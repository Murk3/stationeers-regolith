using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Mining;
using Murk.Regolith.Profiles;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Wraps OnServer.MineAsteroid (the path all voxel mining goes through, planets included) to record where
    /// and by which tool the mining happens, and to enforce strict mining.
    /// </summary>
    [HarmonyPatch(typeof(OnServer), nameof(OnServer.MineAsteroid))]
    internal static class MineAsteroidPatch
    {
        private static bool Prefix(long parentBrainNetId, Vector3 worldVoxelPosition, float amount, long toolId)
        {
            MiningContext.Clear();
            MiningContext.LastPosition = worldVoxelPosition;
            if (!Settings.StoneFromMining.Value && !Settings.StrictMining.Value) return true;

            var tool = Assets.Scripts.Objects.Thing.Find<Tool>(toolId);

            if (Settings.StrictMining.Value && tool != null && tool.FindAvailableDirtCanister() == null)
            {
                Plugin.Debug("Strict mining: no canister with room, mining blocked.");
                Notify.Miner(parentBrainNetId, Loc.T("RegolithMiningBlockedTitle", "Mining blocked"), Loc.T("RegolithMiningBlockedText", "Dirt Canister or Soil Can with room required (strict mining)"));
                return false;
            }

            MiningContext.Active = new MiningContext
            {
                ParentBrainId = parentBrainNetId,
                ToolId = toolId,
                Position = worldVoxelPosition,
                Surface = Drops.IsSurface(worldVoxelPosition, out var node),
            };
            // Raw flags (Crust 1, Dirt 2, Macro 4, Bedrock 8) so worlds can be compared for a better soil test.
            Plugin.Debug($"Mining at {worldVoxelPosition} amount {amount:0.###} surface={MiningContext.Active.Surface} nodeType={node} ({(int)node}) bySize[{Drops.FlagsBySize(worldVoxelPosition)}] world={WorldManager.CurrentWorldId}");
            return true;
        }

        [HarmonyFinalizer]
        private static void Finalizer() => MiningContext.Clear();
    }

    /// <summary>
    /// Vanilla puts every mined voxel's density into a Dirt Canister. Here, deep layers send most of it to Stone
    /// and the canister only takes Soil from one world region at a time.
    /// </summary>
    [HarmonyPatch(typeof(Tool), nameof(Tool.OnMinedVoxel))]
    internal static class OnMinedVoxelPatch
    {
        private static float _lastDump = -100f;

        /// <summary>
        /// Why was no canister found? Lists what the tool's owner carries: each top-level slot, and for any Mining Belt or
        /// Backpack its own slots with occupant and canister state. Rate-limited to once every 10 seconds.
        /// </summary>
        private static void DumpSlots(Tool tool)
        {
            if (Time.unscaledTime - _lastDump < 10f) return;
            _lastDump = Time.unscaledTime;
            try
            {
                var root = tool.RootParent;
                Plugin.Debug($"  slot dump: tool {tool.PrefabName} root {root?.PrefabName} parentSlot {tool.ParentSlot?.Type}");
                if (root == null) return;
                foreach (var slot in root.Slots)
                {
                    var occ = slot.Occupant;
                    Plugin.Debug($"  slot {slot.Type}: {(occ == null ? "empty" : occ.PrefabName)}");
                    if (occ is Assets.Scripts.Objects.MiningBelt belt)
                    {
                        Plugin.Debug($"    belt SlotType {belt.SlotType} equippedInMatchingSlot={belt.SlotType == slot.Type}");
                        foreach (var s in belt.Slots)
                        {
                            var o = s.Occupant;
                            var state = (o as global::Objects.DirtCanister)?.DirtCanisterState.ToString();
                            var amount = (o as global::Objects.DirtCanister)?.CurrentCollectedDirt;
                            Plugin.Debug($"    belt slot {s.Type}: {(o == null ? "empty" : o.PrefabName)}{(state != null ? $" state={state} dirt={amount}" : "")}");
                        }
                    }
                }
            }
            catch (System.Exception e)
            {
                Plugin.Debug("slot dump failed: " + e.Message);
            }
        }

        private static bool Prefix(Tool __instance, ref float density)
        {
            var ctx = MiningContext.Active;
            if (ctx == null || !Settings.StoneFromMining.Value || __instance.ReferenceId != ctx.ToolId) return true;

            // The mined amount comes from the client. A voxel holds at most 1 of density, so one hit can never yield more than that: without the cap a modified client could make stone out of nothing.
            if (float.IsNaN(density) || density < 0f) density = 0f;
            density = Mathf.Min(density, 1f);

            if (Spoil.TryGet(ctx.Position, out var heapItem))
            {
                // Heap built from loose material: it gives that material back and nothing else.
                Drops.AddHeap(__instance, ctx, density * Spoil.ItemsPerVoxel, heapItem);
                density = 0f;
                return false;
            }

            float soil = density;
            float share = ctx.Surface ? Settings.SurfaceStonePercent.Value / 100f : Yields.DeepStoneFraction;
            if (share > 0f)
            {
                float stone = density * share;
                soil = density - stone;
                Drops.AddStone(__instance, ctx, stone);
            }

            if (soil > 0f && __instance.ParentSlot != null)
            {
                var canister = __instance.FindAvailableDirtCanister();
                if (canister == null)
                {
                    Plugin.Debug($"Soil {soil:0.###} has no canister with room (none on a Mining Belt/Backpack slot, or full); vanilla discards it.");
                    DumpSlots(__instance);
                }
                else
                {
                    // Soil from any region is accepted; the canister keeps the amount from each so its composition is the blend.
                    var tag = ProfileStore.TagAt(ctx.Position);
                    CanisterContents.AddSoil(canister, tag, soil);
                    Plugin.Debug($"Soil {soil:0.###} from '{tag}' to canister; it now holds: {CanisterContents.Describe(canister)}");
                }
            }

            density = soil;
            return soil > 0f;
        }
    }
}
