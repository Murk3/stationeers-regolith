using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Construction pieces: a copy of a vanilla structure of a similar kind (so the game's own placement, build states, deconstruction
    /// and save code all apply), with its meshes, colliders and texture replaced by ours (Art/Structures, from make_structures.py).
    /// The mesh is placed relative to the vanilla piece it replaces (top, bottom or centre aligned) because the vanilla pivot is not
    /// known; Dump logs the template so the alignment can be checked.
    /// </summary>
    internal static class StructureArt
    {
        internal enum Align { Top, Bottom, Centre, Corner, Surface, CornerFloor }  // CornerFloor: Corner in plan, bottom on the cell floor, no stretch (a road, whose parapets stand above the cell)  // Surface: the mesh's own y=0 sits on the template's lowest point (a ramp's foot), whatever is cast beneath it  // Corner: the piece's low x/z corner sits on the template's, so a bigger piece grows from the first cell

        /// <summary>How our mesh sits against the template: Upright (Y up, as stairs and frames), Laid (a floor-like piece, our up becomes the panel's thickness axis) or Panel (already a panel: width x, height y, thickness z).</summary>
        internal enum Frame { Upright, Laid, Panel }

        private static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");

        /// <param name="forceTurn">Turn the piece to run the way the template does even when it is nearly square in plan (the steep ramp is 2.0 by
        /// 2.1 m: the automatic turn only sees pieces clearly longer one way).</param>
        /// <param name="centreAt">Put the piece's plan centre at this x and z in the template's root space, instead of on the template's own centre:
        /// a piece shorter than its template (the one-cell steep ramp on the two-cell stairs) sits in the cell the cursor is on, (0, 0).</param>
        /// <summary>For a panel (a wall): the model's z of its OUTER face. Set before Create, cleared after. The panel is then stood as a vanilla wall stands:
        /// outer face on the template's own outer plane (the cell's face), thickness running into the cell. Unset, a panel is centred on the template's
        /// thickness, which put our thicker walls 2 cm outside their cell and made their corners meet wrongly (see Art/blender/mitre_walls.py).</summary>
        /// <summary>How far a cast block's top pads stand above the top of its cell: the block's edges are AT the cell's top and its pads rise this much, as the
        /// walls' pads rise from the cell's face. A slab laid as a floor beside a foundation is then level with it, and both are just under a vanilla floor grating's 5 mm.</summary>
        public const float BlockProud = 0.004f;
        public static float? PanelOuterFace;
        /// <summary>The value every cast wall, window wall and cladding sheet is stood with: the wall models' outer face (model z -0.08) goes 2 cm OUTSIDE the
        /// cell's face (root z -0.02), where the walls stood before the corner work. With the outer face on the cell's face (-0.08 here) a ramp, which is 1 cm
        /// wider than its cell each side, came through the wall. The mitred ends are drawn for this position (Art/blender/mitre_walls.py).</summary>
        public const float WallOuterFace = -0.065f;
        public static Structure Create(List<Thing> sources, string template, string newName, string objName, string textureName, Align align, bool meshCollider = false, Frame frame = Frame.Upright, bool reverse = false,
            bool forceTurn = false, Vector2? centreAt = null, bool faceIn = false, bool seal = false, bool large = false)
        {
            var path = Path.Combine(Folder, objName + ".obj");
            if (!File.Exists(path)) { Plugin.Log.LogWarning($"[Regolith] No art for {newName} ({path} missing); not registered."); return null; }

            return ContentRegistry.CloneStructure(sources, template, newName, st =>
            {
                ContentRegistry.TintForArt(st.gameObject);
                var mesh = ItemArt.ReadObj(path, objName);
                // A piece whose shape is not convex (the open ramp: a deck on trestles) comes with its solid parts as separate files,
                // <obj>_col00.obj ..., each one convex; they become its collider, so it is solid exactly where it looks solid.
                var colliderParts = meshCollider ? Directory.GetFiles(Folder, objName + "_col*.obj").OrderBy(p => p, StringComparer.Ordinal).Select(p => ItemArt.ReadObj(p, Path.GetFileNameWithoutExtension(p))).ToList() : null;
                Fit(st, mesh, align, meshCollider, frame, reverse, newName, colliderParts, forceTurn, centreAt, faceIn, seal, large);
                AddWreck(st, objName);
                AddPouches(st, objName);
                if (frame == Frame.Panel && objName.StartsWith("Wall_")) AddFlanges(st, large ? 2 : 1);   // cast walls and window walls: the corner fill
                if (objName.StartsWith("Cladding_"))   // seats itself on the wall's own face whichever way round the game stands it (Patches/CladdingSeat.cs)
                {
                    var seat = st.GetComponent<Murk.Regolith.Patches.CladdingSeat>() ?? st.gameObject.AddComponent<Murk.Regolith.Patches.CladdingSeat>();
                    // Root z: the wall is -0.004 (room face) to +0.124 (far face). Room-side sheet -0.024..-0.003; turned, it must be +0.003..+0.024 in its own
                    // frame (+0.027). Far-side sheet +0.123..+0.144; turned, -0.144..-0.123 (-0.267).
                    seat.TurnedShift = -0.12f; // the sheet lands on the face the player aimed at: the wall's room face when stood the same way round as the wall, its far face (-0.12 in its own frame) when turned
                }
                var tex = Path.Combine(Folder, textureName + ".png");
                if (File.Exists(tex)) ItemArt.ApplyTexture(st, tex);

                // the game only lets a spray can paint a thing that has a PaintableMaterial; borrow one from a vanilla wall (PieceColourPatch does the painting)
                if (st.PaintableMaterial == null)
                {
                    var donor = sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureWallFlat" && p.PaintableMaterial != null) ?? sources.FirstOrDefault(p => p is Structure && p.PaintableMaterial != null);
                    if (donor != null) st.PaintableMaterial = donor.PaintableMaterial;
                }
            });
        }

        private static Bounds RootBounds(Transform root, IEnumerable<MeshFilter> filters)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// <summary>
        /// The hidden corner strips of a cast wall (Patches/WallFlanges.cs shows each only where another cast wall meets that edge). Four strips behind the
        /// room face, from 5 mm behind the cell's face to 1.5 cm short of the wall's far face and 13.5 cm past the cell's edge, and four blocks where two
        /// strips meet. Root space: the wall's face is the x-y plane, its thickness +z. They wear the wall's own material, so they take its paint.
        /// A 2x2 (<paramref name="cells"/> 2) carries one strip for each 2 m of each edge, so a partner along half an edge fills that half only.
        /// </summary>
        private static void AddFlanges(Structure st, int cells = 1)
        {
            try
            {
                var body = st.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null);
                if (body == null) return;
                const float z0 = 0.005f, z1 = 0.12f;   // (the corner blocks, where two strips of one wall meet)
                Mesh Box(float x0, float x1, float y0, float y1)
                {
                    var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                    void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
                    {
                        int i0 = v.Count;
                        foreach (var p in new[] { p0, p1, p2, p3 })
                        {
                            v.Add(p); n.Add(normal);
                            float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y);   // the cast pieces' box mapping: the texture repeats every 2 m
                            uv.Add(ax > 0.5f ? new Vector2((p.z + 1f) * 0.5f, (p.y + 1f) * 0.5f) : ay > 0.5f ? new Vector2((p.x + 1f) * 0.5f, (p.z + 1f) * 0.5f) : new Vector2((p.x + 1f) * 0.5f, (p.y + 1f) * 0.5f));
                        }
                        t.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3, i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });   // both ways round: seen from whichever side
                    }
                    Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
                    Quad(P(x0, y0, z0), P(x1, y0, z0), P(x1, y1, z0), P(x0, y1, z0), Vector3.back);
                    Quad(P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1), Vector3.forward);
                    Quad(P(x0, y0, z0), P(x0, y1, z0), P(x0, y1, z1), P(x0, y0, z1), Vector3.left);
                    Quad(P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), P(x1, y0, z1), Vector3.right);
                    Quad(P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), P(x0, y0, z1), Vector3.down);
                    Quad(P(x0, y1, z0), P(x1, y1, z0), P(x1, y1, z1), P(x0, y1, z1), Vector3.up);
                    var m = new Mesh { name = "flange" }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
                    return m;
                }
                void Part(string name, float x0, float x1, float y0, float y1)
                {
                    var go = new GameObject(Murk.Regolith.Patches.WallFlanges.Prefix + name); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = Box(Mathf.Min(x0, x1), Mathf.Max(x0, x1), Mathf.Min(y0, y1), Mathf.Max(y0, y1));
                    go.AddComponent<MeshRenderer>().sharedMaterials = body.sharedMaterials;
                    go.SetActive(false);
                }
                // A strip is half the corner column, cut along the corner's diagonal: its far face carries the wall's own far face out to the arris, and the
                // partner's strip is the other half. So from each side you see that wall's own colour right to the corner (otherwise an unpainted wall's square strip
                // stood proud across a painted wall's face). Cross-section (u outward past the cell's edge at 1.0, w the wall's depth): the diagonal is 7 mm fat so the two halves overlap inside.
                const float far = 0.12f, reach = 1.12f;
                var section = new[] { new Vector2(0.99f, 0.005f), new Vector2(1.007f, 0.005f), new Vector2(reach, far - 0.007f), new Vector2(reach, far), new Vector2(0.99f, far) };
                float grown = 2f * (cells - 1);   // how much further out the +x and +y edges are than a 1x1's
                Mesh Prism(bool alongY, float sign, float l0, float l1)
                {
                    var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                    float Out(float u) => sign > 0f ? u + grown : -u;
                    Vector3 P(Vector2 s, float l) => alongY ? new Vector3(Out(s.x), l, s.y) : new Vector3(l, Out(s.x), s.y);
                    var centre = Vector3.zero; foreach (var s in section) centre += P(s, (l0 + l1) / 2f); centre /= section.Length;
                    void Face(params Vector3[] ps)
                    {
                        int i0 = v.Count; var normal = Vector3.Cross(ps[1] - ps[0], ps[2] - ps[0]).normalized;
                        // The normal must point OUT of the strip. Taken from the corner order alone it pointed in on two of the four strips (the +x and -y
                        // ones, whose sections run the other way round): their faces were lit from behind and showed solid black. The strip is convex, so out is away from its middle.
                        var mid = Vector3.zero; foreach (var p in ps) mid += p; mid /= ps.Length;
                        if (Vector3.Dot(normal, mid - centre) < 0f) normal = -normal;
                        float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);
                        foreach (var p in ps)
                        {
                            v.Add(p); n.Add(normal);   // the cast pieces' box mapping: the texture repeats every 2 m
                            uv.Add(ax >= ay && ax >= az ? new Vector2((p.z + 1f) * 0.5f, (p.y + 1f) * 0.5f) : ay >= az ? new Vector2((p.x + 1f) * 0.5f, (p.z + 1f) * 0.5f) : new Vector2((p.x + 1f) * 0.5f, (p.y + 1f) * 0.5f));
                        }
                        for (int k = 1; k + 1 < ps.Length; k++) t.AddRange(new[] { i0, i0 + k, i0 + k + 1, i0, i0 + k + 1, i0 + k });   // both ways round
                    }
                    for (int i = 0; i < section.Length; i++) { var s0 = section[i]; var s1 = section[(i + 1) % section.Length]; Face(P(s0, l0), P(s1, l0), P(s1, l1), P(s0, l1)); }
                    Face(section.Select(s => P(s, l0)).ToArray()); Face(section.Select(s => P(s, l1)).ToArray());
                    var m = new Mesh { name = "flange" }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
                    return m;
                }
                void Strip(string name, bool alongY, float sign, int k)
                {
                    var go = new GameObject(Murk.Regolith.Patches.WallFlanges.Prefix + name + k); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = Prism(alongY, sign, -1f + 2f * k, 1f + 2f * k);
                    go.AddComponent<MeshRenderer>().sharedMaterials = body.sharedMaterials;
                    go.SetActive(false);
                }
                for (int k = 0; k < cells; k++) { Strip("XP", true, 1f, k); Strip("XN", true, -1f, k); Strip("YP", false, 1f, k); Strip("YN", false, -1f, k); }
                foreach (var (sx, nx) in new[] { (1f, "XP"), (-1f, "XN") }) foreach (var (sy, ny) in new[] { (1f, "YP"), (-1f, "YN") })
                    Part(nx + ny, sx > 0f ? 1f + grown : -1f, sx > 0f ? reach + grown : -reach, sy > 0f ? 1f + grown : -1f, sy > 0f ? reach + grown : -reach);
                if (st.GetComponent<Murk.Regolith.Patches.WallFlanges>() == null) st.gameObject.AddComponent<Murk.Regolith.Patches.WallFlanges>();
                Plugin.Debug($"Corner strips: {st.PrefabName} carries {4 * cells} strips and 4 corner blocks, hidden until another cast wall meets that edge.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Corner strips for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        internal static Func<Vector3, Vector3> LastMap;   // set by Fit: model space to the piece's root space

        /// <summary>A model file put through the same turns and shift as the finished model, so it sits where it was drawn.</summary>
        private static Mesh Mapped(string file, string name)
        {
            var map = LastMap;
            var m = UnityEngine.Object.Instantiate(ItemArt.ReadObj(file, name)); m.name = name;
            var v = m.vertices; var n = m.normals;
            for (int i = 0; i < v.Length; i++)
            {
                var p = map(v[i]);
                if (n != null && i < n.Length) n[i] = (map(v[i] + n[i] * 0.01f) - p).normalized;
                v[i] = p;
            }
            if (v.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = v; if (n != null && n.Length == v.Length) m.normals = n;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Separate filled pouches (<obj>_pouch00.obj upward, the CO2 Rack): each becomes a hidden child wearing the body's material, shown one per
        /// item of charge (Patches/Co2RackPatches.cs). Looks only: no collider.
        /// </summary>
        private static void AddPouches(Structure st, string objName)
        {
            try
            {
                if (LastMap == null) return;
                var files = Directory.GetFiles(Folder, objName + "_pouch*.obj").OrderBy(p => p, StringComparer.Ordinal).ToList();
                if (files.Count == 0) return;
                var body = st.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null);
                if (body == null) return;
                for (int i = 0; i < files.Count; i++)
                {
                    var go = new GameObject(Murk.Regolith.Patches.Co2Racks.PouchPrefix + i.ToString("00")); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = Mapped(files[i], st.PrefabName + "_pouch" + i.ToString("00"));
                    go.AddComponent<MeshRenderer>().sharedMaterials = body.sharedMaterials;
                    go.SetActive(false);
                }
                Plugin.Log.LogInfo($"[Regolith] Pouches: {st.PrefabName} carries {files.Count}, hidden until loaded.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Pouches for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// The piece's wreck: what it shows once destroyed, until cleared. The cast pieces' donors have no broken state, so a destroyed piece
        /// vanished (the log said "Broken states of ... NONE" for every wall, block and ramp). If Art/Structures/Broken_&lt;obj&gt;.obj exists
        /// (Art/blender/make_cast_wrecks.py: the piece's own model with concrete broken out by how it fails) the piece gets one broken state
        /// (MachineArt.AddBrokenStates) showing it, put through the same turns and shift as the finished model; Broken_&lt;obj&gt;_rebar.obj, the
        /// exposed bars, rides on it as a child in a dark steel material. Collision is the PIECE's own, copied onto the wreck (the hook's
        /// footprint box would turn a ramp into a wall): a wreck stands where the piece stood and is walked on as the piece was.
        /// </summary>
        internal static void AddWreck(Structure st, string objName)
        {
            try
            {
                var path = Path.Combine(Folder, "Broken_" + objName + ".obj");
                if (!File.Exists(path) || LastMap == null) return;
                if (st.BrokenBuildStates != null && st.BrokenBuildStates.Count > 0) { Plugin.Log.LogInfo($"[Regolith] Cast wreck: {st.PrefabName} already has broken states; left as they are."); return; }
                var bodyRenderer = st.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null);
                var solid = st.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToList();
                // The wreck wears copies of the piece's materials under our own names: the game repaints any wreck material whose name holds its
                // colour-material word with the structure's paint (decompiled Structure.UpdateStateVisualizer), which would strip the cast texture.
                var wreckMaterials = bodyRenderer != null ? bodyRenderer.sharedMaterials.Select(m => m == null ? null : new Material(m) { name = "RegolithCastWreck" }).ToArray() : null;
                MachineArt.AddBrokenStates(st, 1, wreckMaterials);
                if (st.BrokenBuildStates == null || st.BrokenBuildStates.Count == 0) return;
                var state = st.BrokenBuildStates[0].BuildState;
                var go = state.LinkedGameObjects[0];
                var mesh = Mapped(path, st.PrefabName + "_broken");
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                int bars = 0;
                var rebarPath = Path.Combine(Folder, "Broken_" + objName + "_rebar.obj");
                if (File.Exists(rebarPath) && bodyRenderer != null)
                {
                    var rb = new GameObject("Rebar"); rb.transform.SetParent(go.transform, false); rb.layer = go.layer;
                    var rm = Mapped(rebarPath, st.PrefabName + "_broken_rebar"); bars = rm.triangles.Length / 3;
                    rb.AddComponent<MeshFilter>().sharedMesh = rm;
                    var steel = new Material(bodyRenderer.sharedMaterial) { name = "RegolithRebar", mainTexture = null, color = new Color(0.20f, 0.11f, 0.08f) };   // rusted bar; the name keeps the game's wreck repaint off it
                    if (steel.HasProperty("_Glossiness")) steel.SetFloat("_Glossiness", 0.15f);
                    rb.AddComponent<MeshRenderer>().sharedMaterial = steel;
                }
                // the piece's own solid colliders, copied under the wreck object: the game switches every other child off when the piece breaks
                var copies = new List<Collider>();
                foreach (var c in solid)
                {
                    var h = new GameObject("Collision"); h.transform.SetParent(go.transform, false); h.layer = c.gameObject.layer;
                    h.transform.position = c.transform.position; h.transform.rotation = c.transform.rotation; h.transform.localScale = c.transform.lossyScale;
                    Collider made = null;
                    if (c is BoxCollider b) { var nb = h.AddComponent<BoxCollider>(); nb.center = b.center; nb.size = b.size; made = nb; }
                    else if (c is MeshCollider mc && mc.sharedMesh != null) { var nm = h.AddComponent<MeshCollider>(); nm.convex = mc.convex; nm.sharedMesh = mc.sharedMesh; made = nm; }
                    if (made == null) { UnityEngine.Object.DestroyImmediate(h); continue; }
                    made.sharedMaterial = c.sharedMaterial; made.enabled = false; copies.Add(made);
                }
                if (copies.Count > 0)
                {
                    foreach (var old in state.Colliders) if (old != null) UnityEngine.Object.DestroyImmediate(old);
                    state.Colliders = copies;
                }
                Plugin.Debug($"Cast wreck: {st.PrefabName} shows Broken_{objName} when destroyed ({mesh.triangles.Length / 3} triangles, bars {bars}), collision {(copies.Count > 0 ? $"copied from the piece ({copies.Count} colliders)" : "the footprint box (the piece had no solid collider to copy)")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Cast wreck for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        private static void Fit(Structure st, Mesh mesh, Align align, bool meshCollider, Frame frame, bool reverse, string pieceName, List<Mesh> colliderParts = null, bool forceTurn = false, Vector2? centreAt = null, bool faceIn = false, bool seal = false, bool large = false)
        {
            var root = st.transform;
            var filters = st.GetComponentsInChildren<MeshFilter>(true);
            var tb = RootBounds(root, filters);
            Func<Vector3, Vector3> map = v => v;   // every turn, stretch and shift the piece's points get, in order: a wreck model is put through the same (AddWreck)

            // The vanilla floor and wall panels are modelled lying in the prefab's XY plane with their thickness along +Z (the game turns the
            // prefab onto a floor or a wall face). Our pieces are Y-up, so lay ours the same way: our up becomes the prefab's +Z.
            if (frame == Frame.Laid)
            {
                var laid = UnityEngine.Object.Instantiate(mesh);
                var lv = laid.vertices;
                for (int i = 0; i < lv.Length; i++) lv[i] = new Vector3(lv[i].x, -lv[i].z, lv[i].y);
                laid.vertices = lv;
                var ln = laid.normals;
                for (int i = 0; i < ln.Length; i++) ln[i] = new Vector3(ln[i].x, -ln[i].z, ln[i].y);
                laid.normals = ln;
                laid.RecalculateBounds();
                { var prev = map; map = v => { var p = prev(v); return new Vector3(p.x, -p.z, p.y); }; }
                mesh = laid;
            }
            var ob = mesh.bounds;
            bool turnedToFit = false; // remembered, so the collider parts can be given the same turn

            // a long piece (a ramp) is turned to run the same way as the vanilla piece it replaces
            if (frame == Frame.Upright && (forceTurn || ((tb.size.x > tb.size.z) != (ob.size.x > ob.size.z) && Mathf.Abs(tb.size.x - tb.size.z) > 0.5f && Mathf.Abs(ob.size.x - ob.size.z) > 0.5f)))
            {
                var turned = UnityEngine.Object.Instantiate(mesh);
                var tv = turned.vertices;
                for (int i = 0; i < tv.Length; i++) tv[i] = new Vector3(tv[i].z, tv[i].y, -tv[i].x);
                turned.vertices = tv;
                var tn = turned.normals;
                for (int i = 0; i < tn.Length; i++) tn[i] = new Vector3(tn[i].z, tn[i].y, -tn[i].x);
                turned.normals = tn;
                var tri = turned.triangles;
                turned.triangles = tri; // rotation about Y keeps the winding
                turned.RecalculateBounds();
                turnedToFit = true;
                { var prev = map; map = v => { var p = prev(v); return new Vector3(p.z, p.y, -p.x); }; }
                mesh = turned;
                ob = mesh.bounds;
            }
            if (reverse)
            {
                var back = UnityEngine.Object.Instantiate(mesh);
                var bv = back.vertices;
                for (int i = 0; i < bv.Length; i++) bv[i] = new Vector3(-bv[i].x, bv[i].y, -bv[i].z);
                back.vertices = bv;
                var bn = back.normals;
                for (int i = 0; i < bn.Length; i++) bn[i] = new Vector3(-bn[i].x, bn[i].y, -bn[i].z);
                back.normals = bn;
                back.RecalculateBounds();
                { var prev = map; map = v => { var p = prev(v); return new Vector3(-p.x, p.y, -p.z); }; }
                mesh = back;
                ob = mesh.bounds;
            }
            // a block must be exactly as tall as the cell, or stacked blocks show a gap
            if (frame == Frame.Upright && !meshCollider && (align == Align.Centre || align == Align.Corner) && ob.size.y > 0.1f && Mathf.Abs(ob.size.y - tb.size.y) < 0.1f)
            {
                var tall = UnityEngine.Object.Instantiate(mesh);
                var yv = tall.vertices;
                float k = (tb.size.y + BlockProud) / ob.size.y;   // the top pads stand BlockProud above the cell's top (see BlockProud)
                for (int i = 0; i < yv.Length; i++) yv[i] = new Vector3(yv[i].x, ob.center.y + (yv[i].y - ob.center.y) * k, yv[i].z);
                tall.vertices = yv;
                tall.RecalculateBounds();
                { var prev = map; float cy0 = ob.center.y, k0 = k; map = v => { var p = prev(v); return new Vector3(p.x, cy0 + (p.y - cy0) * k0, p.z); }; }
                mesh = tall;
                ob = mesh.bounds;
            }
            int axis = frame == Frame.Upright ? 1 : 2; // up, or the thickness axis of a panel
            bool proudTop = frame == Frame.Upright && !meshCollider && (align == Align.Centre || align == Align.Corner);
            Vector3 shift = tb.center - ob.center;
            if (align == Align.Corner) { shift.x = tb.min.x - ob.min.x; shift.z = tb.min.z - ob.min.z; }
            if (align == Align.Top) shift[axis] = tb.max[axis] - ob.max[axis];
            else if (align == Align.Bottom) shift[axis] = tb.min[axis] - ob.min[axis];
            else if (align == Align.Surface) shift[axis] = tb.min[axis];
            if (align == Align.CornerFloor) { shift.x = tb.min.x - ob.min.x; shift.z = tb.min.z - ob.min.z; shift.y = tb.min.y - ob.min.y; }
            if (centreAt.HasValue) { shift.x = centreAt.Value.x - ob.center.x; shift.z = centreAt.Value.y - ob.center.z; }
            if (frame == Frame.Panel && PanelOuterFace.HasValue) shift.z = tb.min.z - PanelOuterFace.Value;
            if (large) { shift.x += 1f; shift.y += 1f; }   // a 2x2 panel grows from the first face to the right and upward, as the metal ones do
            if (proudTop && Mathf.Abs(ob.size.y - tb.size.y - BlockProud) < 0.001f) shift.y += BlockProud / 2f;   // bottom on the cell's floor, the extra above
            shift += PieceTuning.OffsetFor(st.PrefabName);
            if (faceIn)
            {
                // Half a turn about the root's up axis, after the placing: the piece comes out on the other side of its face (the side its own cell
                // is on) and still faces away from that face. The CO2 Rack hangs on the inside edge of its cell.
                var inward = UnityEngine.Object.Instantiate(mesh);
                var iv = inward.vertices; for (int i = 0; i < iv.Length; i++) iv[i] = new Vector3(-iv[i].x, iv[i].y, -iv[i].z);
                inward.vertices = iv;
                var inn = inward.normals; for (int i = 0; i < inn.Length; i++) inn[i] = new Vector3(-inn[i].x, inn[i].y, -inn[i].z);
                inward.normals = inn; inward.RecalculateBounds();
                var before = map; var s1 = shift;
                map = v => { var p = before(v) + s1; return new Vector3(-p.x, p.y, -p.z) - new Vector3(-s1.x, s1.y, -s1.z); };
                mesh = inward; shift = new Vector3(-shift.x, shift.y, -shift.z);
            }
            { var prev = map; var s0 = shift; LastMap = v => prev(v) + s0; }
            Plugin.Debug($"Piece {st.PrefabName}: template root-space bounds {tb.center:0.00}/{tb.size:0.00}, our mesh {ob.center:0.00}/{ob.size:0.00}, shift {shift:0.00}, {align}, {frame}. Grid fields: ratio {st.BoundsGridRatio}, shiftForward {st.BoundsGridShiftForward}, shiftSide {st.BoundsGridShiftSide}, extraHeight {st.BoundsGridExtraHeight}, addHeight {st.BoundsGridAddHeight}, addBottom {st.BoundsGridAddBottom}, extraWidth {st.BoundsGridExtraWidth}, extraForward {st.BoundsGridExtraForward}, boundsForward {st.BoundsForward}, boundsExpand {st.BoundsExpand}. Class {st.GetType().Name}, collision {st.StructureCollisionType}, allowMounting {st.AllowMounting}, placement {st.GetPlacementType()}, gridSize {st.GridSize}.");

            // JOINTS. A piece's model reaches its cell edge exactly (measured: wall 2.000 x 2.000, block 2.000 x 2.000 after the height fit), and so does
            // its neighbour's. Two separate meshes that only touch along a line leave a hairline you can see through. So the DRAWN piece is made 4 mm larger on every
            // side it can meet a neighbour with: only the points lying on the piece's outer planes move, straight out. Those points are the end
            // faces and the outer edge of the chamfers (walls 2 cm, blocks 2.5 cm), so no broad face grows: neighbours' end faces pass into each
            // other, their chamfers cross in a line, and nothing overlaps in one plane to shimmer. Walls and slabs: the four edges. Blocks: all six
            // sides. Ramps have their own overlap. Collision, the placement outline and the wreck keep the true size.
            const float Seal = 0.004f;
            var drawn = (Vector3[])null; int sealedPoints = 0;
            // our mesh in the root's space, then into each mesh child's own space
            var rootVerts = mesh.vertices.Select(v => v + shift).ToArray();
            drawn = (Vector3[])rootVerts.Clone();
            if ((!meshCollider || seal) && rootVerts.Length > 0)   // a road has its own solid parts for collision and is still sealed
            {
                var pb = new Bounds(rootVerts[0], Vector3.zero); foreach (var v in rootVerts) pb.Encapsulate(v);
                int axes = frame == Frame.Upright ? 3 : 2;                    // a panel is not thickened
                for (int i = 0; i < drawn.Length; i++)
                {
                    bool moved = false;
                    for (int a = 0; a < axes; a++)
                    {
                        if (drawn[i][a] <= pb.min[a] + 0.0005f) { drawn[i][a] -= Seal; moved = true; }
                        else if (drawn[i][a] >= pb.max[a] - 0.0005f && !(a == 1 && axes == 3)) { drawn[i][a] += Seal; moved = true; }   // not a block's top: its pads are already proud
                    }
                    if (moved) sealedPoints++;
                }
                Plugin.Debug($"Piece {st.PrefabName}: drawn {Seal * 1000f:0} mm past its cell on {(axes == 3 ? "all six sides" : "its four edges")} to close the joints ({sealedPoints} of {drawn.Length} points moved; true size {pb.size.x:0.000} x {pb.size.y:0.000} x {pb.size.z:0.000}, {frame}).");
            }
            foreach (var mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.name = mesh.name + "_" + mf.name;
                var verts = new Vector3[rootVerts.Length];
                for (int i = 0; i < verts.Length; i++) verts[i] = mf.transform.InverseTransformPoint(root.TransformPoint(drawn[i]));
                copy.vertices = verts;
                copy.RecalculateBounds();
                copy.RecalculateTangents();   // the models carry none; a material with a normal map needs them to light a face the same from every direction
                mf.sharedMesh = copy;
            }

            ReplaceBlueprint(st, mesh, rootVerts, pieceName);

            // colliders: fit boxes to the piece, give mesh colliders our mesh
            var newBounds = new Bounds(rootVerts[0], Vector3.zero);
            foreach (var v in rootVerts) newBounds.Encapsulate(v);
            if (meshCollider)
            {
                // a slope: one convex collider of the piece's own shape, so it can be walked up (a box would be a wall)
                var solid = st.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToList();
                if (solid.Count > 0 && colliderParts != null && colliderParts.Count > 0)
                {
                    // compound: one convex collider per solid part, each put through the same turn, reverse and shift as the visible mesh
                    var host = solid[0].gameObject;
                    var material = solid[0].sharedMaterial;
                    foreach (var c in solid) UnityEngine.Object.DestroyImmediate(c);
                    foreach (var part in colliderParts)
                    {
                        var pv = part.vertices;
                        var cv = new Vector3[pv.Length];
                        for (int i = 0; i < pv.Length; i++)
                        {
                            var v = pv[i];
                            if (turnedToFit) v = new Vector3(v.z, v.y, -v.x);
                            if (reverse) v = new Vector3(-v.x, v.y, -v.z);
                            cv[i] = host.transform.InverseTransformPoint(root.TransformPoint(v + shift));
                        }
                        var cm = new Mesh { name = part.name };
                        cm.vertices = cv; cm.triangles = part.triangles; cm.RecalculateBounds();
                        var mcol = host.AddComponent<MeshCollider>();
                        mcol.convex = true; mcol.sharedMesh = cm; mcol.sharedMaterial = material;
                    }
                    Plugin.Debug($"Piece {st.PrefabName}: compound collider of {colliderParts.Count} convex parts on '{host.name}' (turned {turnedToFit}, reversed {reverse}, shift {shift:0.00}).");
                }
                else if (solid.Count > 0)
                {
                    var host = solid[0].gameObject;
                    var material = solid[0].sharedMaterial;
                    foreach (var c in solid) UnityEngine.Object.DestroyImmediate(c);
                    var cm = new Mesh { name = mesh.name + "_collider" };
                    var cv = new Vector3[rootVerts.Length];
                    for (int i = 0; i < cv.Length; i++) cv[i] = host.transform.InverseTransformPoint(root.TransformPoint(rootVerts[i]));
                    cm.vertices = cv; cm.triangles = mesh.triangles;
                    var mcol = host.AddComponent<MeshCollider>();
                    mcol.convex = true; mcol.sharedMesh = cm; mcol.sharedMaterial = material;
                }
                return;
            }
            foreach (var c in st.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger) continue;
                if (c is BoxCollider box)
                {
                    var lo = c.transform.InverseTransformPoint(root.TransformPoint(newBounds.min));
                    var hi = c.transform.InverseTransformPoint(root.TransformPoint(newBounds.max));
                    var min = Vector3.Min(lo, hi); var max = Vector3.Max(lo, hi);
                    box.center = (min + max) / 2f; box.size = max - min;
                }
                else if (c is MeshCollider mc && mf0(filters) != null)
                {
                    mc.sharedMesh = filters.First(f => f.sharedMesh != null).sharedMesh;
                }
            }
        }

        /// <summary>
        /// The placement preview is not the structure's own mesh: the game builds it from the prefab's Blueprint object (its own mesh and
        /// a list of wireframe edges). Copy that object, give it our mesh, and draw the wireframe from our mesh's hard edges.
        /// </summary>
        internal static void ReplaceBlueprint(Structure st, Mesh mesh, Vector3[] rootVerts, string pieceName, float shortestEdge = 0.15f, int mostEdges = 400)
        {
            try
            {
                if (st.Blueprint == null) return;
                var holder = st.transform.parent;
                var bp = UnityEngine.Object.Instantiate(st.Blueprint, holder);
                bp.name = pieceName + "_blueprint";
                bp.transform.localPosition = Vector3.zero; bp.transform.localRotation = Quaternion.identity; // the cursor puts it at the structure's own origin

                var tris = mesh.triangles;
                var normals = mesh.normals;
                var uv = mesh.uv;
                foreach (var mf in bp.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var copy = new Mesh { name = pieceName + "_blueprint_" + mf.name };
                    var verts = new Vector3[rootVerts.Length];
                    for (int i = 0; i < verts.Length; i++) verts[i] = mf.transform.InverseTransformPoint(bp.transform.TransformPoint(rootVerts[i]));
                    copy.vertices = verts; copy.normals = normals; copy.uv = uv; copy.triangles = tris;
                    copy.RecalculateBounds();
                    mf.sharedMesh = copy;
                }

                var wf = bp.GetComponent<Wireframe>();
                if (wf != null)
                {
                    var b = new Bounds(rootVerts[0], Vector3.zero);
                    foreach (var v in rootVerts) b.Encapsulate(v);
                    wf.BlueprintBounds = b;
                    wf.WireframeEdges = HardEdges(rootVerts, tris, b.center, shortestEdge, mostEdges);
                }
                st.Blueprint = bp;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Could not replace the placement preview of {pieceName}: {e.Message}");
            }
        }

        /// <summary>The visible outline of a mesh: edges on its boundary or where the surface turns by more than 25 degrees, long enough to read, relative to the centre.</summary>
        internal static List<Assets.Scripts.UI.Edge> HardEdges(Vector3[] verts, int[] tris, Vector3 centre, float shortestEdge = 0.15f, int mostEdges = 400)
        {
            // corners matched to the nearest centimetre, as whole numbers: this runs for every triangle of every preview, and text keys made it slow to load
            (int, int, int) Key(Vector3 v) => ((int)Mathf.Round(v.x * 100f), (int)Mathf.Round(v.y * 100f), (int)Mathf.Round(v.z * 100f));
            var order = Comparer<(int, int, int)>.Default;
            var faces = new Dictionary<((int, int, int), (int, int, int)), List<Vector3>>();
            var ends = new Dictionary<((int, int, int), (int, int, int)), (Vector3, Vector3)>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                var p = new[] { verts[tris[t]], verts[tris[t + 1]], verts[tris[t + 2]] };
                var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
                for (int e = 0; e < 3; e++)
                {
                    var a = Key(p[e]); var b = Key(p[(e + 1) % 3]);
                    var key = order.Compare(a, b) <= 0 ? (a, b) : (b, a);
                    if (!faces.TryGetValue(key, out var list)) { faces[key] = list = new List<Vector3>(); ends[key] = (p[e], p[(e + 1) % 3]); }
                    list.Add(n);
                }
            }
            var result = new List<Assets.Scripts.UI.Edge>();
            foreach (var kv in faces)
            {
                var (p1, p2) = ends[kv.Key];
                if ((p2 - p1).magnitude < shortestEdge) continue;
                bool hard = kv.Value.Count == 1 || (kv.Value.Count >= 2 && Vector3.Angle(kv.Value[0], kv.Value[1]) > 25f);
                if (!hard) continue;
                result.Add(new Assets.Scripts.UI.Edge { Point1 = p1 - centre, Point2 = p2 - centre });
                if (result.Count >= mostEdges) break;
            }
            return result;
        }

        private static MeshFilter mf0(MeshFilter[] filters) => filters.FirstOrDefault(f => f.sharedMesh != null);

#if REGOLITH_DEV
        /// <summary>
        /// Log everything a replacement mesh must respect on a vanilla machine body: every node with its position, rotation and scale,
        /// mesh and collider bounds, the pipe, chute, power and data connections (type, role, position), the interactables (switches,
        /// levers, wheels: action, state, collider) and the item slots, all in the root's space, plus the overall root-space bounds.
        /// </summary>
        /// <summary>
        /// Writes every mesh of a machine body (each mesh object, and each build state's draw-data mesh) to Art/Dump as an OBJ in the machine's own root
        /// space (game coordinates, x right / y up / z forward, no conversion), so the real shapes can be looked at when modelling a replacement.
        /// A mesh that is not readable at run time is skipped and logged.
        /// </summary>
        private static void ExportBodyMeshes(Thing t)
        {
            try
            {
                var dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "RegolithArtDump");
                Directory.CreateDirectory(dir);
                var root = t.transform;
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                    WriteMesh(dir, t.PrefabName + "__" + mf.name, mf.sharedMesh, p => root.InverseTransformPoint(mf.transform.TransformPoint(p)));
                ExportTextures(dir, t);
                if (t is Structure ts && ts.BuildStates != null)
                {
                    var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (field != null)
                        for (int i = 0; i < ts.BuildStates.Count; i++)
                        {
                            var dd = (Rendering.DrawData)field.GetValue(ts.BuildStates[i]);
                            if (dd.IsValid()) WriteMesh(dir, t.PrefabName + "__drawdata" + i, dd.mesh, p => p);
                        }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Mesh export failed for " + t.PrefabName + ": " + e.Message);
            }
        }

        /// <summary>Writes the textures of a machine's materials (the body's atlas and the like) to Art/Dump as PNGs, via a render texture (they are usually unreadable).</summary>
        private static void ExportTextures(string dir, Thing t)
        {
            var seen = new HashSet<Texture>();
            var mats = new List<Material>();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) mats.AddRange(r.sharedMaterials);
            var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null && t is Structure tst && tst.BuildStates != null)
                foreach (var bs in tst.BuildStates) { var dd = (Rendering.DrawData)field.GetValue(bs); if (dd.IsValid()) mats.AddRange(dd.materials); }
            foreach (var m in mats)
            {
                if (m == null) continue;
                foreach (var prop in m.GetTexturePropertyNames())
                {
                    var tex = m.GetTexture(prop);
                    if (tex == null || tex is Texture2DArray || !seen.Add(tex)) continue;
                    var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                    var prev = RenderTexture.active;
                    try
                    {
                        Graphics.Blit(tex, rt);
                        RenderTexture.active = rt;
                        var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                        copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                        var name = t.PrefabName + "__tex__" + m.shader.name + "__" + prop + "__" + tex.name;
                        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                        File.WriteAllBytes(Path.Combine(dir, name + ".png"), copy.EncodeToPNG());
                        UnityEngine.Object.Destroy(copy);
                    }
                    finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
                }
            }
        }

        private static void WriteMesh(string dir, string name, Mesh mesh, Func<Vector3, Vector3> toRoot)
        {
            if (mesh == null) return;
            Vector3[] verts; Vector2[] uvs; int[][] subs; string how = "";
            if (mesh.isReadable)
            {
                verts = mesh.vertices; uvs = mesh.uv;
                subs = new int[mesh.subMeshCount][];
                for (int sm = 0; sm < subs.Length; sm++) subs[sm] = mesh.GetTriangles(sm);
            }
            else if (TryReadFromGpu(mesh, out verts, out uvs, out subs, out var why)) how = ", read back from the GPU";
            else { Plugin.Log.LogInfo($"[Regolith] Mesh {name} ({mesh.name}) is not readable; not exported ({why})."); return; }

            var sb = new System.Text.StringBuilder();
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var v in verts) { var r = toRoot(v); sb.Append("v ").Append(r.x.ToString("0.####", ci)).Append(' ').Append(r.y.ToString("0.####", ci)).Append(' ').Append(r.z.ToString("0.####", ci)).Append('\n'); }
            foreach (var uv in uvs) sb.Append("vt ").Append(uv.x.ToString("0.#####", ci)).Append(' ').Append(uv.y.ToString("0.#####", ci)).Append('\n');
            for (int sm = 0; sm < subs.Length; sm++)
            {
                sb.Append("g sub").Append(sm).Append('\n');
                var tris = subs[sm];
                for (int i = 0; i + 2 < tris.Length; i += 3) sb.Append("f ").Append(tris[i] + 1).Append('/').Append(uvs.Length > 0 ? (tris[i] + 1).ToString() : "").Append(' ').Append(tris[i + 1] + 1).Append('/').Append(uvs.Length > 0 ? (tris[i + 1] + 1).ToString() : "").Append(' ').Append(tris[i + 2] + 1).Append('/').Append(uvs.Length > 0 ? (tris[i + 2] + 1).ToString() : "").Append('\n');
            }
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            File.WriteAllText(Path.Combine(dir, name + ".obj"), sb.ToString());
            Plugin.Log.LogInfo($"[Regolith] Exported mesh {name} ({verts.Length} vertices{how}) to Art/Dump.");
        }
#endif

        private static int FormatBytes(UnityEngine.Rendering.VertexAttributeFormat f)
        {
            switch (f)
            {
                case UnityEngine.Rendering.VertexAttributeFormat.Float32: case UnityEngine.Rendering.VertexAttributeFormat.UInt32: case UnityEngine.Rendering.VertexAttributeFormat.SInt32: return 4;
                case UnityEngine.Rendering.VertexAttributeFormat.Float16: case UnityEngine.Rendering.VertexAttributeFormat.UNorm16: case UnityEngine.Rendering.VertexAttributeFormat.SNorm16:
                case UnityEngine.Rendering.VertexAttributeFormat.UInt16: case UnityEngine.Rendering.VertexAttributeFormat.SInt16: return 2;
                default: return 1;
            }
        }

        /// <summary>
        /// Most vanilla meshes are not kept in memory for scripts (not "readable"), but they are on the graphics card. This reads the
        /// vertex and index buffers back from there, for the reference dump only (positions and the first UV set).
        /// </summary>
        internal static bool TryReadFromGpu(Mesh mesh, out Vector3[] verts, out Vector2[] uvs, out int[][] subs, out string why)
            => TryReadFromGpu(mesh, out verts, out uvs, out _, out subs, out why);

        /// <summary>As above, with the vertex normals where their format can be read (null otherwise): a whole vanilla body kept from an
        /// unreadable mesh (the Electric Kiln on the Advanced Furnace) must keep its smooth shading.</summary>
        internal static bool TryReadFromGpu(Mesh mesh, out Vector3[] verts, out Vector2[] uvs, out Vector3[] normals, out int[][] subs, out string why)
        {
            verts = null; uvs = new Vector2[0]; subs = null; why = ""; normals = null;
            try
            {
                int n = mesh.vertexCount;
                var attrs = mesh.GetVertexAttributes();
                var offsets = new Dictionary<int, int>();
                int posStream = -1, posOffset = 0, uvStream = -1, uvOffset = 0, nrmStream = -1, nrmOffset = 0;
                var posFormat = UnityEngine.Rendering.VertexAttributeFormat.Float32; var uvFormat = UnityEngine.Rendering.VertexAttributeFormat.Float32;
                var nrmFormat = UnityEngine.Rendering.VertexAttributeFormat.Float32;
                foreach (var a in attrs)
                {
                    offsets.TryGetValue(a.stream, out int off);
                    if (a.attribute == UnityEngine.Rendering.VertexAttribute.Normal && a.dimension >= 3) { nrmStream = a.stream; nrmOffset = off; nrmFormat = a.format; }
                    if (a.attribute == UnityEngine.Rendering.VertexAttribute.Position) { posStream = a.stream; posOffset = off; posFormat = a.format; }
                    if (a.attribute == UnityEngine.Rendering.VertexAttribute.TexCoord0) { uvStream = a.stream; uvOffset = off; uvFormat = a.format; }
                    offsets[a.stream] = off + FormatBytes(a.format) * a.dimension;
                }
                if (posStream < 0) { why = "no position attribute"; return false; }

                var streams = new Dictionary<int, byte[]>(); var strides = new Dictionary<int, int>();
                foreach (var s in new[] { posStream, uvStream, nrmStream })
                {
                    if (s < 0 || streams.ContainsKey(s)) continue;
                    using (var vb = mesh.GetVertexBuffer(s))
                    {
                        if (vb == null) { why = "no vertex buffer " + s; return false; }
                        var data = new byte[vb.count * vb.stride];
                        vb.GetData(data);
                        streams[s] = data; strides[s] = vb.stride;
                    }
                }
                float Read(byte[] d, int at, UnityEngine.Rendering.VertexAttributeFormat f) =>
                    f == UnityEngine.Rendering.VertexAttributeFormat.Float16 ? Mathf.HalfToFloat(BitConverter.ToUInt16(d, at)) : BitConverter.ToSingle(d, at);
                int step = FormatBytes(posFormat);
                if (posFormat != UnityEngine.Rendering.VertexAttributeFormat.Float32 && posFormat != UnityEngine.Rendering.VertexAttributeFormat.Float16) { why = "position format " + posFormat; return false; }
                verts = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    int at = i * strides[posStream] + posOffset;
                    verts[i] = new Vector3(Read(streams[posStream], at, posFormat), Read(streams[posStream], at + step, posFormat), Read(streams[posStream], at + 2 * step, posFormat));
                }
                if (uvStream >= 0 && (uvFormat == UnityEngine.Rendering.VertexAttributeFormat.Float32 || uvFormat == UnityEngine.Rendering.VertexAttributeFormat.Float16))
                {
                    int us = FormatBytes(uvFormat);
                    uvs = new Vector2[n];
                    for (int i = 0; i < n; i++)
                    {
                        int at = i * strides[uvStream] + uvOffset;
                        uvs[i] = new Vector2(Read(streams[uvStream], at, uvFormat), Read(streams[uvStream], at + us, uvFormat));
                    }
                }
                if (nrmStream >= 0 && (nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.Float32 || nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.Float16
                                       || nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.SNorm8 || nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.SNorm16))
                {
                    int ns = FormatBytes(nrmFormat); var d = streams[nrmStream];
                    float Comp(int at) => nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.SNorm8 ? Mathf.Max((sbyte)d[at] / 127f, -1f)
                                        : nrmFormat == UnityEngine.Rendering.VertexAttributeFormat.SNorm16 ? Mathf.Max(BitConverter.ToInt16(d, at) / 32767f, -1f)
                                        : Read(d, at, nrmFormat);
                    normals = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        int at = i * strides[nrmStream] + nrmOffset;
                        normals[i] = new Vector3(Comp(at), Comp(at + ns), Comp(at + 2 * ns)).normalized;
                    }
                }

                int[] indices;
                using (var ib = mesh.GetIndexBuffer())
                {
                    if (ib == null) { why = "no index buffer"; return false; }
                    if (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16)
                    {
                        var raw = new ushort[ib.count]; ib.GetData(raw);
                        indices = new int[raw.Length];
                        for (int i = 0; i < raw.Length; i++) indices[i] = raw[i];
                    }
                    else { indices = new int[ib.count]; ib.GetData(indices); }
                }
                subs = new int[mesh.subMeshCount][];
                for (int sm = 0; sm < subs.Length; sm++)
                {
                    var d = mesh.GetSubMesh(sm);
                    if (d.topology != MeshTopology.Triangles) { subs[sm] = new int[0]; continue; }
                    subs[sm] = new int[d.indexCount];
                    for (int i = 0; i < d.indexCount; i++) subs[sm][i] = indices[d.indexStart + i] + d.baseVertex;
                }
                return true;
            }
            catch (Exception e) { why = e.GetType().Name + ": " + e.Message; return false; }
        }

