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
    /// The Gas Absorber (DESIGN-NOTES-ABSORBER.md; art Art/blender/make_absorber.py, Content/GasAbsorberArt.cs): a bubble column on the Advanced Furnace class that reacts a gas
    /// into a liquid. The chemistry is the ordinary gas-only recipe engine (group "absorber", KilnPatches.ReactGas): a recipe may list vanilla and GasCore liquids in gasIn and gasOut.
    /// This class is the plumbing: the gas inlet and outlet as the donor does them, and the two liquid pumps by name.
    ///   liquid inlet (InputNetwork2): draws every liquid some absorber recipe uses as an input, while the chamber's liquid is below the sight glass's full mark.
    ///   liquid outlet (OutputNetwork2): sends out every liquid some absorber recipe makes (products) and any other no recipe takes (<see cref="Leaving"/>), except one that
    ///     the recipe of a loaded item takes: nitric acid is a product of one recipe and the reagent of the limestone in the bin, and water stays for calcium chloride.
    ///   cooling water in and warm water out (two added ports, optional): the coil, <see cref="Cool"/>. Many absorber reactions give off more heat than their feed
    ///   can soak up, so without the coil the column reaches the recipe's top temperature and the reaction waits.
    /// </summary>
    internal static class GasAbsorber
    {
        public const string Group = "absorber";

        private const string Peroxide = "regolith:liquid_hydrogen_peroxide";
        private const float PeroxideWaterPerMole = 4.41f; // 30 % by weight (DESIGN-NOTES-PEROXIDE.md)

        /// <summary>A vanilla liquid by name, or a GasCore liquid or brine by key (the "liquid_" species and the "_solution" brines).</summary>
        public static bool IsLiquid(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key.Contains(":")) return key.Contains("liquid_") || key.EndsWith("_solution");
            return key == "Water" || key == "PollutedWater" || key.StartsWith("Liquid");
        }

        private static void Take(Atmosphere a, string key, float moles) { if (key.Contains(":")) GasCoreGas.Remove(a, key, moles); else Gases.Remove(a, key, moles); }

        public static (List<string> Inputs, List<string> Products) Liquids(string group = Group)
        {
            var inputs = new List<string>(); var products = new List<string>();
            foreach (var r in KilnRecipes.GasRecipes(group).Concat(KilnRecipes.AllIn(group)))   // the item recipes' liquids too
            {
                foreach (var k in r.GasIn.Keys) if (IsLiquid(k) && !inputs.Contains(k)) inputs.Add(k);
                foreach (var k in r.GasOut.Keys) if (IsLiquid(k) && !products.Contains(k)) products.Add(k);
            }
            return (inputs, products);
        }

        /// <summary>
        /// What the liquid outlet may send out: every product, and any other liquid no absorber recipe takes, such as sodium aluminate
        /// solution left in the column of an older save, or a condensate. Products only while GasCore cannot yet list the liquids.
        /// </summary>
        private static IEnumerable<string> Leaving(List<string> inputs, List<string> products)
        {
            var all = GasCoreGas.LiquidNames();
            return all == null ? products : products.Union(all.Where(k => !inputs.Contains(k)));
        }

        /// <summary>The liquids the recipes of the items now loaded take in: these stay in the column.</summary>
        private static HashSet<string> Held(AdvancedFurnace f, string group = Group)
        {
            var held = new HashSet<string>();
            var state = Kiln.For(f);
            lock (state)
                foreach (var charge in state.Charges)
                {
                    if (!(charge.Value > 1e-4f)) continue;
                    foreach (var r in KilnRecipes.ForInput(group, charge.Key))
                        foreach (var key in r.GasIn.Keys) if (IsLiquid(key)) held.Add(key);
                    foreach (var r in KilnRecipes.GasRecipes(group)) // a catalyst in the bin (silver ore for hydrogen peroxide): its recipe's liquid stays too
                        if (r.CatalystHashes.ContainsKey(charge.Key))
                            foreach (var key in r.GasIn.Keys) if (IsLiquid(key)) held.Add(key);
                }
            return held;
        }

        public static void Pump(AdvancedFurnace f, float dt, string group = Group)
        {
            var chamber = f.InternalAtmosphere; if (chamber == null) return;
            Cool(f, chamber, dt);
            var (inputs, products) = Liquids(group);
            float cap = KilnTuning.AbsorberLiquidMolPerSecond * dt;

            var inNet = f.InputNetwork2?.Atmosphere;
            bool column = group == Group; // the Gas Absorber's column holds 100 L and fills at 2 L a second; the Membrane Cell keeps its own limits
            float fullRatio = column ? GasAbsorberArt.ColumnFullRatio(chamber) : GasAbsorberArt.FullRatio;
            if (inNet != null && inputs.Count > 0 && chamber.LiquidVolumeRatio < fullRatio)
            {
                // The litres still to draw this tick: the pump's share and what the column has room for, spread over the liquids in the order the recipes list them.
                float litresLeft = column ? KilnTuning.AbsorberFillLitresPerSecond * dt : float.MaxValue;
                if (column) litresLeft = Mathf.Min(litresLeft, Mathf.Max(0f, (fullRatio - chamber.LiquidVolumeRatio) * chamber.Volume.ToFloat()));
                foreach (var key in inputs)
                {
                    float avail; float kelvin;
                    lock (inNet) { avail = Gases.Moles(inNet, key); kelvin = inNet.Temperature.ToFloat(); }
                    float perMole = column ? Mathf.Max(0.001f, PrecipitationTank.LitresPerMole(key)) : 1f;
                    float n = Mathf.Min(avail, column ? litresLeft / perMole : cap);
                    if (n <= 1e-4f) continue;
                    lock (inNet) Take(inNet, key, n);
                    lock (chamber) Gases.Add(chamber, key, n, kelvin);
                    if (column) litresLeft -= n * perMole;
                }
            }

            var outNet = f.OutputNetwork2?.Atmosphere;
            if (outNet != null && outNet.PressureGassesAndLiquids.ToFloat() <= KilnTuning.AbsorberOutputMaxKPa)
            {
                var held = Held(f, group);
                foreach (var key in Leaving(inputs, products))
                {
                    if (held.Contains(key)) continue;
                    float have; float kelvin;
                    lock (chamber) { have = Gases.Moles(chamber, key); kelvin = chamber.Temperature.ToFloat(); }
                    float n = Mathf.Min(have, cap);
                    if (n <= 1e-4f) continue;
                    lock (chamber) Take(chamber, key, n);
                    lock (outNet) Gases.Add(outNet, key, n, kelvin);
                    if (key == Peroxide) CarryWater(chamber, outNet, n * PeroxideWaterPerMole, kelvin);
                }
            }
        }

        /// <summary>Peroxide leaves with its water, a 30 % mixture, even while the bin's item holds the column's water back; boiling the water off concentrates it.</summary>
        private static void CarryWater(Atmosphere chamber, Atmosphere outNet, float moles, float kelvin)
        {
            float n;
            lock (chamber) { n = Mathf.Min(moles, Gases.Moles(chamber, "Water")); if (n > 1e-4f) Take(chamber, "Water", n); }
            if (n > 1e-4f) lock (outNet) Gases.Add(outNet, "Water", n, kelvin);
        }

        // ---- the cooling water coil ----

        private class Coil { public Thing Machine; public Atmosphere In, Out; }
        private static readonly Dictionary<long, Coil> Coils = new Dictionary<long, Coil>();
        private static float _nextLook;
        private const float WaterLitresPerMole = 0.018f; // the game's liquid water

        /// <summary>
        /// The cooling coil: draws coolant (any liquid, water or a GasCore liquid) from the pipe on the coil's inlet, up to AbsorberCoolantMolPerSecond of water's volume a second, warms it to
        /// AbsorberCoilApproachKelvin under the column and sends it out of the coil's outlet; the heat it gains leaves the column with it. It takes nothing from a column
        /// that is not warmer than the water by more than that, and never cools it closer to the water than that. Each atmosphere is locked on its own, never nested.
        /// </summary>
        private static void Cool(AdvancedFurnace f, Atmosphere chamber, float dt)
        {
            Atmosphere waterIn, waterOut;
            lock (Coils)
            {
                if (!Coils.TryGetValue(f.ReferenceId, out var coil)) Coils[f.ReferenceId] = coil = new Coil();
                coil.Machine = f;
                waterIn = coil.In; waterOut = coil.Out;
            }
            if (waterIn == null || waterOut == null) return;

            // Whatever liquid the coil's inlet pipe carries is the coolant: each liquid in the proportions the pipe holds it, with its own heat capacity and volume.
            var keys = CoolantKeys();
            float tin; var share = new Dictionary<string, float>(); float have = 0f, litresPerMole = 0f, heatPerMole = 0f;
            lock (waterIn)
            {
                tin = waterIn.Temperature.ToFloat();
                foreach (var key in keys) { float m = Gases.Moles(waterIn, key); if (m > 1e-6f) { share[key] = m; have += m; } }
            }
            if (have < 0.05f) return;
            foreach (var key in share.Keys.ToList())
            {
                float fraction = share[key] / have; share[key] = fraction;
                float perMole = key == "Water" ? WaterLitresPerMole : Mathf.Max(0.001f, GasCoreGas.LitresPerMole(key));
                litresPerMole += fraction * perMole;
                heatPerMole += fraction * Gases.HeatPerMole(key);
            }
            float room; // coolant the outlet line can still take, moles: an overfilled liquid pipe goes to enormous pressure, so a tenth of it is left free, as the Belt Filter does
            lock (waterOut)
            {
                if (waterOut.PressureGassesAndLiquids.ToFloat() > KilnTuning.AbsorberOutputMaxKPa) return;
                room = (0.9f * waterOut.Volume.ToFloat() - waterOut.TotalVolumeLiquids.ToFloat()) / litresPerMole;
            }
            if (room <= 0f) return;

            float column, capacity; lock (chamber) { column = chamber.Temperature.ToFloat(); capacity = (float)chamber.GasMixture.HeatCapacity.ToDouble(); }
            float approach = KilnTuning.AbsorberCoilApproachKelvin;
            float tout = column - approach;
            if (tout <= tin) return;
            float perMoleHeat = heatPerMole * (tout - tin);
            float flow = KilnTuning.AbsorberCoolantMolPerSecond * WaterLitresPerMole * dt / litresPerMole; // the same litres a second as the water coil always drew
            float n = Mathf.Min(flow, have * 0.95f, room, capacity * (column - tin - approach) / perMoleHeat);
            if (n <= 1e-4f) return;

            foreach (var kv in share)
            {
                float moles = n * kv.Value;
                lock (waterIn) { if (kv.Key == "Water") waterIn.GasMixture.Water.Remove(new MoleQuantity(moles)); else Gases.Remove(waterIn, kv.Key, moles); }
                lock (waterOut) Gases.Add(waterOut, kv.Key, moles, tout);
            }
            lock (chamber) chamber.GasMixture.RemoveEnergy(new MoleEnergy(n * perMoleHeat));
        }

        /// <summary>The liquids a coil can carry: the game's water and every liquid GasCore lists.</summary>
        private static List<string> CoolantKeys()
        {
            var keys = new List<string> { "Water" };
            var all = GasCoreGas.LiquidNames();
            if (all != null) keys.AddRange(all.Where(k => k != "Water"));
            return keys;
        }

        /// <summary>Main thread: find the pipe networks on each absorber's coil ports (a port's collider can only be read here).</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1f;
            List<KeyValuePair<long, Coil>> coils; lock (Coils) coils = Coils.ToList();
            foreach (var kv in coils)
            {
                var machine = kv.Value.Machine;
                if (machine == null || machine.ThingTransform == null) { lock (Coils) Coils.Remove(kv.Key); continue; }
                var waterIn = PortNetwork(machine, GasAbsorberArt.CoolInName); var waterOut = PortNetwork(machine, GasAbsorberArt.CoolOutName); // no device field holds the coil ports
                lock (Coils) { kv.Value.In = waterIn; kv.Value.Out = waterOut; }
            }
        }

        private static Atmosphere PortNetwork(Thing t, string colliderName) => PortPipes.Network(t, colliderName);

        public static string Describe(Assets.Scripts.Objects.Thing t)
        {
            var chamber = (t as FurnaceBase)?.InternalAtmosphere;
            if (chamber == null) return "";
            return Loc.T("RegolithAbsorberLiquid", "Liquid column {0:0} % full ({1:0} of {2:0} L)", Mathf.Clamp01(chamber.LiquidVolumeRatio / GasAbsorberArt.ColumnFullRatio(chamber)) * 100f, chamber.LiquidVolumeRatio * chamber.Volume.ToFloat(), GasAbsorberArt.FullLitres);
        }
    }

    /// <summary>The donor drains chamber liquid into OutputNetwork2 on its own; the absorber lets only the products out, so it does the gas and the liquids itself.</summary>
    [HarmonyPatch(typeof(AdvancedFurnace), nameof(AdvancedFurnace.HandleGasInput))]
    internal static class AbsorberPlumbingPatch
    {
        private static bool Prefix(AdvancedFurnace __instance)
        {
            if (__instance.PrefabHash != Kiln.AbsorberHash) return true;
            if (__instance.OnOff && __instance.Powered && __instance.Error <= 0)
            {
                if (__instance.InputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InputNetwork.Atmosphere, __instance.InternalAtmosphere, new VolumeLitres(__instance.OutputSetting2), AtmosphereHelper.MatterState.Gas, MoleQuantity.Zero);
                if (__instance.OutputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InternalAtmosphere, __instance.OutputNetwork.Atmosphere, new VolumeLitres(__instance.OutputSetting), AtmosphereHelper.MatterState.Gas, MoleQuantity.Zero);
                if (__instance.IsStructureCompleted) GasAbsorber.Pump(__instance, AtmosphericsManager.Instance.TickSpeedSeconds);
            }
            return false;
        }
    }
}
