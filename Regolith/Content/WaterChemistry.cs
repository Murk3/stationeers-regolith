using System;
using System.Collections.Generic;
using Assets.Scripts.Atmospherics;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// What is dissolved in a liquid network, and what that means for a plant drinking from it. Every figure is from
    /// DESIGN-NOTES-LIQUID-FEED.md, "Agreed numbers"; the sources and how firm each is are there.
    /// A mole of one of our solution liquids is one mole of its salt with its water (DESIGN-NOTES-CHEMISTRY.md), so the table below
    /// only says what one mole of each liquid carries. Concentrations are per litre of all the water present, free and in solutions.
    /// </summary>
    internal static class WaterChemistry
    {
        public const double KgPerMolWater = 0.0180153;   // and one litre per kilogram

        // grams per mole of what the limits are counted in
        private const double N = 14.007, P = 30.974, K = 39.098, Cl2 = 70.906, Li = 6.94, Al = 26.982, I = 126.904, ClO4 = 99.45, ClO3 = 83.45, F = 18.998, H2O2 = 34.015;

        /// <summary>Full feed, mg per litre: half-strength Hoagland solution.</summary>
        public const double FullN = 105.0, FullP = 15.5, FullK = 117.5;

        public class Solute
        {
            public string Key;           // GasCore liquid; null is the game's liquid hydrochloric acid
            public double Water;         // moles of water one mole of the liquid carries (0 for a pure liquid)
            public double Ions;          // moles of ions a salt gives, for the total salt limit (acids and caustic soda are not salts)
            public bool Taken;           // a nutrient salt: plants take it up with the water they drink; everything else stays behind
            public double Nitrogen, Phosphorus, Potassium; // moles of the atom per mole, counted only for the salts that are taken
            public double Ammonium;      // moles of ammonium (or ammonia) nitrogen
            public double Acid, Alkali;  // moles of hydrogen or hydroxide per mole
            public double Carbonate;     // moles of carbonate or bicarbonate
            public double Chlorine;      // moles of free chlorine, as Cl2
            public double Lithium, Aluminium, Iodide, Iodate, Perchlorate, Fluoride; // moles of the atom or ion (iodine for iodide and iodate)
            public double Peroxide;      // moles of hydrogen peroxide
            public double Chlorate;      // moles of chlorate
        }

        public static readonly Solute[] Solutes =
        {
            new Solute { Key = "regolith:sodium_chloride_solution", Water = 9, Ions = 2 },
            new Solute { Key = "regolith:magnesium_sulphate_solution", Water = 19, Ions = 2, Taken = true },
            new Solute { Key = "regolith:perchlorate_solution", Water = 12, Ions = 3, Perchlorate = 2 },   // calcium perchlorate, as the salt item
            new Solute { Key = "regolith:aluminium_chloride_solution", Water = 16, Ions = 4, Aluminium = 1 },
            new Solute { Key = "regolith:calcium_chloride_solution", Water = 8, Ions = 3 },
            new Solute { Key = "regolith:sodium_carbonate_solution", Water = 27.4, Ions = 3, Carbonate = 1 },
            new Solute { Key = "regolith:aluminium_sulphate_solution", Water = 52.2, Ions = 5, Aluminium = 2 },
            new Solute { Key = "regolith:potassium_sulphate_solution", Water = 87.1, Ions = 3, Taken = true, Potassium = 2 },
            new Solute { Key = "regolith:phosphoric_acid_solution", Water = 8.17, Acid = 1, Taken = true, Phosphorus = 1 },
            new Solute { Key = "regolith:sodium_sulphate_solution", Water = 40.4, Ions = 3 },
            new Solute { Key = "regolith:potassium_nitrate_solution", Water = 17.76, Ions = 2, Taken = true, Nitrogen = 1, Potassium = 1 },
            new Solute { Key = "regolith:calcium_nitrate_solution", Water = 7.52, Ions = 3, Taken = true, Nitrogen = 2 },
            new Solute { Key = "regolith:ammonium_nitrate_solution", Water = 2.314, Ions = 2, Taken = true, Nitrogen = 2, Ammonium = 1 },
            new Solute { Key = "regolith:potassium_chloride_solution", Water = 12.17, Ions = 2, Taken = true, Potassium = 1 },
            new Solute { Key = "regolith:monoammonium_phosphate_solution", Water = 17.3, Ions = 2, Taken = true, Nitrogen = 1, Ammonium = 1, Phosphorus = 1 },
            new Solute { Key = "regolith:diammonium_phosphate_solution", Water = 12.64, Ions = 3, Taken = true, Nitrogen = 2, Ammonium = 2, Phosphorus = 1 },
            new Solute { Key = "regolith:sodium_hydroxide_solution", Water = 2.04, Alkali = 1 },
            new Solute { Key = "regolith:bleach_solution", Water = 22.1, Ions = 4, Chlorine = 1 },   // sodium hypochlorite and the salt made with it
            new Solute { Key = "regolith:calcium_hypochlorite_solution", Water = 22.1, Ions = 3, Chlorine = 1 },
            new Solute { Key = "regolith:calcium_chlorate_solution", Water = 6, Ions = 3, Chlorate = 2 },
            new Solute { Key = "regolith:sulphurous_acid_solution", Water = 32, Acid = 2 },
            new Solute { Key = "regolith:sodium_aluminate_solution", Water = 14, Ions = 2, Alkali = 1, Aluminium = 1 },
            new Solute { Key = "regolith:magnesium_chloride_solution", Water = 9.73, Ions = 3 },
            new Solute { Key = "regolith:ammonium_chloride_solution", Water = 7.98, Ions = 2, Taken = true, Nitrogen = 1, Ammonium = 1 },
            new Solute { Key = "regolith:sodium_bicarbonate_solution", Water = 48.57, Ions = 2, Carbonate = 1 },
            new Solute { Key = "regolith:sodium_bromide_solution", Water = 6.29, Ions = 2 },
            new Solute { Key = "regolith:hydroiodic_acid_solution", Water = 5.36, Acid = 1, Iodide = 1 },
            new Solute { Key = "regolith:calcium_iodate_solution", Water = 9017, Ions = 3, Iodate = 2 },
            new Solute { Key = "regolith:lithium_sulphate_solution", Water = 17.5, Ions = 3, Lithium = 2 },
            new Solute { Key = "regolith:lithium_carbonate_solution", Water = 308.4, Ions = 3, Lithium = 2, Carbonate = 1 },
            new Solute { Key = "regolith:liquid_hydrogen_peroxide", Peroxide = 1 },
            new Solute { Key = "regolith:liquid_phosphoric_acid", Acid = 1, Taken = true, Phosphorus = 1 },
            new Solute { Key = "regolith:liquid_pyrophosphoric_acid", Acid = 2 },   // plants take phosphate once water has turned it back
            new Solute { Key = "regolith:liquid_metaphosphoric_acid", Acid = 1 },
            new Solute { Key = "regolith:sodium_chlorate_solution", Water = 21.3, Ions = 2, Chlorate = 1 },
            new Solute { Key = "regolith:sodium_perchlorate_solution", Water = 20.3, Ions = 2, Perchlorate = 1 },
            new Solute { Key = "regolith:sodium_nitrate_solution", Water = 5.18, Ions = 2, Taken = true, Nitrogen = 1 },
            new Solute { Key = "regolith:monosodium_phosphate_solution", Water = 7.01, Ions = 2, Taken = true, Phosphorus = 1 },
            new Solute { Key = "regolith:disodium_phosphate_solution", Water = 65.7, Ions = 3, Taken = true, Phosphorus = 1 },
            new Solute { Key = "regolith:trisodium_phosphate_solution", Water = 65.0, Ions = 4, Taken = true, Phosphorus = 1, Alkali = 1 },
            new Solute { Key = "regolith:sodium_iodide_solution", Water = 4.67, Ions = 2, Iodide = 1 },
            new Solute { Key = "regolith:sodium_sulphite_solution", Water = 22.6, Ions = 3 },
            new Solute { Key = "regolith:sodium_metavanadate_solution", Water = 35.07, Ions = 2 },   // plant harm of vanadate and nitrite is not modelled (only the salt load counts)
            new Solute { Key = "regolith:sodium_nitrite_solution", Water = 4.52, Ions = 2 },
            new Solute { Key = "regolith:lithium_chloride_solution", Water = 2.8, Ions = 2, Lithium = 1 },
            new Solute { Key = "regolith:ammonium_sulphate_solution", Water = 9.65, Ions = 3, Taken = true, Nitrogen = 2, Ammonium = 2 },
            new Solute { Key = "regolith:lithium_hydroxide_solution", Water = 10.4, Ions = 2, Alkali = 1, Lithium = 1 },
            new Solute { Key = "regolith:liquid_sulphuric_acid", Acid = 2 },
            new Solute { Key = "regolith:liquid_nitric_acid", Acid = 1 },
            new Solute { Key = "regolith:liquid_ammonia", Alkali = 1, Ammonium = 1 },
            new Solute { Key = "halogens:liquid_hydrogen_fluoride", Acid = 1, Fluoride = 1 },
            new Solute { Key = null, Acid = 1 },   // the game's liquid hydrochloric acid
        };

        public enum Harm { Salt, Ammonium, Acid, Alkali, Carbonate, Chlorine, Lithium, Aluminium, Iodide, Iodate, Perchlorate, Fluoride, Peroxide, Chlorate }

        /// <summary>Where growth starts to fall and where it is halved; it is nothing as far again beyond.</summary>
        public static (double Start, double Half) Limits(Harm h)
        {
            switch (h)
            {
                case Harm.Salt: return (40, 110);          // mmol of ions per litre
                case Harm.Ammonium: return (30, 100);      // mg of nitrogen per litre
                case Harm.Acid:
                case Harm.Alkali: return (1, 2);           // mmol per litre, net
                case Harm.Carbonate: return (3, 30);       // mmol per litre
                case Harm.Chlorine: return (0.2, 1);       // mg per litre from here down
                case Harm.Lithium: return (2.5, 50);
                case Harm.Aluminium: return (5, 90);
                case Harm.Iodide: return (3, 20);
                case Harm.Iodate: return (24, 160);
                case Harm.Perchlorate: return (25, 500);
                case Harm.Chlorate: return (10, 50);       // mg of chlorate per litre; A GUESS: a known weedkiller, but no figure for where growth suffers was found
                case Harm.Peroxide: return (100, 300);     // mg per litre; no firm figure found
                default: return (1, 100);                  // fluoride; the half figure is a guess
            }
        }

        public static bool InMillimoles(Harm h) => h == Harm.Salt || h == Harm.Acid || h == Harm.Alkali || h == Harm.Carbonate;

        public static double GrowthAt(Harm h, double value)
        {
            var (start, half) = Limits(h);
            if (value <= start) return 1.0;
            return Math.Max(0.0, 1.0 - 0.5 * (value - start) / (half - start));
        }

        public struct Found { public Harm Harm; public double Value, Growth; }

        public class Analysis
        {
            public double Litres, WaterMoles;       // all the water, free and in solutions
            public double N, P, K;                  // mg per litre from the salts plants take
            public double Feed;                     // 0 to 1: the scarcest of the three
            public double Growth = 1.0;             // the harms multiplied together
            public double Salt;                     // mmol of ions per litre
            public readonly List<Found> Harms = new List<Found>();
            public bool Plain => Feed <= 0.0 && Harms.Count == 0;
        }

        public static double Moles(Atmosphere a, Solute s) =>
            s.Key == null ? a.GasMixture.LiquidHydrochloricAcid.Quantity.ToDouble() : GasCoreGas.Moles(a, s.Key);

        /// <summary>Moles of all the water in the network: the game's water plus what our solutions carry.</summary>
        public static double WaterMoles(Atmosphere a)
        {
            double water = a.GasMixture.Water.Quantity.ToDouble();
            if (!HasOtherLiquid(a)) return water;
            foreach (var s in Solutes) if (s.Water > 0) water += Moles(a, s) * s.Water;
            return water;
        }

        private static bool HasOtherLiquid(Atmosphere a) => a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() > 1e-9;

        public static Analysis Read(Atmosphere a, bool storesAluminium = false, double saltAllowed = 0)
        {
            var r = new Analysis();
            if (a == null) return r;
            r.WaterMoles = a.GasMixture.Water.Quantity.ToDouble();
            if (!HasOtherLiquid(a)) { r.Litres = r.WaterMoles * KgPerMolWater; return r; }
            double ions = 0, n = 0, p = 0, k = 0, ammonium = 0, acid = 0, alkali = 0, carbonate = 0, chlorine = 0, lithium = 0, aluminium = 0, iodide = 0, iodate = 0, perchlorate = 0, fluoride = 0, peroxide = 0, chlorate = 0;
            foreach (var s in Solutes)
            {
                double m = Moles(a, s);
                if (!(m > 0)) continue;
                r.WaterMoles += m * s.Water;
                ions += m * s.Ions;
                if (s.Taken) { n += m * s.Nitrogen; p += m * s.Phosphorus; k += m * s.Potassium; }
                ammonium += m * s.Ammonium; acid += m * s.Acid; alkali += m * s.Alkali; carbonate += m * s.Carbonate; chlorine += m * s.Chlorine;
                lithium += m * s.Lithium; aluminium += m * s.Aluminium; iodide += m * s.Iodide; iodate += m * s.Iodate; perchlorate += m * s.Perchlorate; fluoride += m * s.Fluoride; peroxide += m * s.Peroxide; chlorate += m * s.Chlorate;
            }
            r.Litres = r.WaterMoles * KgPerMolWater;
            if (r.WaterMoles < 0.5) return r;   // too little liquid for a plant to drink: no strength to speak of
            double mmol = 1000.0 / r.Litres;
            r.N = n * N * mmol; r.P = p * P * mmol; r.K = k * K * mmol;
            r.Feed = Math.Max(0.0, Math.Min(1.0, Math.Min(r.N / FullN, Math.Min(r.P / FullP, r.K / FullK))));
            r.Salt = ions * mmol;
            if (!Settings.PlantWaterHarm.Value) return r;   // the feed counts either way
            void Add(Harm harm, double value)
            {
                // a salt-marsh plant's harm from salt begins much higher, and rises as steeply from there
                double from = harm == Harm.Salt && saltAllowed > 0 ? saltAllowed - Limits(harm).Start : 0;
                double g = GrowthAt(harm, value - from);
                if (g >= 1.0) return;
                r.Harms.Add(new Found { Harm = harm, Value = value, Growth = g });
                r.Growth *= g;
            }
            Add(Harm.Salt, ions * mmol);
            Add(Harm.Ammonium, ammonium * N * mmol);
            Add(acid >= alkali ? Harm.Acid : Harm.Alkali, Math.Abs(acid - alkali) * mmol);
            Add(Harm.Carbonate, carbonate * mmol);
            Add(Harm.Chlorine, chlorine * Cl2 * mmol);
            Add(Harm.Lithium, lithium * Li * mmol);
            if (!storesAluminium) Add(Harm.Aluminium, aluminium * Al * mmol);
            Add(Harm.Iodide, iodide * I * mmol);
            Add(Harm.Iodate, iodate * I * mmol);
            Add(Harm.Perchlorate, perchlorate * ClO4 * mmol);
            Add(Harm.Fluoride, fluoride * F * mmol);
            Add(Harm.Peroxide, peroxide * H2O2 * mmol);
            Add(Harm.Chlorate, chlorate * ClO3 * mmol);
            return r;
        }
    }
}
