using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Corner fill for cast walls. A wall stands on a face of its cell with its thickness running outward, so two walls of one room both stand
    /// outside the cell's edge and the square column between their ends is empty: the gap at every corner. A strip of concrete behind each edge
    /// fills it. The strips used to be part of the wall's model, and on every edge with NO neighbour (the top of a roofless wall, the end of a
    /// free-standing one) they stood out as fins. Each wall now carries four strips and four corner blocks as
    /// hidden children (StructureArt.AddFlanges) and shows a strip only while another cast wall stands on the adjoining face of the same cell.
    /// Looks only: no collider, no game state; every player's game works it out from the walls it has, so nothing is sent between them.
    /// </summary>
    internal sealed class WallFlanges : MonoBehaviour
    {
        private static readonly HashSet<WallFlanges> All = new HashSet<WallFlanges>();
        public const string Prefix = "CastFlange_";
        private static readonly string[] Sides = { "XP", "XN", "YP", "YN" };
        private static readonly Vector3[] Out = { Vector3.right, Vector3.left, Vector3.up, Vector3.down };
        private GameObject[] _strips;                                 // one for each 2 m of each side: side * cells + k
        private readonly GameObject[] _corners = new GameObject[4];   // XP+YP, XP+YN, XN+YP, XN+YN
        private int _cells = 1;                                       // 1, or 2 for a 2x2
        private bool _live;

        private Vector3 Middle => transform.TransformPoint(new Vector3(_cells - 1f, _cells - 1f, 0f));

        private void Start()
        {
            var st = GetComponent<Structure>();
            if (st == null || st.IsCursor) { enabled = false; return; }   // the placement ghost shows none
            _cells = transform.Find(Prefix + "XP1") != null ? 2 : 1;
            _strips = new GameObject[4 * _cells];
            for (int i = 0; i < 4; i++) for (int k = 0; k < _cells; k++) _strips[i * _cells + k] = transform.Find(Prefix + Sides[i] + k)?.gameObject;
            int c = 0;
            foreach (var a in new[] { "XP", "XN" }) foreach (var b in new[] { "YP", "YN" }) _corners[c++] = transform.Find(Prefix + a + b)?.gameObject;
            _live = true; All.Add(this);
            RefreshNear(Middle, _cells, null);
        }

        private void OnDestroy()
        {
            if (!_live) return;
            All.Remove(this);
            RefreshNear(Middle, _cells, this);
        }

        /// <summary>Every live wall within reach of a change works its strips out again; <paramref name="gone"/> is a wall being removed, which still has its colliders this frame.</summary>
        private static void RefreshNear(Vector3 at, int cells, WallFlanges gone)
        {
            foreach (var w in All)
            {
                if (w == null) continue;
                float reach = 3.2f + 1.5f * (cells - 1 + w._cells - 1);
                if ((w.Middle - at).sqrMagnitude < reach * reach) w.Refresh(gone);
            }
        }

        private void Refresh(WallFlanges gone)
        {
            var on = new bool[_strips.Length];
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < _cells; k++)
                {
                    int far = _cells - 1;
                    var cell = i == 0 ? new Vector3(far, k) : i == 1 ? new Vector3(0, k) : i == 2 ? new Vector3(k, far) : new Vector3(k, 0);
                    // The partner stands on the adjoining face of the same cell: past this edge by half a wall's thickness, and back on the room side.
                    var centre = transform.TransformPoint(cell * 2f + Out[i] * 1.06f + Vector3.back * 0.30f);
                    var half = i < 2 ? new Vector3(0.03f, 0.60f, 0.15f) : new Vector3(0.60f, 0.03f, 0.15f);
                    int n = i * _cells + k;
                    foreach (var hit in Physics.OverlapBox(centre, half, transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                    {
                        var other = hit.GetComponentInParent<WallFlanges>();
                        if (other != null && other != this && other != gone && other._live) { on[n] = true; break; }
                    }
                    if (_strips[n] != null && _strips[n].activeSelf != on[n]) _strips[n].SetActive(on[n]);
                }
            // a corner block shows where the two strips that end at that corner both do
            int last = _cells - 1;
            for (int c = 0; c < 4; c++)
            {
                bool xPlus = c < 2, yPlus = c % 2 == 0;
                bool both = on[(xPlus ? 0 : 1) * _cells + (yPlus ? last : 0)] && on[(yPlus ? 2 : 3) * _cells + (xPlus ? last : 0)];
                if (_corners[c] != null && _corners[c].activeSelf != both) _corners[c].SetActive(both);
            }
        }
    }
}
