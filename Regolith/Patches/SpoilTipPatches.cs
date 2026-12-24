using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Spoil Tip, placeholder body: a copy of the vanilla Chute Outlet (chute in, data). Loose material fed to it (tailings,
    /// sand, gravel, limestone, pozzolan, quicklime) builds real terrain. Material goes in as terrain density, so any amount
    /// counts: Spoil.ItemsPerVoxel items fill one voxel, fewer make a smaller mound. The heap shows its own tint and returns
    /// exactly that material when mined. Anything else is left in the chute.
    ///
    /// Heap rule: material falls from the discharge point until it rests on something solid, then rolls sideways into any
    /// lower gap, taking the sides in turn so the heap grows as a cone (cell-by-cell, so about 45 degrees, a little steeper
    /// than real spoil; steepness is a later tuning step). A cell fills up before the next one is started.
    ///
    /// Tripping: when the heap reaches the discharge point the tip locks itself with the machine's own Lock state and
    /// stops. It resumes only when a player unlocks it, so it never starts dumping again under someone who is digging
    /// the heap away.
    /// </summary>
    internal static class SpoilTip
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.SpoilTipName);

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>Items the tip takes from the chute per server tick at most, so a full stack does not appear all at once.</summary>
        public const int ItemsPerTick = 20;

        /// <summary>No material is placed within this distance of the local player, so terrain never grows into them.</summary>
        public const float PlayerClearance = 1.6f;

        /// <summary>A voxel at or above this density counts as solid (the Terrain Manipulator uses the same limit).</summary>
        public const float Solid = 200f / 255f;

        /// <summary>Below this a cell counts as empty.</summary>
        private const float Empty = 0.03f;

        private static readonly Vector3Int[] Sides =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(0, 0, 1), new Vector3Int(-1, 0, 0), new Vector3Int(0, 0, -1),
        };

        private static int _turn;

        /// <summary>Density at a world cell. At or under bedrock counts as solid and is never read: the octree there is not safe to query.</summary>
        // Settling (not the Spoil Tip) treats structures as solid: a frame, floor or machine carries the heap, which is built on it
        // instead of falling through to whatever terrain is far below. The Spoil Tip's heap must not see its own chute and frame.
        private static bool _structures;
        private static readonly Dictionary<Vector3Int, bool> StructureCache = new Dictionary<Vector3Int, bool>();
        private static readonly Collider[] StructureHits = new Collider[16];

        private static bool HasStructure(Vector3Int p)
        {
            return false; // replaced by the virtual floor (see InFloor); the cell-collider test treated a whole large-grid cell as solid
            if (!_structures) return false;
            if (StructureCache.TryGetValue(p, out var known)) return known;
            bool found = false;
            int n = Physics.OverlapBoxNonAlloc(new Vector3(p.x, p.y, p.z), new Vector3(0.45f, 0.45f, 0.45f), StructureHits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && !found; i++)
            {
                var c = StructureHits[i];
                if (c != null && c.GetComponentInParent<Structure>() != null) found = true;
            }
            StructureCache[p] = found;
            return found;
        }

        // Settling on a structure: the item rests at a known height, so a flat virtual floor is laid there (a few cells wide) and the
        // heap piles on it. Where it is nothing to do with terrain: the floor stands in for the frame or machine under the heap.
        private static int _floorY = int.MinValue;
        private static Vector3Int _floorCentre;
        private const int FloorRadius = 5;

        private static bool InFloor(Vector3Int p) =>
            _floorY != int.MinValue && p.y <= _floorY && p.y >= _floorY - 1 &&
            Mathf.Abs(p.x - _floorCentre.x) <= FloorRadius && Mathf.Abs(p.z - _floorCentre.z) <= FloorRadius;

        private static float Density(Vector3Int p)
        {
            if (LodManager.IsAtOrUnderBedrock(new Vector3(p.x, p.y, p.z))) return 1f;
            return VoxelTerrain.GetDensityWorldSpace(p);
        }

        /// <summary>
        /// A cell the falling material cannot pass: solid, or part-filled with a different material (mixing two materials in one
        /// voxel would make "mining it returns exactly what built it" untrue). Part-filled natural terrain, such as the soft edge
        /// of a surface, does not block: material passes through it and comes to rest on the clean cell above.
        /// </summary>
        private static bool Blocking(Vector3Int p, int hash)
        {
            float d = Density(p);
            if (d > Solid || InFloor(p)) return true;
            return d > Empty && Spoil.TryGetRaw(p, out var other) && other != hash;
        }

        /// <summary>A cell material can be added to: empty air, or part-filled with the same material.</summary>
        private static bool Clean(Vector3Int p, int hash)
        {
            if (InFloor(p)) return false;
            float d = Density(p);
            if (d <= Empty) return true;
            return Spoil.TryGetRaw(p, out var other) && other == hash && d <= Solid;
        }

        /// <summary>Where the next material of the heap goes, or null when the discharge point is blocked or there is nothing to rest on.</summary>
        public static Vector3Int? NextSpot(Vector3Int discharge, int hash, bool liftIfBlocked = false)
        {
            // A loose item rests on the surface, so its own cell (or the one above) is often inside the terrain or an earlier heap.
            // Settling starts from the first free cell above it; the Spoil Tip must not, since a heap reaching its outlet is the stop signal.
            if (liftIfBlocked)
                for (int lift = 0; lift < 6 && Blocking(discharge, hash); lift++) discharge += Vector3Int.up;
            if (Blocking(discharge, hash)) return null;
            var p = discharge;
            for (int guard = 0; guard < 40; guard++)
            {
                var below = p + Vector3Int.down;
                if (!Blocking(below, hash))
                {
                    p = below;
                    continue;
                }

                // resting on something solid: roll into a lower gap if there is one
                bool moved = false;
                for (int i = 0; i < Sides.Length; i++)
                {
                    var side = p + Sides[(_turn + i) % Sides.Length];
                    if (!Blocking(side, hash) && !Blocking(side + Vector3Int.down, hash))
                    {
                        p = side;
                        _turn = (_turn + i + 1) % Sides.Length;
                        moved = true;
                        break;
                    }
                }
                if (!moved) break;
            }

            // The cell it came to rest in may hold soft natural terrain; use the clean cell above instead.
            for (int up = 0; up < 3 && !Clean(p, hash); up++) p += Vector3Int.up;
            if (!Clean(p, hash) || (Density(p + Vector3Int.down) <= Empty && !InFloor(p + Vector3Int.down))) return null; // blocked, or nothing to rest on within reach
            return p;
        }

        public static bool NearPlayer(Vector3Int voxel)
        {
            var centre = new Vector3(voxel.x + 0.5f, voxel.y + 0.5f, voxel.z + 0.5f);
            return Vector3.Distance(centre, InventoryManager.ParentPosition) < PlayerClearance;
        }

        /// <summary>
        /// Deposit up to <paramref name="items"/> of a material at the heap that grows from <paramref name="discharge"/>.
        /// Returns how many items were actually placed; stops early when the heap is blocked or a player is too close.
        /// Terrain meshes are rebuilt once at the end, not per cell.
        /// </summary>
        /// <summary>How far sideways a heap may spread from the point it is dropped at; anything further is not part of that heap.</summary>
        public const int MaxSpread = 10;

        public static int Deposit(Vector3Int discharge, int hash, int items, out bool blocked, bool liftIfBlocked = false, int? floorY = null)
        {
            Breadcrumb.Mark($"Deposit {items} of {hash} at {discharge}");
            _structures = false;
            StructureCache.Clear();
            _floorY = floorY ?? int.MinValue; // settling on a structure: a virtual floor at the height the item rests at
            _floorCentre = discharge;
            blocked = false;
            float remaining = items;
            var touched = new List<Vector3Int>();
            for (int guard = 0; guard < 80 && remaining >= 0.5f; guard++)
            {
                var spot = NextSpot(discharge, hash, liftIfBlocked);
                if (spot == null) { blocked = true; break; }
                // A heap grows down and out from where material is dropped. A spot above the drop point (beyond the lift allowed for
                // items resting in terrain) or far to the side means the search went wrong: stop, as if the heap were full.
                int maxUp = liftIfBlocked ? 7 : 0;
                if (spot.Value.y > discharge.y + maxUp || Mathf.Abs(spot.Value.x - discharge.x) > MaxSpread || Mathf.Abs(spot.Value.z - discharge.z) > MaxSpread)
                {
                    Plugin.Debug($"Heap spot {spot.Value} rejected: drop point {discharge}.");
                    blocked = true;
                    break;
                }
                if (NearPlayer(spot.Value)) break; // wait for the player to step back

                float existing = Spoil.TryGetRaw(spot.Value, out _) ? Density(spot.Value) : 0f;
                if (existing < Empty) existing = 0f;
                float room = (1f - existing) * Spoil.ItemsPerVoxel;
                float add = Mathf.Min(remaining, room);
                Put(spot.Value, hash, existing + add / Spoil.ItemsPerVoxel);
                remaining -= add;
                touched.Add(spot.Value);
            }
            _structures = false;
            _floorY = int.MinValue;
            StructureCache.Clear();
            Finish(touched);
            return Mathf.RoundToInt(items - remaining);
        }

        /// <summary>Set one cell's density to the given amount of a material, tinted, and remember it.</summary>
        private static void Put(Vector3Int voxel, int itemHash, float density)
        {
            Spoil.Mark(voxel, itemHash); // sets the tint first, so the mesh built for the cell already has it
            VoxelTerrain.SetDensityWorldSpace(new Vector3(voxel.x, voxel.y, voxel.z), Mathf.Clamp01(density), RoomChangeSource.VoxelAdd, false, true, VoxelNodeType.Dirt);
        }

        private static readonly Collider[] Overlaps = new Collider[128];
        private static readonly List<(Vector3Int min, Vector3Int max, float due)> Later = new List<(Vector3Int, Vector3Int, float)>();

        /// <summary>Run the delayed item checks that are due. Called every frame.</summary>
        public static void RunLater()
        {
            if (Later.Count == 0) return;
            for (int i = Later.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < Later[i].due) continue;
                RaiseItems(Later[i].min, Later[i].max);
                Later.RemoveAt(i);
            }
        }

        /// <summary>
        /// After a batch: rebuild the terrain meshes of the affected area once (the way the game's own explosions do, because many
        /// separate rebuilds can leave gaps), then put any loose item that the new surface would swallow on top of it. Terrain that
        /// grows into an item makes the physics engine push it out at up to 10 m/s, which is what flings things across a base.
        /// The density field changes at once but the collider mesh lags, so items are placed on the NEW surface before it arrives.
        /// </summary>
        private static void Finish(IList<Vector3Int> voxels)
        {
            if (voxels.Count == 0) return;
            var min = voxels[0];
            var max = voxels[0];
            foreach (var v in voxels) { min = Vector3Int.Min(min, v); max = Vector3Int.Max(max, v); }

            RaiseItems(min, max);
            // The collider mesh arrives a moment later; check the area again after it has, for items that settled back in.
            Later.Add((min, max, Time.unscaledTime + 1.5f));
            Later.Add((min, max, Time.unscaledTime + 4f));
            LodManager.Instance.DirtyLodsBounds(new Vector3(min.x - 2, min.y - 2, min.z - 2), new Vector3(max.x + 2, max.y + 2, max.z + 2));
        }

        private static void RaiseItems(Vector3Int min, Vector3Int max)
        {
            Breadcrumb.Mark($"RaiseItems {min}..{max}");
            var centre = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f + 1f, (min.z + max.z) * 0.5f);
            var half = new Vector3((max.x - min.x) * 0.5f + 2.5f, (max.y - min.y) * 0.5f + 4f, (max.z - min.z) * 0.5f + 2.5f);
            int count = Physics.OverlapBoxNonAlloc(centre, half, Overlaps);
            var done = new HashSet<DynamicThing>();
            for (int i = 0; i < count; i++)
            {
                var thing = Overlaps[i] != null ? Overlaps[i].GetComponentInParent<DynamicThing>() : null;
                if (thing == null || thing is Assets.Scripts.Objects.Entities.Human || !done.Add(thing)) continue;
                var body = thing.RigidBody;
                if (body == null || body.isKinematic) continue;

                // Highest solid cell in this item's column, searching down from above it.
                var pos = body.position;
                int x = Mathf.RoundToInt(pos.x), z = Mathf.RoundToInt(pos.z);
                int top = Mathf.CeilToInt(pos.y) + 4;
                for (int y = top; y >= Mathf.FloorToInt(pos.y) - 3; y--)
                {
                    if (Density(new Vector3Int(x, y, z)) > 0.5f)
                    {
                        float surface = y + 0.5f;
                        if (surface + 0.3f > pos.y) // the surface now reaches the item
                        {
                            body.position = new Vector3(pos.x, surface + 0.5f, pos.z);
                            body.velocity = Vector3.zero;
                            body.angularVelocity = Vector3.zero;
                        }
                        break;
                    }
                }
            }
        }

        public class State
        {
            [JsonProperty("tripped")] public bool Tripped;   // heap reached the discharge point; waits for an unlock
            [JsonIgnore] public float AutoResetAt;           // fallback when the body has no Lock state to use
        }

        /// <summary>
        /// Where the material leaves the tip, in the world: the middle of its two flap doors (Open1 and Open2), which face wherever the tip faces. The game hangs
        /// the tip by a fixed 90 degree turn and a player can turn it further, so the model's own axes say nothing about where the outlet is; the root position
        /// alone is only right while the flaps happen to face straight down. Falls back to the root position if the flaps cannot be found.
        /// </summary>
        public static Vector3 DischargePoint(Thing tip)
        {
            try
            {
                var flaps = tip.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Open1" || r.name == "Open2").ToList();
                if (flaps.Count > 0)
                {
                    var c = Vector3.zero;
                    foreach (var f in flaps) c += f.bounds.center;
                    return c / flaps.Count;
                }
            }
            catch { /* fall through */ }
            return tip.Position;
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static State For(Thing t)
        {
            lock (States)   // the logic tick reads through here while the main thread adds tips
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot() { lock (States) return new Dictionary<long, State>(States); }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }
    }

    [HarmonyPatch(typeof(ChuteOutlet), "OnServerExportTick")]
    internal static class SpoilTipTickPatch
    {
        private static bool Prefix(ChuteOutlet __instance)
        {
            if (!SpoilTip.Is(__instance)) return true;
            if (!GameManager.RunSimulation || !__instance.IsStructureCompleted) return false;

            var state = SpoilTip.For(__instance);
            if (state.Tripped)
            {
                // A player unlocking the tip is the reset. If the body has no Lock state, reset after a delay instead.
                if (!__instance.IsLocked && (!__instance.HasLockState || Time.unscaledTime >= state.AutoResetAt))
                {
                    state.Tripped = false;
                    Plugin.Log.LogInfo($"[Regolith] Spoil Tip {__instance.ReferenceId} reset.");
                }
                else return false;
            }

            var chute = __instance.ImportChute;
            var item = chute != null ? chute.TransportSlot.Occupant : null;
            if (item == null || !Spoil.Materials.ContainsKey(item.PrefabHash)) { SetDoors(__instance, false); return false; }

            float quantity = item is Stackable stack ? stack.Quantity : 1f;
            int take = Mathf.Min((int)quantity, SpoilTip.ItemsPerTick);
            if (take < 1) return false;

            var origin = SpoilTip.DischargePoint(__instance);
            var discharge = new Vector3Int(Mathf.FloorToInt(origin.x), Mathf.FloorToInt(origin.y), Mathf.FloorToInt(origin.z));
            int placed = SpoilTip.Deposit(discharge, item.PrefabHash, take, out bool blocked);

            if (placed > 0)
            {
                if (placed >= quantity || !(item is Stackable s)) OnServer.Destroy(item);
                else s.SetQuantity((int)(quantity - placed));
                Plugin.Debug($"Spoil Tip {__instance.ReferenceId} at {discharge}: placed {placed} {item.PrefabName}.");
                SetDoors(__instance, true);
            }
            if (blocked) Trip(__instance, state);
            return false;
        }

        /// <summary>The tip places its material itself, so the game's own export step (which opens the flap doors) never runs: open them while it is tipping and close them when the chute is empty. Visual only.</summary>
        private static void SetDoors(ChuteOutlet tip, bool open)
        {
            try
            {
                var doors = tip.InteractExport;
                if (doors != null && doors.State != (open ? 1 : 0)) OnServer.Interact(doors, open ? 1 : 0);
            }
            catch { /* a body without an export interactable keeps its doors as they are */ }
        }

        private static void Trip(ChuteOutlet tip, SpoilTip.State state)
        {
            state.Tripped = true;
            state.AutoResetAt = Time.unscaledTime + 120f;
            try { tip.IsLocked = true; } catch { /* no lock on this body: the timer resets it */ }
            Plugin.Log.LogInfo($"[Regolith] Spoil Tip {tip.ReferenceId} tripped: the heap has reached the outlet. {(tip.IsLocked ? "Unlock it to resume." : "No Lock state on this body; it resets in 2 minutes.")}");
        }
    }

    /// <summary>Say why it has stopped on the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class SpoilTipTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!SpoilTip.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = SpoilTip.For(__instance);
            string status = s.Tripped
                ? Loc.T("RegolithSpoilTipTripped", "TRIPPED: heap at the outlet")
                : Loc.T("RegolithSpoilTipItemsPerVoxel", "{0:0} items fill one voxel", Spoil.ItemsPerVoxel);
            __result.State = string.IsNullOrEmpty(__result.State) ? status : __result.State + "\n" + status;
        }
    }
}
