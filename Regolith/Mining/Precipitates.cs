using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// What the Belt Filter, the generated "Wet X", "X Filter Cake" and "Crude X" items, their drying and the re-wetting of Crude X need to know about each precipitate
    /// (DESIGN-NOTES-BELT-FILTER.md). One entry per precipitate, read from Regolith/Chemistry/precipitates.json in this mod and every
    /// enabled mod (the same id in a later mod replaces the earlier one). Item names follow one pattern: ItemRegolithWet{Name} and
    /// ItemRegolith{Name}FilterCake and ItemRegolithCrude{Name}, where {Name} is the product's name without its ItemRegolith prefix.
    /// </summary>
    internal class Precipitate
    {
        [JsonProperty("id")] public string Id;
        /// <summary>The dry item (for example ItemRegolithLithiumCarbonate).</summary>
        [JsonProperty("product")] public string Product;
        /// <summary>Moles of the product in one 100 g item.</summary>
        [JsonProperty("productMolPerItem")] public float ProductMolPerItem;
        /// <summary>Molar mass of the product, g/mol (used for the dissolved loss).</summary>
        [JsonProperty("productGramsPerMol")] public float ProductGramsPerMol;
        /// <summary>Moles of water one washed Filter Cake item keeps (the cake moisture).</summary>
        [JsonProperty("cakeWaterMol")] public float CakeWaterMol;
        [JsonProperty("wash")] public WashData Wash = new WashData();
        /// <summary>
        /// A wet item with nothing in it to wash out (Wet Chalk Mud: only water): it has no Filter Cake and the Belt Filter refuses it; it only dries, in warm air or a
        /// kiln, to the product. "wash" and "cakeWaterMol" are left out of such an entry.
        /// </summary>
        [JsonProperty("dryOnly")] public bool DryOnly;
        /// <summary>Grams of the product that dissolve in 100 g of water at the wash temperature (optional; the wash liquor carries the loss away).</summary>
        [JsonProperty("dissolvedGramsPer100gWater")] public float DissolvedGramsPer100gWater;
        /// <summary>The GasCore liquid the dissolved loss leaves as on the wash liquor outlet (for example a lithium carbonate solution). The loss is applied only when this is set and GasCore has it, so no matter vanishes into a liquid that does not exist.</summary>
        [JsonProperty("dissolvedLiquid")] public string DissolvedLiquid;
        /// <summary>Moles of water one mole of the dissolved liquid carries (the species holds its own water): the wash takes this out of the free water it releases, so no water is made.</summary>
        [JsonProperty("dissolvedWaterMol")] public float DissolvedWaterMol;
        /// <summary>The mother liquor one Wet X item carries (liquids and moles, plus the salts it leaves when it dries). Filled in with the tank recipe that makes the item.</summary>
        [JsonProperty("entrained")] public List<EntrainedLiquid> Entrained = new List<EntrainedLiquid>();
        /// <summary>Optional colour override for the generated items, r g b in 0..1; by default the product's own colour.</summary>
        [JsonProperty("colour")] public float[] Colour;

        public class WashData
        {
            /// <summary>Moles of wash water one item takes.</summary>
            [JsonProperty("waterMol")] public float WaterMol;
            /// <summary>The wash water must be at least this warm (K) or the filter waits.</summary>
            [JsonProperty("minKelvin")] public float MinKelvin;
        }

        public class EntrainedLiquid
        {
            [JsonProperty("liquid")] public string Liquid;
            [JsonProperty("mol")] public float Mol;
            /// <summary>Litres one mole of this liquid takes in a pipe (molarVolumeLiquidLPerMol in the gas pack); needed to keep the outlet from overfilling.</summary>
            [JsonProperty("litresPerMol")] public float LitresPerMol;
            /// <summary>Moles of water this liquid holds per mole (a GasCore solution carries its water): released as vapour when the item dries.</summary>
            [JsonProperty("waterMol")] public float WaterMol;
            /// <summary>The solid this solute leaves in the item when it dries, as the item of that salt and how many items per mole (omitted when it leaves none). It stays mixed into Crude X.</summary>
            [JsonProperty("saltItem")] public string SaltItem;
            [JsonProperty("saltItemPerMol")] public float SaltItemPerMol;
        }

        /// <summary>Names the Wet X and Crude X items when two precipitates give the same product (the caustic aluminium hydroxide beside the soda one); the cake is still named after the product.</summary>
        [JsonProperty("name")] public string NameOverride;
        /// <summary>The washed cake is another entry's: the same substance holding the same water, so no second cake item or cake recipe is made.</summary>
        [JsonProperty("sharedCake")] public bool SharedCake;

        private const string Prefix = "ItemRegolith";
        [JsonIgnore] public int ProductHash;
        [JsonIgnore] public string ProductName => Product != null && Product.StartsWith(Prefix, StringComparison.Ordinal) ? Product.Substring(Prefix.Length) : Product;
        [JsonIgnore] public string Name => string.IsNullOrEmpty(NameOverride) ? ProductName : NameOverride;
        [JsonIgnore] public string WetItem => Prefix + "Wet" + Name;
        [JsonIgnore] public string CakeItem => Prefix + ProductName + "FilterCake";
        [JsonIgnore] public string CrudeItem => Prefix + "Crude" + Name;
        /// <summary>
        /// True when the mother liquor leaves something other than the product behind when a Wet X item dries: drying cannot sort it out again, so the unwashed item dries to Crude X, not
        /// to the product. With nothing but water and the product in the liquor, drying does give the product.
        /// </summary>
        [JsonIgnore] public bool HasCrude => Entrained != null && Entrained.Any(e => !string.IsNullOrEmpty(e.SaltItem) && e.SaltItem != Product && e.SaltItemPerMol > 0f);
        /// <summary>Crude X items (100 g each) one Wet X item leaves: its product (one item) and the solids of its mother liquor, all in one.</summary>
        [JsonIgnore] public float CrudePerWet => 1f + (Entrained == null ? 0f : Entrained.Where(e => !string.IsNullOrEmpty(e.SaltItem) && e.SaltItemPerMol > 0f).Sum(e => e.Mol * e.SaltItemPerMol));
        /// <summary>Re-wetting Crude X in the Leach Tank is drying run backwards: moles of water one Crude X item takes, and the Wet X items it gives.</summary>
        [JsonIgnore] public float RewetWaterMol => WetWaterMol / CrudePerWet;
        [JsonIgnore] public float WetPerCrude => 1f / CrudePerWet;
        /// <summary>Moles of water vapour one Wet X item gives off when it dries: the water its entrained liquids carry.</summary>
        [JsonIgnore] public float WetWaterMol => Entrained == null ? 0f : Entrained.Sum(e => e.Mol * e.WaterMol);
        /// <summary>Moles of the product dissolved into the wash liquor per item washed (the optional loss), at most the whole item.</summary>
        [JsonIgnore] public float DissolvedMolPerItem => ProductGramsPerMol <= 0f ? 0f : Mathf.Min(ProductMolPerItem, DissolvedGramsPer100gWater * Wash.WaterMol * 18.015f / 100f / ProductGramsPerMol);
    }

    internal static class Precipitates
    {
        private static readonly Dictionary<string, Precipitate> ById = new Dictionary<string, Precipitate>(StringComparer.Ordinal);
        private static readonly Dictionary<int, Precipitate> ByWet = new Dictionary<int, Precipitate>();
        private static readonly Dictionary<int, Precipitate> ByCake = new Dictionary<int, Precipitate>();
        private static readonly Dictionary<int, Precipitate> ByCrude = new Dictionary<int, Precipitate>();
        private static bool _asked;

        private static void Ask()
        {
            if (_asked) return;
            _asked = true;
            Murk.Regolith.Profiles.ProfileStore.Touch();
        }

        public static IEnumerable<Precipitate> All { get { Ask(); return ById.Values; } }
        public static bool TryGetWet(int hash, out Precipitate p) { Ask(); return ByWet.TryGetValue(hash, out p); }
        public static bool TryGetCake(int hash, out Precipitate p) { Ask(); return ByCake.TryGetValue(hash, out p); }
        public static bool TryGetCrude(int hash, out Precipitate p) { Ask(); return ByCrude.TryGetValue(hash, out p); }

        /// <summary>Load Regolith/Chemistry/precipitates.json from this mod and every enabled mod; a later mod's entry with the same id replaces the earlier one.</summary>
        public static void LoadFrom(IEnumerable<string> modRoots)
        {
            ById.Clear(); ByWet.Clear(); ByCake.Clear(); ByCrude.Clear();
            foreach (var root in modRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(root, "Regolith", "Chemistry", "precipitates.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var list = JsonConvert.DeserializeObject<List<Precipitate>>(File.ReadAllText(path)) ?? new List<Precipitate>();
                    foreach (var p in list)
                    {
                        string why = Problem(p);
                        if (why != null) { Plugin.Log.LogWarning($"[Regolith] {path}: precipitate '{p?.Id}' skipped: {why}."); continue; }
                        p.ProductHash = Animator.StringToHash(p.Product);
                        ById[p.Id] = p;
                    }
                    Plugin.Log.LogInfo($"[Regolith] Precipitates read from {path}.");
                }
                catch (Exception e) { Plugin.Log.LogError($"[Regolith] Precipitates {path} unreadable: {e.Message}"); }
            }
            foreach (var p in ById.Values)
            {
                ByWet[Animator.StringToHash(p.WetItem)] = p;
                if (!p.DryOnly && !p.SharedCake) ByCake[Animator.StringToHash(p.CakeItem)] = p;
                if (p.HasCrude) ByCrude[Animator.StringToHash(p.CrudeItem)] = p;
            }
            Murk.Regolith.Patches.LeachTank.SetRewets(ByCrude.Values);
            foreach (var p in ById.Values) AddKilnDrying(p);
            Plugin.Log.LogInfo($"[Regolith] {ById.Count} precipitates: {string.Join(", ", ById.Keys)}.");
        }

        /// <summary>Latent heat of vaporisation of water, J/mol: the game's own water. The kiln pays it; the open-air drying ignores it, as the game's ice melting does.</summary>
        private const float LatentJPerMol = (float)Murk.Regolith.Content.SolutionLiquids.GameWaterLatent;

        /// <summary>The kiln dries both items: the cake to the product and steam, Wet X to steam and Crude X (or to the product, when its liquor leaves nothing else). Generated from the entry, never hand-written.</summary>
        private static void AddKilnDrying(Precipitate p)
        {
            var cake = new KilnRecipe { Id = "dry-" + p.Id + "-filter-cake", Input = p.CakeItem, MinKelvin = Murk.Regolith.Patches.PrecipitateDrying.DryingKelvin, Rate = KilnRate, Enthalpy = LatentJPerMol * p.CakeWaterMol };
            if (p.CakeWaterMol > 0f) cake.GasOut["Steam"] = p.CakeWaterMol;
            cake.SolidOut[p.Product] = 1f;
            if (!p.DryOnly && !p.SharedCake) KilnRecipes.AddGenerated(cake);
            var wet = new KilnRecipe { Id = "dry-" + p.Id + "-wet", Input = p.WetItem, MinKelvin = Murk.Regolith.Patches.PrecipitateDrying.DryingKelvin, Rate = KilnRate, Enthalpy = LatentJPerMol * p.WetWaterMol };
            if (p.WetWaterMol > 0f) wet.GasOut["Steam"] = p.WetWaterMol;
            if (p.HasCrude) wet.SolidOut[p.CrudeItem] = p.CrudePerWet;
            else wet.SolidOut[p.Product] = p.CrudePerWet;
            KilnRecipes.AddGenerated(wet);
        }

        /// <summary>Items a kiln dries per second at most (a dial; the same 0.5 as the Belt Filter's washing).</summary>
        private const float KilnRate = 0.5f;

        private static string Problem(Precipitate p)
        {
            if (p == null) return "empty entry";
            if (string.IsNullOrEmpty(p.Id)) return "no id";
            if (string.IsNullOrEmpty(p.Product)) return "no product item";
            if (p.ProductMolPerItem <= 0f) return "productMolPerItem must be above 0";
            if (p.CakeWaterMol < 0f) return "cakeWaterMol cannot be negative";
            if (p.DryOnly)
            {
                if (p.Entrained == null || p.Entrained.Count == 0) return "a dryOnly entry needs the water it carries under entrained";
                if (p.DissolvedGramsPer100gWater > 0f) return "a dryOnly entry is not washed, so it cannot have a dissolved loss";
            }
            else if (p.Wash == null || p.Wash.WaterMol <= 0f) return "wash.waterMol must be above 0";
            else if (p.Wash.MinKelvin <= 0f) return "wash.minKelvin must be above 0";
            if (p.DissolvedGramsPer100gWater < 0f) return "dissolvedGramsPer100gWater cannot be negative";
            if (p.DissolvedGramsPer100gWater > 0f && p.ProductGramsPerMol <= 0f) return "dissolvedGramsPer100gWater needs productGramsPerMol";
            if (p.Colour != null && p.Colour.Length != 3) return "colour needs three numbers";
            foreach (var e in p.Entrained ?? new List<Precipitate.EntrainedLiquid>())
                if (e == null || string.IsNullOrEmpty(e.Liquid) || e.Mol <= 0f || e.LitresPerMol <= 0f) return "an entrained liquid needs a name, moles above 0 and litresPerMol above 0";
            return null;
        }
    }
}
