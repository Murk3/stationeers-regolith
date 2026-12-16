using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Membrane Cell: a chlor-alkali and hydrochloric acid cell, on the Advanced Furnace body like the Gas Absorber, running the
    /// gas recipe engine in its own group ("membrane": Data/Recipes/kiln.json). A feed of brine or hydrochloric acid comes in on the liquid inlet (InputNetwork2, with spare water in the same
    /// pipe if a recipe asks for it); caustic soda solution and the water that is left go out on the liquid outlet (OutputNetwork2); chlorine goes out on the gas outlet (OutputNetwork) and
    /// hydrogen on its own added port ("RegolithCellHydrogenOut"), so the two gases never mix, as in a real cell. The pumping is the Absorber's (GasAbsorber.Pump, by group).
    /// Power: an electric machine. Its heater holds the cell at 90 C and its draw is what the reactions take, 2 F V a mole of chlorine (3.0 V for brine, the sourced figure; 2.0 V for
    /// hydrochloric acid, no source found for a diaphragm cell). All the electricity is counted as taken by the reaction; the heat the extra voltage would
    /// give off is not modelled. Not modelled: the membrane, the Ti/RuO2 anode and nickel cathode, brine purity (calcium and magnesium under 20 ppb) and the water of real 22-37 % acid.
    /// </summary>
    internal static class MembraneCell
    {
        public const string HydrogenPort = "RegolithCellHydrogenOut";
        public const string Group = "membrane";
        private const string Chlorine = "halogens:chlorine", Hydrogen = "Hydrogen";
        /// <summary>Most a gas outlet moves a second, moles.</summary>
        private const float VentMolPerSecond = 5f;

        private class Port { public Thing Machine; public Atmosphere Hydrogen; }
        private static readonly Dictionary<long, Port> Ports = new Dictionary<long, Port>();
        private static float _nextLook;

        public static bool Is(Thing t) => t != null && t.PrefabHash == Kiln.MembraneHash;

        private static void Move(Atmosphere chamber, Atmosphere outNet, string key, float dt)
        {
            if (outNet == null) return;
            float have, kelvin; lock (chamber) { have = Gases.Moles(chamber, key); kelvin = chamber.Temperature.ToFloat(); }
            float n = Mathf.Min(have, VentMolPerSecond * dt);
            if (n <= 1e-4f) return;
            lock (outNet) { if (outNet.PressureGassesAndLiquids.ToFloat() > KilnTuning.AbsorberOutputMaxKPa) return; }
            lock (chamber) { if (key.Contains(":")) GasCoreGas.Remove(chamber, key, n); else Gases.Remove(chamber, key, n); }
            lock (outNet) Gases.Add(outNet, key, n, kelvin);
        }

        /// <summary>Chlorine out of the gas outlet and hydrogen out of its own port, nothing else (the liquids go by the Absorber's pump).</summary>
        public static void Vent(AdvancedFurnace f, float dt)
        {
            var chamber = f.InternalAtmosphere; if (chamber == null) return;
            Move(chamber, f.OutputNetwork?.Atmosphere, Chlorine, dt);
            Atmosphere h2; lock (Ports) { h2 = Ports.TryGetValue(f.ReferenceId, out var p) ? p.Hydrogen : null; if (p == null) Ports[f.ReferenceId] = new Port { Machine = f }; }
            Move(chamber, h2, Hydrogen, dt);
        }

        /// <summary>Main thread: find the pipe network on each cell's hydrogen port (a port's collider can only be read here).</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1f;
            List<KeyValuePair<long, Port>> ports; lock (Ports) ports = Ports.ToList();
            foreach (var kv in ports)
            {
                var machine = kv.Value.Machine;
                if (machine == null || machine.ThingTransform == null) { lock (Ports) Ports.Remove(kv.Key); continue; }
                var port = (machine as SmallGrid)?.OpenEnds?.FirstOrDefault(c => c != null && c.Collider != null && c.Collider.name == HydrogenPort);
                var net = port?.GetPipe()?.PipeNetwork?.Atmosphere;
                lock (Ports) kv.Value.Hydrogen = net;
            }
        }
    }

    /// <summary>The cell's own plumbing: the donor would send every gas out of one outlet and every liquid out of the second.</summary>
    [HarmonyPatch(typeof(AdvancedFurnace), nameof(AdvancedFurnace.HandleGasInput))]
    internal static class MembraneCellPlumbingPatch
    {
        private static bool Prefix(AdvancedFurnace __instance)
        {
            if (!MembraneCell.Is(__instance)) return true;
            if (__instance.OnOff && __instance.Powered && __instance.Error <= 0 && __instance.IsStructureCompleted)
            {
                float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
                GasAbsorber.Pump(__instance, dt, MembraneCell.Group);
                MembraneCell.Vent(__instance, dt);
            }
            return false;
        }
    }

    /// <summary>
    /// What the Membrane Cell and the Corona Generator say when the chamber is looked at (they showed the Electric Kiln's "Reductant carbon, Charge, Products
    /// waiting", which mean nothing to a gas and liquid reactor): the heater, what it is making, and why not when it is idle.
    /// </summary>
    internal static class GasReactorTip
    {
        public static string Describe(Thing t, string group)
        {
            var m = t as FurnaceBase; var chamber = m?.InternalAtmosphere;
            if (m == null || chamber == null) return "";
            if (!m.OnOff) return Loc.T("RegolithCommonSwitchedOff", "Switched off.");
            if (!m.Powered) return Loc.T("RegolithReactorNotPowered", "NOT POWERED: needs about {0:0.#} kW", KilnTuning.HeaterWatts(group) / 1000f);
            var s = Kiln.For(m);
            float kelvin = chamber.Temperature.ToFloat(), target = s.TargetKelvin > 0f ? s.TargetKelvin : KilnTuning.DefaultTarget(group);
            (float Rate, float Window) last; lock (KilnGasReactions.Last) KilnGasReactions.Last.TryGetValue(m.ReferenceId, out last);
            var sb = new System.Text.StringBuilder();
            sb.Append(Loc.T("RegolithReactorHeat", "Cell {0:0} K, held at {1:0} K, drawing {2:0.#} kW.", kelvin, target, s.HeaterWatts / 1000f));
            if (last.Rate > 1e-5f) sb.Append("\n" + Loc.T("RegolithReactorMaking", "Running: {0:0.###} mol of reaction a second.", last.Rate));
            else
            {
                string why;
                float lowest = float.MaxValue;
                foreach (var r in KilnRecipes.GasRecipes(group)) lowest = System.Math.Min(lowest, r.MinKelvin);
                if (group == "membrane")
                    why = kelvin < lowest - 1f ? Loc.T("RegolithMembraneWarming", "Warming up: it starts at {0:0} K.", lowest)
                        : Gases.Moles(chamber, "regolith:sodium_chloride_solution") < 0.01f && Gases.Moles(chamber, "LiquidHydrochloricAcid") < 0.01f ? Loc.T("RegolithMembraneNoFeed", "No brine or hydrochloric acid in the cell")
                        : Loc.T("RegolithReactorIdle", "Idle: waiting for feed or room to work.");
                else
                {
                    float oxygen = Gases.Moles(chamber, "Oxygen"), ozone = Gases.Moles(chamber, "Ozone");
                    why = oxygen < 0.01f ? Loc.T("RegolithCoronaNoOxygen", "No oxygen in the cell")
                        : kelvin < lowest - 1f || kelvin > 330f ? Loc.T("RegolithCoronaOutsideWindow", "Outside its working range ({0:0} to {1:0} K).", lowest, 320f)
                        : ozone / System.Math.Max(1e-6f, oxygen + ozone) > 0.065f ? Loc.T("RegolithCoronaAtLimit", "Cell gas at its richest in ozone")
                        : Loc.T("RegolithReactorIdle", "Idle: waiting for feed or room to work.");
                }
                sb.Append("\n" + why);
            }
            if (group == "corona") sb.Append("\n" + Loc.T("RegolithCoronaHazard", "Ozone explodes above 40 kPa (spark: 12 kPa)"));
            if (group == "membrane") sb.Append("\n" + Loc.T("RegolithMembraneLiquid", "Liquid in the cell {0:0} % of its volume.", chamber.LiquidVolumeRatio * 100f));
            return sb.ToString();
        }
    }
}
