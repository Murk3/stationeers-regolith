using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// What happens on the Precast Plant's press bed when a batch starts: concrete or marscrete pours into the mould and, for a heated batch, heating elements glow:
    ///   1. for the first PourSeconds a stream falls from the spout's lip (SPOUT_TIP in make_precastplant.py) and the mould fills;
    ///   2. the fill stays while the batch cures and goes when it is done (the kit has left);
    ///   3. a heated batch (marscrete): after the pour, the heating elements under the platen glow (they are RegolithIndicator lamps
    ///      of kind "PrecastHeating", added in ContentRegistry; unlit they are plain grey bars).
    /// Concrete is the palette's concrete grey, marscrete its taupe: fixed colours on the plant's own material, so nothing here repaints.
    /// With no mould on show (product chosen by logic) the pour makes a plain slab on the bed.
    /// Like the lamp and the mould display, this reads the host's state: a multiplayer client sees none of it.
    /// </summary>
    internal class PrecastCastingFx : MonoBehaviour
    {
        public const float PourSeconds = 4f;
        public Vector3 Bed;          // root space: middle of the bed, on its surface
        public Vector3 SpoutTip;     // root space: where the stream leaves the lip
        private Thing _plant;
        private PrecastMouldDisplay _mould;
        private Transform _stream, _fill;
        private MeshRenderer _streamR, _fillR;
        private MeshFilter _streamF, _fillF;
        private Mesh _concrete, _marscrete;
        private float _started = -1f;   // Time.time when the batch on the bed began; below 0 = no batch
        private bool _heated;

        public static void Install(Structure st, Vector3 bed, Vector3 spoutTip)
        {
            try
            {
                if (st == null || st.PaintableMaterial == null) { Plugin.Log.LogWarning($"[Regolith] Casting effects not added to {st?.PrefabName}: no paintable material."); return; }
                var go = new GameObject("RegolithCasting"); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                var fx = go.AddComponent<PrecastCastingFx>(); fx.Bed = bed; fx.SpoutTip = spoutTip;
                foreach (var name in new[] { "RegolithPourStream", "RegolithPourFill" })
                {
                    var part = new GameObject(name); part.transform.SetParent(go.transform, false); part.layer = st.gameObject.layer;
                    part.AddComponent<MeshFilter>();
                    var r = part.AddComponent<MeshRenderer>(); r.sharedMaterial = st.PaintableMaterial; r.enabled = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                Plugin.Log.LogInfo($"[Regolith] Casting effects added to {st.PrefabName}: bed {bed:0.000}, spout tip {spoutTip:0.000}, pour {PourSeconds:0} s.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Casting effects not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>A unit cube (centred) with every UV on one palette cell of a colour atlas (the palette is its lower-left quarter, at half scale).</summary>
        private static Mesh Cube(string name, int cellColumn, int cellRow)
        {
            var uv = new Vector2((cellColumn + 0.5f) / 16f, (cellRow + 0.5f) / 16f);
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up, v = Vector3.Cross(n, u);
                int b = verts.Count;
                foreach (var (su, sv) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }) { verts.Add((n + u * su + v * sv) * 0.5f); norms.Add(n); uvs.Add(uv); }
                tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        private void Start()
        {
            _plant = GetComponentInParent<Thing>();
            _mould = _plant != null ? _plant.GetComponentInChildren<PrecastMouldDisplay>(true) : null;
            _stream = transform.Find("RegolithPourStream"); _fill = transform.Find("RegolithPourFill");
            if (_stream != null) { _streamR = _stream.GetComponent<MeshRenderer>(); _streamF = _stream.GetComponent<MeshFilter>(); }
            if (_fill != null) { _fillR = _fill.GetComponent<MeshRenderer>(); _fillF = _fill.GetComponent<MeshFilter>(); }
            _concrete = Cube("RegolithConcrete", 5, 3);   // CONC 167,172,167
            _marscrete = Cube("RegolithMarscrete", 1, 3); // TAUPE 154,134,112
        }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_plant == null || _plant.ReferenceId == 0L || _streamR == null || _fillR == null) return; // the prefab and the ghost have no state
            float left = 0f, seconds = 0f; bool heated = false;
            if (PrecastPlant.Is(_plant))
            {
                var s = PrecastPlant.For(_plant);
                lock (s) { left = s.JobLeft; seconds = s.JobSeconds; heated = s.JobHeated; }
            }
            if (left <= 0f)
            {
                if (_started >= 0f) { _started = -1f; _streamR.enabled = false; _fillR.enabled = false; }
                return;
            }
            if (_started < 0f)
            {
                // The batch's own clock moves in steps of an atmosphere tick; start ours from it and then run smoothly.
                _started = Time.time - Mathf.Max(0f, seconds - left);
                _heated = heated;
                var mesh = heated ? _marscrete : _concrete;
                _streamF.sharedMesh = mesh; _fillF.sharedMesh = mesh;
            }
            float elapsed = Time.time - _started;
            float level = Mathf.Clamp01(elapsed / PourSeconds);

            // The fill: inside the mould on show, or a plain slab on the bare bed.
            bool inMould = _mould != null && _mould.Showing;
            // The fill is the mould's INSIDE, worked out from how the moulds are built (form_box in make_kits.py, at the item's scale of 2):
            // beyond the inner face of an end wall there is the wall (0.024) and a carry handle (0.064), and beyond a side wall the wall and
            // the ribs and clamps (0.032). First it was a share of the whole size (86% long, 84% wide), which suits the long slab and ramp
            // moulds but on the short block mould came out past the end walls.
            float k = inMould ? _mould.Scale : 1f;
            float fx = inMould ? _mould.ShownSize.x - 2f * 0.092f * k : 0.50f, fz = inMould ? _mould.ShownSize.z - 2f * 0.060f * k : 0.34f;
            float fh = inMould ? _mould.ShownSize.y * 0.72f : 0.05f;
            float floor = Bed.y + (inMould ? 0.008f : 0f);
            float top = floor + Mathf.Max(0.002f, fh * level);
            _fill.localPosition = new Vector3(Bed.x, (floor + top) * 0.5f, Bed.z);
            _fill.localScale = new Vector3(fx, top - floor, fz);
            _fillR.enabled = true;

            // The stream: from the lip down to the surface of the fill, while pouring; it thins out at the end.
            bool pouring = elapsed < PourSeconds;
            if (pouring)
            {
                float thick = 0.030f * Mathf.Clamp01((PourSeconds - elapsed) / 0.6f);
                float bottom = Mathf.Min(top, SpoutTip.y - 0.005f);
                _stream.localPosition = new Vector3(SpoutTip.x, (SpoutTip.y + bottom) * 0.5f, SpoutTip.z);
                _stream.localScale = new Vector3(Mathf.Max(thick, 0.004f), SpoutTip.y - bottom, Mathf.Max(thick, 0.004f));
            }
            _streamR.enabled = pouring;
        }

        /// <summary>For the heating elements (RegolithIndicator, kind "PrecastHeating"): a heated batch, once its pour is over.</summary>
        public static bool Heating(Thing plant)
        {
            if (!PrecastPlant.Is(plant)) return false;
            var s = PrecastPlant.For(plant);
            lock (s) return s.JobHeated && s.JobLeft > 0f && s.JobSeconds - s.JobLeft >= PourSeconds;
        }
    }
}
