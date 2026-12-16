using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// What the Precast Plant makes, read from Regolith/Recipes/precast.json. A mould item selects the product; a recipe lists
    /// alternative ingredient sets (variants: lime and pozzolan, Portland cement, marscrete), each of which can make its own kit.
    /// An ingredient is a prefab name, or "@sulphur_ice" for any frozen sulphur item.
    /// </summary>
    internal class PrecastRecipe
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("mould")] public string Mould;
        [JsonProperty("seconds")] public float Seconds = 20f;
        [JsonProperty("yield")] public int Yield = 1;
        [JsonProperty("default")] public bool IsDefault = true; // the recipe a fitted mould selects; others are chosen by logic (Setting)
        [JsonProperty("variants")] public List<Variant> Variants = new List<Variant>();

        public class Variant
        {
            [JsonProperty("name")] public string Name;
            [JsonProperty("kit")] public string Kit;
            [JsonProperty("ingredients")] public Dictionary<string, float> Ingredients = new Dictionary<string, float>();
            [JsonProperty("water")] public float Water;      // moles of water drawn from the liquid input when a batch starts
            [JsonProperty("heated")] public bool Heated;     // the plant draws extra power for its heater while this batch cures (marscrete)
            [JsonProperty("accelerator")] public Dictionary<string, float> Accelerator = new Dictionary<string, float>(); // optional: used up, if the plant holds enough, to shorten the cure (calcium chloride in concrete)
            [JsonProperty("acceleration")] public float Acceleration = 1f;   // cure time multiplier when the accelerator is used
            [JsonProperty("altAccelerator")] public Dictionary<string, float> AltAccelerator = new Dictionary<string, float>(); // used only when there is not enough of the first (sodium aluminate beside calcium chloride)
            [JsonProperty("altAcceleration")] public float AltAcceleration = 1f;
            [JsonProperty("altKit")] public string AltKit;   // what the batch makes with the second accelerator, when that makes a different piece (fast-set walls and windows); null = the same kit
            /// <summary>
            /// More accelerators, tried in this order after the two above. The first whose items the plant holds enough of is used up and shortens the cure by its factor;
            /// list the one that changes nothing about the product before one that makes a different piece, as sodium aluminate (fast-set) follows calcium chloride.
            /// </summary>
            [JsonProperty("accelerators")] public List<Accel> Accelerators = new List<Accel>();
            [JsonIgnore] private bool _normalised;

            public class Accel
            {
                [JsonProperty("items")] public Dictionary<string, float> Items = new Dictionary<string, float>();
                [JsonProperty("acceleration")] public float Acceleration = 1f;   // cure time multiplier
                [JsonProperty("kit")] public string Kit;                         // what the batch makes with it, when that is a different piece; null = the variant's own kit
            }

            /// <summary>The accelerators in the order they are tried: calcium chloride's (accelerator), sodium aluminate's (altAccelerator), then the list.</summary>
            public void Normalise()
            {
                if (_normalised) return;
                _normalised = true;
                var all = new List<Accel>();
                if (Accelerator.Count > 0) all.Add(new Accel { Items = Accelerator, Acceleration = Acceleration });
                if (AltAccelerator.Count > 0) all.Add(new Accel { Items = AltAccelerator, Acceleration = AltAcceleration, Kit = AltKit });
                all.AddRange(Accelerators);
                Accelerators = all;
            }
        }
    }

    internal static class PrecastRecipes
    {
        /// <summary>Sulphur, held by the plant in moles: frozen sulphur items each add SulphurIceMoles, and liquid sulphur can be drawn from the liquid input.</summary>
        public const string Sulphur = "@sulphur";
        /// <summary>Water, held by the plant in moles, drawn from the liquid input a little at a time.</summary>
        public const string WaterKey = "@water";

        private static readonly Dictionary<string, PrecastRecipe> ByMould = new Dictionary<string, PrecastRecipe>();
        private static readonly HashSet<string> Ingredients = new HashSet<string>();
        private static readonly List<PrecastRecipe> OrderList = new List<PrecastRecipe>();

        /// <summary>The recipes in file order: logic Setting 1 is the first, 2 the second, and so on.</summary>
        public static IReadOnlyList<PrecastRecipe> Ordered => OrderList;

        /// <summary>How much of the ingredient one item adds (sulphur ice is counted in moles).</summary>
        public static float UnitsPerItem(string key) => key == Sulphur ? PrecastTuning.SulphurIceMoles : 1f;
        /// <summary>The same for a particular item: a Native Sulphur item is 100 g of the element, 3.119 mol, where a sulphur ice item is SulphurIceMoles.</summary>
        public static float UnitsFor(Assets.Scripts.Objects.Thing thing, string key) =>
            key == Sulphur && thing != null && thing.PrefabName == Murk.Regolith.Content.ContentRegistry.NativeSulphurName ? Murk.Regolith.Patches.RockCrusher.MolSulphurPerItem : UnitsPerItem(key);

        /// <summary>How much of the ingredient the plant will hold.</summary>
        public static float CapFor(string key) => key == Sulphur ? PrecastTuning.SulphurCapMoles : key == WaterKey ? 300f : 100f;

        public static bool IsMould(string prefabName) => ByMould.ContainsKey(prefabName);
        public static bool IsIngredient(string key) => key != null && Ingredients.Contains(key);
        public static bool TryForMould(string mould, out PrecastRecipe recipe) => ByMould.TryGetValue(mould ?? "", out recipe);
        public static IEnumerable<PrecastRecipe> All => ByMould.Values;

        /// <summary>The ingredient key an item counts as, or null if no recipe uses it.</summary>
        public static string KeyFor(Assets.Scripts.Objects.Thing thing)
        {
            if (thing == null) return null;
            if (Ingredients.Contains(thing.PrefabName)) return thing.PrefabName;
            if (thing.PrefabName == Murk.Regolith.Content.ContentRegistry.NativeSulphurName && Ingredients.Contains(Sulphur)) return Sulphur;
            if (Ingredients.Contains(Sulphur))
                for (var t = thing.GetType(); t != null; t = t.BaseType)
                    if (t.Name == "PureIce")
                        return IceSpecies.IsSulphurIce(thing) ? Sulphur : null;
            return null;
        }

        public static void LoadFrom(IEnumerable<string> modRoots)
        {
            ByMould.Clear();
            Ingredients.Clear();
            OrderList.Clear();
            foreach (var root in modRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(root, "Regolith", "Recipes", "precast.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var list = JsonConvert.DeserializeObject<List<PrecastRecipe>>(File.ReadAllText(path));
                    foreach (var r in list ?? new List<PrecastRecipe>())
                    {
                        if (r == null || string.IsNullOrEmpty(r.Mould)) { Plugin.Log.LogWarning($"[Regolith] {path}: a precast recipe has no mould; skipped."); continue; }
                        if (r.Variants == null || r.Variants.Any(v => v == null || v.Ingredients == null || v.Accelerator == null || v.AltAccelerator == null || v.Ingredients.Values.Any(x => float.IsNaN(x) || float.IsInfinity(x) || x < 0f)))
                        { Plugin.Log.LogWarning($"[Regolith] {path}: precast recipe '{r.Id ?? r.Mould}' has an empty or unusable variant; skipped."); continue; }
                        int at = OrderList.FindIndex(x => x.Id != null && x.Id == r.Id || x.Id == null && x.Mould == r.Mould);
                        if (at >= 0) OrderList[at] = r; else OrderList.Add(r); // a later mod's recipe with the same id replaces it
                        if (r.IsDefault || !ByMould.ContainsKey(r.Mould)) ByMould[r.Mould] = r;
                    }
                    Plugin.Log.LogInfo($"[Regolith] Precast recipes read from {path}.");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[Regolith] Precast recipes {path} unreadable: {e.Message}");
                }
            }
            try
            {
                foreach (var r in OrderList)
                    foreach (var v in r.Variants)
                    {
                        foreach (var key in v.Ingredients.Keys) Ingredients.Add(key);
                        v.Normalise();
                        foreach (var a in v.Accelerators) foreach (var key in a.Items.Keys) Ingredients.Add(key);
                    }
            }
            catch (Exception e) { Plugin.Log.LogError("[Regolith] Precast recipes could not be prepared: " + e.Message); }
            Plugin.Log.LogInfo($"[Regolith] {ByMould.Count} precast recipes: {string.Join(", ", ByMould.Values.Select(r => r.Id ?? r.Mould))}.");
        }
    }
}

