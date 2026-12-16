using System.Collections.Generic;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Flame-retardant cladding: the shapes of the vanilla composite cladding (the ten flat-faced ones), cast in the Precast Plant with a flame-retardant
    /// additive. Everything is vanilla's, placement and strength included, except this. The piece clads the inside edge of the cell it stands in, to the depth of a standard wall
    /// (a full frame, a wall or more cladding can lie flush behind it). What it protects is what is mounted BEHIND it (cables running along the cell edge, pipes, devices), from the
    /// side it exists in, plus the piece itself. So a thing is covered when it is within <see cref="Reach"/> of the piece's colliders and on the back side of the
    /// piece's main outward face (<see cref="FrontPos"/>, <see cref="FrontNormal"/>, in the piece's own frame). Things in front of it, in the open cell, are not. One piece does not
    /// protect the whole cell, and a sheet each side of a cell edge covers both sides. It is no airtight wall: that is vanilla cladding's own.
    /// Which things: any that would ignite from the air, through <see cref="Thing.ShouldIgnite"/>. Fires already burning are not put out by this; a covered thing just cannot start one.
    /// Behind a corner or angled piece the single main face is used (the shape's first mark position), which is a simplification to check in game.
    /// </summary>
    internal sealed class FlameRetardantCladding : MonoBehaviour
    {
        /// <summary>The distance from a piece's colliders inside which a thing is covered: the thickness of a wall and of this cladding, 0.13 m.</summary>
        public const float Reach = 0.13f;
        public const string Prefix = "StructureRegolithFlameRetardantCladding";

        private static readonly HashSet<FlameRetardantCladding> Pieces = new HashSet<FlameRetardantCladding>();
        /// <summary>The main outward face, in the piece's own frame: a point on it and its normal (set when the piece is registered).</summary>
        public Vector3 FrontPos, FrontNormal = Vector3.forward;
        private Structure _structure;

        private void OnEnable() { _structure = GetComponent<Structure>(); if (_structure != null && !_structure.IsCursor) Pieces.Add(this); }
        private void OnDisable() { Pieces.Remove(this); }

        /// <summary>True if a standing piece of flame-retardant cladding covers the thing.</summary>
        internal static bool Covers(Thing thing)
        {
            if (Pieces.Count == 0 || thing == null) return false;
            var pos = thing.Position;
            foreach (var piece in Pieces)
            {
                var st = piece._structure;
                if (st == null || st.IsCursor || st.IsBroken || st.IsBeingDestroyed || !st.IsStructureCompleted) continue;
                if (!piece.Behind(pos)) continue;
                if (Near(st, pos)) return true;   // within reach of its colliders, and behind it (the piece itself is behind its own front face)
            }
            return false;
        }

        private bool Behind(Vector3 world) => Vector3.Dot(transform.InverseTransformPoint(world) - FrontPos, FrontNormal) < 0f;

        private static readonly Collider[] Hits = new Collider[16];

        private static bool Near(Structure piece, Vector3 pos)
        {
            // cheap reject: the piece's own bounds, grown by the reach
            var centre = piece.CenterPosition;
            if ((pos - centre).sqrMagnitude > 12f * 12f) return false;
            int n = Physics.OverlapSphereNonAlloc(pos, Reach, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i];
                if (c != null && c.transform.IsChildOf(piece.transform)) return true;
            }
            return false;
        }
    }

    /// <summary>A covered thing does not ignite from the air (see <see cref="FlameRetardantCladding"/>).</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.ShouldIgnite))]
    internal static class FlameRetardantCladdingPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Thing __instance, ref bool __result)
        {
            if (!__result) return;
            try { if (FlameRetardantCladding.Covers(__instance)) __result = false; }
            catch (System.Exception e) { Plugin.Debug("Flame-retardant cladding check failed: " + e.Message); }
        }
    }
}
