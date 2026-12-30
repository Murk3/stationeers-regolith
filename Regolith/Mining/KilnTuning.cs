using System.Collections.Generic;

namespace Murk.Regolith.Mining
{
    /// <summary>Basic Kiln tuning, read from the "kiln" section of yields.json. Every value is a first guess to be tuned in play.</summary>
    internal static class KilnTuning
    {
        /// <summary>Moles of carbon in one fuel item (one item is 100 g; carbon is 12 g/mol).</summary>
        public static float FuelMolesPerUnit = 8.33f;
        /// <summary>Carbon burned per second at most, in moles.</summary>
        public static float BurnMolesPerSecond = 0.2f;
        /// <summary>Heat released per mole of carbon burned to CO2, joules.</summary>
        public static float CarbonEnergyPerMole = 393500f;
        /// <summary>Fuel starts burning above this temperature without a spark, kelvin.</summary>
        public static float IgnitionKelvin = 480f;
        /// <summary>Limestone items calcined per second at zero back-pressure.</summary>
        public static float CalcineUnitsPerSecond = 0.3f;
        /// <summary>Heat absorbed per mole of limestone calcined, joules (about 178 kJ).</summary>
        public static float CalcineEnthalpyPerMole = 178000f;
        /// <summary>Fuel items the kiln will hold before it stops taking more.</summary>
        public static float FuelCap = 60f;
        /// <summary>Limestone items the kiln will hold before it stops taking more.</summary>
        public static float ChargeCap = 60f;
        /// <summary>Quicklime items that build up before the kiln ejects a stack (any remainder is ejected once the charge is used up).</summary>
        /// <summary>Pressure difference between the chamber and outside that the kiln is rated for, kPa. The Furnace is 60,795.</summary>
        public static float RatingKPa = 2000f;
        /// <summary>Default rating of machines built on the Advanced Furnace body: the vanilla Furnace's own 60,795 kPa. Only the two kilns are the lighter 2,000 kPa vessels.</summary>
        public static float HeavyRatingKPa = 60795f;
        /// <summary>Ratings (overpressure against the outside air) of the Advanced Furnace machines, each a real plant's pressure class: electrolysis cells and chlorinator near atmospheric, the retort a little above,
        /// the contact process a few bar, the catalytic converter the low-to-medium pressures of Claus, Deacon, Sabatier and the shift, the high-pressure converter the 150 to 300 bar of ammonia synthesis.
        /// A machine holding gas under pressure explodes above its rating, so none can be an unlimited gas store.</summary>
        public static float ElectrolyserRatingKPa = 1000f, KrollRatingKPa = 6000f, ChlorinatorRatingKPa = 5000f, AcidRatingKPa = 8000f, ConverterRatingKPa = 15000f, HighPressureRatingKPa = 60000f, AbsorberRatingKPa = 1000f, MembraneRatingKPa = 1000f, CoronaRatingKPa = 500f;   // corona: 6.9 mol per cent ozone at 500 kPa is 34 kPa of ozone, under the 40.5 kPa at which ozone goes off by itself
        /// <summary>The Gas Absorber's liquid pumps: moles of each reagent or product liquid moved per second.</summary>
        public static float AbsorberLiquidMolPerSecond = 50f;
        /// <summary>The Gas Absorber's liquid inlet: litres a second drawn from the feed pipe in all (your 30 December choice, about 2.2 times the 0.9 L a second it was), while the column is below its full mark.</summary>
        public static float AbsorberFillLitresPerSecond = 2f;
        /// <summary>The Gas Absorber will not push product liquid into a line already above this pressure (kPa).</summary>
        public static float AbsorberOutputMaxKPa = 3000f;
        /// <summary>The Gas Absorber's cooling water coil: the most water it draws, moles a second, and how far under the column temperature the water leaves it, kelvin.</summary>
        public static float AbsorberCoolantMolPerSecond = 50f, AbsorberCoilApproachKelvin = 5f;
        /// <summary>Failure pressure of a machine: the pressure at which it bursts. Which pressures a reaction runs at is each recipe's own window (minKPa, maxKPa), as in the vanilla furnace.</summary>
        public static float BurstFor(Assets.Scripts.Objects.Thing t) => RatingFor(t);
        public static float RatingFor(Assets.Scripts.Objects.Thing t)
        {
            if (t == null) return RatingKPa;
            int h = t.PrefabHash;
            if (h == Murk.Regolith.Patches.Kiln.Hash || h == Murk.Regolith.Patches.Kiln.ElectricHash) return RatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.ElectrolyserHash) return ElectrolyserRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.KrollHash) return KrollRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.ChlorinatorHash) return ChlorinatorRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.AcidHash) return AcidRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.ClausHash) return ConverterRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.HighPressureHash) return HighPressureRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.AbsorberHash) return AbsorberRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.MembraneHash) return MembraneRatingKPa;
            if (h == Murk.Regolith.Patches.Kiln.CoronaHash) return CoronaRatingKPa;
            return HeavyRatingKPa;
        }
        /// <summary>Damage dealt to the kiln when it fails; the kiln has about 500 health, so this destroys it outright.</summary>
        public static float FailureDamage = 600f;
        /// <summary>Blast force as a fraction of the Furnace's at the same pressure-to-rating ratio.</summary>
        public static float ExplosionForceScale = 0.15f;
        /// <summary>Blast radius as a fraction of the Furnace's at the same pressure-to-rating ratio; the blast needs at least 3 m to damage anything.</summary>
        public static float ExplosionRadiusScale = 0.7f;
        /// <summary>Heat released per mole of carbon burned only as far as CO, joules (about 110.5 kJ).</summary>
        public static float CarbonEnergyPerMoleCO = 110500f;
        /// <summary>Oxygen mole fraction at or above which carbon burns fully to CO2.</summary>
        public static float OxygenRichFraction = 0.12f;
        /// <summary>Oxygen mole fraction at or below which carbon burns entirely to CO.</summary>
        public static float OxygenStarvedFraction = 0.02f;

        /// <summary>Fraction of the furnace's heat loss (radiation and convection to the world) the kiln keeps; lower is better insulated.
        /// The Furnace's own loss caps a coal fire near 1,300 K on Mars; clinker needs 1,723 K.</summary>
        public static float HeatLossFactor = 0.15f;
        /// <summary>Electric Kiln: heater power, watts (needs a heavy cable), and the temperature it holds unless logic sets another.</summary>
        public static float ElectricHeaterWatts = 20000f;
        public static float ElectricTargetKelvin = 1173f;
        /// <summary>Reactors on the kiln engine: heater power (W) and the temperature each holds unless logic sets another.</summary>
        public static float ElectrolyserHeaterWatts = 100000f, ElectrolyserTargetKelvin = 1250f;
        public static float KrollHeaterWatts = 20000f, KrollTargetKelvin = 1150f;
        public static float ChlorinatorHeaterWatts = 20000f, ChlorinatorTargetKelvin = 1150f;
        // Kroll retort: argon jacket (W per kelvin of bed above the argon outlet, cap on mol/s, outlet temperature), liquid tetrachloride feed (cap mol/s, vapour held in the chamber), vacuum bake gate.
        public static float JacketWattsPerKelvin = 100f, JacketMaxMolPerSecond = 8f, JacketOutKelvin = 800f;
        public static float FeedMaxMolPerSecond = 1f, FeedChamberMol = 4f;
        public static float MeltWatts = 40000f, MeltItemsPerSecond = 0.2f, CastSeconds = 3f; // melting titanium (1,941 K) is its own electrode step, not the bed: power only
        public static float BakeKelvin = 1150f, BakeKPa = 2f, BakeSeconds = 20f;
        public static float AcidHeaterWatts = 3000f, AcidTargetKelvin = 740f;
        // Membrane Cell: electrolysis power drawn as a heater (about 1 m2 of electrode at 6 kA/m2 and 3 V is 18 kW), holding the cell at 90 C, the chlor-alkali cell's temperature.
        public static float MembraneHeaterWatts = 20000f, MembraneTargetKelvin = 363f;
        // Corona Ozone Generator: discharge power drawn as a heater (0.004 mol of reaction a second at 2.76 MJ is 11 kW; 12 kW allowed). It holds 293 K (a real one is water-cooled: poor cooling destroys the ozone).
        public static float CoronaHeaterWatts = 12000f, CoronaTargetKelvin = 293f;
        // Acid Plant boiler (internal heat exchanger): W per kelvin of bed above the steam it makes, a cap on water per second, steam temperature, and J to take 1 mol of ~293 K water to that steam.
        public static float BoilerWattsPerKelvin = 300f, BoilerMaxMolPerSecond = 8.8f, BoilerSteamKelvin = 450f, BoilerSteamLineKPa = 3000f;
        // The cap was 3 mol/s; raised with the lower latent heat so the boiler still takes at most about 148 kW off the bed.
        // The latent heat is the game's own water (8,000 J per mole; real water 40,700), as for the Crystalliser.
        public static float BoilerJoulesPerMole => 75.3f * (373f - 293f) + (float)Murk.Regolith.Content.SolutionLiquids.GameWaterLatent + 36f * (BoilerSteamKelvin - 373f);
        public static float HeaterWatts(string group) => group == "catalytic" || group == "absorber" ? 0f : group == "electrolyser" ? ElectrolyserHeaterWatts : group == "kroll" ? KrollHeaterWatts : group == "chlorinator" ? ChlorinatorHeaterWatts : group == "acid" ? AcidHeaterWatts : group == "membrane" ? MembraneHeaterWatts : group == "corona" ? CoronaHeaterWatts : ElectricHeaterWatts;
        public static float DefaultTarget(string group) => group == "electrolyser" ? ElectrolyserTargetKelvin : group == "kroll" ? KrollTargetKelvin : group == "chlorinator" ? ChlorinatorTargetKelvin : group == "acid" ? AcidTargetKelvin : group == "membrane" ? MembraneTargetKelvin : group == "corona" ? CoronaTargetKelvin : ElectricTargetKelvin;
        /// <summary>Most of one reagent (an item only used alongside another, like pozzolan) the kiln will hold, so it cannot crowd out the main input.</summary>
        public static float ReagentCap = 25f;

        public static void Apply(Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "fuelMolesPerUnit": FuelMolesPerUnit = kv.Value; break;
                    case "burnMolesPerSecond": BurnMolesPerSecond = kv.Value; break;
                    case "carbonEnergyPerMole": CarbonEnergyPerMole = kv.Value; break;
                    case "ignitionKelvin": IgnitionKelvin = kv.Value; break;
                    case "calcineUnitsPerSecond": CalcineUnitsPerSecond = kv.Value; break;
                    case "calcineEnthalpyPerMole": CalcineEnthalpyPerMole = kv.Value; break;
                    case "fuelCap": FuelCap = kv.Value; break;
                    case "chargeCap": ChargeCap = kv.Value; break;
                    case "emitBatch": break; // no longer used: output waits for a full stack or 30 seconds (Patches/FullStacks.cs)
                    case "ratingKPa": RatingKPa = kv.Value; break;
                    case "heavyRatingKPa": HeavyRatingKPa = kv.Value; break;
                    case "electrolyserRatingKPa": ElectrolyserRatingKPa = kv.Value; break;
                    case "krollRatingKPa": KrollRatingKPa = kv.Value; break;
                    case "chlorinatorRatingKPa": ChlorinatorRatingKPa = kv.Value; break;
                    case "acidRatingKPa": AcidRatingKPa = kv.Value; break;
                    case "converterRatingKPa": ConverterRatingKPa = kv.Value; break;
                    case "highPressureRatingKPa": HighPressureRatingKPa = kv.Value; break;
                    case "failureDamage": FailureDamage = kv.Value; break;
                    case "explosionForceScale": ExplosionForceScale = kv.Value; break;
                    case "explosionRadiusScale": ExplosionRadiusScale = kv.Value; break;
                    case "carbonEnergyPerMoleCO": CarbonEnergyPerMoleCO = kv.Value; break;
                    case "oxygenRichFraction": OxygenRichFraction = kv.Value; break;
                    case "electricHeaterWatts": ElectricHeaterWatts = kv.Value; break;
                    case "electricTargetKelvin": ElectricTargetKelvin = kv.Value; break;
                    case "reagentCap": ReagentCap = kv.Value; break;
                    case "electrolyserHeaterWatts": ElectrolyserHeaterWatts = kv.Value; break;
                    case "electrolyserTargetKelvin": ElectrolyserTargetKelvin = kv.Value; break;
                    case "krollHeaterWatts": KrollHeaterWatts = kv.Value; break;
                    case "krollTargetKelvin": KrollTargetKelvin = kv.Value; break;
                    case "chlorinatorHeaterWatts": ChlorinatorHeaterWatts = kv.Value; break;
                    case "chlorinatorTargetKelvin": ChlorinatorTargetKelvin = kv.Value; break;
                    case "jacketWattsPerKelvin": JacketWattsPerKelvin = kv.Value; break;
                    case "jacketMaxMolPerSecond": JacketMaxMolPerSecond = kv.Value; break;
                    case "jacketOutKelvin": JacketOutKelvin = kv.Value; break;
                    case "feedMaxMolPerSecond": FeedMaxMolPerSecond = kv.Value; break;
                    case "feedChamberMol": FeedChamberMol = kv.Value; break;
                    case "meltWatts": MeltWatts = kv.Value; break;
                    case "meltItemsPerSecond": MeltItemsPerSecond = kv.Value; break;
                    case "castSeconds": CastSeconds = kv.Value; break;
                    case "busBarLifeSeconds": Murk.Regolith.Patches.BusBar.LifeSeconds = kv.Value; break;
                    case "busBarPenalty": Murk.Regolith.Patches.BusBar.Penalty = UnityEngine.Mathf.Clamp(kv.Value, 0f, 2f); break;
                    case "bakeKelvin": BakeKelvin = kv.Value; break;
                    case "bakeKPa": BakeKPa = kv.Value; break;
                    case "bakeSeconds": BakeSeconds = kv.Value; break;
                    case "acidHeaterWatts": AcidHeaterWatts = kv.Value; break;
                    case "acidTargetKelvin": AcidTargetKelvin = kv.Value; break;
                    case "boilerWattsPerKelvin": BoilerWattsPerKelvin = kv.Value; break;
                    case "boilerMaxMolPerSecond": BoilerMaxMolPerSecond = kv.Value; break;
                    case "boilerSteamKelvin": BoilerSteamKelvin = kv.Value; break;
                    case "boilerSteamLineKPa": BoilerSteamLineKPa = kv.Value; break;
                    case "heatLossFactor": HeatLossFactor = UnityEngine.Mathf.Clamp(kv.Value, 0f, 1f); break;
                    case "oxygenStarvedFraction": OxygenStarvedFraction = kv.Value; break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown kiln setting '{kv.Key}' ignored."); break;
                }
            }
        }
    }
}
