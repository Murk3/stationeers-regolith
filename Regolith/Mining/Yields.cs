using System.IO;
using Newtonsoft.Json;

namespace Murk.Regolith.Mining
{
    /// <summary>Tunable yield factors, read from Regolith/yields.json in the mod folder. Missing keys keep their defaults.</summary>
    internal static class Yields
    {
        private class MiningFile
        {
            [JsonProperty("deepStoneFraction")] public float? DeepStoneFraction;
        }

        private class CrusherFile
        {
            [JsonProperty("gravel")] public float? Gravel;
            [JsonProperty("sand")] public float? Sand;
            [JsonProperty("stoneItems")] public float? StoneItems;
        }

        private class TrommelFile
        {
            [JsonProperty("sand")] public float? Sand;
            [JsonProperty("gravel")] public float? Gravel;
        }

        private class FineFile
        {
            [JsonProperty("pozzolan")] public float? Pozzolan;
        }

        private class SpoilFile
        {
            [JsonProperty("tailingsPerVoxel")] public float? TailingsPerVoxel;      // old name
            [JsonProperty("itemsPerVoxel")] public float? ItemsPerVoxel;
            [JsonProperty("tints")] public System.Collections.Generic.Dictionary<string, float[]> Tints; // material -> [hue, strength]
            [JsonProperty("settleSeconds")] public float? SettleSeconds;
        }

        private class YieldFile
        {
            [JsonProperty("mining")] public MiningFile Mining;
            [JsonProperty("crusherCoarse")] public CrusherFile CrusherCoarse;
            [JsonProperty("trommel")] public TrommelFile Trommel;
            [JsonProperty("kiln")] public System.Collections.Generic.Dictionary<string, float> Kiln;
            [JsonProperty("precast")] public System.Collections.Generic.Dictionary<string, float> Precast;
            [JsonProperty("brine")] public System.Collections.Generic.Dictionary<string, float> Brine;
            [JsonProperty("structures")] public System.Collections.Generic.Dictionary<string, float> Structures;
            [JsonProperty("machinePower")] public System.Collections.Generic.Dictionary<string, float> MachinePower;
            [JsonProperty("pieces")] public System.Collections.Generic.Dictionary<string, float[]> Pieces;
            [JsonProperty("deepMiner")] public System.Collections.Generic.Dictionary<string, float> DeepMiner;
            [JsonProperty("crusherFine")] public FineFile CrusherFine;
            [JsonProperty("spoil")] public SpoilFile Spoil;
        }

        /// <summary>Share of a deep-layer voxel's density that becomes Stone; the rest is Soil.</summary>
        public static float DeepStoneFraction { get; private set; } = 0.9f;

        /// <summary>Rock Crusher, coarse mode: output per Stone unit. What is left of 1 unit becomes tailings (mass never grows).</summary>
        public static float CoarseGravel { get; private set; } = 0.6f;
        public static float CoarseSand { get; private set; } = 0.3f;
        /// <summary>How many 100 g items of rock one Stone unit stands for (2, so each Stone is 200 g; stones per mined voxel are unchanged). Crushing one Stone gives this many items split by the fractions above, so mass is conserved.</summary>
        public static float StoneItems { get; private set; } = 2f;
        /// <summary>Rock Crusher, fine milling: pozzolan made per sand unit (1 sand gives 1 pozzolan).</summary>
        public static float FinePozzolan { get; private set; } = 1f;

        public static float CoarseMinerals => UnityEngine.Mathf.Max(0f, 1f - CoarseGravel - CoarseSand);

        /// <summary>Trommel: output per Soil unit; the rest is tailings (the soluble fraction goes to salt concentrate from Phase 2).</summary>
        public static float TrommelSand { get; private set; } = 0.5f;
        public static float TrommelGravel { get; private set; } = 0.2f;
        public static float TrommelTailings => UnityEngine.Mathf.Max(0f, 1f - TrommelSand - TrommelGravel);