namespace Murk.Regolith.Mining
{
    /// <summary>Precast Plant tuning, read from the "precast" section of yields.json.</summary>
    internal static class PrecastTuning
    {
        /// <summary>Moles of sulphur in one frozen sulphur item (GasCore's ice units; tune if the real figure differs).</summary>
        public static float SulphurIceMoles = 50f;
        /// <summary>Most sulphur the plant will hold, in moles.</summary>
        public static float SulphurCapMoles = 400f;
        /// <summary>Most liquid sulphur drawn from the liquid input per atmosphere tick, in moles.</summary>
        public static float LiquidSulphurPerTick = 5f;
        /// <summary>Most water drawn from the liquid input per atmosphere tick, in moles.</summary>
        public static float WaterPerTick = 5f;
        /// <summary>Hot-mixed marscrete: share of the batch's sulphur moles that escapes as gas into the room while it cures (small, but a closed room fills up).</summary>
        public static float OffgasFraction = 0.002f;
        /// <summary>Of that gas, the share that is sulphur dioxide; the rest is hydrogen sulphide.</summary>
        public static float SulphurDioxideShare = 0.7f;
        /// <summary>Concrete: share of the batch's water that leaves as vapour into the room while it cures.</summary>
        public static float WaterVapourFraction = 0.05f;
        /// <summary>Concrete is exothermic: joules per binder item (Portland cement or quicklime) that reach the room air, a small part of the real heat of hydration (most stays in the cast piece).</summary>
        public static float HydrationHeatPerItem = 100000f;
        /// <summary>Extra power drawn while a marscrete batch cures, watts (keep it within a normal cable).</summary>
        public static float HeaterWatts = 1000f;
        /// <summary>Least room pressure (kPa) for a hot-mixed (marscrete) batch to start: molten sulphur boils off below its vapour pressure at the curing heat (about 0.5 kPa).</summary>
        public static float MarscreteMinKPa = 0.01f;
        /// <summary>Least room pressure (kPa) for a concrete (cement or lime) batch: its water boils off below its vapour pressure at plant temperature (about 3 kPa at room temperature).</summary>
        public static float ConcreteMinKPa = 3.2f;

        public static void Apply(System.Collections.Generic.Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "sulphurIceMoles": SulphurIceMoles = kv.Value; break;
                    case "sulphurCapMoles": SulphurCapMoles = kv.Value; break;
                    case "liquidSulphurPerTick": LiquidSulphurPerTick = kv.Value; break;
                    case "waterPerTick": WaterPerTick = kv.Value; break;
                    case "heaterWatts": HeaterWatts = kv.Value; break;
                    case "marscreteMinKPa": MarscreteMinKPa = Mathf.Max(0f, kv.Value); break;
                    case "concreteMinKPa": ConcreteMinKPa = Mathf.Max(0f, kv.Value); break;
                    case "offgasFraction": OffgasFraction = Mathf.Clamp01(kv.Value); break;
                    case "sulphurDioxideShare": SulphurDioxideShare = Mathf.Clamp01(kv.Value); break;
                    case "waterVapourFraction": WaterVapourFraction = Mathf.Clamp01(kv.Value); break;
                    case "hydrationHeatPerItem": HydrationHeatPerItem = Mathf.Max(0f, kv.Value); break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown precast setting '{kv.Key}' ignored."); break;
                }
            }
        }
    }
}
