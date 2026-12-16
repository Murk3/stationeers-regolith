using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Seats a plaster cladding sheet on the wall it covers. The sheet's model is drawn in the WALL's own frame (the room-side sheet just in front of
    /// the wall's room face, the far-side sheet just behind its far face), which is right only when the game stands the sheet the same way round as
    /// the wall. It does not always: the same cell face can be reached from either side, and a sheet placed the other way round is turned half a turn,
    /// so its model lands 12 cm off the wall or on its other side (Player.log: a window wall at z 806.00..806.12 and its far-side
    /// sheet at 805.86). This finds the cast wall on the sheet's face and, if the sheet is the other way round, moves the sheet's mesh and collider
    /// through the wall's thickness to the face it is meant for. So "room side" and "far side" always mean the WALL's sides, whichever way the sheet
    /// itself was stood. Looks and the sheet's own collider only; each player's game works it out for itself.
    /// </summary>
    internal sealed class CladdingSeat : MonoBehaviour
    {
        /// <summary>How far along its own z a sheet standing the other way round must move: set on the prefab (room-side sheet +0.027, far-side sheet -0.267).</summary>
        public float TurnedShift;
        private static readonly Dictionary<(Mesh, int), Mesh> Moved = new Dictionary<(Mesh, int), Mesh>();
        private bool _done;

        private IEnumerator Start()
        {
            var st = GetComponent<Structure>();
            if (st == null || st.IsCursor) yield break;
            foreach (float wait in new[] { 0f, 0.5f, 2f, 6f })   // on loading a save the wall may arrive after the sheet
            {
                if (wait > 0f) yield return new WaitForSeconds(wait);
                if (_done || TrySeat()) yield break;
            }
        }

        private bool Behind(Structure wall)
        {
            if (wall == null) return false;
            foreach (var face in WallFaces.Spots(wall)) if ((face - transform.position).sqrMagnitude <= 0.04f) return true;   // any of a 2x2's four
            return false;
        }

        private bool TrySeat()
        {
            foreach (var hit in Physics.OverlapBox(transform.position, new Vector3(0.5f, 0.5f, 0.25f), transform.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                var wall = hit.GetComponentInParent<WallFlanges>();   // every cast wall carries one
                if (wall == null || !Behind(wall.GetComponent<Structure>())) continue;
                if (Mathf.Abs(Vector3.Dot(wall.transform.forward, transform.forward)) < 0.9f) continue;   // a wall on another face of the cell
                _done = true;
                if (Vector3.Dot(wall.transform.forward, transform.forward) > 0f) return true;   // the same way round: the model is already in place
                var shift = new Vector3(0f, 0f, TurnedShift);
                foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || mf.name.StartsWith("BrokenState") || mf.transform.parent != null && mf.transform.parent.name.StartsWith("BrokenState")) continue;
                    var key = (mf.sharedMesh, Mathf.RoundToInt(TurnedShift * 1000f));
                    if (!Moved.TryGetValue(key, out var moved))
                    {
                        moved = Instantiate(mf.sharedMesh); moved.name = mf.sharedMesh.name + "_turned";
                        var v = moved.vertices; var local = mf.transform.InverseTransformVector(transform.TransformVector(shift));
                        for (int i = 0; i < v.Length; i++) v[i] += local;
                        moved.vertices = v; moved.RecalculateBounds(); Moved[key] = moved;
                    }
                    mf.sharedMesh = moved;
                }
                foreach (var box in GetComponents<BoxCollider>()) box.center += shift;
                return true;
            }
            return false;
        }
    }
}
