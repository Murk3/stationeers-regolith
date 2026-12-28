using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Plants fed and harmed through their water (DESIGN-NOTES-LIQUID-FEED.md; the figures are in Content/WaterChemistry.cs).
    /// A plant takes nutrient salts with the water it drinks; everything else stays in the water and builds up. The feed raises growth and
    /// healing by up to a quarter and the harvest by up to 1.5; with solid fertiliser the larger counts. Harm lowers growth and harvest and,
    /// past the point where growth is halved, damages the plant. The game's IsFertilized flag is never set (Plants and Nutrition gives a
    /// perennial five fruit on it). Plants that drink something other than water (GasCore's) are left alone.
    /// </summary>
    internal static class PlantFeed
    {
        public const double GrowthBonus = 0.25, HarvestBonus = 1.5;
        public const float DryDamagePerTick = 0.25f;   // what the game does each tick to a plant with no water at all
        private const double SettleWater = 0.05;       // moles drunk before the matching salt is taken, so the amounts are not vanishingly small

        public class State
        {
            [JsonProperty("feed")] public double FeedSum;       // seconds weighted by the feed
            [JsonProperty("growth")] public double GrowthSum;   // seconds weighted by the harm's growth factor
            [JsonProperty("time")] public double Time;
            [JsonProperty("owed")] public double Owed;          // water drunk whose salt has not been taken yet, moles
            [JsonProperty("al")] public double Aluminium;       // grams a hydrangea has taken up since it last flowered
            [JsonIgnore] public double Strain;                  // litres of water waiting to be stripped of aluminium
            [JsonIgnore] public double Feed, Growth = 1.0;      // now
            [JsonIgnore] public double Pace = 1.0;              // how fast it grows for want of the salt it likes
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static State Find(Plant p)
        {
            if (p == null) return null;
            lock (States) return States.TryGetValue(p.ReferenceId, out var s) ? s : null;
        }

        private static State For(Plant p)
        {
            lock (States)
            {
                if (!States.TryGetValue(p.ReferenceId, out var s)) States[p.ReferenceId] = s = new State();
                return s;
            }
        }

        /// <summary>Grams of aluminium this plant has taken up, counting afresh from here. The Gardens mod colours a hydrangea by it.</summary>
        public static double TakeAluminium(Plant p)
        {
            var s = Find(p);
            if (s == null) return 0;
            lock (s)
            {
                double grams = s.Aluminium;
                s.Aluminium = 0;
                return grams;
            }
        }

        public static Dictionary<long, State> Snapshot() { lock (States) return States.Where(kv => Thing.Find<Plant>(kv.Key) != null).ToDictionary(kv => kv.Key, kv => kv.Value); }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        public static bool DrinksWater(Plant p) => p != null && !p.AddsToWater && p.lifeRequirements?.Data?.LiquidPerTick != null && p.lifeRequirements.Data.LiquidPerTick.Type == Chemistry.GasType.Water;

        public static Atmosphere WaterOf(Plant p) => p != null && p.IsPlanted ? p.ParentTray?.WaterAtmosphere : null;

        // a hydrangea takes aluminium up and stores it in its leaves and flowers (it is what turns them blue), so it does it no harm
        private static bool StoresAluminium(Plant p) => p.PrefabName == "ItemGardenHydrangea";   // from the Gardens mod

        // samphire (also from Gardens) is a salt-marsh plant: it takes up sodium and chloride, stands far saltier water and grows slowly in fresh
        private static bool LovesSalt(Plant p) => p.PrefabName == "ItemGardenSamphire";
        private const double SaltStood = 1000, SaltWanted = 200, FreshPace = 1.0 / 3.0;   // mmol of ions per litre
        private static readonly HashSet<string> SeaSalts = new HashSet<string>
        {
            "regolith:sodium_chloride_solution", "regolith:sodium_sulphate_solution", "regolith:calcium_chloride_solution",
            "regolith:magnesium_chloride_solution", "regolith:potassium_chloride_solution",
        };

        private static WaterChemistry.Analysis ReadFor(Plant p, Atmosphere a) => WaterChemistry.Read(a, StoresAluminium(p), LovesSalt(p) ? SaltStood : 0);

        private static double PaceIn(double salt) => FreshPace + (1 - FreshPace) * Math.Min(1.0, salt / SaltWanted);

        private static readonly Func<Plant, float> SolidBoost = AccessTools.MethodDelegate<Func<Plant, float>>(AccessTools.PropertyGetter(typeof(Plant), "FertilizerBoost"));

        /// <summary>What to multiply the game's growth efficiency by: the harm, and as much of the feed's boost as goes beyond solid fertiliser's.</summary>
        public static float GrowthFactor(Plant p)
        {
            var s = Find(p);
            if (s == null) return 1f;
            double feed, growth, pace;
            lock (s) { feed = s.Feed; growth = s.Growth; pace = s.Pace; }
            if (feed <= 0 && growth >= 1 && pace >= 1) return 1f;
            double solid = SolidBoost(p);
            if (!(solid > 0)) solid = 1;
            return (float)(Math.Max(solid, 1.0 + GrowthBonus * feed) / solid * growth * pace);
        }

        /// <summary>Atmosphere tick: after a drink, take the matching share of each nutrient salt; the salt's own water goes back to the tray.</summary>
        public static void Drank(Plant plant, double water)
        {
            var a = WaterOf(plant);
            if (a == null || !(water > 0)) return;
            var s = For(plant);
            lock (a)
            lock (s)
            {
                s.Owed += water;
                if (s.Owed < SettleWater) return;
                double total = WaterChemistry.WaterMoles(a);
                double share = total > 0.5 ? Math.Min(0.5, s.Owed / total) : 0;
                s.Owed = 0;
                if (share <= 0 || a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() <= 1e-9) return;
                foreach (var solute in WaterChemistry.Solutes)
                {
                    if (!solute.Taken) continue;
                    double moles = WaterChemistry.Moles(a, solute);
                    if (!(moles > 0)) continue;
                    var kelvin = a.Temperature;
                    float taken = GasCoreGas.Remove(a, solute.Key, (float)(moles * share));
                    if (taken <= 0f || solute.Water <= 0) continue;
                    var back = new MoleQuantity(taken * solute.Water);
                    a.GasMixture.Add(new Mole(Chemistry.GasType.Water, back, IdealGas.Energy(kelvin, Mole.SpecificHeat(Chemistry.GasType.Water), back)));
                }
            }
        }

        private const double StripLitresPerMinute = 2.0;   // water a hydrangea clears of aluminium, far more than it drinks
        private const double StripStep = 0.5;              // litres saved up before taking, so the amounts are not vanishingly small
        private const double GramsPerMoleAluminium = 26.982, LitresPerMoleWater = 0.018;

        /// <summary>
        /// Atmosphere tick: a hydrangea takes the aluminium out of 2 L of its water a minute, at the strength the water has. The
        /// salt goes into the plant with it, and the solution's water goes back to the tray.
        /// </summary>
        private static void Strip(Atmosphere a, State s, Func<WaterChemistry.Solute, bool> takes)
        {
            lock (a)
            lock (s)
            {
                s.Strain += StripLitresPerMinute / 60.0 * GameManager.GameTickSpeedSeconds;
                if (s.Strain < StripStep) return;
                double litres = WaterChemistry.WaterMoles(a) * LitresPerMoleWater;
                double share = litres > 0.01 ? Math.Min(1.0, s.Strain / litres) : 0;
                s.Strain = 0;
                if (share <= 0 || a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() <= 1e-9) return;
                foreach (var solute in WaterChemistry.Solutes)
                {
                    if (!takes(solute)) continue;
                    double moles = WaterChemistry.Moles(a, solute);
                    if (!(moles > 0)) continue;
                    var kelvin = a.Temperature;
                    float taken = GasCoreGas.Remove(a, solute.Key, (float)(moles * share));
                    if (taken <= 0f) continue;
                    s.Aluminium += taken * solute.Aluminium * GramsPerMoleAluminium;
                    if (solute.Water <= 0) continue;
                    var back = new MoleQuantity(taken * solute.Water);
                    a.GasMixture.Add(new Mole(Chemistry.GasType.Water, back, IdealGas.Energy(kelvin, Mole.SpecificHeat(Chemistry.GasType.Water), back)));
                }
            }
        }

        /// <summary>Atmosphere tick: what the water is doing to the plant now.</summary>
        public static void Look(Plant plant)
        {
            var a = DrinksWater(plant) && !plant.IsDead ? WaterOf(plant) : null;
            if (a == null)
            {
                var old = Find(plant);
                if (old != null) lock (old) { old.Feed = 0; old.Growth = 1; old.Pace = 1; }
                return;
            }
            WaterChemistry.Analysis found;
            lock (a) found = ReadFor(plant, a);
            var s = For(plant);   // every planted plant is counted from the start: the harvest goes by averages over its life
            lock (s) { s.Feed = found.Feed; s.Growth = found.Growth; s.Pace = LovesSalt(plant) ? PaceIn(found.Salt) : 1; }
            if (StoresAluminium(plant)) Strip(a, s, x => x.Aluminium > 0);
            else if (LovesSalt(plant)) Strip(a, s, x => x.Key != null && SeaSalts.Contains(x.Key));
            if (found.Growth < 0.5)
                plant.DamageState.Damage(ChangeDamageType.Increment, (float)(DryDamagePerTick * (0.5 - found.Growth) / 0.5), DamageUpdateType.Toxic);
        }

        public static void Lived(Plant plant, float seconds)
        {
            if (!plant.IsPlanted || plant.IsDead || !(seconds > 0)) return;
            var s = Find(plant);
            if (s == null) return;
            lock (s) { s.FeedSum += s.Feed * seconds; s.GrowthSum += s.Growth * seconds; s.Time += seconds; }
        }

        public static bool Averages(Plant plant, out double feed, out double growth)
        {
            feed = 0; growth = 1;
            var s = Find(plant);
            if (s == null) return false;
            lock (s)
            {
                if (!(s.Time > 0)) return false;
                feed = s.FeedSum / s.Time; growth = s.GrowthSum / s.Time;
            }
            return true;
        }

        private static string Name(WaterChemistry.Harm h)
        {
            switch (h)
            {
                case WaterChemistry.Harm.Salt: return Loc.T("RegolithWaterSalt", "too much dissolved salt");
                case WaterChemistry.Harm.Ammonium: return Loc.T("RegolithWaterAmmonium", "too much ammonium");
                case WaterChemistry.Harm.Acid: return Loc.T("RegolithWaterAcid", "acid");
                case WaterChemistry.Harm.Alkali: return Loc.T("RegolithWaterAlkali", "alkali");
                case WaterChemistry.Harm.Carbonate: return Loc.T("RegolithWaterCarbonate", "carbonate");
                case WaterChemistry.Harm.Chlorine: return Loc.T("RegolithWaterChlorine", "bleach (free chlorine)");
                case WaterChemistry.Harm.Lithium: return Loc.T("RegolithWaterLithium", "lithium");
                case WaterChemistry.Harm.Aluminium: return Loc.T("RegolithWaterAluminium", "aluminium");
                case WaterChemistry.Harm.Iodide: return Loc.T("RegolithWaterIodide", "iodide");
                case WaterChemistry.Harm.Iodate: return Loc.T("RegolithWaterIodate", "iodate");
                case WaterChemistry.Harm.Perchlorate: return Loc.T("RegolithWaterPerchlorate", "perchlorate");
                case WaterChemistry.Harm.Chlorate: return Loc.T("RegolithWaterChlorate", "chlorate (a weedkiller)");
                case WaterChemistry.Harm.Peroxide: return Loc.T("RegolithWaterPeroxide", "hydrogen peroxide");
                default: return Loc.T("RegolithWaterFluoride", "fluoride");
            }
        }

        /// <summary>Lines for the planter: the feed in its water and each harm with its figure and where it starts. Null when there is neither.</summary>
        public static string Describe(Plant plant)
        {
            if (!DrinksWater(plant) || plant.IsDead) return null;
            var a = WaterOf(plant);
            if (a == null) return null;
            var found = ReadFor(plant, a);
            bool anyFeed = found.N > 0.05 || found.P > 0.05 || found.K > 0.05;
            bool slow = LovesSalt(plant) && PaceIn(found.Salt) < 0.999;
            if (!anyFeed && !slow && found.Harms.Count == 0) return null;
            var sb = new StringBuilder();
            if (anyFeed) sb.Append(Loc.T("RegolithPlantFeed", "Feed in the water: {0:0} % of full (N {1:0}, P {2:0.#}, K {3:0} mg/L; full is 105, 15.5, 117.5)", found.Feed * 100, found.N, found.P, found.K));
            if (slow)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Loc.T("RegolithPlantWantsSalt", "Wants salty water: {0:0} mmol/L (full speed from {1:0}); growth {2:0} %", found.Salt, SaltWanted, PaceIn(found.Salt) * 100));
            }
            foreach (var h in found.Harms)
            {
                if (sb.Length > 0) sb.Append('\n');
                string unit = WaterChemistry.InMillimoles(h.Harm) ? "mmol/L" : "mg/L";
                sb.Append(Loc.T("RegolithPlantHarm", "Water harms this plant: {0}, {1:0.##} {3} (harm starts at {2:0.##}); growth {4:0} %", Name(h.Harm), h.Value, h.Harm == WaterChemistry.Harm.Salt && LovesSalt(plant) ? SaltStood : WaterChemistry.Limits(h.Harm).Start, unit, h.Growth * 100));
            }
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(Plant), "TakePlantDrink")]
    internal static class PlantFeedDrinkPatch
    {
        private static void Postfix(Plant __instance, MoleQuantity __result)
        {
            if (!GameManager.RunSimulation || !PlantFeed.DrinksWater(__instance)) return;
            PlantFeed.Drank(__instance, __result.ToDouble());
        }
    }

    [HarmonyPatch(typeof(Plant), nameof(Plant.OnAtmosphericTick))]
    internal static class PlantFeedTickPatch
    {
        private static void Postfix(Plant __instance)
        {
            if (!GameManager.RunSimulation || __instance.BreathingAtmosphere == null || __instance.BreathingAtmosphere.BeingDestroyed) return;
            PlantFeed.Look(__instance);
        }
    }

    [HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick))]
    internal static class PlantFeedLifePatch
    {
        private static void Postfix(Plant __instance, float deltaTime)
        {
            if (GameManager.RunSimulation) PlantFeed.Lived(__instance, deltaTime);
        }
    }

    [HarmonyPatch(typeof(PlantLifeRequirements), nameof(PlantLifeRequirements.GrowthEfficiency))]
    internal static class PlantFeedGrowthPatch
    {
        private static void Postfix(PlantLifeRequirements __instance, ref float __result)
        {
            if (__instance.Plant != null) __result *= PlantFeed.GrowthFactor(__instance.Plant);
        }
    }

    /// <summary>The harvest: the feed's share of up to 1.5 more (or solid fertiliser's boost if larger), then cut by the average harm.</summary>
    [HarmonyPatch(typeof(PlantLifeRequirements), nameof(PlantLifeRequirements.SetHarvestQuantityOnMature))]
    [HarmonyPriority(Priority.Last)]
    internal static class PlantFeedHarvestPatch
    {
        private static readonly System.Reflection.MethodInfo SetBoost = AccessTools.PropertySetter(typeof(Plant), nameof(Plant.FertilizerHarvestQuantityBoost));

        private static void Prefix(PlantLifeRequirements __instance, out float? __state)
        {
            __state = null;
            var plant = __instance.Plant;
            if (plant == null || !PlantFeed.Averages(plant, out var feed, out _)) return;
            float mine = (float)(PlantFeed.HarvestBonus * feed), had = plant.FertilizerHarvestQuantityBoost;
            if (mine <= had) return;
            __state = had;
            SetBoost.Invoke(plant, new object[] { mine });
        }

        private static void Postfix(PlantLifeRequirements __instance, float? __state)
        {
            var plant = __instance.Plant;
            if (plant == null) return;
            if (__state.HasValue) SetBoost.Invoke(plant, new object[] { __state.Value });
            if (!Settings.PlantWaterHarm.Value) return;   // harm met earlier in the plant's life does not count either
            if (!PlantFeed.Averages(plant, out _, out var growth) || growth >= 0.999) return;
            float cut = (float)(plant.HarvestQuantity * growth);
            int whole = Mathf.FloorToInt(cut);
            if (UnityEngine.Random.Range(0f, 1f) < cut - whole) whole++;
            plant.HarvestQuantity = Mathf.Max(whole, 1);   // the game's own least harvest
        }
    }

    [HarmonyPatch(typeof(Plant), nameof(Plant.SetStateMessage))]
    internal static class PlantFeedTooltipPatch
    {
        private static void Postfix(Plant __instance, Thing.DelayedActionInstance __0)
        {
            var text = PlantFeed.Describe(__instance);
            if (text != null) __0.AppendStateMessage(text);
        }
    }
}
