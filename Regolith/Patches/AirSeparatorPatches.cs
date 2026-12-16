using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Trace Gas Capture: argon and the other trace gases come from the air. A copy of the Filtration machine with an integrated intake vent in place of the gas
    /// input pipe: it draws the air of the cell it stands in at 75 % of a Powered Vent Large per tick, runs it through the gas filters fitted in it (GasCore's own filters for the
    /// noble gases: print them at a GasCore Filter Bender), sends what they catch out of the filtered port and everything else out of the waste port (which has to be piped to
    /// somewhere that takes it: a vent outside, say).
    ///   - In a room it works as filtration would: the room's air, whatever is in it.
    ///   - In the open (the cell's atmosphere is the planet's) the air is the world's main gases plus its trace gases, which the game's world files do not list: they come
    ///     from the world profile (Data/Profiles/*.json "traceGases", partial pressures in kPa; Mars has argon, the Moon a hair of it). The flow is what the vent would move, so
    ///     a thin or poor atmosphere gives little and needs a lot of air and power.
    /// The filters wear as GasCore and the game make them. Gas only.
    /// </summary>
    internal static class AirSeparator
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.AirSeparatorName);
        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>Share of a Powered Vent Large's pressure step per tick that the intake moves.</summary>
        public const float IntakeShare = 0.75f;
        /// <summary>Pressure step per tick, kPa: set from the vent prefab at start; this is the fallback.</summary>
        public static float StepKPa = 100f;
        /// <summary>Always-on draw while switched on, in watts (intake fan and compressor); the donor adds its own gas-transfer energy.</summary>
        public static float BaseWatts = 1000f;
        /// <summary>It stops drawing while either outlet pipe is at or above this pressure, kPa.</summary>
        public const float LineCapKPa = 4500f;

        private static readonly AccessTools.FieldRef<FiltrationMachineBase, float> PowerUsed = AccessTools.FieldRefAccess<FiltrationMachineBase, float>("_powerUsedDuringTick");
        private static readonly Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));
        private static readonly Dictionary<long, string> Last = new Dictionary<long, string>();

        private static void Say(Thing t, string s) { lock (Last) Last[t.ReferenceId] = s; }
        private static string Said(Thing t) { lock (Last) return Last.TryGetValue(t.ReferenceId, out var s) ? s : ""; }

        public static bool OutletsOk(FiltrationMachineBase m) => m.OutputNetwork != null && m.OutputNetwork2 != null;

        public static void Tick(FiltrationMachineBase m)
        {
            if (!m.OnOff || !m.Powered || !OutletsOk(m) || m.Mode == 0)
            {
                PowerUsed(m) = 0f; m.ProcessedMoles = MoleQuantity.Zero; Say(m, "");
                return;
            }
            var filtered = m.OutputNetwork.Atmosphere; var waste = m.OutputNetwork2.Atmosphere;
            if (filtered == null || waste == null) return;
            float lineKPa; lock (waste) lineKPa = waste.PressureGassesAndLiquids.ToFloat();
            float filteredKPa; lock (filtered) filteredKPa = filtered.PressureGassesAndLiquids.ToFloat();
            if (lineKPa >= LineCapKPa || filteredKPa >= LineCapKPa) { PowerUsed(m) = 0f; m.ProcessedMoles = MoleQuantity.Zero; Say(m, lineKPa >= LineCapKPa ? Loc.T("RegolithAirSepWasteFull", "Waste line full") : Loc.T("RegolithAirSepFilteredFull", "Filtered line full")); return; }

            var fitted = new List<GasFilter>();
            foreach (var slot in m.Slots)
                if (slot != null && slot.Type == Slot.Class.GasFilter && slot.Contains<GasFilter>(out var f) && f != null && !f.IsEmpty) fitted.Add(f);
            if (fitted.Count == 0) { PowerUsed(m) = 0f; m.ProcessedMoles = MoleQuantity.Zero; Say(m, Loc.T("RegolithAirSepNoFilter", "No gas filter fitted.")); return; }

            var src = Controller(m)?.CloneGlobalAtmosphere(m.WorldGrid, 0L);
            if (src == null) return;
            PowerUsed(m) = FiltrationMachineBase.EnergyPerAtmosphere;
            GasMixture mix; float drawn; bool open; float tempK;
            lock (src)
            {
                open = src.Room == null;      // the planet's air (open), not a sealed room's
                tempK = src.Temperature.ToFloat();
                float volume = src.Volume.ToFloat();
                var trace = open ? ProfileStore.Current?.TraceGases : null;
                float pAir = src.PressureGassesAndLiquids.ToFloat(), pTrace = 0f;
                if (trace != null) foreach (var kv in trace) pTrace += (float)kv.Value;
                float pAll = pAir + pTrace;
                if (pAll <= 1e-15f) { m.ProcessedMoles = MoleQuantity.Zero; Say(m, Loc.T("RegolithAirSepNoAir", "No air to draw.")); return; }
                float share = Mathf.Min(1f, StepKPa / pAll);                    // of the cell's air, as a vent would move it
                var airMoles = IdealGas.Quantity(new PressurekPa(pAir * share), src.Volume, src.Temperature);
                mix = src.Remove(airMoles, AtmosphereHelper.MatterState.Gas);
                drawn = airMoles.ToFloat();
                if (trace != null)
                    foreach (var kv in trace)
                    {
                        float mol = IdealGas.Quantity(new PressurekPa((float)kv.Value * share), src.Volume, src.Temperature).ToFloat();
                        GasCoreGas.AddToMixture(ref mix, kv.Key, mol, tempK);
                        drawn += mol;
                    }
            }
            if (!mix.IsValid) { Say(m, Loc.T("RegolithAirSepNoAir", "No air to draw.")); return; }

            var caught = new GasMixture(MoleQuantity.Zero);
            foreach (var f in fitted) f.FilterGas(ref mix, ref caught);          // GasCore's and the game's own filters, as in the Filtration machine
            float caughtMol = caught.GetTotalMolesGassesAndLiquids.ToFloat();
            if (caughtMol > 0f) lock (filtered) filtered.Add(caught);
            lock (waste) waste.Add(mix);
            m.ProcessedMoles = new MoleQuantity(drawn);
            Say(m, open ? Loc.T("RegolithAirSepDrawingOutside", "Outside air: drawing {0:0.###} mol per tick, the filters caught {1:0.#####} mol.", drawn, caughtMol)
                      : Loc.T("RegolithAirSepDrawingRoom", "Room air: drawing {0:0.###} mol per tick, the filters caught {1:0.#####} mol.", drawn, caughtMol));
        }

        public static string Describe(Thing t)
        {
            var m = t as FiltrationMachineBase;
            var sb = new StringBuilder();
            if (m != null) sb.Append((!m.OnOff ? Loc.T("RegolithCommonSwitchedOff", "Switched off.") : !OutletsOk(m) ? Loc.T("RegolithAirSepConnectOutlets", "Filtered or waste outlet not piped") : !m.Powered ? Loc.T("RegolithCommonNoPower", "No power.") : Said(t)));
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(FiltrationMachineBase), nameof(FiltrationMachineBase.OnAtmosphericTick))]
    internal static class AirSeparatorTickPatch
    {
        private static bool Prefix(FiltrationMachineBase __instance)
        {
            if (!AirSeparator.Is(__instance)) return true;
            try { AirSeparator.Tick(__instance); }
            catch (Exception e) { Plugin.Debug("Trace Gas Capture tick failed: " + e.Message); }
            return false;
        }
    }

    /// <summary>The machine has no input pipe: it is operable with its two outlets connected.</summary>
    [HarmonyPatch]
    internal static class AirSeparatorOperablePatch
    {
        private static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(FiltrationMachineBase), "IsOperable");

        private static bool Prefix(FiltrationMachineBase __instance, ref bool __result)
        {
            if (!AirSeparator.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) { __result = false; return false; }
            bool ok = AirSeparator.OutletsOk(__instance);
            if (__instance.Error == 1)
            {
                if (!ok) { __result = false; return false; }
                if (GameManager.RunSimulation) OnServer.Interact(__instance.InteractError, 0);
                __result = true; return false;
            }
            if (ok) { __result = true; return false; }
            if (GameManager.RunSimulation) OnServer.Interact(__instance.InteractError, 1);
            __result = false; return false;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class AirSeparatorTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!AirSeparator.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            RegolithText.Append(ref __result, AirSeparator.Describe(__instance));
        }
    }
}
