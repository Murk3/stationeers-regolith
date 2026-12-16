using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Ammonia and water, the pair an absorption refrigerator is built on. Wherever the pipe chemistry runs (pipes, tanks, canisters, rooms; not a machine's own chamber), ammonia gas
    /// dissolves in free water until the gas is at the pressure the solution would hold at its strength and temperature, and a solution gives its ammonia back as gas when it is
    /// warmer or the gas around it is thinner. So the loop is made from vanilla parts: an absorber (a cooled pipe or tank with lean solution and ammonia gas), a pump, a heat
    /// exchanger between the two lines, a generator (any heated pipe or tank; the hot rich solution gives ammonia gas and leaves lean solution), then the ammonia condensation
    /// and evaporation chambers that are already there.
    ///
    /// The solution is one species, regolith:ammonia_solution: 30 % ammonia by weight, a mole holding one ammonia and 2.2059 waters. Free water in the same atmosphere thins it, so
    /// the strength is just the mix: all solution is 30 %, equal parts solution and water about 17 %. (The sourced table goes to 40 %; the 30 % limit is a choice of this model.)
    /// It does not boil: water leaves a solution only with its ammonia here (the real vapour has some water in it; a rectifier takes that out in real plants, 7 % of the generator heat).
    ///
    /// Data (Tillner-Roth and Friend 1998, read from scans): the pressure over the solution is
    /// fitted to ln P = c0 + c1 ln w + c2 (ln w)^2 + (c3 + c4 ln w + c5 (ln w)^2) / T over 10 to 40 % and 0 to 160 C by least squares (worst point 7 %, mean 2.6 %; it puts a 30 %
    /// solution's boiling point at 27.6 C at 100 kPa and 102.6 C at 1,000 kPa against 27.3 and 101.8 in the table). Below 10 % the pressure falls in proportion to the strength
    /// (Henry's law). The pressure is the total over the solution, taken as all ammonia. The heat of dissolving the gas, 35.4 kJ a mole at 10 % falling to 30.5 at 40 %, is
    /// the table's value at 20 C and is used at any temperature. The pace is a fifth of the gap a tick and at most two moles a second (chosen value).
    /// </summary>
    internal static class AmmoniaSolution
    {
        public const string Solution = "regolith:ammonia_solution", Gas = "regolith:ammonia";
        /// <summary>Moles of water in a mole of the solution: 30 g of ammonia to 70 g of water.</summary>
        public const double WatersPer = 2.20588398557;
        private const double NH3Mass = 17.031, WaterMass = 18.015, GasConstant = 8.314, Least = 1e-6, Finish = 0.001, Share = 0.2, RunsASecond = 2.0;
        private static readonly double[] C = { 14.789799088528573, -1.2971057090233946, -0.15353027191479554, -2025.4315730506662, 1450.4904928350609, 211.45670723591934 };

        /// <summary>Ammonia share of the weight of the solution phase: <paramref name="solution"/> moles of solution with <paramref name="water"/> moles of water in all (its own and free).</summary>
        public static double Strength(double solution, double water)
        {
            double ammonia = solution * NH3Mass;
            return ammonia > 0 ? ammonia / (ammonia + water * WaterMass) : 0.0;
        }

        /// <summary>The ammonia pressure in kPa over a solution of this strength (weight share) and temperature.</summary>
        public static double PressureKPa(double strength, double kelvin)
        {
            if (!(strength > 0) || !(kelvin > 0)) return 0.0;
            double top = Math.Min(strength, 0.40), at = Math.Max(top, 0.10), x = Math.Log(at);
            double p = Math.Exp(C[0] + C[1] * x + C[2] * x * x + (C[3] + C[4] * x + C[5] * x * x) / kelvin);
            return top < 0.10 ? p * top / 0.10 : p;
        }

        /// <summary>Joules a mole of ammonia gives out dissolving (taking in when it leaves): the table's 20 C values, 35.4 kJ at 10 % to 30.5 at 40 %.</summary>
        public static double HeatPerMole(double strength)
        {
            double w = Math.Max(0.10, Math.Min(0.40, strength));
            return (35.4 - (w - 0.10) * (35.4 - 30.5) / 0.30) * 1000.0;
        }

        public static void Run(Atmosphere a)
        {
            if (a == null) return;
            double s = Gases.Moles(a, Solution), g = Gases.Moles(a, Gas), free = a.GasMixture.Water.Quantity.ToDouble();
            if (!(s > Least) && !(g > Least && free > Least)) return;
            double volume = a.Volume.ToFloat(), kelvin = a.Temperature.ToFloat();
            if (!(volume > 0) || !(kelvin > 0)) return;
            double all = s * WatersPer + free;                   // the water of the solution phase, bound and free: it does not change
            double k = GasConstant * kelvin / volume;            // kPa a mole of the gas makes
            double Gap(double x) => (g - x) * k - PressureKPa(Strength(s + x, all), kelvin);   // more dissolved: less gas pressure, more over the solution; falls as x grows

            double lo = -s, hi = Math.Min(g, free / WatersPer), x;
            if (!(hi > 0) && !(s > Least)) return;
            if (Gap(hi) >= 0) x = hi;
            else
            {
                for (int i = 0; i < 40; i++)
                {
                    double mid = 0.5 * (lo + hi);
                    if (Gap(mid) > 0) lo = mid; else hi = mid;
                }
                x = 0.5 * (lo + hi);
            }
            double size = Math.Abs(x);
            if (!(size > Least)) return;
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
            double n = size < Finish ? size : size * Share;
            n = Math.Min(n, RunsASecond * dt);
            double heat = HeatPerMole(Strength(s + Math.Sign(x) * n * 0.5, all));
            if (x < 0)
            {
                // letting ammonia go takes heat from the liquid: never chilled below the floor
                double room = a.GasMixture.HeatCapacity.ToDouble() * Math.Max(0.0, kelvin - Neutralisation.FloorKelvin);
                if (heat * n > room) n *= room / (heat * n);
                n = Math.Min(n, s);
            }
            else n = Math.Min(n, Math.Min(g, free / WatersPer));
            if (!(n > Least)) return;

            double before = a.GasMixture.TotalEnergy.ToDouble();
            if (x > 0)
            {
                Gases.Remove(a, Gas, (float)n);
                Gases.Remove(a, "Water", (float)(n * WatersPer));
                Gases.Add(a, Solution, (float)n, (float)kelvin);
                Neutralisation.SetEnergy(a, before + heat * n);
            }
            else
            {
                Gases.Remove(a, Solution, (float)n);
                Gases.Add(a, Gas, (float)n, (float)kelvin);
                Gases.Add(a, "Water", (float)(n * WatersPer), (float)kelvin);
                Neutralisation.SetEnergy(a, before - heat * n);
            }
        }
    }
}
