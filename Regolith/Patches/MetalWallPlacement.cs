using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game checks only the first face of a wall when it is placed, then destroys a wall whose face turns out to be taken (and its materials with it).
    /// A 2x2 covers four faces, so: a 2x2 may not go where any of them is taken, and nothing may be placed on a face a 2x2 already holds.
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CanConstruct))]
    internal static class MetalWallPlacementPatch
    {
        private static readonly FieldInfo Faces = AccessTools.Field(typeof(Structure), "blockingGrids");

        private static void Postfix(Structure __instance, ref CanConstructInfo __result)
        {
            if (!__result.CanConstruct || __instance.StructureCollisionType != CollisionType.BlockFace || Faces == null) return;
            var controller = GridController.World;
            if (controller == null) return;
            bool large = MetalWalls.LargeHashes.Contains(__instance.PrefabHash);
            var offsets = Faces.GetValue(__instance) as Vector3[];
            if (offsets == null || offsets.Length == 0) offsets = new[] { Vector3.zero };
            var rotation = __instance.ThingTransformRotation;
            var position = __instance.ThingTransformPosition;
            var centre = __instance.CenterPosition;
            foreach (var offset in offsets)
            {
                var face = new Grid3(rotation * offset + position);
                var cell = controller.GetCell(new WorldGrid(face.GridCenter(centre)).Value);
                if (cell == null) continue;
                var local = face - cell.Grid;
                if (!cell.Lookup.IsValid(local)) continue;
                var there = cell.Lookup[local];
                if (there == null || there == __instance || there.IsBeingDestroyed) continue;
                if (!large && !MetalWalls.LargeHashes.Contains(there.PrefabHash)) continue; // the game's own business
                __result = CanConstructInfo.InvalidPlacement(GameStrings.FaceBlockedByStructure.AsString(there.DisplayName));
                return;
            }
        }
    }
}
