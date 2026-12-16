using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The vanilla Electrolyzer (ElectrolysisMachine) on the mod's liquids (DESIGN-NOTES-UNUSED-SALTS.md). The game's own machine takes only water from its input pipe and
    /// puts oxygen and hydrogen into its output pipe. It has one liquid inlet and one gas outlet, so what a reaction here makes goes back into the input pipe (a circulating loop) and the
    /// hydrogen goes out. The first of these that the pipe can feed runs instead of the water:
    ///   brine below 40 C:           2 NaCl + H2O -> NaOCl + NaCl + H2     (bleach)
    ///   brine at 40 C and above:    NaCl + 3 H2O -> NaClO3 + 3 H2         (chlorate)
    ///   sodium chlorate solution:   NaClO3 + H2O -> NaClO4 + H2           (perchlorate; so a brine loop left running goes on to it once the salt is used up)
    ///   sulphur dioxide and water:  SO2 + 2 H2O -> H2SO4 + H2             (SO2 as gas or liquid in the pipe)
    ///   sodium sulphate solution:   Na2SO4 + 3 H2O -> H2SO4 + 2 NaOH + H2 + 1/2 O2   (salt splitting): the acid goes back into the input pipe with
    ///                               the water the solution gives up, the caustic soda solution into the machine's SECOND input pipe (the two compartments of a real cell), hydrogen and
    ///                               oxygen out of the gas outlet together as the game's own water electrolysis does. It runs only with a pipe on input 2 (else the machine does what it did).
    /// The brine reactions need spare water in the pipe as well, to make up the product solutions. Water is untouched: with none of these in the pipe the vanilla code runs as before.
    /// Real cells use ruthenium-oxide coated titanium anodes for brine (with a little sodium dichromate for chlorate), platinum or lead dioxide for perchlorate and platinum for sulphur
    /// dioxide: none is modelled. Left out: the little oxygen real brine cells give off with their hydrogen, and the heat sulphuric acid gives off on mixing with water.
    /// Power is the game's own: the machine's draw times its efficiency factor is the reaction energy a tick (the game's x40), divided by the reaction's energy per mole.
    /// </summary>
    internal static class Electrolyzer
    {
        public const float ChlorateKelvin = 313.15f;   // 40 C: below it brine makes bleach, from it chlorate

        private const string Brine = "regolith:sodium_chloride_solution", Bleach = "regolith:bleach_solution", Chlorate = "regolith:sodium_chlorate_solution",
                             Perchlorate = "regolith:sodium_perchlorate_solution", Acid = "regolith:liquid_sulphuric_acid", Dioxide = "regolith:sulphur_dioxide",
                             LiquidDioxide = "regolith:liquid_sulphur_dioxide",
                             SodiumSulphate = "regolith:sodium_sulphate_solution", SodiumHydroxide = "regolith:sodium_hydroxide_solution";

        public sealed class Cell
        {
            public string Name, Product;
            public (string Key, float Moles)[] In;
            public float Hydrogen, Joules, MinKelvin = 0f, MaxKelvin = float.MaxValue;
            /// <summary>Salt splitting: oxygen out with the hydrogen; the water the solution gives back into the input pipe; the second product (per mole of Product) into input 2.</summary>
            public float Oxygen, WaterBack;
            public string SecondProduct; public float SecondMoles;
        }

        // Per mole of product. Water in a brine reaction: what the reaction uses plus what the product solution holds beyond the brine's own (WaterChemistry: brine 9, bleach 22.1, chlorate 21.3).
        // Energies are reaction enthalpies: bleach and chlorate sourced; perchlorate +260.5 from ion figures not checked against a table; sulphur dioxide +54.5 to the pure acid
        // (formation enthalpies from memory), and 25 more where it starts as a liquid.
        public static readonly Cell[] Cells =
        {
            new Cell { Name = "bleach", In = new[] { (Brine, 2f), ("Water", 5.1f) }, Product = Bleach, Hydrogen = 1f, Joules = 345800f, MaxKelvin = ChlorateKelvin },
            new Cell { Name = "chlorate", In = new[] { (Brine, 1f), ("Water", 15.3f) }, Product = Chlorate, Hydrogen = 3f, Joules = 920700f, MinKelvin = ChlorateKelvin },
            new Cell { Name = "perchlorate", In = new[] { (Chlorate, 1f) }, Product = Perchlorate, Hydrogen = 1f, Joules = 260500f },
            new Cell { Name = "sulphuric acid", In = new[] { (Dioxide, 1f), ("Water", 2f) }, Product = Acid, Hydrogen = 1f, Joules = 54500f },
            new Cell { Name = "sulphuric acid", In = new[] { (LiquidDioxide, 1f), ("Water", 2f) }, Product = Acid, Hydrogen = 1f, Joules = 79400f },
            // Salt splitting. Per mole of sodium sulphate (a solution of 40.4 waters): 3 waters go (2 into the ion exchange, 1 into the hydrogen and oxygen), the two caustic soda solutions
            // take 2 x 2.04, so 40.4 - 3 - 4.08 = 33.32 waters are left free. Energy 492,790 J a mole: the mod's own heat for the acid and caustic soda neutralising to sodium sulphate
            // solution (206,960, Tools/make_neutralisation.py) run backwards, plus 285,830 for splitting a mole of water; real cells need 4,600 to 4,800 kWh a tonne of NaOH
            // (about 1,325 kJ a mole of sodium sulphate), the extra lost as voltage and heat: not modelled, like the other cells.
            new Cell { Name = "salt splitting", In = new[] { (SodiumSulphate, 1f) }, Product = Acid, Hydrogen = 1f, Oxygen = 0.5f, WaterBack = 33.32f, Joules = 492790f,
                       SecondProduct = SodiumHydroxide, SecondMoles = 2f },
        };

        private static readonly HashSet<long> Reported = new HashSet<long>();

        public static void Report(ElectrolysisMachine m, Cell cell)
        {
            lock (Reported)
                if (!Reported.Add(m.ReferenceId)) return;
            Plugin.Log.LogInfo($"[Regolith] Electrolyzer {m.ReferenceId} connections: input {m.InputNetwork != null}, input 2 {m.InputNetwork2 != null}, output {m.OutputNetwork != null}, output 2 {m.OutputNetwork2 != null}. Making {cell.Name}: power {ElectrolysisMachine.ActiveUsedPower:0} W x {ElectrolysisMachine.ElectricEfficiency:0}, atmosphere tick {AtmosphericsManager.Instance.TickSpeedSeconds:0.###} s, {ElectrolysisMachine.ElectricEfficiency * ElectrolysisMachine.ActiveUsedPower / cell.Joules:0.###} mol a tick.");
        }

        /// <summary>The first reaction the input pipe can feed, and how many moles of product it has the ingredients for.</summary>
        public static Cell Pick(Atmosphere input, float kelvin, bool hasSecondInput, out float most)
        {
            foreach (var cell in Cells)
            {
                most = 0f;
                if (kelvin < cell.MinKelvin || kelvin >= cell.MaxKelvin) continue;
                if (cell.SecondProduct != null && !hasSecondInput) continue;
                float n = float.MaxValue;
                foreach (var (key, moles) in cell.In) n = Mathf.Min(n, Gases.Moles(input, key) / moles);
                if (!(n > 1e-4f)) continue;
                most = n;
                return cell;
            }
            most = 0f;
            return null;
        }
    }

    [HarmonyPatch(typeof(ElectrolysisMachine), nameof(ElectrolysisMachine.OnAtmosphericTick))]
    internal static class ElectrolyzerLiquidPatch
    {
        private static readonly Func<ElectrolysisMachine, bool> Operable = AccessTools.MethodDelegate<Func<ElectrolysisMachine, bool>>(AccessTools.PropertyGetter(typeof(ElectrolysisMachine), "IsOperable"));

        private static bool Prefix(ElectrolysisMachine __instance)
        {
            try
            {
                if (!__instance.OnOff || !__instance.Powered) return true;           // the game's idle handling
                var input = __instance.InputNetwork?.Atmosphere;
                var gasOut = __instance.OutputNetwork?.Atmosphere;
                var second = __instance.InputNetwork2?.Atmosphere;
                if (input == null || gasOut == null) return true;
                float kelvin, most;
                Electrolyzer.Cell cell;
                lock (input)
                {
                    kelvin = input.Temperature.ToFloat();
                    if (!(kelvin > 1f)) kelvin = 293.15f;
                    cell = Electrolyzer.Pick(input, kelvin, second != null, out most);
                }
                if (cell == null) return true;                                       // nothing of ours to work on: the game's own electrolysis of water
                if (!Operable(__instance) || __instance.Mode == 0) return true;      // the game's idle handling
                Electrolyzer.Report(__instance, cell);

                __instance.UsedPower = ElectrolysisMachine.ActiveUsedPower;
                float n = Mathf.Min(ElectrolysisMachine.ElectricEfficiency * __instance.UsedPower / cell.Joules, most);
                lock (input)
                {
                    foreach (var (key, moles) in cell.In) Gases.Remove(input, key, n * moles);
                    Gases.Add(input, cell.Product, n, kelvin);
                    if (cell.WaterBack > 0f) Gases.Add(input, "Water", n * cell.WaterBack, kelvin);
                }
                if (cell.SecondProduct != null) lock (second) Gases.Add(second, cell.SecondProduct, n * cell.SecondMoles, kelvin);
                lock (gasOut)
                {
                    Gases.Add(gasOut, "Hydrogen", n * cell.Hydrogen, ElectrolysisMachine.OutputTemperature.ToFloat());
                    if (cell.Oxygen > 0f) Gases.Add(gasOut, "Oxygen", n * cell.Oxygen, ElectrolysisMachine.OutputTemperature.ToFloat());
                }

                __instance.ProcessedMoles = new MoleQuantity(n * cell.Hydrogen);
                if (__instance.Activate == 0) OnServer.Interact(__instance.InteractActivate, 1);
                return false;                                                        // this was done instead of the water
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Electrolyzer step failed: " + e.Message);
                return true;
            }
        }
    }
}
