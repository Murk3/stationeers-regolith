using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Murk.Regolith.Profiles
{
    /// <summary>
    /// Works out a deep-mining region's soil and rock from the world's baseline (DESIGN-NOTES-REGION-CHEMISTRY.md). One shared table says which
    /// minerals each vanilla ore tends to come with; the world's environment flags switch parts of it off (no alunite where liquid water never
    /// worked the crust); a world may replace entries or seed a mineral its baseline lacks. A region written out by hand in the profile still wins.
    /// </summary>
    internal static class RegionChemistry
    {
        private class Table
        {
            [JsonProperty("ores")] public Dictionary<string, Dictionary<string, float>> Ores = new Dictionary<string, Dictionary<string, float>>();
            [JsonProperty("regionNames")] public Dictionary<string, string> RegionNames = new Dictionary<string, string>();
            [JsonProperty("gates")] public Dictionary<string, List<Dictionary<string, List<string>>>> Gates = new Dictionary<string, List<Dictionary<string, List<string>>>>();
        }

        private static readonly Table Shared = new Table();
        private static readonly Dictionary<string, Layer> Cache = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Fillers soak up whatever the other minerals leave: the bulk rock, or the ice on an icy world.</summary>
        private static readonly string[] Fillers = { "silicate", "waterIce" };

        /// <summary>The most any one mineral's share can rise in a region (absolute, 0..1): a x8 on a mineral that is already common would swamp the world's own character.</summary>
        private const float MaxRise = 0.12f;

        public static void LoadFrom(IEnumerable<string> modRoots)
        {
            Shared.Ores.Clear(); Shared.RegionNames.Clear(); Shared.Gates.Clear(); Cache.Clear();
            foreach (var root in modRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(root, "Regolith", "Chemistry", "associations.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var t = JsonConvert.DeserializeObject<Table>(File.ReadAllText(path));
                    if (t == null) continue;
                    foreach (var o in t.Ores) { if (!Shared.Ores.TryGetValue(o.Key, out var d)) Shared.Ores[o.Key] = d = new Dictionary<string, float>(); foreach (var m in o.Value) d[m.Key] = m.Value; }
                    foreach (var n in t.RegionNames) Shared.RegionNames[n.Key] = n.Value;
                    foreach (var g in t.Gates) Shared.Gates[g.Key] = g.Value;
                }
                catch (Exception e) { Plugin.Log.LogError($"[Regolith] Chemistry table {path} skipped: {e.Message}"); }
            }
            Plugin.Log.LogInfo($"[Regolith] Region chemistry: {Shared.Ores.Count} ore associations, {Shared.Gates.Count} mineral gates.");
        }

        /// <summary>
        /// A world's seeds are its trace minerals, which the baseline lacks. Called once after loading, it adds each seed that the world's environment
        /// allows to the default layer and to every hand-written layer that lacks it (a hand-written mineral is never changed), taking the share from the bulk filler (silicate or ice).
        /// </summary>
        public static void SeedBaselines(IEnumerable<WorldProfile> profiles)
        {
            foreach (var p in profiles.Distinct())
            {
                if (p.Seeds == null || p.Seeds.Count == 0) continue;
                var layers = new List<Layer> { p.Default };
                layers.AddRange(p.Regions.Values);
                foreach (var layer in layers)
                {
                    if (layer == null) continue;
                    SeedInto(p, layer.Soil, 1f);
                    SeedInto(p, layer.Rock, RockSeedScale);
                }
            }
        }

        /// <summary>The crusher splits a stone's small mineral fraction by the rock's minor minerals, so trace seeds at the soil's amounts would swamp the rock's own gypsum, alunite and pyrite; rock gets this share of each seed.</summary>
        private const float RockSeedScale = 0.25f;

        private static void SeedInto(WorldProfile p, Dictionary<string, float> composition, float scale)
        {
            if (composition == null || composition.Count == 0) return;
            float added = 0f;
            foreach (var seed in p.Seeds)
                if (!composition.ContainsKey(seed.Key) && IsKnown(seed.Key) && Passes(p, seed.Key) && !(seed.Key == RockOnly && scale >= 1f)) { composition[seed.Key] = seed.Value * scale; added += seed.Value * scale; }
            if (added <= 0f) return;
            string filler = Fillers.Where(composition.ContainsKey).OrderByDescending(f => composition[f]).FirstOrDefault();
            if (filler != null) composition[filler] = Math.Max(0.01f, composition[filler] - added);
            else { float total = composition.Values.Sum(); foreach (var key in composition.Keys.ToList()) composition[key] /= total; }
        }

        // ---- which regions have a composition ----

        /// <summary>The ore weights of a region: from the profile's own mix, else an equal share for each ore named in the region's id ("...RegionIronCopperSilicon").</summary>
        public static Dictionary<string, float> MixFor(Layer written, string regionId)
        {
            if (written?.Mix != null && written.Mix.Count > 0 && written.Mix.Values.Sum() > 0f)
            {
                float total = written.Mix.Values.Sum();
                return written.Mix.ToDictionary(kv => kv.Key, kv => kv.Value / total);
            }
            var mix = new Dictionary<string, float>();
            if (string.IsNullOrEmpty(regionId)) return mix;
            int at = regionId.LastIndexOf("Region", StringComparison.Ordinal);
            string tail = at >= 0 ? regionId.Substring(at + "Region".Length) : regionId;
            foreach (Match m in Regex.Matches(tail, "[A-Z][a-z]+"))
                if (Shared.RegionNames.TryGetValue(m.Value, out var ore)) mix[ore] = mix.TryGetValue(ore, out var w) ? w + 1f : 1f;
            float sum = mix.Values.Sum();
            foreach (var k in mix.Keys.ToList()) mix[k] /= sum;
            return mix;
        }

        /// <summary>True when the region is written in the profile or its id names a known ore.</summary>
        public static bool Knows(WorldProfile p, string regionId)
        {
            if (p.Regions.ContainsKey(regionId)) return true;
            return MixFor(null, regionId).Count > 0;
        }

        // ---- the composition ----

        /// <summary>The soil and rock of a region (never null; falls back to the world's default for an unknown region).</summary>
        public static Layer LayerFor(WorldProfile p, string regionId)
        {
            if (string.IsNullOrEmpty(regionId) || regionId == ProfileStore.DefaultRegion) return p.Default;
            string key = p.World + ":" + regionId;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            p.Regions.TryGetValue(regionId, out var written);
            var mix = MixFor(written, regionId);
            Layer layer;
            if (written != null && written.Soil != null && written.Rock != null) layer = written;
            else if (mix.Count == 0 && written == null) layer = p.Default;
            else
            {
                layer = new Layer
                {
                    Mix = written?.Mix,
                    Soil = written?.Soil ?? Deflect(p, p.Default.Soil, mix, true),
                    Rock = written?.Rock ?? Deflect(p, p.Default.Rock, mix, false),
                };
                Log(p, regionId, mix, layer, written);
            }
            Cache[key] = layer;
            return layer;
        }

        /// <summary>Checks on the shipped profiles and table, reported through <paramref name="check"/>.</summary>
        public static void SelfTest(Action<bool, string> check)
        {
            var mars = ProfileStore.Get("Mars2");
            var moon = ProfileStore.Get("Lunar");
            var titan = ProfileStore.Get("Titan");
            check(Shared.Ores.Count > 0 && Shared.Gates.Count > 0, "region chemistry table loaded");
            if (mars != null && moon != null)
            {
                check(Passes(mars, "alunite") && !Passes(moon, "alunite"), "alunite is allowed on Mars and gated out on the Moon");
                check(Passes(mars, "gypsum") && !Passes(moon, "gypsum"), "gypsum is allowed on Mars and gated out on the Moon");
                var marsSilicon = LayerFor(mars, "MarsDeepMiningRegionSilicon");
                check(marsSilicon != null && Math.Abs(marsSilicon.Rock.Values.Sum() - 1f) < 0.01f, "a computed Mars rock layer sums to 1");
                check(marsSilicon != null && marsSilicon.Rock.TryGetValue("silicate", out var sil) && sil > mars.Default.Rock["silicate"] - 0.02f, "a Mars silicon region keeps its silicate");
                var marsCopper = LayerFor(mars, "MarsDeepMiningRegionCopper");
                check(marsCopper.Rock.TryGetValue("pyrite", out var cu) && cu > mars.Default.Rock["pyrite"] * 2f, "a Mars copper region carries more pyrite than the default");
                var moonGold = LayerFor(moon, "DeepMinerRegionGold");
                check(!moonGold.Rock.ContainsKey("alunite") && !moonGold.Rock.ContainsKey("pyrite"), "a Moon gold region grows no alunite or pyrite");
                var moonIron = LayerFor(moon, "DeepMinerRegionIron");
                check(moonIron.Rock.TryGetValue("ilmenite", out var ilm) && ilm > moon.Default.Rock["ilmenite"] * 2f, "a Moon iron region carries more ilmenite");
            }
            check(ProfileStore.Get("Antarctica") != null && ProfileStore.Get("Tutorial3") == mars && ProfileStore.Get("Moon") == moon, "Antarctica has a profile and the tutorial and alias world ids resolve to their planet's profile");
            check(mars != null && mars.Default.Soil.ContainsKey("albite") && mars.Default.Rock.ContainsKey("albite") && mars.Regions.Values.All(r => r.Rock == null || r.Rock.ContainsKey("albite")), "seeded trace minerals reach the default and the hand-written layers");
            if (titan != null)
            {
                var mix = LayerFor(titan, "TitanDeepMiningRegionMix");
                check(mix != null && Math.Abs(mix.Rock.Values.Sum() - 1f) < 0.01f, "Titan's mixed region has a computed rock that sums to 1");
                check(Knows(titan, "TitanDeepMiningRegionCopper"), "Titan's copper region is recognised from its name");
            }
        }

        /// <summary>A species found only in rock (veins of native sulphur): never seeded into soil.</summary>
        private const string RockOnly = "nativeSulphur";

        private static bool IsKnown(string mineral) => Murk.Regolith.Mining.Minerals.Items.ContainsKey(mineral) || Fillers.Contains(mineral) || Murk.Regolith.Mining.IceSpecies.IsIce(mineral) || mineral == "ironOxide" || mineral == Murk.Regolith.Mining.Minerals.Silica || mineral == RockOnly;

        /// <summary>Does the world's environment allow this mineral to be raised? A flag the world does not set never blocks.</summary>
        public static bool Passes(WorldProfile p, string mineral)
        {
            if (!Shared.Gates.TryGetValue(mineral, out var alternatives) || alternatives.Count == 0) return true;
            foreach (var clause in alternatives)
            {
                bool ok = true;
                foreach (var req in clause)
                {
                    if (!p.Environment.TryGetValue(req.Key, out var have) || string.IsNullOrEmpty(have)) continue;
                    if (!req.Value.Contains(have, StringComparer.OrdinalIgnoreCase)) { ok = false; break; }
                }
                if (ok) return true;
            }
            return false;
        }

        private static float OreMultiplier(WorldProfile p, string ore, string mineral)
        {
            if (p.Deflections.TryGetValue(ore, out var over) && over != null && over.TryGetValue(mineral, out var o)) return o;
            return Shared.Ores.TryGetValue(ore, out var table) && table.TryGetValue(mineral, out var m) ? m : 1f;
        }

        private static Dictionary<string, float> Deflect(WorldProfile p, Dictionary<string, float> baseline, Dictionary<string, float> mix, bool soil)
        {
            var result = new Dictionary<string, float>();
            if (baseline == null || baseline.Count == 0) return result;
            float baseSum = baseline.Values.Sum();
            foreach (var kv in baseline) result[kv.Key] = kv.Value / baseSum;
            foreach (var seed in p.Seeds)
                if (!result.ContainsKey(seed.Key) && IsKnown(seed.Key) && Passes(p, seed.Key) && !(soil && seed.Key == RockOnly)) result[seed.Key] = seed.Value;

            string filler = Fillers.Where(result.ContainsKey).OrderByDescending(f => result[f]).FirstOrDefault();
            var ores = mix.Keys.ToList();
            foreach (var mineral in result.Keys.ToList())
            {
                if (mineral == filler) continue;
                float factor = 1f;
                bool gated = Passes(p, mineral);
                foreach (var ore in ores)
                {
                    float m = OreMultiplier(p, ore, mineral);
                    if (m > 1f && !gated) continue; // a raise the environment does not allow
                    factor += mix[ore] * (m - 1f);
                }
                float was = result[mineral], now = was * Math.Max(0.02f, factor);
                result[mineral] = Math.Min(now, was + MaxRise); // a region leans toward an ore, it does not turn into a different planet
            }

            float others = result.Where(kv => kv.Key != filler).Sum(kv => kv.Value);
            if (filler != null)
            {
                if (others > 0.95f) { float k = 0.95f / others; foreach (var key in result.Keys.ToList()) if (key != filler) result[key] *= k; others = 0.95f; }
                result[filler] = 1f - others;
            }
            else
            {
                float total = result.Values.Sum();
                foreach (var key in result.Keys.ToList()) result[key] /= total;
            }
            return result;
        }

        private static void Log(WorldProfile p, string regionId, Dictionary<string, float> mix, Layer layer, Layer written)
        {
            try
            {
                string Show(Dictionary<string, float> now, Dictionary<string, float> was)
                {
                    var sb = new StringBuilder();
                    foreach (var kv in now.OrderByDescending(k => k.Value))
                    {
                        was.TryGetValue(kv.Key, out var before);
                        float norm = before / Math.Max(0.0001f, was.Values.Sum());
                        if (Math.Abs(kv.Value - norm) < 0.0005f && kv.Value < 0.2f) continue;
                        sb.Append($" {kv.Key} {kv.Value:0.####}");
                        if (before > 0f) sb.Append($" (was {norm:0.####})"); else sb.Append(" (new)");
                    }
                    return sb.ToString();
                }
                string mixText = string.Join(", ", mix.Select(kv => $"{kv.Key} {kv.Value:0.##}"));
                Plugin.Log.LogInfo($"[Regolith] Region {regionId} on {p.World} computed (ores: {mixText}{(written != null ? "; part written in profile" : "")}).\n  soil:{Show(layer.Soil, p.Default.Soil)}\n  rock:{Show(layer.Rock, p.Default.Rock)}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Region dump failed: " + e.Message); }
        }
    }
}