#if REGOLITH_DEV
        /// <summary>Writes an item's inventory icon to Art/Dump, so our icons can be compared with the game's.</summary>
        private static void ExportThumbnail(string dir, Thing t)
        {
            try
            {
                var s = t.Thumbnail;
                if (s == null || s.texture == null) return;
                var tex = s.texture;
                var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                var prev = RenderTexture.active;
                try
                {
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    var r = s.textureRect;
                    var copy = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                    copy.ReadPixels(new Rect(r.x, tex.height - r.y - r.height, r.width, r.height), 0, 0);
                    File.WriteAllBytes(Path.Combine(dir, t.PrefabName + "__icon.png"), copy.EncodeToPNG());
                    UnityEngine.Object.Destroy(copy);
                }
                finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
            }
            catch (Exception e) { Plugin.Log.LogInfo($"[Regolith] Icon of {t.PrefabName} not exported: {e.Message}"); }
        }
        /// <summary>Exports the meshes and textures of vanilla items (kits, ores, ingots, bags, sheets) to Art/Dump, so new items can be drawn in their style.</summary>
        public static void DumpItems(List<Thing> sources, IEnumerable<string> names)
        {
            foreach (var n in names)
            {
                var t = sources.FirstOrDefault(p => p != null && p.PrefabName == n);
                if (t == null) { Plugin.Log.LogInfo($"[Regolith] Item {n} not found for the dump."); continue; }
                ExportBodyMeshes(t);
                ExportThumbnail(Path.Combine(BepInEx.Paths.BepInExRootPath, "RegolithArtDump"), t);
            }
            // candidates for sack, bag and powder references: list what the game has
            var like = new System.Text.RegularExpressions.Regex("Bag|Sack|Flour|Fertil|Powder|Seed|Food|Egg|Can[A-Z]|Mix|Dust|Slag|Brick");
            Plugin.Log.LogInfo("[Regolith] Reference candidates: " + string.Join(", ", sources.Where(p => p != null && p.PrefabName != null && p.PrefabName.StartsWith("Item") && like.IsMatch(p.PrefabName)).Select(p => p.PrefabName)));
        }

        public static void DumpMachine(List<Thing> sources, string bodyName)
        {
            try
            {
                var t = sources.FirstOrDefault(p => p != null && p.PrefabName == bodyName) as Structure;
                if (t == null) { Plugin.Log.LogInfo($"[Regolith] Machine body {bodyName} not found."); return; }
                var root = t.transform;
                var sb = new System.Text.StringBuilder();
                var all = RootBounds(root, t.GetComponentsInChildren<MeshFilter>(true));
                sb.AppendLine($"[Regolith] Machine body {bodyName}: {t.GetType().Name}, GridSize {t.GridSize}, root-space mesh bounds {all.center:0.00} size {all.size:0.00}, BuildStates {t.BuildStates?.Count ?? 0}");
                foreach (var tr in t.GetComponentsInChildren<Transform>(true))
                {
                    var mf = tr.GetComponent<MeshFilter>();
                    var cols = tr.GetComponents<Collider>();
                    if (mf == null && cols.Length == 0 && tr != root) continue;
                    string path = tr == root ? "(root)" : tr.name;
                    sb.Append($"    {path} pos {root.InverseTransformPoint(tr.position):0.00} rot {tr.localEulerAngles:0} scale {tr.localScale:0.00}{(tr.gameObject.activeSelf ? "" : " (inactive)")}");
                    if (mf?.sharedMesh != null)
                    {
                        var rb = RootBounds(root, new[] { mf });
                        sb.Append($" mesh {mf.sharedMesh.name} root-bounds {rb.center:0.00}/{rb.size:0.00}");
                        // which material each submesh wears (needed to replace a body mesh without losing its paint or its hazard stripes)
                        var mr = mf.GetComponent<Renderer>();
                        if (mr != null)
                            sb.Append(" materials [" + string.Join("; ", mr.sharedMaterials.Select((m, i) => m == null ? $"{i}: none" : $"{i}: {m.name} ({(m.mainTexture != null ? m.mainTexture.name : "no texture")})")) + "]");
                    }
                    foreach (var c in cols)
                    {
                        var cb = c.bounds;
                        var lo = root.InverseTransformPoint(cb.min); var hi = root.InverseTransformPoint(cb.max);
                        sb.Append($" {c.GetType().Name}{(c.isTrigger ? "(trigger)" : "")} {((lo + hi) / 2f):0.00}/{(Vector3.Max(lo, hi) - Vector3.Min(lo, hi)):0.00}");
                    }
                    sb.AppendLine();
                }
                var ends = (t.GetType().GetField("OpenEnds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(t)
                            ?? t.GetType().GetProperty("OpenEnds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(t)) as System.Collections.IEnumerable;
                if (ends != null)
                    foreach (Connection c in ends)
                        sb.AppendLine($"    CONNECTION {c.ConnectionType}/{c.ConnectionRole} at {(c.Transform != null ? root.InverseTransformPoint(c.Transform.position) : Vector3.zero):0.00} facing {(c.Transform != null ? root.InverseTransformDirection(c.Transform.forward) : Vector3.zero):0.00}{(c.Collider != null ? " collider " + c.Collider.name : "")}");
                if (t.Interactables != null)
                    foreach (var i in t.Interactables)
                        sb.AppendLine($"    INTERACTABLE {i.Action} state {i.State}{(i.Collider != null ? " collider " + i.Collider.name + " at " + root.InverseTransformPoint(i.Collider.bounds.center).ToString("0.00") : "")}");
                if (t.Slots != null)
                    foreach (var s in t.Slots)
                        sb.AppendLine($"    SLOT {s.Type} {s.Action}{(s.Location != null ? " at " + root.InverseTransformPoint(s.Location.position).ToString("0.00") : "")}");
                Plugin.Log.LogInfo(sb.ToString().TrimEnd());
                ExportBodyMeshes(t);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not dump machine body " + bodyName + ": " + e.Message);
            }
        }

        /// <summary>Log a template's geometry (children, mesh bounds, colliders, grid fields) so alignment problems can be diagnosed from the log.</summary>
        public static void Dump(List<Thing> sources, string templateName)
        {
            try
            {
                var t = sources.FirstOrDefault(p => p != null && p.PrefabName == templateName) as Structure;
                if (t == null) return;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[Regolith] Template {templateName}: {t.GetType().Name}, GridSize {t.GridSize}, ForceGridBounds {t.ForceGridBounds?.Count ?? 0}, BuildStates {t.BuildStates?.Count ?? 0}");
                foreach (var tr in t.GetComponentsInChildren<Transform>(true))
                {
                    var mf = tr.GetComponent<MeshFilter>();
                    var col = tr.GetComponents<Collider>();
                    if (mf == null && col.Length == 0 && tr != t.transform) continue;
                    string path = tr == t.transform ? "(root)" : tr.name;
                    sb.Append($"    {path} pos {tr.localPosition:0.00} scale {tr.localScale:0.00}");
                    if (mf?.sharedMesh != null) sb.Append($" mesh {mf.sharedMesh.name} bounds {mf.sharedMesh.bounds.center:0.00}/{mf.sharedMesh.bounds.size:0.00}");
                    foreach (var c in col)
                        sb.Append(c is BoxCollider b ? $" box {b.center:0.00}/{b.size:0.00}" : $" {c.GetType().Name}{(c.isTrigger ? " trigger" : "")}");
                    sb.AppendLine();
                }
                Plugin.Log.LogInfo(sb.ToString().TrimEnd());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not dump " + templateName + ": " + e.Message);
            }
        }
#endif
    }
}

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Per-piece nudges in metres, in the prefab's own axes (x, y, z), from the "pieces" section of yields.json, added to the computed
    /// alignment. A way to correct a piece that sits off its cell without rebuilding: edit the file and restart the game.
    /// The key is matched against the piece's name ("foundation", "block", "ramp").
    /// </summary>
    internal static class PieceTuning
    {
        private static readonly System.Collections.Generic.Dictionary<string, UnityEngine.Vector3> Offsets = new System.Collections.Generic.Dictionary<string, UnityEngine.Vector3>(System.StringComparer.OrdinalIgnoreCase);

        public static void Apply(System.Collections.Generic.Dictionary<string, float[]> values)
        {
            Offsets.Clear();
            if (values == null) return;
            foreach (var kv in values)
                if (kv.Value != null && kv.Value.Length >= 3) Offsets[kv.Key] = new UnityEngine.Vector3(kv.Value[0], kv.Value[1], kv.Value[2]);
        }

        public static UnityEngine.Vector3 OffsetFor(string prefabName)
        {
            foreach (var kv in Offsets)
                if (prefabName.IndexOf(kv.Key, System.StringComparison.OrdinalIgnoreCase) >= 0) return kv.Value;
            return UnityEngine.Vector3.zero;
        }
    }
}
