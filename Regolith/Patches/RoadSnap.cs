using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Road end snapping. The game puts a ghost where the aim lands, so aiming at a road put the next one on top of it, and a long run was very
    /// hard to lay. Now, holding a road and aiming at a road, the ghost joins that road's nearer end at the same height, with the rotation the player chose.
    /// Aiming at anything else is unchanged. Only the placement update's own call for the ghost's cell is redirected. When an end of the ghost meets the
    /// road's, the ghost turns from green to yellow, as a pipe's does when it will join.
    /// </summary>
    [HarmonyPatch(typeof(InventoryManager), "PlacementMode")]
    internal static class RoadSnap
    {
        private static readonly Regex Road = new Regex(@"^StructureRegolith(?:Concrete|Marscrete)Road(Left|Right)?(\d+)x(\d+)$", RegexOptions.Compiled);

        /// <summary>An open end, in the piece's own space: the middle of the end face, and the way out of it.</summary>
        private struct End
        {
            public Vector3 At, Out;
            public End(float x, float z, Vector3 outward) { At = new Vector3(x, 0f, z); Out = outward; }
        }

        private static bool _warned;
        private static bool _joined; // this frame's ghost has an end on a road's end

        internal static bool IsRoad(Structure st) => st != null && st.PrefabName != null && Road.IsMatch(st.PrefabName);

        // The footprint is x -1..3 and z -1..2*along-1 from the pivot cell's centre (every road is two cells across). A turn is open on its far z side and on one x side.
        private static bool Shape(Structure st, out End[] ends, out Bounds box)
        {
            ends = null; box = default;
            if (st == null || st.PrefabName == null) return false;
            var m = Road.Match(st.PrefabName);
            if (!m.Success) return false;
            float far = 2f * int.Parse(m.Groups[3].Value) - 1f;
            box = new Bounds(new Vector3(1f, 0f, (far - 1f) / 2f), new Vector3(4f, 2f, far + 1f));
            switch (m.Groups[1].Value)
            {
                case "Left": ends = new[] { new End(1f, far, Vector3.forward), new End(3f, 1f, Vector3.right) }; break;
                case "Right": ends = new[] { new End(1f, far, Vector3.forward), new End(-1f, 1f, Vector3.left) }; break;
                default: ends = new[] { new End(1f, -1f, Vector3.back), new End(1f, far, Vector3.forward) }; break;
            }
            return true;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var theirs = AccessTools.Method(typeof(Structure), nameof(Structure.GetWorldGrid), new[] { typeof(Vector3) });
            var ours = AccessTools.Method(typeof(RoadSnap), nameof(WorldGrid));
            var tooltipColour = AccessTools.Field(typeof(PassiveTooltip), nameof(PassiveTooltip.color));
            var tint = AccessTools.Method(typeof(RoadSnap), nameof(Tint));
            var lines = new List<CodeInstruction>(code);
            int redirected = 0, tinted = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Calls(theirs)) { lines[i].opcode = OpCodes.Call; lines[i].operand = ours; redirected++; }
                // "tooltip.color = color": the ghost, its grid and the tooltip all take that local, so it is changed here, once
                else if (i > 0 && lines[i].StoresField(tooltipColour) && lines[i - 1].IsLdloc())
                {
                    var store = StoreFor(lines[i - 1]);
                    lines.InsertRange(i, new[] { new CodeInstruction(OpCodes.Call, tint), new CodeInstruction(OpCodes.Dup), store });
                    i += 3;
                    tinted++;
                }
            }
            if (redirected == 0) Plugin.Log.LogWarning("[Regolith] Road snapping not in place: the placement update no longer asks the ghost for its cell.");
            else Plugin.Log.LogInfo($"[Regolith] Road snapping in place ({redirected} calls, {tinted} ghost colour).");
            return lines;
        }

        private static CodeInstruction StoreFor(CodeInstruction load)
        {
            if (load.opcode == OpCodes.Ldloc_0) return new CodeInstruction(OpCodes.Stloc_0);
            if (load.opcode == OpCodes.Ldloc_1) return new CodeInstruction(OpCodes.Stloc_1);
            if (load.opcode == OpCodes.Ldloc_2) return new CodeInstruction(OpCodes.Stloc_2);
            if (load.opcode == OpCodes.Ldloc_3) return new CodeInstruction(OpCodes.Stloc_3);
            return new CodeInstruction(load.opcode == OpCodes.Ldloc_S ? OpCodes.Stloc_S : OpCodes.Stloc, load.operand);
        }

        private static Color Tint(Color colour) => _joined && colour == Color.green ? Color.yellow : colour;

        private static Vector3 WorldGrid(Structure cursor, Vector3 position)
        {
            _joined = false;
            try
            {
                if (TrySnap(cursor, out var pivot, out _joined)) return cursor.GetWorldGrid(pivot);
            }
            catch (Exception e)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning("[Regolith] Road snapping failed: " + e); }
            }
            return cursor.GetWorldGrid(position);
        }

        private static bool TrySnap(Structure cursor, out Vector3 pivot, out bool joined)
        {
            pivot = default;
            joined = false;
            if (!Shape(cursor, out var held, out var box)) return false;
            var turn = cursor.ThingTransform.rotation;
            if (Vector3.Dot(turn * Vector3.up, Vector3.up) < 0.99f) return false;

            // the game's own aim: same ray, same reach, same mask
            float reach = RocketGrid.GridLength * 0.3f + cursor.GetCursorOffset;
            if (!Physics.Raycast(InputHelpers.GetCameraRay(), out var hit, reach, CursorManager.Instance.CursorHitMask)) return false;
            var road = hit.collider.GetComponentInParent<Structure>();
            if (road == null || road == cursor || !Shape(road, out var theirs, out _)) return false;
            var t = road.transform;
            if (Vector3.Dot(t.up, Vector3.up) < 0.99f) return false;

            Vector3 join = default, away = default;
            float nearest = float.MaxValue;
            foreach (var end in theirs)
            {
                var at = t.position + t.rotation * end.At;
                var gap = at - hit.point; gap.y = 0f;
                if (gap.sqrMagnitude < nearest) { nearest = gap.sqrMagnitude; join = at; away = t.rotation * end.Out; }
            }

            foreach (var end in held)
                if (Vector3.Dot(turn * end.Out, away) < -0.9f) { pivot = join - turn * end.At; joined = true; return true; }

            // no end of the held piece faces that way at this rotation: put its side against the end, centred, so rotating it from there brings an end round
            float half = Mathf.Abs(Vector3.Dot(turn * box.extents, away));
            pivot = join + away * half - turn * box.center;
            return true;
        }
    }
}
