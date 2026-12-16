using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Liquids that break down by themselves, wherever they are: pipes, tanks, rooms and machine chambers (DESIGN-NOTES-PHASE-AUDIT.md). The breakdown does not depend on phase.
    ///
    /// Bleach, from 343 K: 3 NaOCl gives NaClO3 + 2 NaCl. Per 3 mol of Bleach (each with its salt and 22.1 water): 5 Sodium Chloride Solution (9 water) and 1 Sodium
    /// Chlorate Solution (21.3 water), 116.8 kJ given off (formation enthalpies from memory). The pace is the real one: half gone in 3.5 days at 333 K and 1.9 hours at
    /// 373 K (registration data for 10 % available chlorine; activation energy 98 kJ), so about 30 hours at 343 K.
    ///
    /// Calcium Hypochlorite, the same at the same pace: 6 Ca(OCl)Cl gives Ca(ClO3)2 + 5 CaCl2. Per mole of it: 1/6 Calcium Chlorate Solution (6 water),
    /// 5/6 Calcium Chloride Solution (8 water) and 14.43 free water, and the same heat per mole as bleach (the same change of the hypochlorite ion).
    ///
    /// Sulphurous Acid, from 343 K (chosen): its sulphur dioxide comes out and leaves the water, 1 % a second, taking 27 kJ per mole (source-checked).
    ///
    /// Phosphoric acid, 1 % of what is there a second (no real rate found):
    ///   from 486 K: 2 H3PO4 gives H4P2O7 + steam, 24.6 kJ taken for each H4P2O7 (16.6 to liquid water from formation enthalpies from memory, plus the game's 8 for the steam);
    ///   from 590 K: H4P2O7 gives 2 HPO3 + steam, 66.2 kJ taken (58.2 + 8).
    /// Neither cools the liquid below the temperature it starts at. Cooler than that, liquid water in the same place turns them back, giving the liquid-water heat off.
    ///
    /// The old Phosphoric Acid Solution (published before the acid became a pure liquid) turns into the acid and its 8.17 water at once, at the same temperature.
    /// </summary>
    internal static class PhaseBreakdown
    {
        public const string Bleach = "regolith:bleach_solution", Salt = "regolith:sodium_chloride_solution", Chlorate = "regolith:sodium_chlorate_solution";
        public const string OldPhosphoric = "regolith:phosphoric_acid_solution", Phosphoric = "regolith:liquid_phosphoric_acid";
        public const string Pyro = "regolith:liquid_pyrophosphoric_acid", Meta = "regolith:liquid_metaphosphoric_acid";

        public const float BleachKelvin = 343f, PyroKelvin = 486f, MetaKelvin = 590f;
        private const double BleachRateAt373 = 0.693147 / 6826.0;   // per second
        private const double BleachActivationOverR = 98000.0 / 8.314;
        private const double BleachJoules = 116800.0 / 3.0;         // per mole of bleach
        private const double AcidRate = 0.01;                       // per second
        private const double PyroJoules = 24600.0, MetaJoules = 66200.0, PyroBackJoules = 16600.0, MetaBackJoules = 58200.0;
        private const float OldPhosphoricWater = 8.17f;
        private const float Least = 1e-6f;

        public static void Step(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            lock (a)
            {
                if (a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() <= 1e-9) return; // nothing but water
                float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
                Convert(a);
                BreakBleach(a, dt);
                BreakCalciumHypochlorite(a, dt);
                Outgas(a, dt);
                Phosphorics(a, dt);
            }
        }

        private static void Convert(Atmosphere a)
        {
            float old = GasCoreGas.Moles(a, OldPhosphoric);
            if (!(old > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            float taken = GasCoreGas.Remove(a, OldPhosphoric, old);
            if (!(taken > 0f)) return;
            GasCoreGas.Add(a, Phosphoric, taken, kelvin);
            Gases.Add(a, "Water", taken * OldPhosphoricWater, kelvin);
        }

        private static void BreakBleach(Atmosphere a, float dt)
        {
            float bleach = GasCoreGas.Moles(a, Bleach);
            if (!(bleach > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin >= BleachKelvin)) return;
            double rate = BleachRateAt373 * Math.Exp(-BleachActivationOverR * (1.0 / kelvin - 1.0 / 373.15));
            float n = (float)(bleach * (1.0 - Math.Exp(-rate * dt)));
            if (bleach < 0.001f) n = bleach;
            if (!(n > Least)) return;
            float taken = GasCoreGas.Remove(a, Bleach, n);
            if (!(taken > 0f)) return;
            GasCoreGas.Add(a, Salt, taken * 5f / 3f, kelvin);
            GasCoreGas.Add(a, Chlorate, taken / 3f, kelvin);
            a.GasMixture.AddEnergy(new MoleEnergy(taken * BleachJoules));
        }

        private static void BreakCalciumHypochlorite(Atmosphere a, float dt)
        {
            float have = GasCoreGas.Moles(a, "regolith:calcium_hypochlorite_solution");
            if (!(have > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin >= BleachKelvin)) return;
            double rate = BleachRateAt373 * Math.Exp(-BleachActivationOverR * (1.0 / kelvin - 1.0 / 373.15));
            float n = (float)(have * (1.0 - Math.Exp(-rate * dt)));
            if (have < 0.001f) n = have;
            if (!(n > Least)) return;
            float taken = GasCoreGas.Remove(a, "regolith:calcium_hypochlorite_solution", n);
            if (!(taken > 0f)) return;
            GasCoreGas.Add(a, "regolith:calcium_chlorate_solution", taken / 6f, kelvin);
            GasCoreGas.Add(a, "regolith:calcium_chloride_solution", taken * 5f / 6f, kelvin);
            Gases.Add(a, "Water", taken * 14.4333f, kelvin);
            a.GasMixture.AddEnergy(new MoleEnergy(taken * BleachJoules));
        }

        private static void Outgas(Atmosphere a, float dt)
        {
            const string Acid = "regolith:sulphurous_acid_solution";
            const float Threshold = 343f;
            const double Joules = 27000.0;
            float have = GasCoreGas.Moles(a, Acid);
            if (!(have > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin > Threshold)) return;
            double n = have * Math.Min(1.0, AcidRate * dt);
            if (have < 0.001f) n = have;
            n = Math.Min(n, a.GasMixture.HeatCapacity.ToDouble() * (kelvin - Threshold) / Joules);
            if (!(n > Least)) return;
            float taken = GasCoreGas.Remove(a, Acid, (float)n);
            if (!(taken > 0f)) return;
            Gases.Add(a, "regolith:sulphur_dioxide", taken, kelvin);
            Gases.Add(a, "Water", taken * 32f, kelvin);
            a.GasMixture.RemoveEnergy(new MoleEnergy(taken * Joules));
        }

        private static void Phosphorics(Atmosphere a, float dt)
        {
            // dehydration, hot
            Dry(a, dt, Phosphoric, 2f, Pyro, 1f, PyroKelvin, PyroJoules);
            Dry(a, dt, Pyro, 1f, Meta, 2f, MetaKelvin, MetaJoules);
            // water turns them back, cooler
            Wet(a, dt, Meta, 2f, Pyro, 1f, MetaKelvin, MetaBackJoules);
            Wet(a, dt, Pyro, 1f, Phosphoric, 2f, PyroKelvin, PyroBackJoules);
        }

        /// <summary><paramref name="uses"/> of the liquid give <paramref name="makes"/> of the product and one steam, taking heat, never cooling below the threshold.</summary>
        private static void Dry(Atmosphere a, float dt, string from, float uses, string to, float makes, float threshold, double joules)
        {
            float have = GasCoreGas.Moles(a, from);
            if (!(have > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin > threshold)) return;
            double times = have * Math.Min(1.0, AcidRate * dt) / uses;
            if (have < 0.001f) times = have / uses;
            times = Math.Min(times, a.GasMixture.HeatCapacity.ToDouble() * (kelvin - threshold) / joules);
            if (!(times > Least)) return;
            float taken = GasCoreGas.Remove(a, from, (float)(times * uses));
            if (!(taken > 0f)) return;
            float done = taken / uses;
            GasCoreGas.Add(a, to, done * makes, kelvin);
            Gases.Add(a, "Steam", done, kelvin);
            a.GasMixture.RemoveEnergy(new MoleEnergy(done * joules));
        }

        /// <summary><paramref name="uses"/> of the liquid and one liquid water give <paramref name="makes"/> of the product, giving off heat.</summary>
        private static void Wet(Atmosphere a, float dt, string from, float uses, string to, float makes, float threshold, double joules)
        {
            float have = GasCoreGas.Moles(a, from);
            if (!(have > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin < threshold)) return;
            double water = a.GasMixture.Water.Quantity.ToDouble();
            double times = have * Math.Min(1.0, AcidRate * dt) / uses;
            if (have < 0.001f) times = have / uses;
            times = Math.Min(times, water);
            if (!(times > Least)) return;
            float taken = GasCoreGas.Remove(a, from, (float)(times * uses));
            if (!(taken > 0f)) return;
            float done = taken / uses;
            a.GasMixture.Water.Remove(new MoleQuantity(done));
            GasCoreGas.Add(a, to, done * makes, kelvin);
            a.GasMixture.AddEnergy(new MoleEnergy(done * joules));
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class PhaseBreakdownStatePatch
    {
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { PhaseBreakdown.Step(__instance); }
            catch (Exception e) { Plugin.Debug("Breakdown tick failed: " + e.Message); }
        }
    }
}
