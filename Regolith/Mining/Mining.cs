using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;
using TerrainSystem;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>What the current MineAsteroid call is doing. OnMinedVoxel has no position, so the call that wraps it records it.</summary>
    internal sealed class MiningContext
    {
        public static MiningContext Active;

        /// <summary>Position of the most recent mining call, kept after Clear() for the F8 marker.</summary>
        public static Vector3 LastPosition;

        public long ParentBrainId;
        public long ToolId;
        public Vector3 Position;
        public bool Surface;

        public static void Clear() => Active = null;
    }

    /// <summary>
    /// What a canister holds, by region: the soil amount from each (world:region) tag, kept by canister ReferenceId. The
    /// canister's composition is the amount-weighted average of those regions' profiles, so soil from different regions
    /// blends instead of being refused. The amounts always add up to the canister's own dirt total (Reconcile).
    /// </summary>
    internal static class CanisterContents
    {
        private const float Epsilon = 0.0005f;

        private static readonly Dictionary<long, Dictionary<string, float>> Contents =
            new Dictionary<long, Dictionary<string, float>>();

        private static readonly HashSet<long> LegacyWeights = new HashSet<long>();

        /// <summary>Record soil from this tag going into the canister; call just before the game adds the same amount.</summary>
        public static void AddSoil(global::Objects.DirtCanister canister, string tag, float amount)
        {
            Reconcile(canister);
            var held = Get(canister, create: true);
            held.TryGetValue(tag, out var current);
            held[tag] = current + amount;
        }

        /// <summary>
        /// Make the recorded amounts add up to the canister's real dirt total. Dirt with no record (mined before the mod, or
        /// by vanilla code) counts as the current world's default region; if the canister lost dirt, every region shrinks in proportion.
        /// </summary>
        public static void Reconcile(global::Objects.DirtCanister canister)
        {
            float total = canister.CurrentCollectedDirt;
            if (total <= Epsilon)
            {
                Contents.Remove(canister.ReferenceId);
                return;
            }
            var held = Get(canister, create: true);
            float sum = 0f;
            foreach (var v in held.Values) sum += v;

            if (LegacyWeights.Remove(canister.ReferenceId) && sum > Epsilon)
            {
                // Entry came from a version 1 sidecar: weights, not amounts. Scale to the real total.
                float k = total / sum;
                foreach (var key in new List<string>(held.Keys)) held[key] *= k;
            }
            else if (sum < total - Epsilon)
            {
                var legacy = Profiles.ProfileStore.Current.World + ":" + Profiles.ProfileStore.DefaultRegion;
                held.TryGetValue(legacy, out var cur);
                held[legacy] = cur + (total - sum);
            }
            else if (sum > total + Epsilon)
            {
                float scale = total / sum;
                foreach (var key in new List<string>(held.Keys)) held[key] *= scale;
            }
        }

        /// <summary>Fraction of the canister's contents from each region, summing to 1. Empty when the canister is empty.</summary>
        public static Dictionary<string, float> Fractions(global::Objects.DirtCanister canister)
        {
            Reconcile(canister);
            var result = new Dictionary<string, float>();
            if (!Contents.TryGetValue(canister.ReferenceId, out var held)) return result;
            float sum = 0f;
            foreach (var v in held.Values) sum += v;
            if (sum <= Epsilon) return result;
            foreach (var kv in held) result[kv.Key] = kv.Value / sum;
            return result;
        }

        public static string Describe(global::Objects.DirtCanister canister)
        {
            var f = Fractions(canister);
            if (f.Count == 0) return "empty";
            return string.Join(", ", System.Linq.Enumerable.Select(f, kv => $"{kv.Key} {kv.Value * 100f:0.#}%"));
        }

        private static Dictionary<string, float> Get(global::Objects.DirtCanister canister, bool create)
        {
            var id = canister.ReferenceId;
            if (!Contents.TryGetValue(id, out var held) && create)
                Contents[id] = held = new Dictionary<string, float>();
            return held;
        }

        /// <summary>Contents for canisters that still exist, for the sidecar save file.</summary>
        public static Dictionary<long, Dictionary<string, float>> Snapshot()
        {
            var live = new Dictionary<long, Dictionary<string, float>>();
            foreach (var kv in Contents)
                if (Thing.Find(kv.Key) is global::Objects.DirtCanister) live[kv.Key] = new Dictionary<string, float>(kv.Value);
            return live;
        }

        /// <summary>Replace everything (null clears), used when a save is loaded.</summary>
        public static void Restore(Dictionary<long, Dictionary<string, float>> contents)
        {
            Contents.Clear();
            LegacyWeights.Clear();
            if (contents == null) return;
            foreach (var kv in contents) Contents[kv.Key] = new Dictionary<string, float>(kv.Value);
        }

        /// <summary>Version 1 sidecars held one tag per canister with no amounts; weights of 1 are rescaled to the real total on first use.</summary>
        public static void RestoreLegacyTags(Dictionary<long, string> tags)
        {
            Contents.Clear();
            LegacyWeights.Clear();
            if (tags == null) return;
            foreach (var kv in tags)
            {
                Contents[kv.Key] = new Dictionary<string, float> { { kv.Value, 1f } };
                LegacyWeights.Add(kv.Key);
            }
        }
    }

    /// <summary>Short banner messages for the player who is mining, rate-limited so repeated strikes do not spam.</summary>
    internal static class Notify
    {
        private static float _last = -100f;

        public static void Miner(long humanId, string title, string text)
        {
            if (!Settings.ShowMessages.Value) return;
            var local = Assets.Scripts.Inventory.InventoryManager.ParentHuman;
            if (local == null || local.ReferenceId != humanId) return;
            if (Time.unscaledTime - _last < 8f) return;
            _last = Time.unscaledTime;
            try { global::UI.PointOfInterestMessage.Show(title, text, 4f); }
            catch (System.Exception e) { Plugin.Debug("Banner failed: " + e.Message); }
        }
    }

    internal static class Drops
    {
        private static readonly Dictionary<long, float> StoneAccumulator = new Dictionary<long, float>();
        private static readonly Dictionary<(long tool, int item), float> HeapAccumulator = new Dictionary<(long tool, int item), float>();

        /// <summary>Accumulate Stone for this tool and drop whole items onto the belt, as a vein would.</summary>
        public static void AddStone(Tool tool, MiningContext ctx, float amount) =>
            AddDrop(tool, ctx, amount, StoneAccumulator, ContentRegistry.StoneHash, "Stone");

        /// <summary>Material from mining heap: a voxel returns the same number of items that built it.</summary>
        public static void AddHeap(Tool tool, MiningContext ctx, float amount, int itemHash)
        {
            HeapAccumulator.TryGetValue((ctx.ToolId, itemHash), out var total);
            var scratch = new Dictionary<long, float> { { ctx.ToolId, total } };
            AddDrop(tool, ctx, amount, scratch, itemHash, Spoil.Materials.TryGetValue(itemHash, out var m) ? m.Item : "Heap material");
            HeapAccumulator[(ctx.ToolId, itemHash)] = scratch[ctx.ToolId];
        }

        private static void AddDrop(Tool tool, MiningContext ctx, float amount, Dictionary<long, float> accumulator, int hash, string label)
        {
            accumulator.TryGetValue(ctx.ToolId, out var total);
            total += amount;
            int whole = Mathf.FloorToInt(total);
            accumulator[ctx.ToolId] = total - whole;
            if (whole < 1) return;
            Murk.Regolith.Content.ContentRegistry.ApplyWorldColour(); // no-op unless the world changed

            var human = Thing.Find<Human>(ctx.ParentBrainId);
            if (human == null || hash == 0) return;

            // Same drop point vanilla uses for vein ore.
            Vector3 drop = (ctx.Position - human.CenterPosition) * 0.5f + human.CenterPosition;
            var ore = Thing.Create<Ore>(hash, drop, Random.rotation, 0L);
            if (ore == null) return;
            ore.SetQuantity(Mathf.Clamp(whole, 1, ore.MaxQuantity));
            if (hash == ContentRegistry.StoneHash) StackRegions.Set(ore, ProfileStore.TagAt(ctx.Position)); // the Rock Crusher grinds it with this region's composition
            tool.OnMinedOre(ore);
            Plugin.Debug($"{label} x{whole} dropped for tool {ctx.ToolId}");
        }

        /// <summary>Surface shell (Soil) versus deeper rock, read the way vanilla's own surface check does.</summary>
        public static bool IsSurface(Vector3 worldVoxelPosition, out VoxelNodeType node)
        {
            // The octree stores node types at every level; a coarse level (32 voxels) reports Crust far deeper than the
            // fine terrain has it, which did not match the visible soil/rock change. Size 1 is the finest.
            node = VoxelTerrain.GetReadonlyNodeTypeWorldSpace(worldVoxelPosition, VoxelTerrain.GetDepth(Settings.SurfaceNodeSize.Value));
            return (node & VoxelNodeType.Crust) != 0 && !BelowLavaWorldStoneDepth(worldVoxelPosition);
        }

        /// <summary>
        /// A lava world can carry Crust almost down to the lava (Vulcan does), so there a depth decides. It is measured in the
        /// original, unmined terrain: if that is solid this far above the voxel, the voxel is that deep, whatever has been dug since.
        /// </summary>
        private static bool BelowLavaWorldStoneDepth(Vector3 worldVoxelPosition)
        {
            int depth = Settings.LavaWorldStoneDepth.Value;
            if (depth <= 0 || WorldSetting.Current?.Data?.TerrainSettings?.LavaData == null) return false;
            var above = Vector3Int.FloorToInt(worldVoxelPosition) + Vector3Int.up * depth;
            return VoxelTerrain.GetReadonlyDensityWorldSpace(above) > 127;
        }

        /// <summary>Node-type flags at each octree size, for the verbose log, so worlds can be compared against what is visible.</summary>
        public static string FlagsBySize(Vector3 worldVoxelPosition)
        {
            var parts = new List<string>();
            foreach (var size in new[] { 1, 2, 4, 8, 16, 32 })
            {
                var n = VoxelTerrain.GetReadonlyNodeTypeWorldSpace(worldVoxelPosition, VoxelTerrain.GetDepth(size));
                parts.Add($"{size}:{(int)n}");
            }
            return string.Join(" ", parts);
        }
    }
}
