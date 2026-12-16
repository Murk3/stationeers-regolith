using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Assets.Scripts.Atmospherics;
using HarmonyLib;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Our two patches on GasCore for solution liquids (DESIGN-NOTES-CHEMISTRY.md; rule in Content/SolutionLiquids.cs). They are installed by hand, because GasCore is a soft dependency and may load
    /// after us: tried at Awake and again once prefabs load, which is before any world does.
    /// 1. Boiling: GasCore boils one mole of liquid into one mole of vapour. A mole of our solution stands for W moles of water (its specific heat / 72), so the volume GasCore caps the boiling against
    ///    is divided by W, the steam it hands back is multiplied by W, and the steam is given the rest of the heat the boiled solution held (the definitions' ratio of 1 / W hands it only one mole of water's
    ///    worth). The net cost is then W x 8,000 J per mole of solution, the game's water. Without this patch the other water is lost and the pipe cools: safe, never a runaway.
    /// 2. Saves: a pipe's heat is saved as energy. Saves from before 0.1.4 (no "solutionHeat" mark in the sidecar) have each solution's energy rescaled to its new specific heat as the atmosphere loads.
    /// </summary>
    internal static class SolutionHeat
    {
        /// <summary>The mark written to the sidecar: this save's solution energies are on the 0.1.4 figures.</summary>
        public const int SaveMark = 2;

        public static bool BoilingPatched, SaveHookPatched;

        /// <summary>The save being loaded (or loaded last, until the next save) is from before 0.1.4.</summary>
        public static volatile bool OldSave;
        public static int Converted, LeftAlone;

        /// <summary>Specific heats as released up to 0.1.3: 36 for these five, 110 for the others.</summary>
        private static readonly HashSet<string> OldThirtySix = new HashSet<string>
        {
            "regolith:sodium_chloride_solution", "regolith:magnesium_sulphate_solution", "regolith:perchlorate_solution",
            "regolith:aluminium_chloride_solution", "regolith:calcium_chloride_solution",
        };

        private static readonly HashSet<string> OldHundredTen = new HashSet<string>
        {
            "regolith:sodium_carbonate_solution", "regolith:aluminium_sulphate_solution", "regolith:potassium_sulphate_solution", "regolith:phosphoric_acid_solution",
            "regolith:sodium_sulphate_solution", "regolith:potassium_nitrate_solution", "regolith:potassium_chloride_solution", "regolith:monoammonium_phosphate_solution",
            "regolith:diammonium_phosphate_solution", "regolith:sodium_hydroxide_solution", "regolith:bleach_solution", "regolith:sodium_aluminate_solution",
            "regolith:magnesium_chloride_solution", "regolith:ammonium_chloride_solution", "regolith:sodium_bromide_solution", "regolith:hydroiodic_acid_solution",
            "regolith:calcium_iodate_solution", "regolith:lithium_sulphate_solution", "regolith:lithium_carbonate_solution",
        };

        /// <summary>A solution's temperature on its old figure must be in this range for its energy to be rescaled (a guard against rescaling twice, and against pipes that had already run away).</summary>
        private const double LowestKelvin = 150.0, HighestKelvin = 700.0;

        public static void TryInstall(Harmony harmony)
        {
            if (BoilingPatched && SaveHookPatched) return;
            bool here = false;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == "GasCore.Runtime") here = true;
            if (!here || harmony == null) return; // GasCore not loaded yet (tried again later) or not present
            try { Impl.Install(harmony); }
            catch (Exception e) { Plugin.Log.LogError("[Regolith] Could not patch GasCore for solution liquids: " + e); }
        }

        private static class Impl
        {
            private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Install(Harmony harmony)
            {
                var runtime = typeof(GasCore.Runtime.GasCoreApi).Assembly;
                if (!BoilingPatched)
                {
                    var boil = runtime.GetType("GasCore.Runtime.Atmospherics.DynamicPhaseChangeEngine")?.GetMethod("ChangeState", Any);
                    if (boil == null) Plugin.Log.LogError("[Regolith] GasCore's boiling method was not found: boiling a solution will lose its water.");
                    else
                    {
                        harmony.Patch(boil, prefix: new HarmonyMethod(typeof(Impl), nameof(BoilPrefix)), postfix: new HarmonyMethod(typeof(Impl), nameof(BoilPostfix)));
                        BoilingPatched = true;
                    }
                }
                if (!SaveHookPatched)
                {
                    var load = runtime.GetType("GasCore.Runtime.Persistence.PersistenceSavePatches")?.GetMethod("BuildAtmosphereLoadState", Any);
                    if (load == null) Plugin.Log.LogError("[Regolith] GasCore's atmosphere load method was not found: solutions in older saves will load at the wrong temperature.");
                    else
                    {
                        harmony.Patch(load, prefix: new HarmonyMethod(typeof(Impl), nameof(LoadPrefix)));
                        SaveHookPatched = true;
                    }
                }
            }

            /// <summary>Moles of water in a mole of this liquid (and its specific heat) if it is one of our solutions as the rule defines them, else 0.</summary>
            private static double Waters(Mole mole, out double specificHeat)
            {
                specificHeat = 0.0;
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                if (registry == null || !GasCore.Runtime.GasCoreApi.TryGetRegistryId(mole, out var id) || !registry.TryGetBySlot(id.Slot, out var entry)) return 0.0;
                var definition = entry.Definition;
                var key = definition.Key;
                if (!key.StartsWith("regolith:", StringComparison.Ordinal) || !key.EndsWith("_solution", StringComparison.Ordinal)) return 0.0;
                if (definition.PhaseChange.EvaporatesTo != "stationeers:steam") return 0.0;
                specificHeat = definition.Thermo.SpecificHeatJPerMolK;
                double waters = specificHeat / Content.SolutionLiquids.GameWaterSpecificHeat;
                return waters > 1.0 && Math.Abs(definition.PhaseChange.EvaporationRatio * waters - 1.0) < 1e-6 ? waters : 0.0;
            }

            /// <summary>GasCore's own test for freezing: at or below the liquid's freezing point.</summary>
            private static bool Frozen(double kelvin, Mole mole)
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                return registry != null && GasCore.Runtime.GasCoreApi.TryGetRegistryId(mole, out var id) && registry.TryGetBySlot(id.Slot, out var entry)
                    && kelvin <= entry.Definition.Thermo.FreezingTemperatureK;
            }

            private static string KeyOf(Mole mole)
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                return registry != null && GasCore.Runtime.GasCoreApi.TryGetRegistryId(mole, out var id) && registry.TryGetBySlot(id.Slot, out var entry) ? entry.Definition.Key : null;
            }

            /// <summary>What the postfix needs about the solution as it was before boiling.</summary>
            private struct Boil { public double Waters, SpecificHeat, Kelvin, Held; public string Key; }

            private static bool BoilPrefix(ref Mole source, ref VolumeLitres volume, ref Mole result, ref bool __result, out Boil __state)
            {
                __state = default;
                try
                {
                    double waters = Waters(source, out var specificHeat), moles = source.Quantity.ToDouble();
                    if (waters <= 0.0 || !(moles > 0.0)) return true;
                    var key = KeyOf(source);
                    // at its freezing point a solution does not boil, it turns to ice (in a thin room it boiled away first and left only its salt;
                    // the game looks for freezing after boiling, so nothing was left to freeze)
                    if (Frozen(source.Energy.ToDouble() / (moles * specificHeat), source))
                    {
                        result = default;
                        __result = true;   // nothing changed state this time
                        return false;
                    }
                    double held = PipeScale.Held(key); // water the scale keeps back (-1: this boiling leaves none)
                    __state = new Boil { Waters = waters, SpecificHeat = specificHeat, Kelvin = source.Energy.ToDouble() / (moles * specificHeat), Held = held, Key = key };
                    volume = new VolumeLitres(volume.ToDouble() / (waters - Math.Max(0.0, held)));
                }
                catch (Exception e) { Plugin.Debug("Solution boiling check failed: " + e.Message); }
                return true;
            }

            private static void BoilPostfix(bool __result, ref Mole result, Boil __state)
            {
                if (__state.Waters <= 0.0 || !__result) return;
                double boiled = result.Quantity.ToDouble(); // moles of solution
                if (!(boiled > 0.0)) return;
                double rest = (__state.SpecificHeat - Content.SolutionLiquids.GameWaterSpecificHeat) * __state.Kelvin * boiled; // the other waters' share of the heat
                double held = Math.Max(0.0, __state.Held);
                rest -= held * Content.SolutionLiquids.GameWaterSpecificHeat * __state.Kelvin * boiled; // the held water's own heat goes with the scale
                result.Set(new MoleQuantity(boiled * (__state.Waters - held)), new MoleEnergy(result.Energy.ToDouble() + rest));
                if (__state.Held >= 0.0) PipeScale.Boiled(__state.Key, boiled, held, __state.Kelvin);
            }

            /// <summary>Gives GasCore a rescaled copy of an old save's atmosphere; the loaded world data itself is not changed.</summary>
            private static void LoadPrefix(ref GasCore.Registry.GasCoreAtmosphereSaveData data, GasCore.Registry.GasRegistry registry)
            {
                if (!OldSave || data?.Gases == null || registry == null) return;
                var gases = new List<GasCore.Registry.GasCoreAtmosphereGasSaveData>(data.Gases.Count);
                bool changed = false;
                foreach (var gas in data.Gases)
                {
                    double energy = gas.Energy;
                    double was = OldThirtySix.Contains(gas.Key) ? 36.0 : OldHundredTen.Contains(gas.Key) ? 110.0 : 0.0;
                    if (was > 0.0 && gas.Moles > 0.0 && registry.TryGetByKey(gas.Key, out var entry))
                    {
                        double kelvin = gas.Energy / (gas.Moles * was);
                        if (kelvin >= LowestKelvin && kelvin <= HighestKelvin)
                        {
                            energy = gas.Energy * entry.Definition.Thermo.SpecificHeatJPerMolK / was;
                            changed = true;
                            Converted++;
                        }
                        else
                        {
                            LeftAlone++;
                            Plugin.Log.LogWarning($"[Regolith] Older save: {gas.Key} in atmosphere {data.ReferenceId} reads {kelvin:0} K on its old figure; its heat is left as saved.");
                        }
                    }
                    gases.Add(new GasCore.Registry.GasCoreAtmosphereGasSaveData(gas.Key, gas.StableHash, gas.Moles, energy));
                }
                if (!changed) return;
                data = new GasCore.Registry.GasCoreAtmosphereSaveData(data.ReferenceId, gases);
                Plugin.Debug($"Older save: solution heat rescaled in atmosphere {data.ReferenceId}.");
            }
        }
    }
}