        public static void LoadFrom(string modRoot)
        {
            var path = Path.Combine(modRoot, "Regolith", "yields.json");
            if (!File.Exists(path))
            {
                Plugin.Log.LogWarning($"[Regolith] No yields file at {path}; using built-in defaults.");
                return;
            }
            try
            {
                var file = JsonConvert.DeserializeObject<YieldFile>(File.ReadAllText(path));
                var f = file?.Mining?.DeepStoneFraction;
                if (f.HasValue)
                {
                    if (f.Value < 0f || f.Value > 1f)
                        Plugin.Log.LogWarning($"[Regolith] yields.json: deepStoneFraction {f.Value} is outside 0..1; clamped.");
                    DeepStoneFraction = UnityEngine.Mathf.Clamp01(f.Value);
                }
                var c = file?.CrusherCoarse;
                if (c?.Gravel != null) CoarseGravel = UnityEngine.Mathf.Clamp01(c.Gravel.Value);
                if (c?.Sand != null) CoarseSand = UnityEngine.Mathf.Clamp01(c.Sand.Value);
                if (c?.StoneItems != null) StoneItems = UnityEngine.Mathf.Max(0.1f, c.StoneItems.Value);
                if (CoarseGravel + CoarseSand > 1f)
                {
                    Plugin.Log.LogWarning("[Regolith] yields.json: crusherCoarse gravel + sand exceeds 1; scaled down so mass does not grow.");
                    float k = 1f / (CoarseGravel + CoarseSand);
                    CoarseGravel *= k; CoarseSand *= k;
                }
                KilnTuning.Apply(file?.Kiln);
                PrecastTuning.Apply(file?.Precast);
                Murk.Regolith.Patches.BrineTuning.Apply(file?.Brine);
                StructureTuning.Apply(file?.Structures);
                MachinePower.Apply(file?.MachinePower);
                Murk.Regolith.Patches.DeepMinerTuning.Apply(file?.DeepMiner);
                Murk.Regolith.Content.PieceTuning.Apply(file?.Pieces);
                var perVoxel = file?.Spoil?.ItemsPerVoxel ?? file?.Spoil?.TailingsPerVoxel;
                if (perVoxel != null) Mining.Spoil.ItemsPerVoxel = UnityEngine.Mathf.Max(1f, perVoxel.Value);
                if (file?.Spoil?.Tints != null)
                    foreach (var t in file.Spoil.Tints)
                        if (t.Value != null && t.Value.Length == 2) Mining.Spoil.SetTint(t.Key, UnityEngine.Mathf.Repeat(t.Value[0], 1f), UnityEngine.Mathf.Clamp01(t.Value[1]));
                if (file?.Spoil?.SettleSeconds != null) Mining.Spoil.SettleSeconds = UnityEngine.Mathf.Max(5f, file.Spoil.SettleSeconds.Value);
                if (file?.CrusherFine?.Pozzolan != null) FinePozzolan = UnityEngine.Mathf.Clamp(file.CrusherFine.Pozzolan.Value, 0f, 1f);
                var tr = file?.Trommel;
                if (tr?.Sand != null) TrommelSand = UnityEngine.Mathf.Clamp01(tr.Sand.Value);
                if (tr?.Gravel != null) TrommelGravel = UnityEngine.Mathf.Clamp01(tr.Gravel.Value);
                if (TrommelSand + TrommelGravel > 1f)
                {
                    Plugin.Log.LogWarning("[Regolith] yields.json: trommel sand + gravel exceeds 1; scaled down so mass does not grow.");
                    float tk = 1f / (TrommelSand + TrommelGravel);
                    TrommelSand *= tk; TrommelGravel *= tk;
                }
                Plugin.Log.LogInfo($"[Regolith] Yields loaded: deepStoneFraction={DeepStoneFraction}, crusher coarse gravel={CoarseGravel} sand={CoarseSand} minerals={CoarseMinerals}; trommel sand={TrommelSand} gravel={TrommelGravel} tailings={TrommelTailings}.");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"[Regolith] yields.json unreadable, defaults kept: {e.Message}");
            }
        }
    }
}
