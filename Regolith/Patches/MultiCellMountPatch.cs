using System;
using System.Text.RegularExpressions;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Face-mount placement (an RTG on a foundation, say) works out the faces to snap to from the supporting structure's own position, which is its first cell. On a
    /// multi-cell foundation every other cell then offers the origin cell's faces, so the cursor turns sideways and will not mount. For the length of the placement
    /// update, move the aimed foundation's transform to the centre of the cell being aimed at, so the game's maths sees the right cell, then put it back.
    /// </summary>
    [HarmonyPatch(typeof(InventoryManager), "PlacementMode")]
    internal static class MultiCellMountPatch
    {
        private static readonly Regex Size = new Regex(@"(?:Foundation|Road(?:Left|Right)?)(\d+)x(\d+)$", RegexOptions.Compiled);

        private struct Moved { public Transform T; public Vector3 Original; }

        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(out Moved __state)
        {
            __state = default;
            try
            {
                var cursor = InventoryManager.ConstructionCursor;
                if (cursor == null || !(CursorManager.CursorThing is Structure target) || target.PrefabName == null) return;
                if (RoadSnap.IsRoad(cursor)) return; // a road ghost never face-mounts, and RoadSnap needs the aimed road where it really is
                if (!target.PrefabName.StartsWith("StructureRegolith")) return;
                // a cast 2x2 wall extends +x and +y from its first face; a foundation or road extends +x and +z
                bool wall = WallFaces.IsLarge(target) && (target.PrefabName.Contains("Concrete") || target.PrefabName.Contains("Marscrete"));
                var m = Size.Match(target.PrefabName);
                if (!wall && !m.Success) return;
                int across = wall ? 2 : int.Parse(m.Groups[1].Value), along = wall ? 2 : int.Parse(m.Groups[2].Value);
                if (across * along <= 1) return;

                // the point the game aims at, found the same way it does
                var aim = InputHelpers.GetCameraForwardGrid((cursor.GridSize > 0.5f) ? 0.3f : 0.6f, cursor.GetCursorOffset, out _);
                var t = target.transform;
                var local = Quaternion.Inverse(t.rotation) * (aim - t.position);   // 2 m per cell from the origin cell
                int ix = Mathf.Clamp(Mathf.RoundToInt(local.x / 2f), 0, across - 1);
                int iz = Mathf.Clamp(Mathf.RoundToInt((wall ? local.y : local.z) / 2f), 0, along - 1);
                if (ix == 0 && iz == 0) return;

                __state = new Moved { T = t, Original = t.position };
                t.position = t.position + t.rotation * (wall ? new Vector3(ix * 2f, iz * 2f, 0f) : new Vector3(ix * 2f, 0f, iz * 2f));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Multi-cell mount prefix failed: " + e.Message);
            }
        }

        [HarmonyFinalizer]
        [HarmonyPriority(Priority.Last)]
        private static void Finalizer(Moved __state)
        {
            if (__state.T != null) __state.T.position = __state.Original;
        }
    }
}
