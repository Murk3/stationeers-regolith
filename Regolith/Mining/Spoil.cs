using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Content;
using Murk.Regolith.Patches;
using TerrainSystem;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Heap voxels: terrain built from loose material (tailings, sand, gravel, limestone, pozzolan, quicklime), by the Spoil
    /// Tip or by loose items settling. Each voxel remembers its material, so mining it returns exactly that material, at
    /// the rate it was built from, and nothing else. Each material also gets its own terrain tint (see HeapTint).
    /// </summary>
    internal static class Spoil
    {
        /// <summary>Items that fill one voxel (1 cubic metre). Material goes in as terrain density, so fewer items make a smaller mound.</summary>
        public static float ItemsPerVoxel { get; set; } = 40f;

        /// <summary>Seconds a loose item must lie still before it settles into the terrain.</summary>
        public static float SettleSeconds { get; set; } = 30f;

        public class Material
        {
            public string Key;       // name used in yields.json
            public string Item;      // item prefab name
            public int Hash;
            public float Hue;        // terrain tint hue, 0..1
            public float Strength;   // terrain tint strength, 0 = no tint (plain dark rock)
        }

        /// <summary>The materials that can become heap, by item hash. Tints are first guesses, tunable in yields.json.</summary>
        public static readonly Dictionary<int, Material> Materials = Build(
            ("tailings", ContentRegistry.TailingsName, 0.00f, 0.00f),
            ("gravel", ContentRegistry.GravelName, 0.62f, 0.15f),
            ("sand", ContentRegistry.SandName, 0.11f, 1.00f),
            ("limestone", ContentRegistry.LimestoneName, 0.14f, 0.70f),
            ("pozzolan", ContentRegistry.PozzolanName, 0.08f, 0.30f),
            ("quicklime", ContentRegistry.QuicklimeName, 0.50f, 0.15f));

        private static Dictionary<int, Material> Build(params (string key, string item, float hue, float strength)[] rows) =>
            rows.ToDictionary(r => Animator.StringToHash(r.item),
                r => new Material { Key = r.key, Item = r.item, Hash = Animator.StringToHash(r.item), Hue = r.hue, Strength = r.strength });

        public static void SetTint(string key, float hue, float strength)
        {
            foreach (var m in Materials.Values.Where(m => m.Key == key)) { m.Hue = hue; m.Strength = strength; }
        }

        private static readonly Dictionary<Vector3Int, int> Voxels = new Dictionary<Vector3Int, int>();

        public static void Mark(Vector3Int voxel, int itemHash)
        {
            lock (Voxels) Voxels[voxel] = itemHash;
            if (Materials.TryGetValue(itemHash, out var m) && m.Strength > 0f) HeapTint.Set(voxel, m.Hue, m.Strength);
            else HeapTint.Remove(voxel);
        }

        /// <summary>The material recorded for this voxel, without checking or cleaning up.</summary>
        public static bool TryGetRaw(Vector3Int voxel, out int itemHash)
        {
            lock (Voxels) return Voxels.TryGetValue(voxel, out itemHash);
        }

        /// <summary>The material of this voxel if it was built from loose material and still has terrain in it.</summary>
        public static bool TryGet(Vector3 worldVoxelPosition, out int itemHash)
        {
            var v = Vector3Int.FloorToInt(worldVoxelPosition);
            lock (Voxels)
            {
                if (!Voxels.TryGetValue(v, out itemHash)) return false;
                if (VoxelTerrain.GetDensityWorldSpace(v) < 0.02f)
                {
                    Voxels.Remove(v); // mined out
                    HeapTint.Remove(v);
                    return false;
                }
                return true;
            }
        }

        /// <summary>x, y, z, item hash for every heap voxel.</summary>
        public static int[] Snapshot()
        {
            lock (Voxels) return Voxels.SelectMany(kv => new[] { kv.Key.x, kv.Key.y, kv.Key.z, kv.Value }).ToArray();
        }

        public static void Restore(int[] flat)
        {
            lock (Voxels)
            {
                Voxels.Clear();
                if (flat == null) return;
                for (int i = 0; i + 3 < flat.Length; i += 4)
                {
                    var v = new Vector3Int(flat[i], flat[i + 1], flat[i + 2]);
                    Voxels[v] = flat[i + 3];
                    if (Materials.TryGetValue(flat[i + 3], out var m) && m.Strength > 0f) HeapTint.Set(v, m.Hue, m.Strength);
                }
            }
        }
    }

    /// <summary>
    /// Loose heap material that lies still for a while sinks into the terrain, a voxel for every Spoil.ItemsPerVoxel items,
    /// wherever it was left: on bare ground, or on a floor, frame or machine, in which case the heap builds up from the
    /// ground beneath until it reaches the stack. Anything left over (fewer than a voxel's worth) stays as a smaller stack,
    /// so nothing is lost or invented.
    /// </summary>
    internal static class Settling
    {
        private class Resting { public Vector3 Position; public float Since; }

        private static readonly Dictionary<long, Resting> Seen = new Dictionary<long, Resting>();
        private static float _nextScan;
        private const float ScanInterval = 3f;
        private static readonly Dictionary<long, float> LastReport = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> RetryAt = new Dictionary<long, float>(); // a stack that could not settle is not retried for a while
        private const float RetryDelay = 120f; // a stack with no ground beneath it (on a floor high above the terrain) will not settle by waiting
        private static float _nextSummary;
        private const int MaxPerScan = 3;

        public static void Tick()
        {
            SpoilTip.RunLater();
            if (!Settings.SettleTailings.Value || !GameManager.RunSimulation || Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanInterval;

            Breadcrumb.Mark("Settling scan");
            var alive = new HashSet<long>();
            int settledThisScan = 0, reallySettled = 0, tracked = 0, moving = 0, waiting = 0, retrying = 0, failed = 0;
            foreach (var thing in OcclusionManager.AllThings.ToList())
            {
                if (thing == null || !Spoil.Materials.ContainsKey(thing.PrefabHash) || !(thing is Stackable stack)) continue;
                if (stack.ParentSlot != null || stack.IsBeingDestroyed || stack.RootParent != stack) continue; // free in the world only
                alive.Add(stack.ReferenceId);
                tracked++;

                var pos = stack.Position;
                if (!Seen.TryGetValue(stack.ReferenceId, out var r) || Vector3.Distance(r.Position, pos) > 0.15f)
                {
                    Seen[stack.ReferenceId] = new Resting { Position = pos, Since = Time.unscaledTime };
                    moving++;
                    continue;
                }
                float resting = Time.unscaledTime - r.Since;
                if (resting < Spoil.SettleSeconds) { waiting++; continue; }
                if (RetryAt.TryGetValue(stack.ReferenceId, out var retryAt) && Time.unscaledTime < retryAt) { retrying++; continue; }
                if (!CanSettle(pos, stack, out var why))
                {
                    Plugin.Debug($"Settling: {stack.PrefabName} x{stack.Quantity} resting {resting:0}s but not settling: {why}.");
                    RetryAt[stack.ReferenceId] = Time.unscaledTime + RetryDelay;
                    continue;
                }
                if (settledThisScan >= MaxPerScan) continue; // the rest wait for the next scan
                settledThisScan++;
                if (Settle(stack)) { reallySettled++; Seen.Remove(stack.ReferenceId); RetryAt.Remove(stack.ReferenceId); }
                else { failed++; RetryAt[stack.ReferenceId] = Time.unscaledTime + RetryDelay; }
            }
            foreach (var id in Seen.Keys.Where(id => !alive.Contains(id)).ToList()) { Seen.Remove(id); RetryAt.Remove(id); }

            // One summary line a minute while there is anything to report.
            if (tracked > 0 && Time.unscaledTime >= _nextSummary && Settings.VerboseMachineLogging.Value)
            {
                _nextSummary = Time.unscaledTime + 60f;
                Plugin.Debug($"Settling: {tracked} loose heap stacks: {moving} still moving, {waiting} resting under {Spoil.SettleSeconds:0} s, {retrying} waiting to retry, {failed} could not settle this scan, {reallySettled} settled.");
            }
        }

        private static bool CanSettle(Vector3 pos, Thing self, out string why)
        {
            if (Settings.SettleOnStructures.Value) { why = null; return true; }

            // Bare terrain only: surface voxels are often part-full, so look two voxels down and accept over half density.
            float d1 = VoxelTerrain.GetDensityWorldSpace(Vector3Int.RoundToInt(pos + Vector3.down * 0.4f));
            float d2 = VoxelTerrain.GetDensityWorldSpace(Vector3Int.RoundToInt(pos + Vector3.down * 1.0f));
            if (d1 < 0.5f && d2 < 0.5f) { why = $"no terrain under it (density {d1:0.00} / {d2:0.00})"; return false; }
            foreach (var hit in Physics.RaycastAll(pos + Vector3.up * 0.2f, Vector3.down, 0.9f))
            {
                var other = hit.collider.GetComponentInParent<Thing>();
                if (other == null || other == self) continue; // the ray starts inside the item's own collider
                why = $"resting on {other.PrefabName}";
                return false;
            }
            why = null;
            return true;
        }

        /// <summary>The top of the structure the stack rests on, if it rests on one (not on bare terrain).</summary>
        private static Vector3? SurfaceUnder(Stackable stack)
        {
            Vector3? best = null;
            float bestDist = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(stack.Position + Vector3.up * 0.3f, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                var other = hit.collider.GetComponentInParent<Thing>();
                if (other == null || other == stack || other is DynamicThing) continue;
                if (hit.collider.GetComponentInParent<Assets.Scripts.Objects.Structure>() == null) continue;
                if (hit.distance < bestDist) { bestDist = hit.distance; best = hit.point; }
            }
            return best;
        }

        private static bool Settle(Stackable stack)
        {
            // Any amount settles: material goes in as terrain density, so a handful makes a small mound.
            var discharge = Vector3Int.RoundToInt(stack.Position) + Vector3Int.up;
            int quantity = (int)stack.Quantity;
            int? floorY = null;
            // Resting on a structure (a frame, floor or machine): find the surface under the stack and build the heap on it.
            var support = SurfaceUnder(stack);
            if (support.HasValue)
            {
                int surface = Mathf.CeilToInt(support.Value.y - 0.25f);  // first cell centre at or above the surface
                discharge = new Vector3Int(Mathf.RoundToInt(stack.Position.x), surface, Mathf.RoundToInt(stack.Position.z));
                floorY = surface - 1;
                Plugin.Debug($"Settling: {stack.PrefabName} rests on a structure at height {support.Value.y:0.00}; heap starts at {discharge}.");
            }
            int placed = SpoilTip.Deposit(discharge, stack.PrefabHash, quantity, out bool blocked, liftIfBlocked: floorY == null, floorY: floorY);
            if (placed <= 0)
            {
                if (!LastReport.TryGetValue(stack.ReferenceId, out var told) || Time.unscaledTime - told > 60f)
                {
                    LastReport[stack.ReferenceId] = Time.unscaledTime;
                    Plugin.Debug($"{stack.PrefabName} x{quantity} at {stack.Position} cannot settle yet: {(blocked ? "no spot to build a heap (nothing solid beneath within reach, or no free cell above)" : "a player is too close")}.");
                }
                return false;
            }

            int left = quantity - placed;
            Plugin.Debug($"{stack.PrefabName} x{quantity} settled into the ground; {left} left over.");
            if (left <= 0) OnServer.Destroy(stack);
            else stack.SetQuantity(left);
            return left <= 0;
        }
    }
}
