using System;
using System.Linq;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Shows the mould fitted to a Precast Plant standing on the bed of its press, so the player can see which product the plant is set
    /// up for (art: Art/blender/make_precastplant.py, MOULD_AT and MOULD_SCALE; review sheet Art/review/precastplant_moulds.png).
    ///
    /// It is the mould ITEM's own mesh and materials, taken from the item's prefab when it is needed, so the three moulds look in the press
    /// exactly as they do in the hand, only smaller: the moulds are up to 0.97 x 0.66 m and the press bay between its posts is 0.58 x 0.44,
    /// so they are shown at 0.58 of their size. No mould fitted: the bed is bare. Product chosen by logic (Setting above 0): the bed is
    /// bare as well, because the plant is then not casting in the fitted mould, and showing that one would name the wrong product.
    ///
    /// The fitted mould is part of the plant's Regolith state, which only the host holds: a multiplayer client sees the bed bare (the same
    /// limit as the curing lamp and the kiln's dial).
    /// </summary>
    internal class PrecastMouldDisplay : MonoBehaviour
    {
        public Vector3 At;            // root space: the middle of the bed, on its surface
        public float Scale = 0.58f;
        [NonSerialized] public bool Showing;         // a mould is on the bed
        [NonSerialized] public Vector3 ShownSize;    // its size as shown, root axes (PrecastCastingFx fills it)
        private Thing _plant;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private string _shown = "";   // prefab name on show; "" = nothing
        private float _next;

        /// <summary>Prefab side: an empty child that the component fills in.</summary>
        public static void Install(Structure st, Vector3 at, float scale)
        {
            try
            {
                if (st == null) return;
                var go = new GameObject("RegolithFittedMould");
                go.transform.SetParent(st.transform, false);
                go.layer = st.gameObject.layer;
                go.AddComponent<MeshFilter>();
                var r = go.AddComponent<MeshRenderer>(); r.enabled = false;
                var d = go.AddComponent<PrecastMouldDisplay>(); d.At = at; d.Scale = scale;
                Plugin.Log.LogInfo($"[Regolith] Fitted-mould display added to {st.PrefabName} at {at:0.000}, scale {scale:0.00}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Fitted-mould display not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        private void Start() { _plant = GetComponentInParent<Thing>(); _filter = GetComponent<MeshFilter>(); _renderer = GetComponent<MeshRenderer>(); }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_plant == null || _plant.ReferenceId == 0L || _renderer == null || Time.time < _next) return; // the prefab and the placement ghost have no state
            _next = Time.time + 0.5f;
            string want = "";
            if (PrecastPlant.Is(_plant))
            {
                var s = PrecastPlant.For(_plant);
                lock (s) want = s.Selected > 0 || s.Mould == null ? "" : s.Mould;
            }
            if (want == _shown)
            {
                // Shown once at load, then hidden again by the game's own build-state / visibility pass (the mould is not part of any build state):
                // keep asserting it while a mould is meant to be on the bed.
                if (Showing && (!_renderer.enabled || !gameObject.activeSelf))
                {
                    gameObject.SetActive(true); _renderer.enabled = true;
                    Plugin.Debug($"Precast Plant {_plant.ReferenceId}: the game hid the fitted mould; shown again.");
                }
                return;
            }
            _shown = want;
            Showing = want.Length > 0 && Show(want);
            if (!Showing) _renderer.enabled = false;
        }

        private bool Show(string prefabName)
        {
            try
            {
                var item = Prefab.Find<Thing>(Animator.StringToHash(prefabName));
                var source = item != null ? item.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).OrderByDescending(f => f.sharedMesh.vertexCount).FirstOrDefault() : null;
                var sourceRenderer = source != null ? source.GetComponent<MeshRenderer>() : null;
                if (source == null || sourceRenderer == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Fitted-mould display: no mesh found on the item prefab {prefabName}.");
                    return false;
                }
                // The mesh as the item wears it (its own turn and scale under the item's root), then our scale; stood on the bed by its lowest point.
                var turn = Quaternion.Inverse(item.transform.rotation) * source.transform.rotation;
                var size = source.transform.lossyScale * Scale;
                var b = source.sharedMesh.bounds;
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = turn * Vector3.Scale(corner, size);
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
                transform.localRotation = turn;
                transform.localScale = size;
                transform.localPosition = At - new Vector3((lo.x + hi.x) * 0.5f, lo.y, (lo.z + hi.z) * 0.5f);
                _filter.sharedMesh = source.sharedMesh;
                _renderer.sharedMaterials = sourceRenderer.sharedMaterials;
                _renderer.enabled = true;
                ShownSize = hi - lo;
                Plugin.Debug($"Precast Plant {_plant.ReferenceId}: showing {prefabName} on the press bed, {hi.x - lo.x:0.000} x {hi.y - lo.y:0.000} x {hi.z - lo.z:0.000} m.");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Fitted-mould display for {prefabName}: {e.GetType().Name}: {e.Message}");
                return false;
            }
        }
    }
}
