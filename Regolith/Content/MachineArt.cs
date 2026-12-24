using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Machine add-ons. The vanilla machine bodies are detailed (rollers, windows, doors, pipe flanges, bins, switches, all placed against the game's own slots and
    /// connections), so the body stays and our meshes are added on top as child objects. The game's machines are flat painted boxes whose surfaces are tiny
    /// flat-colour textures, so the add-ons simply wear the game's own materials: the machine's tinted body paint for "paint", and the untinted vanilla gray,
    /// hazard-stripe and palette materials for the rest. Meshes: Art/Machines/&lt;Name&gt;__&lt;kind&gt;.obj (make_machines.py), in the vanilla body's root space.
    /// </summary>
    internal static class MachineArt
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Machines");

        private static IEnumerable<Material> MaterialsOf(Thing t)
        {
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) yield return m;
            var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null && t is Structure s && s.BuildStates != null)
                foreach (var bs in s.BuildStates)
                {
                    var dd = (Rendering.DrawData)field.GetValue(bs);
                    if (dd.IsValid()) foreach (var m in dd.materials) if (m != null) yield return m;
                }
        }

        private static Material Find(IEnumerable<Material> from, string textureName)
        {
            foreach (var m in from)
            {
                var tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                if (tex != null && tex.name.IndexOf(textureName, StringComparison.OrdinalIgnoreCase) >= 0) return m;
            }
            return null;
        }

        /// <param name="paint">name of the body texture the add-on's paint should match, e.g. "color_yellow"</param>
        /// <param name="spinKind">optional: an extra mesh set "Name__drum_*" that is spun about a pivot while the machine runs</param>
        public static void AddDecor(List<Thing> sources, Structure st, string objName, string paint, Vector3? pivot = null, Vector3? spinAxis = null, float degreesPerSecond = 90f, Quaternion? placement = null)
        {
            try
            {
                if (st == null) return;
                var vanilla = sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureRecycler");
                var van = vanilla != null ? MaterialsOf(vanilla).ToList() : new List<Material>();
                // the game's "color_*" atlases hold every flat colour; use the vanilla (untinted) one, and the vanilla hazard-stripe material
                var matAtlas = Find(van, "color_gray") ?? Find(van, "color_yellow") ?? MaterialsOf(st).FirstOrDefault();
                var matHazard = Find(van, "hazard_texture") ?? matAtlas;
                if (matAtlas == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: no material found for {st.PrefabName}."); return; }
                var byKind = new Dictionary<string, Material> { { "paint", matAtlas }, { "metal", matAtlas }, { "hazard", matHazard }, { "dark", matAtlas }, { "accent", matAtlas } };

                // Some machines are placed by the game with a fixed turn (the Furnace stands on its model's z axis, the Chute Outlet hangs from it), so the model's own
                // axes are not the world's. The add-ons are designed in the world's frame (y up) and put under a group turned back by that placement, so they land right.
                var group = new GameObject("RegolithDecor_" + objName);
                group.transform.SetParent(st.transform, false);
                group.transform.localRotation = Quaternion.Inverse(placement ?? Quaternion.identity);
                group.layer = st.gameObject.layer;

                int made = 0;
                Transform spin = null;
                foreach (var file in Directory.GetFiles(Folder, objName + "__*.obj"))
                {
                    var kind = Path.GetFileNameWithoutExtension(file).Substring(objName.Length + 2);
                    bool inDrum = kind.StartsWith("drum_");
                    if (inDrum) kind = kind.Substring(5);
                    if (!byKind.TryGetValue(kind, out var mat)) continue;
                    var mesh = ItemArt.ReadObj(file, objName + "_" + kind);

                    Transform parent = group.transform;
                    if (inDrum)
                    {
                        if (spin == null)
                        {
                            var pv = new GameObject("RegolithSpin_" + objName);
                            pv.transform.SetParent(group.transform, false);
                            pv.transform.localPosition = pivot ?? Vector3.zero;
                            pv.layer = st.gameObject.layer;
                            var sp = pv.AddComponent<DecorSpinner>();
                            sp.Axis = spinAxis ?? Vector3.forward; sp.DegreesPerSecond = degreesPerSecond;
                            spin = pv.transform;
                        }
                        parent = spin;
                    }
                    var go = new GameObject("RegolithDecor_" + objName + "_" + kind);
                    go.transform.SetParent(parent, false);
                    go.layer = st.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    made++;
                }
                var pm = st.PaintableMaterial;
                Plugin.Debug($"Machine art: {st.PrefabName} PaintableMaterial = {(pm != null ? pm.name + " (" + (pm.HasProperty("_MainTex") && pm.GetTexture("_MainTex") != null ? pm.GetTexture("_MainTex").name : "no texture") + ")" : "none")}; atlas material used by add-ons = {matAtlas.name}. Add-on parts are NOT painted with the machine unless their material is its PaintableMaterial.");
                Plugin.Debug($"Machine art: {st.PrefabName} given {made} add-on meshes from '{objName}' (atlas {matAtlas.name}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Machine art for {st?.PrefabName} not applied: {e.Message}");
            }
        }

        /// <summary>
        /// A machine designed as one object on a vanilla machine's frame (Art/MACHINE-ART.md): its body mesh, and the meshes of named moving
        /// parts, are replaced by ours. The vanilla doors, bins, switches and windows are separate objects and stay untouched.
        ///
        /// The vanilla body keeps its own material slots and they are NOT changed, so painting works exactly as on the vanilla machine. A mesh
        /// with fewer submeshes than the renderer has materials is drawn again with every spare material, so ours gets one submesh per slot.
        /// Our body comes as up to three meshes, each for one kind of vanilla slot:
        ///   &lt;name&gt;_paint.obj   the slot that is the machine's PaintableMaterial (a colour atlas): required
        ///   &lt;name&gt;_fixed.obj   the spaceships_dif palette slot, where the body has one (Recycler)
        ///   &lt;name&gt;_hazard.obj  the hazard-stripe slot
        /// Slots with no file get an empty submesh. Parts (rolls) are single meshes and keep the part's own material.
        /// </summary>
        /// <param name="keepVanilla">Boxes in the body's root space. Triangles of the vanilla body lying wholly inside one are kept, in their own
        /// material slot: the connection plates with the game's own power and data marks, and the recessed switch bezel. Our body must stay out of them.</param>
        /// <param name="bodyChild">Name of the child object that carries the body mesh, where the root has none (the Sorter's "BuildState1").</param>
        /// <param name="dropVanilla">Boxes in root space: vanilla triangles lying wholly inside one are NOT kept, even inside a keep box (the Furnace's pedestal and bin collar on the Basic Kiln).</param>
        /// <summary>Set before a ReplaceMeshes call, used by that call and cleared: kept vanilla triangles lying wholly inside a box are shifted
        /// by its offset (root space). For a fitting that is part of the body mesh and has to move: the Advanced Furnace's pressure gauge on the
        /// Electric Kiln. Move its separate child objects (the needle) with Relocate by the same offset.</summary>
        public static (Bounds box, Vector3 by)[] MoveVanilla;

        /// <summary>Set before a ReplaceMeshes call, used by that call and cleared: kept vanilla triangles lying wholly inside a box are TURNED
        /// about the body's origin and then shifted (new = turn * old + by). For a fitting in the body mesh that turns with a part: the Water
        /// Purifier's hazard sill under its bin on the Paddle Dryer. Right only where the body object sits unturned at the root's origin (the
        /// stage log line says so for each machine); turn the separate child objects with TurnGroup by the same turn.</summary>
        public static (Bounds box, Quaternion turn, Vector3 by)[] TurnVanilla;

        /// <summary>Set before a ReplaceMeshes call, used by that call and cleared: the kept vanilla body is CUT AWAY inside these boxes (root
        /// space). Unlike a drop box, a triangle that only crosses a box is clipped at its faces, so a clean opening is left: the Crystalliser's
        /// door hollow, its tie rods, and the top of its chamber where the dome goes.</summary>
        public static Bounds[] CutVanilla;

        /// <summary>Set before a ReplaceMeshes call, used by that call and cleared: vanilla triangles lying wholly inside one of these upright
        /// cylinders (axis x and z, radius, from y0 to y1; root space) are not kept. For round styling a box cannot pick out without taking
        /// the corners with it: the Evaporation Chamber's cone and ribbed neck on the Crystalliser.</summary>
        public static (float x, float z, float radius, float y0, float y1)[] DropVanillaCylinders;

        private struct CutVertex { public Vector3 P, N; public Vector2 U; }

        /// <summary>The parts of a convex polygon outside a box: the polygon is split at each face of the box in turn; what is outside that
        /// face is kept, what is inside goes on to the next face, and what is inside all six is thrown away.</summary>
        private static List<List<CutVertex>> OutsideBox(List<CutVertex> poly, Bounds box)
        {
            var result = new List<List<CutVertex>>();
            var cur = poly;
            for (int axis = 0; axis < 3 && cur != null; axis++)
                for (int side = 0; side < 2 && cur != null; side++)
                {
                    float limit = side == 0 ? box.min[axis] : box.max[axis];
                    float sign = side == 0 ? 1f : -1f; // inside the box means sign * (p[axis] - limit) > 0
                    var inside = new List<CutVertex>(); var outside = new List<CutVertex>();
                    for (int i = 0; i < cur.Count; i++)
                    {
                        var a = cur[i]; var b = cur[(i + 1) % cur.Count];
                        float da = sign * (a.P[axis] - limit), db = sign * (b.P[axis] - limit);
                        if (da > 0f) inside.Add(a); else outside.Add(a);
                        if ((da > 0f) != (db > 0f))
                        {
                            float t = da / (da - db);
                            var m = new CutVertex { P = Vector3.Lerp(a.P, b.P, t), N = Vector3.Lerp(a.N, b.N, t).normalized, U = Vector2.Lerp(a.U, b.U, t) };
                            inside.Add(m); outside.Add(m);
                        }
                    }
                    if (outside.Count >= 3) result.Add(outside);
                    cur = inside.Count >= 3 ? inside : null;
                }
            return result;
        }

        public static void ReplaceMeshes(Structure st, string bodyObj, Bounds[] keepVanilla, Bounds[] dropVanilla, string bodyChild, params (string child, string obj)[] parts)
        {
            var moves = MoveVanilla; MoveVanilla = null;
            var turns = TurnVanilla; TurnVanilla = null;
            var cuts = CutVanilla; CutVanilla = null;
            var cylinders = DropVanillaCylinders; DropVanillaCylinders = null;
            try
            {
                if (st == null) return;
                var paint = st.PaintableMaterial;
                var files = new Dictionary<string, Mesh>();
                foreach (var kind in new[] { "paint", "fixed", "hazard" })
                {
                    var path = Path.Combine(Folder, bodyObj + "_" + kind + ".obj");
                    if (File.Exists(path)) files[kind] = ItemArt.ReadObj(path, bodyObj + "_" + kind);
                }
                // A body that keeps the whole vanilla mesh (the Basic Kiln on the Furnace) may add only fixed parts, so no single file is required.
                if (files.Count == 0 || paint == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} body not replaced (meshes found {files.Count}, PaintableMaterial {paint != null}).");
                    return;
                }

                string KindOf(Material m)
                {
                    if (m == null) return null;
                    var tex = m.mainTexture != null ? m.mainTexture.name : "";
                    if (m == paint || tex.StartsWith("color_", StringComparison.OrdinalIgnoreCase)) return "paint";
                    if (tex.IndexOf("spaceships", StringComparison.OrdinalIgnoreCase) >= 0) return "fixed";
                    if (tex.IndexOf("hazard", StringComparison.OrdinalIgnoreCase) >= 0) return "hazard";
                    return null;
                }

                Mesh Combine(Material[] mats, string what, Mesh vanilla)
                {
                    var slotOf = new Dictionary<string, int>();
                    for (int i = 0; i < mats.Length; i++) { var k = KindOf(mats[i]); if (k != null && !slotOf.ContainsKey(k)) slotOf[k] = i; }
                    foreach (var kind in files.Keys)
                        if (!slotOf.ContainsKey(kind))
                        {
                            Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} {what}: no '{kind}' slot in [{string.Join(", ", mats.Select(m => m == null ? "none" : m.name))}]; body not replaced.");
                            return null;
                        }
                    var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
                    var tris = new List<int>[mats.Length];
                    for (int i = 0; i < mats.Length; i++) tris[i] = new List<int>();
                    var placed = new List<string>();
                    foreach (var kv in files)
                    {
                        int offset = verts.Count, slot = slotOf[kv.Key];
                        verts.AddRange(kv.Value.vertices); norms.AddRange(kv.Value.normals); uvs.AddRange(kv.Value.uv);
                        tris[slot].AddRange(kv.Value.triangles.Select(k => k + offset));
                        placed.Add($"{kv.Key} {kv.Value.vertexCount} vertices in slot {slot} ({mats[slot].name})");
                    }
                    int kept = 0, moved = 0, cutCount = 0, cylinderDropped = 0; int turnedKept = 0;
                    if (vanilla != null && keepVanilla != null && keepVanilla.Length > 0)
                    {
                        // Most vanilla meshes are not readable by scripts (the Sorter's is not); those are read back from the graphics card.
                        Vector3[] vv = null, vnrm = null; Vector2[] vu = null; int[][] vsubs = null; string how = "readable", why = "";
                        if (vanilla.isReadable)
                        {
                            vv = vanilla.vertices; vu = vanilla.uv; vnrm = vanilla.normals; // its own normals: a kept curved body must stay smooth
                            vsubs = new int[vanilla.subMeshCount][];
                            for (int sm = 0; sm < vsubs.Length; sm++) vsubs[sm] = vanilla.GetTriangles(sm);
                        }
                        else if (StructureArt.TryReadFromGpu(vanilla, out vv, out vu, out vnrm, out vsubs, out why)) how = "read back from the GPU" + (vnrm != null ? " with its normals" : ", normals not readable (kept triangles are shaded flat)");
                        else vv = null;
                        if (vv == null)
                            Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} {what}: the vanilla mesh could not be read ({why}), so its connection plates and bezel could not be kept.");
                        else
                        {
                            bool Inside(Vector3 q) { foreach (var b in keepVanilla) if (b.Contains(q)) return true; return false; }
                            bool Dropped(Vector3 q) { if (dropVanilla != null) foreach (var b in dropVanilla) if (b.Contains(q)) return true; return false; }
                            for (int sm = 0; sm < Mathf.Min(vsubs.Length, mats.Length); sm++)
                            {
                                var vt = vsubs[sm];
                                for (int k = 0; k + 2 < vt.Length; k += 3)
                                {
                                    Vector3 p0 = vv[vt[k]], p1 = vv[vt[k + 1]], p2 = vv[vt[k + 2]];
                                    if (!Inside(p0) || !Inside(p1) || !Inside(p2)) continue;
                                    if (Dropped(p0) && Dropped(p1) && Dropped(p2)) continue;
                                    if (cylinders != null)
                                    {
                                        bool gone = false;
                                        foreach (var cy in cylinders)
                                        {
                                            bool In(Vector3 q) => q.y >= cy.y0 && q.y <= cy.y1 && (q.x - cy.x) * (q.x - cy.x) + (q.z - cy.z) * (q.z - cy.z) < cy.radius * cy.radius;
                                            if (In(p0) && In(p1) && In(p2)) { gone = true; break; }
                                        }
                                        if (gone) { cylinderDropped++; continue; }
                                    }
                                    if (cuts != null)
                                    {
                                        var triBox = new Bounds(p0, Vector3.zero); triBox.Encapsulate(p1); triBox.Encapsulate(p2);
                                        if (cuts.Any(cb => cb.Intersects(triBox)))
                                        {
                                            var flat = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                                            CutVertex V(int vi) => new CutVertex { P = vv[vi], N = vnrm != null && vi < vnrm.Length ? vnrm[vi] : flat, U = vi < vu.Length ? vu[vi] : Vector2.zero };
                                            var pieces = new List<List<CutVertex>> { new List<CutVertex> { V(vt[k]), V(vt[k + 1]), V(vt[k + 2]) } };
                                            foreach (var cb in cuts)
                                            {
                                                var next = new List<List<CutVertex>>();
                                                foreach (var piece in pieces) next.AddRange(OutsideBox(piece, cb));
                                                pieces = next;
                                            }
                                            foreach (var piece in pieces)
                                                for (int c = 1; c + 1 < piece.Count; c++)
                                                    foreach (var cv in new[] { piece[0], piece[c], piece[c + 1] })
                                                    {
                                                        tris[sm].Add(verts.Count);
                                                        verts.Add(cv.P); norms.Add(cv.N); uvs.Add(cv.U);
                                                    }
                                            cutCount++; kept++;
                                            continue;
                                        }
                                    }
                                    var shiftBy = Vector3.zero;
                                    if (moves != null)
                                        foreach (var (mb, by) in moves)
                                            if (mb.Contains(p0) && mb.Contains(p1) && mb.Contains(p2)) { shiftBy = by; moved++; break; }
                                    var turnBy = Quaternion.identity;
                                    if (turns != null)
                                        foreach (var (tb, tq, tby) in turns)
                                            if (tb.Contains(p0) && tb.Contains(p1) && tb.Contains(p2)) { turnBy = tq; shiftBy = tby; turnedKept++; break; }
                                    var n = Vector3.Cross(p1 - p0, p2 - p0).normalized; // flat: these are small flat plates and marks
                                    for (int c = 0; c < 3; c++)
                                    {
                                        int vi = vt[k + c];
                                        tris[sm].Add(verts.Count);
                                        verts.Add(turnBy * vv[vi] + shiftBy); norms.Add(turnBy * (vnrm != null && vi < vnrm.Length ? vnrm[vi] : n)); uvs.Add(vi < vu.Length ? vu[vi] : Vector2.zero);
                                    }
                                    kept++;
                                }
                            }
                            Plugin.Debug($"Machine art: {st.PrefabName} {what}: vanilla mesh {how}{(moves != null ? $"; {moved} kept triangles moved" : "")}{(turns != null ? $"; {turnedKept} kept triangles turned" : "")}{(cuts != null ? $"; {cutCount} triangles clipped at {cuts.Length} cut boxes" : "")}{(cylinders != null ? $"; {cylinderDropped} triangles dropped inside {cylinders.Length} cylinders" : "")}.");
                        }
                    }                    var mesh = new Mesh { name = bodyObj };
                    if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
                    mesh.subMeshCount = mats.Length;
                    for (int i = 0; i < mats.Length; i++) mesh.SetTriangles(tris[i], i);
                    mesh.RecalculateBounds();
                    Plugin.Debug($"Machine art: {st.PrefabName} {what} replaced: {string.Join("; ", placed)}; {mats.Length} slots kept; {kept} vanilla triangles kept inside {(keepVanilla != null ? keepVanilla.Length : 0)} boxes; bounds {mesh.bounds.center:0.00}/{mesh.bounds.size:0.00}{(vanilla != null ? $" (vanilla {vanilla.bounds.center:0.00}/{vanilla.bounds.size:0.00})" : "")}.");
                    return mesh;
                }

                MeshFilter bodyFilter = bodyChild == null ? st.GetComponent<MeshFilter>()
                    : st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == bodyChild);
                var bodyRenderer = bodyFilter != null ? bodyFilter.GetComponent<MeshRenderer>() : null;
                if (bodyFilter != null && bodyRenderer != null)
                {
                    var mesh = Combine(bodyRenderer.sharedMaterials, "body" + (bodyChild != null ? " (" + bodyChild + ")" : ""), bodyFilter.sharedMesh);
                    if (mesh != null) bodyFilter.sharedMesh = mesh;
                }
                else Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no body mesh object{(bodyChild != null ? " named '" + bodyChild + "'" : " on its root")}.");
                // Some machines are drawn from a build state's draw data instead of (or as well as) a mesh object.
                var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null && st.BuildStates != null)
                    for (int bi = st.BuildStates.Count - 1; bi >= 0; bi--) // the LAST state is the finished machine; earlier ones are construction stages
                    {
                        var bs = st.BuildStates[bi];
                        var dd = (Rendering.DrawData)field.GetValue(bs);
                        if (!dd.IsValid()) continue;
                        var mesh = Combine(dd.materials, $"build-state {bi} draw data", dd.mesh);
                        if (mesh != null) { dd.mesh = mesh; field.SetValue(bs, dd); }
                        break;
                    }

                foreach (var (child, obj) in parts)
                {
                    var path = Path.Combine(Folder, obj + ".obj");
                    var mf = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == child);
                    if (mf == null || !File.Exists(path)) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} part '{child}' not replaced (object {mf != null}, file {File.Exists(path)})."); continue; }
                    var mesh = ItemArt.ReadObj(path, obj);
                    var was = mf.sharedMesh;
                    mf.sharedMesh = mesh;
                    var r = mf.GetComponent<MeshRenderer>();
                    Plugin.Debug($"Machine art: {st.PrefabName} part {child} replaced by {obj} ({mesh.vertexCount} vertices; centre {(was != null ? was.bounds.center.ToString("0.00") : "-")} -> {mesh.bounds.center:0.00}, size {(was != null ? was.bounds.size.ToString("0.00") : "-")} -> {mesh.bounds.size:0.00}); materials [{(r != null ? string.Join(", ", r.sharedMaterials.Select(m => m == null ? "none" : m.name)) : "none")}].");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Machine art for {st?.PrefabName} not applied: {e.Message}");
            }
        }

        /// <summary>The connections a machine's class holds in fields of its own, by field name.</summary>
        public static IEnumerable<KeyValuePair<string, Connection>> ConnectionFields(Thing t)
        {
            for (var type = t.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (f.FieldType == typeof(Connection) && f.GetValue(t) is Connection value) yield return new KeyValuePair<string, Connection>(f.Name, value);
        }

        /// <summary>The device connection fields emptied by taking a connection off a machine, for the self-check.</summary>
        public static readonly List<KeyValuePair<Thing, string>> EmptiedFields = new List<KeyValuePair<Thing, string>>();

        /// <summary>
        /// Empties one of a device's connection fields without leaving it null. The game saves these fields on the prefab as objects of their own, so a null one comes
        /// back on a placed machine as a blank connection with no cursor target and no owner; the filtration machine's tooltip asks "is the cursor on this port?" with no
        /// cursor target at all, matches the blank one and throws every frame (the Air Separator, which could then not be used). The stand-in belongs to the machine, is
        /// nowhere (no transform, so it never finds a pipe), and has a cursor target on a switched-off child that nothing can ever hit.
        /// </summary>
        private static void EmptyField(SmallGrid grid, FieldInfo field)
        {
            var dead = grid.transform.Find("RegolithNoPort");
            if (dead == null)
            {
                var go = new GameObject("RegolithNoPort");
                go.transform.SetParent(grid.transform, false);
                go.AddComponent<BoxCollider>().enabled = false;
                go.SetActive(false);
                dead = go.transform;
            }
            field.SetValue(grid, new Connection(grid) { ConnectionType = NetworkType.None, ConnectionRole = ConnectionRole.None, Collider = dead.GetComponent<Collider>() });
            EmptiedFields.Add(new KeyValuePair<Thing, string>(grid, field.Name));
        }

        /// <summary>
        /// Moves one of a machine's connections (a chute in or out) to another grid cell. A connection's cell and the cell it faces come from its
        /// Transform's position and forward when the machine is placed (game: Connection.SetGrids), so on the prefab clone it is enough to move that
        /// Transform. <paramref name="position"/> and <paramref name="forward"/> are in the machine's root space; forward points INTO the machine.
        /// </summary>
        public static void MoveConnection(Structure st, string type, string role, Vector3 position, Vector3 forward)
        {
            try
            {
                var ends = (st.GetType().GetField("OpenEnds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(st)
                            ?? st.GetType().GetProperty("OpenEnds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(st)) as System.Collections.IEnumerable;
                if (ends == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no connection list; {type}/{role} not moved."); return; }
                foreach (Connection c in ends)
                {
                    if (c.ConnectionType.ToString() != type || c.ConnectionRole.ToString() != role) continue;
                    var root = st.transform;
                    var was = c.Transform != null ? root.InverseTransformPoint(c.Transform.position) : Vector3.zero;
                    var tr = c.Transform;
                    // The device class names some connections again in fields of its own (DeviceInputOutput.InputConnection and the like), saved on the prefab as separate objects. Find the ones
                    // that stand for this connection now, before it can be given a new transform: they are what the machine reads its pipe networks from, and they must follow it.
                    var only = ((System.Collections.IEnumerable)ends).Cast<Connection>().Count(o => o != null && o.ConnectionType == c.ConnectionType && o.ConnectionRole == c.ConnectionRole) == 1;
                    var links = ConnectionFields(st).Where(f => !ReferenceEquals(f.Value, c) && f.Value.ConnectionType == c.ConnectionType && f.Value.ConnectionRole == c.ConnectionRole && (only || f.Value.Transform == c.Transform)).ToList();
                    // Never move something that carries more than the connection: give the connection a transform of its own instead.
                    if (tr == null || tr == root || tr.childCount > 0 || tr.GetComponent<Renderer>() != null)
                    {
                        var go = new GameObject($"Regolith{type}{role}Connection");
                        go.transform.SetParent(root, false);
                        go.layer = st.gameObject.layer;
                        tr = go.transform; c.Transform = tr;
                    }
                    tr.position = root.TransformPoint(position);
                    tr.rotation = root.rotation * Quaternion.LookRotation(forward, Mathf.Abs(forward.y) > 0.9f ? Vector3.forward : Vector3.up);
                    if (c.Collider != null && c.Collider.transform != tr) c.Collider.transform.position = tr.position;
                    foreach (var link in links)
                    {
                        var left = link.Value.Transform;
                        if (left != tr && (left == null || (left.position - tr.position).sqrMagnitude > 1e-4f))
                            Plugin.Log.LogInfo($"[Regolith] {st.PrefabName}: the device's {link.Key} was left at {(left != null ? root.InverseTransformPoint(left.position).ToString("0.00") : "no transform")} when {type}/{role} moved to {position:0.00}; relinked.");
                        link.Value.Transform = tr;
                        link.Value.Collider = c.Collider;
                    }
                    Plugin.Debug($"Machine art: {st.PrefabName} connection {type}/{role} moved from {was:0.00} to {position:0.00} facing {forward:0.0} (transform '{tr.name}'{(c.Collider != null ? ", collider '" + c.Collider.name + "'" : "")}).");
                    return;
                }
                Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no {type}/{role} connection to move.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Machine art: connection {type}/{role} of {st?.PrefabName} not moved: {e.Message}");
            }
        }

        /// <summary>
        /// Turns and moves named child objects of a machine in the machine's ROOT space: new position = turn * old + shift, new rotation = turn * old,
        /// both measured from the root whatever the object's parent is. Done once, on the prefab. Move the GROUP a part belongs to (the Furnace's
        /// doors and export slot hang under 'ExportGate', its bin under 'ImportBinHazardStripes'): the game slides doors along their own parent's
        /// axes, so a moved group keeps working. The first version transformed each part's LOCAL position as if it were root space, and the bin
        /// and doors ended up in the wrong place.
        /// </summary>
        public static void Relocate(Structure st, Quaternion turn, Vector3 shift, params string[] children)
        {
            var root = st.transform;
            foreach (var name in children)
            {
                try
                {
                    var tr = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name && x != root);
                    if (tr == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no child '{name}' to relocate."); continue; }
                    var was = root.InverseTransformPoint(tr.position);
                    var wasRot = Quaternion.Inverse(root.rotation) * tr.rotation;
                    var now = turn * was + shift;
                    tr.position = root.TransformPoint(now);
                    tr.rotation = root.rotation * (turn * wasRot);
                    Plugin.Debug($"Machine art: {st.PrefabName} child {name} relocated in root space from {was:0.00} to {now:0.00}; parent '{(tr.parent != null ? tr.parent.name : "none")}', children [{string.Join(", ", tr.Cast<Transform>().Select(c => c.name))}], animator on machine {st.GetComponentInChildren<Animator>(true) != null}.");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[Regolith] Machine art: child '{name}' of {st?.PrefabName} not relocated: {e.Message}");
                }
            }
        }

        /// <summary>
        /// Gives the placement ghost our body's shape (it is otherwise still the donor machine's), and logs the box the game reserves for the
        /// machine, which is what decides how low it can be placed.
        /// </summary>
        public static void GhostFromBody(Structure st, string bodyChild = null)
        {
            try
            {
                var mf = bodyChild == null ? st.GetComponent<MeshFilter>() : st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == bodyChild);
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) { Plugin.Log.LogInfo($"[Regolith] Machine art: {st.PrefabName} ghost not changed (no readable body mesh)."); return; }
                var root = st.transform; var v = mf.sharedMesh.vertices;
                var rootVerts = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) rootVerts[i] = root.InverseTransformPoint(mf.transform.TransformPoint(v[i]));
                StructureArt.ReplaceBlueprint(st, mf.sharedMesh, rootVerts, st.PrefabName);
                var box = st.GetComponent<BoxCollider>();
                Plugin.Debug($"Machine art: {st.PrefabName} ghost rebuilt from its body; body y {mf.sharedMesh.bounds.min.y:0.000}..{mf.sharedMesh.bounds.max.y:0.000}; root box collider {(box != null ? $"centre {box.center:0.000} size {box.size:0.000} (bottom y {box.center.y - box.size.y / 2:0.000})" : "none")}; Structure.Bounds centre {st.Bounds.center:0.000} size {st.Bounds.size:0.000}.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Machine art: ghost of {st?.PrefabName} not rebuilt: {e.Message}");
            }
        }
        /// <summary>
        /// A working part of our own on a machine whose vanilla body has no moving part (the Trommel's screen drum on the Sorter): a child object
        /// at <paramref name="pivot"/> (root space) carrying &lt;obj&gt;.obj, modelled round its own origin, turning about <paramref name="axis"/>
        /// while the machine is on and powered. It wears the machine's PaintableMaterial, so its UVs must be on that atlas (palette cells = fixed colours).
        /// </summary>
        public static void AddSpinner(Structure st, string obj, Vector3 pivot, Vector3 axis, float degreesPerSecond)
        {
            try
            {
                if (st == null) return;
                var path = Path.Combine(Folder, obj + ".obj");
                if (!File.Exists(path) || st.PaintableMaterial == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} spinner '{obj}' not added (file {File.Exists(path)}, PaintableMaterial {st.PaintableMaterial != null})."); return; }
                var go = new GameObject("RegolithSpin_" + obj);
                go.transform.SetParent(st.transform, false);
                go.transform.localPosition = pivot;
                go.layer = st.gameObject.layer;
                var mesh = ItemArt.ReadObj(path, obj);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = st.PaintableMaterial;
                var sp = go.AddComponent<DecorSpinner>();
                sp.Axis = axis; sp.DegreesPerSecond = degreesPerSecond;
                Plugin.Debug($"Machine art: {st.PrefabName} spinner {obj} added at {pivot:0.00} ({mesh.vertexCount} vertices, size {mesh.bounds.size:0.00}), axis {axis}, {degreesPerSecond:0} deg/s.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Machine art: spinner for {st?.PrefabName} not added: {e.Message}");
            }
        }

        /// <summary>
        /// Diagnostic, VerboseMachineLogging only. The Recycler's window pane is untouched on our crusher (enabled, vanilla material) yet shows
        /// none of the white haze it has on a Recycler. This adds a second copy of the pane 4 cm in front of the first, clear of our body.
        /// If the copy shows haze, our body is hiding or overdrawing the vanilla pane where it sits; if neither does, the pane's own state on
        /// our clone is at fault. Remove once the glass is understood.
        /// </summary>
        /// <summary>
        /// The window glass. On the Rock Crusher the Recycler's own pane object is there, enabled, on its own material (white, about a quarter
        /// opaque: the haze), and shows nothing; why is still not known. Objects this mod
        /// adds to a prefab with nothing but a mesh and a renderer do draw (the indicator lamps), so this makes the glass again that way: a new
        /// plain object at the pane's place with the pane's mesh and material, and the old pane's mesh blanked so the two can never both show.
        /// </summary>
        public static void RemakeGlass(Structure st)
        {
            try
            {
                if (st == null) return;
                var pane = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name.StartsWith("WindowPane") && f.sharedMesh != null);
                var paneRenderer = pane != null ? pane.GetComponent<MeshRenderer>() : null;
                if (pane == null || paneRenderer == null || paneRenderer.sharedMaterial == null) { Plugin.Log.LogWarning($"[Regolith] Glass: {st?.PrefabName} has no window pane to remake."); return; }
                var go = new GameObject("RegolithGlass");
                go.transform.SetParent(pane.transform.parent, false);
                go.transform.localPosition = pane.transform.localPosition; go.transform.localRotation = pane.transform.localRotation; go.transform.localScale = pane.transform.localScale;
                // On the STRUCTURE's layer, not the vanilla pane's (TransparentFX). The remade pane has been in the right place, enabled and active on every
                // run (log) and has never been seen, glint texture or not (from above the bay looks open). The one glass of ours
                // that does draw, the window wall's pane, uses the same shader and sits on the structure's own layer; this one differed only in its layer.
                go.layer = st.gameObject.layer;
                // The top pane must reach the rear of the top opening. The Recycler's top pane stops at root z -0.040, where the Recycler's own bay ends; our
                // bay's top opening runs back to the rear hazard strip (z -0.085 to -0.055, 3 cm above the glass), so a gap showed behind the glass.
                // The rear edge of the top pane is carried back under that strip, to z -0.090.
                var glassMesh = pane.sharedMesh; string reach = "vanilla mesh (not readable: the top pane is not extended)";
                if (glassMesh.isReadable)
                {
                    glassMesh = UnityEngine.Object.Instantiate(pane.sharedMesh); glassMesh.name = "RegolithCrusherGlass";
                    var gv = glassMesh.vertices; int movedBack = 0;
                    for (int i = 0; i < gv.Length; i++)
                    {
                        var rootPoint = st.transform.InverseTransformPoint(pane.transform.TransformPoint(gv[i]));
                        if (rootPoint.z > -0.03f) continue;                       // only the top pane's rear edge lies behind z -0.03
                        rootPoint.z = -0.090f; gv[i] = pane.transform.InverseTransformPoint(st.transform.TransformPoint(rootPoint)); movedBack++;
                    }
                    glassMesh.vertices = gv; glassMesh.RecalculateBounds(); reach = $"top pane carried back to z -0.090 ({movedBack} points)";
                }
                go.AddComponent<MeshFilter>().sharedMesh = glassMesh;
                var r = go.AddComponent<MeshRenderer>();
                // The vanilla glass, as it is (a custom texture looked odd once the pane drew). The haze-and-glint
                // texture was made on the wrong idea that the pane was drawn but too faint to see; it was never drawn (wrong layer, above).
                var glassMaterial = paneRenderer.sharedMaterial;
                r.sharedMaterial = glassMaterial;
                var props = new List<string>();
                try { var sh = glassMaterial.shader; for (int i = 0; i < sh.GetPropertyCount(); i++) { var pn = sh.GetPropertyName(i); var pt = sh.GetPropertyType(i); props.Add(pn + "=" + (pt == UnityEngine.Rendering.ShaderPropertyType.Color ? glassMaterial.GetColor(pn).ToString() : pt == UnityEngine.Rendering.ShaderPropertyType.Float || pt == UnityEngine.Rendering.ShaderPropertyType.Range ? glassMaterial.GetFloat(pn).ToString("0.###") : pt.ToString())); } } catch (Exception) { }
                Plugin.Log.LogInfo($"[Regolith] Glass shader {glassMaterial.shader.name} properties: {string.Join("; ", props)}.");
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                var others = string.Join(", ", pane.GetComponents<Component>().Where(c => !(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer)).Select(c => c.GetType().Name));
                pane.sharedMesh = new Mesh { name = "blank" };
                Plugin.Log.LogInfo($"[Regolith] Glass remade on {st.PrefabName}: new plain object at {go.transform.localPosition:0.000}, layer {LayerMask.LayerToName(go.layer)}, {reach}, material {r.sharedMaterial.name} (queue {r.sharedMaterial.renderQueue}; the vanilla pane was on layer {LayerMask.LayerToName(pane.gameObject.layer)}); the old pane '{pane.name}' blanked (its other components: {(others.Length > 0 ? others : "none")}).");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Glass on {st?.PrefabName} not remade: {e.GetType().Name}: {e.Message}"); }
        }

        public static void GlassTest(Structure st)
        {
            try
            {
                if (st == null || !Settings.VerboseMachineLogging.Value) return;
                var pane = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name.StartsWith("WindowPane"));
                if (pane == null) { Plugin.Log.LogInfo($"[Regolith] Glass test: {st.PrefabName} has no window pane object."); return; }
                var copy = UnityEngine.Object.Instantiate(pane.gameObject, pane.transform.parent);
                copy.name = "RegolithGlassTest";
                copy.transform.localPosition = pane.transform.localPosition + new Vector3(0f, 0.04f, 0.04f); // up and out: clear of the hazard frame
                copy.transform.localRotation = pane.transform.localRotation; copy.transform.localScale = pane.transform.localScale;
                var r = pane.GetComponent<MeshRenderer>();
                Plugin.Log.LogInfo($"[Regolith] Glass test: {st.PrefabName} pane '{pane.name}' at {pane.transform.localPosition:0.000}, mesh bounds {pane.sharedMesh.bounds.center:0.000}/{pane.sharedMesh.bounds.size:0.000}, material {(r != null && r.sharedMaterial != null ? r.sharedMaterial.name + " queue " + r.sharedMaterial.renderQueue + " shader " + r.sharedMaterial.shader.name : "none")}; test copy added 4 cm up and out.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Glass test failed: " + e.Message); }
        }
        /// <summary>
        /// Construction stages. A machine goes up in two to four build states and only the last one is our model: the earlier ones still
        /// showed the donor machine. Each earlier stage now shows OUR finished
        /// body built up from the ground to a fraction of its height (stage k of m earlier stages: k/(m+1)), wearing the finished body's
        /// materials. Call after ReplaceMeshes. Stages are found both ways the game keeps them: child objects with "BuildState" in their
        /// name, and each build state's draw data.
        /// </summary>
        /// <param name="designed">One set of boxes (root space) for each earlier stage, first stage first: a triangle of the finished body
        /// is in a stage if all three corners lie inside one of that stage's boxes, or of an earlier stage's. So a stage is designed (the
        /// base; then the structure without the fittings that go on last) instead of being a slice by height, where a lid or a motor
        /// could show before what it stands on. The table is Art/blender/review_stages.py; a machine with a different number of earlier
        /// stages than box sets falls back to the height slices.</param>
        /// <summary>Set before a StagesFromBody call with designed boxes; used once and cleared. A true entry makes that stage (first stage
        /// first) one of WHOLE PARTS: its boxes are pick boxes, and every connected part of the finished body (triangles joined by shared
        /// corners, to the millimetre) that has a corner inside one comes complete, wherever the rest of it reaches. Nothing is ever cut, so
        /// no stage can show a slice of a frame or a drum. For a body that keeps the whole donor mesh, where a height cut leaves scraps (Electric Kiln:
        /// odd first stages with floating disconnected bits). A false or
        /// missing entry keeps the triangle rule for that stage. Later stages still include everything an earlier stage picked.</summary>
        public static bool[] StageWholeParts;

        public static void StagesFromBody(Structure st, string bodyChild, params Bounds[][] designed)
        {
            StagesFromBodyCore(st, bodyChild, designed);
        }

        public static void StagesFromBody(Structure st, string bodyChild = null)
        {
            StagesFromBodyCore(st, bodyChild, null);
        }

        /// <summary>The mesh (vertices in <paramref name="from"/>'s space) re-expressed in <paramref name="to"/>'s space, both relative to the same root, so it lands in the same place.</summary>
        internal static Mesh InStageSpace(Mesh mesh, Transform from, Transform to, Transform root)
        {
            var toRoot = root.worldToLocalMatrix;
            var a = toRoot * from.localToWorldMatrix;                 // body space -> root space
            var b = (toRoot * to.localToWorldMatrix).inverse;         // root space -> stage object space
            var m = b * a;
            if (m == Matrix4x4.identity || (m.GetColumn(3) == Vector4.zero && m.GetColumn(0) == new Vector4(1, 0, 0, 0) && m.GetColumn(1) == new Vector4(0, 1, 0, 0))) return mesh;
            var verts = mesh.vertices; var normals = mesh.normals;
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
            var rot = m.inverse.transpose;
            for (int i = 0; i < normals.Length; i++) normals[i] = ((Vector3)rot.MultiplyVector(normals[i])).normalized;
            mesh.vertices = verts; mesh.normals = normals; mesh.RecalculateBounds();
            return mesh;
        }

        private static void StagesFromBodyCore(Structure st, string bodyChild, Bounds[][] designed)
        {
            var wholeStages = StageWholeParts; StageWholeParts = null;
            try
            {
                if (st == null) return;
                MeshFilter bodyFilter = bodyChild == null ? st.GetComponent<MeshFilter>()
                    : st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == bodyChild);
                var bodyRenderer = bodyFilter != null ? bodyFilter.GetComponent<MeshRenderer>() : null;
                var body = bodyFilter != null ? bodyFilter.sharedMesh : null;
                if (body == null || bodyRenderer == null || !body.isReadable) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} construction stages not made (no readable body mesh)."); return; }
                var verts = body.vertices; var mats = bodyRenderer.sharedMaterials;
                float y0 = body.bounds.min.y, height = Mathf.Max(body.bounds.size.y, 0.01f);
                Mesh Upto(float fraction, string name)
                {
                    float top = y0 + height * fraction;
                    var m = new Mesh { name = name };
                    if (verts.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    m.SetVertices(verts); m.SetNormals(body.normals); m.SetUVs(0, body.uv);
                    m.subMeshCount = body.subMeshCount;
                    for (int s = 0; s < body.subMeshCount; s++)
                    {
                        var t = body.GetTriangles(s); var keep = new List<int>(t.Length);
                        for (int k = 0; k + 2 < t.Length; k += 3)
                            if ((verts[t[k]].y + verts[t[k + 1]].y + verts[t[k + 2]].y) / 3f <= top) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
                        m.SetTriangles(keep, s);
                    }
                    m.RecalculateBounds();
                    return m;
                }
                // Nothing floats. A box can cut a part so that a face or a corner of it is left with nothing under it. The kept
                // triangles are welded into parts by shared corners, parts whose boxes touch (1 cm slack) are joined, and a joined group that does
                // not reach the body's floor is dropped. The same rule is in Art/blender/review_stages.py (floating), which reports what it drops.
                // A part picked whole (StageWholeParts) is never dropped: it is there by design, and the measure of the floor is the body's lowest
                // point, which on the Advanced Furnace is the liquid stub, 5 cm below the frame's feet: the frame alone would count as floating.
                int dropped = 0; int[] partOf = null;
                void Ground(List<int>[] kept, HashSet<int> exempt = null)
                {
                    var id = new Dictionary<Vector3Int, int>(); var par = new List<int>();
                    int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
                    int Key(int v) { var k = new Vector3Int(Mathf.RoundToInt(verts[v].x * 1000f), Mathf.RoundToInt(verts[v].y * 1000f), Mathf.RoundToInt(verts[v].z * 1000f)); if (!id.TryGetValue(k, out int n)) { n = par.Count; par.Add(n); id[k] = n; } return n; }
                    foreach (var t in kept) for (int k = 0; k + 2 < t.Count; k += 3) { int a = Find(Key(t[k])); par[Find(Key(t[k + 1]))] = a; par[Find(Key(t[k + 2]))] = a; }
                    var box = new Dictionary<int, Bounds>();
                    foreach (var t in kept) for (int k = 0; k < t.Count; k++) { int r = Find(Key(t[k])); if (box.TryGetValue(r, out var b)) { b.Encapsulate(verts[t[k]]); box[r] = b; } else box[r] = new Bounds(verts[t[k]], Vector3.zero); }
                    var ids = box.Keys.ToList(); var grp = ids.ToDictionary(i => i, i => i);
                    int G(int a) { while (grp[a] != a) { grp[a] = grp[grp[a]]; a = grp[a]; } return a; }
                    var grown = ids.ToDictionary(i => i, i => { var b = box[i]; b.Expand(0.02f); return b; });
                    for (int i = 0; i < ids.Count; i++) for (int j = i + 1; j < ids.Count; j++) if (grown[ids[i]].Intersects(box[ids[j]])) grp[G(ids[i])] = G(ids[j]);
                    var low = new Dictionary<int, float>();
                    foreach (var i in ids) { int g = G(i); low[g] = Mathf.Min(low.TryGetValue(g, out float l) ? l : float.MaxValue, box[i].min.y); }
                    foreach (var t in kept)
                        for (int k = t.Count - 3; k >= 0; k -= 3)
                            if (low[G(Find(Key(t[k])))] > y0 + 0.03f && !(exempt != null && exempt.Contains(partOf[t[k]]))) { t.RemoveRange(k, 3); dropped++; }
                }
                // A designed stage: the triangles lying wholly inside one of the boxes of this stage or an earlier one.
                // Whole parts (StageWholeParts): the body's connected parts, found once. partOf[v] is the part of vertex v.
                var pickedNote = new List<string>();
                void FindParts()
                {
                    var id = new Dictionary<Vector3Int, int>(); var par = new List<int>(); var keyOf = new int[verts.Length];
                    int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
                    for (int v = 0; v < verts.Length; v++)
                    {
                        var k = new Vector3Int(Mathf.RoundToInt(verts[v].x * 1000f), Mathf.RoundToInt(verts[v].y * 1000f), Mathf.RoundToInt(verts[v].z * 1000f));
                        if (!id.TryGetValue(k, out int n)) { n = par.Count; par.Add(n); id[k] = n; }
                        keyOf[v] = n;
                    }
                    for (int s = 0; s < body.subMeshCount; s++)
                    {
                        var t = body.GetTriangles(s);
                        for (int k = 0; k + 2 < t.Length; k += 3) { int a = Find(keyOf[t[k]]); par[Find(keyOf[t[k + 1]])] = a; par[Find(keyOf[t[k + 2]])] = a; }
                    }
                    partOf = new int[verts.Length];
                    for (int v = 0; v < verts.Length; v++) partOf[v] = Find(keyOf[v]);
                }
                Mesh Designed(int stage, string name)
                {
                    var boxes = new List<Bounds>(); HashSet<int> picked = null;
                    for (int i = 0; i <= stage && i < designed.Length; i++)
                    {
                        if (wholeStages == null || i >= wholeStages.Length || !wholeStages[i]) { boxes.AddRange(designed[i]); continue; }
                        if (partOf == null) FindParts();
                        if (picked == null) picked = new HashSet<int>();
                        int before = picked.Count;
                        for (int s = 0; s < body.subMeshCount; s++)
                            foreach (int v in body.GetTriangles(s))
                                foreach (var bx in designed[i]) if (bx.Contains(verts[v])) { picked.Add(partOf[v]); break; }
                        if (i == stage && name.IndexOf("_stage", StringComparison.Ordinal) >= 0) pickedNote.Add($"stage {i + 1}: {picked.Count - before} whole parts picked by {designed[i].Length} boxes");
                    }
                    bool In(int ia, int ib, int ic)
                    {
                        if (picked != null && picked.Contains(partOf[ia])) return true; // a triangle's three corners are in one part
                        Vector3 a = verts[ia], b = verts[ib], c = verts[ic];
                        foreach (var bx in boxes) if (bx.Contains(a) && bx.Contains(b) && bx.Contains(c)) return true; return false;
                    }
                    var m = new Mesh { name = name };
                    if (verts.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    m.SetVertices(verts); m.SetNormals(body.normals); m.SetUVs(0, body.uv);
                    m.subMeshCount = body.subMeshCount;
                    var keptAll = new List<int>[body.subMeshCount];
                    for (int s = 0; s < body.subMeshCount; s++)
                    {
                        var t = body.GetTriangles(s); var keep = new List<int>(t.Length);
                        for (int k = 0; k + 2 < t.Length; k += 3)
                            if (In(t[k], t[k + 1], t[k + 2])) { keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]); }
                        keptAll[s] = keep;
                    }
                    Ground(keptAll, picked);
                    for (int s = 0; s < body.subMeshCount; s++) m.SetTriangles(keptAll[s], s);
                    m.RecalculateBounds();
                    return m;
                }
                var done = new List<string>();
                var stageObjects = st.GetComponentsInChildren<MeshFilter>(true)
                    .Where(f => f != bodyFilter && f.name.IndexOf("BuildState", StringComparison.OrdinalIgnoreCase) >= 0 && f.GetComponent<MeshRenderer>() != null)
                    .OrderBy(f => f.name, StringComparer.OrdinalIgnoreCase).ToList();
                for (int i = 0; i < stageObjects.Count; i++)
                {
                    float fraction = (i + 1f) / (stageObjects.Count + 1f);
                    bool byDesign = designed != null && designed.Length == stageObjects.Count;
                    var stageMesh = byDesign ? Designed(i, st.PrefabName + "_stage" + i) : Upto(fraction, st.PrefabName + "_stage" + i);
                    // The stage objects are the donor's own (the Advanced Furnace's are the Alloy Furnace's, with their own offsets and scales), not the body's:
                    // put the vertices where they land on the finished body, in this object's own space (otherwise stage 2 of the Acid Plant sat lower than its outline and stage 1 was out of sight).
                    stageMesh = InStageSpace(stageMesh, bodyFilter.transform, stageObjects[i].transform, st.transform);
                    stageObjects[i].sharedMesh = stageMesh;
                    stageObjects[i].GetComponent<MeshRenderer>().sharedMaterials = mats;
                    var lp = stageObjects[i].transform.localPosition; var ls = stageObjects[i].transform.localScale; var le = stageObjects[i].transform.localEulerAngles;
                    done.Add((byDesign ? $"{stageObjects[i].name} designed ({stageObjects[i].sharedMesh.triangles.Length / 3} triangles)" : $"{stageObjects[i].name} to {fraction:0.00}") + $" [object at {lp:0.00}, turn {le:0}, scale {ls:0.00}, parent {stageObjects[i].transform.parent?.name}; lands at {st.transform.InverseTransformPoint(stageObjects[i].transform.TransformPoint(stageObjects[i].sharedMesh.bounds.center)):0.00} size {stageObjects[i].sharedMesh.bounds.size:0.00} in root space, body {st.transform.InverseTransformPoint(bodyFilter.transform.TransformPoint(body.bounds.center)):0.00}]");
                }
                var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null && st.BuildStates != null && st.BuildStates.Count > 1)
                {
                    int last = -1;
                    for (int bi = st.BuildStates.Count - 1; bi >= 0; bi--) if (((Rendering.DrawData)field.GetValue(st.BuildStates[bi])).IsValid()) { last = bi; break; }
                    for (int bi = 0; bi < last; bi++)
                    {
                        var dd = (Rendering.DrawData)field.GetValue(st.BuildStates[bi]);
                        if (!dd.IsValid()) continue;
                        float fraction = (bi + 1f) / (last + 1f);
                        bool byDesign = designed != null && designed.Length == last;
                        dd.mesh = byDesign ? Designed(bi, st.PrefabName + "_drawstage" + bi) : Upto(fraction, st.PrefabName + "_drawstage" + bi); dd.materials = mats;
                        field.SetValue(st.BuildStates[bi], dd);
                        done.Add(byDesign ? $"draw data {bi} designed" : $"draw data {bi} to {fraction:0.00}");
                    }
                }
                Plugin.Debug($"Machine art: {st.PrefabName} construction stages from our body: {(done.Count > 0 ? string.Join("; ", done) : "none found")} ({st.BuildStates?.Count ?? 0} build states); {dropped} floating triangles dropped{(pickedNote.Count > 0 ? "; " + string.Join("; ", pickedNote) : "")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: construction stages for {st?.PrefabName} not made: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Puts copies of another vanilla machine's parts on this one, as plain drawn objects (their colliders, animators and scripts are
        /// removed): the game's own export doors on a machine whose donor has none (the Advanced Furnace's 'Open1' and 'Open2' on the Leach
        /// Tank's outlet). Each part's place on its own machine, in that machine's root space, is turned and then shifted (root space here).
        /// They stay shut: nothing drives them.
        /// </summary>
        public static void CopyParts(Structure st, Thing source, Quaternion turn, Vector3 shift, params string[] names)
        {
            try
            {
                if (st == null) return;
                if (source == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName}: source prefab for copied parts not found."); return; }
                var srcRoot = source.transform; var root = st.transform;
                foreach (var name in names)
                {
                    var part = source.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name && x != srcRoot);
                    if (part == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {source.PrefabName} has no part '{name}' to copy onto {st.PrefabName}."); continue; }
                    var was = srcRoot.InverseTransformPoint(part.position);
                    var wasRot = Quaternion.Inverse(srcRoot.rotation) * part.rotation;
                    var copy = UnityEngine.Object.Instantiate(part.gameObject, root);
                    copy.name = "Regolith" + name;
                    foreach (var c in copy.GetComponentsInChildren<Component>(true))
                        if (!(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer)) UnityEngine.Object.DestroyImmediate(c);
                    copy.transform.position = root.TransformPoint(turn * was + shift);
                    copy.transform.rotation = root.rotation * (turn * wasRot);
                    copy.transform.localScale = part.lossyScale;
                    copy.SetActive(true);
                    var r = copy.GetComponent<MeshRenderer>();
                    Plugin.Debug($"Machine art: {st.PrefabName} got a copy of {source.PrefabName}/{name}: root space {was:0.000} -> {turn * was + shift:0.000}; materials [{(r != null ? string.Join(", ", r.sharedMaterials.Select(m => m == null ? "none" : m.name)) : "no renderer")}].");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: parts not copied onto {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// The prefab side of a real solids output (Patches/RegolithExport.cs): an export slot whose item shows at <paramref name="slotAt"/>,
        /// a Chute/Output connection in the chute cell at <paramref name="chuteCell"/> facing back into the machine, and the port that
        /// swings the two copied door leaves (children named <paramref name="leafA"/> and <paramref name="leafB"/>, direct children of the
        /// root as CopyParts leaves them) about vertical hinges at the given pivots. All positions are root space.
        /// </summary>
        /// <param name="convertType">With <paramref name="convertRole"/>: instead of adding a connection, an existing one the machine must not
        /// have (the Precast Plant's liquid output) is turned into the Chute/Output, in place, so no other connection's index changes.</param>
        public static void AddExport(Structure st, Vector3 slotAt, Vector3 chuteCell, Vector3 intoMachine, string leafA, Vector3 pivotA, float swingA, string leafB, Vector3 pivotB, float swingB,
            string convertType = null, string convertRole = null)
        {
            try
            {
                if (st == null) return;
                if (!(st is SmallGrid grid)) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} is not a small-grid structure; no export added."); return; }
                var root = st.transform;
                var slotGo = new GameObject("RegolithExportSlot"); slotGo.transform.SetParent(root, false); slotGo.transform.localPosition = slotAt;
                var used = new HashSet<InteractableType>(st.Slots.Select(s => s.Action).Concat(st.Interactables.Select(i => i.Action)));
                var action = new[] { InteractableType.Slot2, InteractableType.Slot3, InteractableType.Slot4, InteractableType.Slot5 }.First(a => !used.Contains(a));
                st.Slots.Add(new Slot { StringKey = "Export", Type = Slot.Class.None, Location = slotGo.transform, Parent = st, Action = action, IsInteractable = false, IsSwappable = false });

                var connGo = new GameObject("RegolithChuteOutputConnection"); connGo.transform.SetParent(root, false); connGo.layer = st.gameObject.layer;
                // Exactly at the centre of the chute's cell, as the Advanced Furnace's own export is (its doors are the ones copied here).
                // The game pairs connections by rounding this point to the small grid (Connection.LocalGrid) and the point half a metre
                // along its forward (FacingGrid), so the centre is the snap point with the most margin; 0.15 short, as it was, also
                // rounded correctly but with 10 cm to spare.
                connGo.transform.localPosition = chuteCell;
                connGo.transform.localRotation = Quaternion.LookRotation(intoMachine, Vector3.up);
                int connIndex; string how;
                var old = convertType == null ? null : grid.OpenEnds.FirstOrDefault(c => c.ConnectionType.ToString() == convertType && c.ConnectionRole.ToString() == convertRole);
                if (old != null)
                {
                    // The donor class also names this connection in a field of its own (DeviceInputOutput.InputConnection2 = the chamber's heat
                    // input, OutputConnection = the purifier's liquid output). Left set, the machine would still call it "Heat connection" in its
                    // tooltip and look for a pipe network on it. Clear every such field that is this connection or a copy at the same place.
                    var oldTransform = old.Transform; var cleared = new List<string>();
                    for (var ty = st.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                        foreach (var f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            if (f.FieldType != typeof(Connection)) continue;
                            var c = f.GetValue(st) as Connection;
                            if (c == null || !(ReferenceEquals(c, old) || (oldTransform != null && c.Transform == oldTransform))) continue;
                            if (!ReferenceEquals(c, old) && c.Collider != null) c.Collider.enabled = false;
                            EmptyField(grid, f); cleared.Add(f.Name);
                        }
                    if (old.Collider != null) { old.Collider.enabled = false; old.Collider = null; } // its cursor target stays where the old connection was
                    old.ConnectionType = NetworkType.Chute; old.ConnectionRole = ConnectionRole.Output; old.Transform = connGo.transform;
                    connIndex = grid.OpenEnds.IndexOf(old); how = $"converted from {convertType}/{convertRole}; donor fields cleared: {(cleared.Count > 0 ? string.Join(", ", cleared) : "none")}";
                }
                else
                {
                    if (convertType != null) Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no {convertType}/{convertRole} connection to convert; a Chute/Output was added instead.");
                    grid.OpenEnds.Add(new Connection(grid) { ConnectionType = NetworkType.Chute, ConnectionRole = ConnectionRole.Output, Transform = connGo.transform });
                    connIndex = grid.OpenEnds.Count - 1; how = "added";
                }

                var portGo = new GameObject("RegolithExportPort"); portGo.transform.SetParent(root, false);
                var port = portGo.AddComponent<Murk.Regolith.Patches.RegolithExportPort>();
                port.SlotIndex = st.Slots.Count - 1; port.ConnectionIndex = connIndex;
                port.LeafA = root.Find(leafA); port.LeafB = root.Find(leafB);
                port.PivotA = pivotA; port.PivotB = pivotB; port.SwingA = swingA; port.SwingB = swingB; port.DropAt = chuteCell;
                if (port.LeafA != null) { port.ClosedPosA = port.LeafA.localPosition; port.ClosedRotA = port.LeafA.localRotation; }
                if (port.LeafB != null) { port.ClosedPosB = port.LeafB.localPosition; port.ClosedRotB = port.LeafB.localRotation; }
                Plugin.Debug($"Export added to {st.PrefabName}: slot {port.SlotIndex} ({action}) at {slotAt:0.00}; connection {port.ConnectionIndex} of {grid.OpenEnds.Count} (Chute/Output, {how}) at {connGo.transform.localPosition:0.00} facing {intoMachine:0.0}; door leaves {(port.LeafA != null ? leafA : "MISSING " + leafA)}, {(port.LeafB != null ? leafB : "MISSING " + leafB)}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: export not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Moves named parts of a machine by <paramref name="shift"/> in root space, each once: a part that hangs under another moved part
        /// is carried by it and is not shifted again (the donor's hierarchy is not known for every body). Slot locations that stood at a
        /// moved part's old place and were not carried are moved too. For a bin or a door pair that goes to another cell on a machine
        /// designed from scratch (Kroll Retort, Chlorinator); the chute connection is moved separately (MoveConnection).
        /// </summary>
        /// <summary>Set before MoveGroup for a donor whose moved parts are driven at run time (the Advanced Furnace's bin): the parts are not moved on the prefab
        /// but given a RegolithOffset, which re-applies the shift after whatever drives them. On the Kroll Retort and the Chlorinator the prefab's bin was moved
        /// (the log showed it and its click zone a metre up) and in game the bin, the ore in it and the Import box all stood at the donor's place: something
        /// puts the bin back every frame, which a move on the prefab cannot survive.</summary>
        public static bool MoveByOffset;
        public static void MoveGroup(Structure st, Vector3 shift, params string[] names)
        {
            try
            {
                if (st == null) return;
                var root = st.transform;
                var all = st.GetComponentsInChildren<Transform>(true);
                var picked = names.Select(n => all.FirstOrDefault(t => t.name == n && t != root)).Where(t => t != null).ToList();
                var missing = names.Where(n => !picked.Any(t => t.name == n)).ToList();
                bool Carried(Transform t) { for (var p = t.parent; p != null && p != root; p = p.parent) if (picked.Contains(p)) return true; return false; }
                var slotWas = st.Slots.Select(s => s?.Location != null ? root.InverseTransformPoint(s.Location.position) : Vector3.zero).ToList();
                var oldPlaces = new List<Vector3>(); var moved = new List<string>();
                // Click zones go with the parts (on the Kroll Retort and the Chlorinator the red Import box and its click zone
                // stayed where the donor's bin had been, below the moved feed housing). A slot's click zone is its own collider, often a box on the ROOT
                // object with an offset centre, so moving the bin's objects and the slot's Location left it behind. Every interactable whose collider
                // sits by a moved part or a moved slot is shifted too, unless a moved part already carries it.
                Vector3 ZoneCentre(Collider c) => root.InverseTransformPoint(c is BoxCollider zb ? c.transform.TransformPoint(zb.center) : c.transform.position);
                var zoneWas = st.Interactables.Select(i => i?.Collider != null ? ZoneCentre(i.Collider) : Vector3.zero).ToList();
                foreach (var t in picked)
                {
                    oldPlaces.Add(root.InverseTransformPoint(t.position));
                    if (Carried(t)) { moved.Add(t.name + " (carried)"); continue; }
                    if (MoveByOffset)
                    {
                        var off = t.gameObject.GetComponent<RegolithOffset>() ?? t.gameObject.AddComponent<RegolithOffset>();
                        off.Shift = t.parent != null ? t.parent.InverseTransformVector(root.TransformVector(shift)) : shift;
                        moved.Add(t.name + " (by offset at run time)"); continue;
                    }
                    t.position = root.TransformPoint(root.InverseTransformPoint(t.position) + shift); moved.Add(t.name);
                }
                int slots = 0;
                for (int i = 0; i < st.Slots.Count; i++)
                {
                    var loc = st.Slots[i]?.Location;
                    if (loc == null || !oldPlaces.Any(o => (o - slotWas[i]).sqrMagnitude < 0.09f)) continue;
                    if (picked.Any(p => loc == p || loc.IsChildOf(p))) { slots++; continue; } // hangs under a moved part: goes with it
                    if ((root.InverseTransformPoint(loc.position) - slotWas[i]).sqrMagnitude > 0.0001f) { slots++; continue; } // already carried
                    loc.position = root.TransformPoint(slotWas[i] + shift); slots++;
                }
                var zones = new List<string>(); var doneColliders = new HashSet<Collider>();
                for (int i = 0; i < st.Interactables.Count; i++)
                {
                    var zone = st.Interactables[i]; var c = zone?.Collider;
                    if (c == null || doneColliders.Contains(c)) continue;
                    bool near = oldPlaces.Any(o => (o - zoneWas[i]).sqrMagnitude < 0.2f) || Enumerable.Range(0, st.Slots.Count).Any(k => st.Slots[k]?.Location != null && (slotWas[k] - zoneWas[i]).sqrMagnitude < 0.2f && (root.InverseTransformPoint(st.Slots[k].Location.position) - slotWas[k]).sqrMagnitude > 0.0001f);
                    if (!near) continue;
                    doneColliders.Add(c);
                    if (picked.Any(p => c.transform == p || c.transform.IsChildOf(p)) || (ZoneCentre(c) - zoneWas[i]).sqrMagnitude > 0.0001f) { zones.Add($"{zone.Action} on '{c.name}' (carried)"); continue; }
                    if (c.transform == root && c is BoxCollider rb) { rb.center += shift; zone.Bounds = new Bounds(zone.Bounds.center + shift, zone.Bounds.size); }
                    else if (c.transform == root) { zones.Add($"{zone.Action} on the root, a {c.GetType().Name}: NOT MOVED"); continue; }
                    else c.transform.position = root.TransformPoint(root.InverseTransformPoint(c.transform.position) + shift);
                    zones.Add($"{zone.Action} on '{c.name}' {zoneWas[i]:0.00} -> {ZoneCentre(c):0.00}");
                }
                Plugin.Debug($"Machine art: {st.PrefabName} parts moved by {shift:0.00}: {string.Join(", ", moved)}; {slots} slot locations with them; click zones: {(zones.Count > 0 ? string.Join(", ", zones) : "none near")}{(missing.Count > 0 ? "; NOT FOUND: " + string.Join(", ", missing) : "")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: parts of {st?.PrefabName} not moved: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Turns named parts of a machine about the root's vertical axis through its origin (new place = turn * old, in root space), each once,
        /// with everything that belongs to them: a part hanging under a turned part is carried; slot locations, the import zone, input trigger
        /// and conveyor place of an importing device, and click zones that stood at a turned part's old place are turned too. For the Water
        /// Purifier's bin on the Paddle Dryer, which faces the hopper's end. Every turned object is turned on the prefab AND given a
        /// RegolithPose, which turns it again whenever the game writes its place (an animator put the Advanced Furnace's bin back at run
        /// time; whether this donor has one is not known). The log line lists what turned, from where to where, and the machine's animators.
        /// </summary>
        public static void TurnGroup(Structure st, Quaternion turn, params string[] names)
        {
            try
            {
                if (st == null) return;
                var root = st.transform;
                var all = st.GetComponentsInChildren<Transform>(true);
                var picked = names.Select(n => all.FirstOrDefault(t => t.name == n && t != root)).Where(t => t != null).ToList();
                var missing = names.Where(n => !picked.Any(t => t.name == n)).ToList();
                Vector3 At(Transform t) => root.InverseTransformPoint(t.position);
                Vector3 ZoneCentre(Collider c) => root.InverseTransformPoint(c is BoxCollider zb ? c.transform.TransformPoint(zb.center) : c.transform.position);
                // Where a part IS, not where its object's origin is (a part's mesh may be modelled far from its origin): the middle of its mesh or collider.
                Vector3 Middle(Transform t)
                {
                    var mf = t.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) return root.InverseTransformPoint(t.TransformPoint(mf.sharedMesh.bounds.center));
                    var col = t.GetComponent<Collider>(); return col != null ? ZoneCentre(col) : At(t);
                }
                var oldPlaces = picked.Select(Middle).ToList();
                var slotWas = st.Slots.Select(sl => sl?.Location != null ? At(sl.Location) : Vector3.zero).ToList();
                var zoneWas = st.Interactables.Select(i => i?.Collider != null ? ZoneCentre(i.Collider) : Vector3.zero).ToList();
                bool Near(Vector3 p, float sq) => oldPlaces.Any(o => (o - p).sqrMagnitude < sq);
                var done = new HashSet<Transform>(); var report = new List<string>();
                void Turn(Transform t, string what)
                {
                    if (t == null) return;
                    if (t == root) { report.Add($"{what} is on the root: NOT TURNED"); return; }
                    if (done.Contains(t)) return;
                    for (var up = t.parent; up != null && up != root; up = up.parent)
                        if (done.Contains(up)) { report.Add($"{what} '{t.name}' (carried by '{up.name}')"); return; }
                    var parent = t.parent != null ? t.parent : root;
                    var was = At(t);
                    var parentTurn = Quaternion.Inverse(root.rotation) * parent.rotation;          // the parent's rotation as the root sees it
                    var local = Quaternion.Inverse(parentTurn) * turn * parentTurn;                 // the turn as the parent sees it
                    Vector3 Map(Vector3 lp) => parent.InverseTransformPoint(root.TransformPoint(turn * root.InverseTransformPoint(parent.TransformPoint(lp))));
                    var offset = Map(Vector3.zero);
                    float drift = (Map(t.localPosition) - (local * t.localPosition + offset)).magnitude;   // 0 unless the parent is scaled unevenly
                    t.localPosition = Map(t.localPosition); t.localRotation = local * t.localRotation;
                    var pose = t.gameObject.GetComponent<RegolithPose>() ?? t.gameObject.AddComponent<RegolithPose>();
                    pose.Turn = local; pose.Offset = offset; pose.SetPos = t.localPosition; pose.SetRot = t.localRotation; pose.Has = true;
                    done.Add(t);
                    report.Add($"{what} '{t.name}' origin {was:0.00} -> {At(t):0.00}, middle {Middle(t):0.00} (parent '{parent.name}', children [{string.Join(", ", t.Cast<Transform>().Select(c => c.name))}]{(drift > 0.001f ? $", DRIFT {drift:0.000}" : "")})");
                }
                foreach (var t in picked) Turn(t, "part");
                for (int i = 0; i < st.Slots.Count; i++)
                {
                    var loc = st.Slots[i]?.Location;
                    if (loc != null && Near(slotWas[i], 0.09f)) Turn(loc, $"slot {i} place");
                }
                if (st is Assets.Scripts.Objects.Pipes.DeviceInputOutputImport imp)
                {
                    if (imp.ImportTrigger != null) Turn(imp.ImportTrigger.transform, "input trigger"); else report.Add("no input trigger");
                    if (imp.ImportConveyorPosition != null) Turn(imp.ImportConveyorPosition, "conveyor place"); else report.Add("no conveyor place");
                    if (imp.ImportZone != null && imp.ImportZone.transform != root) Turn(imp.ImportZone.transform, "import zone");
                    else report.Add(imp.ImportZone == null ? "no import zone" : "import zone on the root (see click zones)");
                    report.Add($"BaseAnimator {(imp.BaseAnimator != null ? $"'{imp.BaseAnimator.name}'" : "none")}, ImportAnimationComponent {(imp.ImportAnimationComponent != null ? $"on '{imp.ImportAnimationComponent.name}'" : "none")}, import layer {imp.ImportLayerIndex}");
                }
                var doneColliders = new HashSet<Collider>();
                for (int i = 0; i < st.Interactables.Count; i++)
                {
                    var zone = st.Interactables[i]; var c = zone?.Collider;
                    if (c == null || doneColliders.Contains(c) || !Near(zoneWas[i], 0.2f)) continue;
                    doneColliders.Add(c);
                    if (c.transform == root && c is BoxCollider rb)
                    {
                        var size = turn * rb.size; rb.center = turn * rb.center; rb.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                        zone.Bounds = new Bounds(rb.center, rb.size);
                        report.Add($"click zone {zone.Action} on the root {zoneWas[i]:0.00} -> {ZoneCentre(c):0.00}");
                    }
                    else Turn(c.transform, $"click zone {zone.Action} on");
                }
                var animators = st.GetComponentsInChildren<Animator>(true);
                Plugin.Log.LogInfo($"[Regolith] Machine art: {st.PrefabName} parts turned by {turn.eulerAngles.y:0} degrees about the vertical: {string.Join("; ", report)}; animators: {(animators.Length > 0 ? string.Join(", ", animators.Select(a => $"'{a.name}' ({(a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : "no controller")}, {(a.enabled ? "on" : "off")})")) : "none")}{(missing.Count > 0 ? "; NOT FOUND: " + string.Join(", ", missing) : "")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: parts of {st?.PrefabName} not turned: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Audit line: every collider under a machine (object, kind, trigger or solid, on or off, centre and size in root space). Read it
        /// when something invisible blocks the player or a chute: a donor's solid colliders on its children are not switched off by SetCollision.</summary>
        public static void DescribeColliders(Structure st)
        {
            try
            {
                if (st == null) return;
                var root = st.transform;
                string One(Collider c)
                {
                    var b = c is BoxCollider bx ? new Bounds(bx.center, bx.size) : c is MeshCollider mc && mc.sharedMesh != null ? mc.sharedMesh.bounds : c is SphereCollider sp ? new Bounds(sp.center, Vector3.one * sp.radius * 2f) : new Bounds(Vector3.zero, Vector3.zero);
                    var lo = Vector3.positiveInfinity; var hi = Vector3.negativeInfinity;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                        var q = root.InverseTransformPoint(c.transform.TransformPoint(corner)); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q);
                    }
                    return $"'{c.name}' {c.GetType().Name}{(c is MeshCollider m2 ? $" (mesh {(m2.sharedMesh != null ? m2.sharedMesh.name : "none")})" : "")} {(c.isTrigger ? "trigger" : "SOLID")}{(c.enabled && c.gameObject.activeSelf ? "" : " off")} x {lo.x:0.00}..{hi.x:0.00} y {lo.y:0.00}..{hi.y:0.00} z {lo.z:0.00}..{hi.z:0.00}";
                }
                Plugin.Log.LogInfo($"[Regolith] Colliders of {st.PrefabName}: {string.Join(" | ", st.GetComponentsInChildren<Collider>(true).Select(One))}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Colliders of {st?.PrefabName} not listed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Gives a machine another starting colour, still repaintable: the game takes a thing's default colour from its PaintableMaterial
        /// (decompiled Thing: CustomColor = GameManager.GetColorSwatch(PaintableMaterial), and only renderer slots wearing that material are
        /// repainted). So every slot wearing the old paint material is given the new one, and PaintableMaterial with it. Call it after
        /// ReplaceMeshes (which finds the paint slot by the old material) and before the stages and ghost are made. PROBE: not yet seen in game.
        /// </summary>
        public static void SetDefaultColour(Structure st, Material colour)
        {
            try
            {
                if (st == null || colour == null || st.PaintableMaterial == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: default colour of {st?.PrefabName} not changed (new material {colour != null}, PaintableMaterial {st?.PaintableMaterial != null})."); return; }
                var old = st.PaintableMaterial; int slots = 0;
                foreach (var r in st.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials; bool any = false;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] == old) { mats[i] = colour; any = true; slots++; }
                    if (any) r.sharedMaterials = mats;
                }
                st.PaintableMaterial = colour;
                Plugin.Debug($"Machine art: {st.PrefabName} default colour {old.name} -> {colour.name} ({slots} renderer slots).");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: default colour of {st?.PrefabName} not changed: {e.GetType().Name}: {e.Message}"); }
        }

        private static Newtonsoft.Json.Linq.JArray _wreckRecipes;
        private static readonly int[][] WreckScorch = { new[] { 3, 6 }, new[] { 3, 6 }, new[] { 1, 6 }, new[] { 7, 7 }, new[] { 4, 6 } };

        /// <summary>The hash both wreck makers use (here and Art/blender/make_wrecks.py), so the review sheet shows what the game builds.</summary>
        private static double WreckNoise(double x, double y, double z, double k)
        {
            double v = Math.Sin(x * 12.9898 + y * 78.233 + z * 37.719 + k * 4.581) * 43758.5453;
            return v - Math.Floor(v);
        }

        /// <summary>
        /// The broken-state model of a machine, made from its own finished body by the recipe in Art/Machines/wrecks.json (design, rules
        /// and the meaning of each op: the header of Art/blender/make_wrecks.py, which draws the same thing for review). Nothing is moved
        /// as a loose part: vertices are deformed in place, regions removed, faces scorched, so the wreck is one connected thing in the
        /// machine's own shape and its own failure mode. The mesh goes on the object each broken build state switches on: the donor's own
        /// where the donor has broken states, otherwise the one AddBrokenStates makes. Call it last, when the body is final.
        /// </summary>
        public static void BrokenFromBody(Structure st)
        {
            try
            {
                if (st == null) return;
                if (_wreckRecipes == null)
                {
                    var path = Path.Combine(Folder, "wrecks.json");
                    _wreckRecipes = File.Exists(path) ? Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(path)) : new Newtonsoft.Json.Linq.JArray();
                    if (_wreckRecipes.Count == 0) Plugin.Log.LogWarning($"[Regolith] Wrecks: no recipes ({path} {(File.Exists(path) ? "is empty" : "is missing")}).");
                }
                var rec = _wreckRecipes.FirstOrDefault(r => (string)r["prefab"] == st.PrefabName) as Newtonsoft.Json.Linq.JObject;
                if (rec == null) return;
                string bodyChild = (string)rec["bodyChild"];
                MeshFilter bodyFilter = string.IsNullOrEmpty(bodyChild) ? st.GetComponent<MeshFilter>() : st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == bodyChild);
                var bodyRenderer = bodyFilter != null ? bodyFilter.GetComponent<MeshRenderer>() : null;
                var body = bodyFilter != null ? bodyFilter.sharedMesh : null;
                if (body == null || bodyRenderer == null || !body.isReadable) { Plugin.Log.LogWarning($"[Regolith] Wrecks: {st.PrefabName} not made (no readable body mesh)."); return; }
                if (st.BrokenBuildStates == null || st.BrokenBuildStates.Count == 0) AddBrokenStates(st, 1);
                int states = st.BrokenBuildStates?.Count ?? 0;
                if (states == 0) { Plugin.Log.LogWarning($"[Regolith] Wrecks: {st.PrefabName} has no broken state to carry a wreck."); return; }

                var P0 = body.vertices; var uv0 = body.uv; var mats = bodyRenderer.sharedMaterials;
                var subs = new int[body.subMeshCount][]; var kinds = new float[body.subMeshCount]; // palette cells across the texture: 16 on a colour atlas, 8 on spaceships_dif, 0 = leave alone
                for (int s = 0; s < subs.Length; s++)
                {
                    subs[s] = body.GetTriangles(s);
                    var tex = s < mats.Length && mats[s] != null && mats[s].mainTexture != null ? mats[s].mainTexture.name : "";
                    kinds[s] = tex.StartsWith("color_", StringComparison.OrdinalIgnoreCase) ? 16f : tex.IndexOf("spaceships", StringComparison.OrdinalIgnoreCase) >= 0 ? 8f : 0f;
                }
                float[] Num(Newtonsoft.Json.Linq.JToken t) => t == null ? null : t.Select(x => (float)x).ToArray();
                bool InBox(Vector3 p, float[] b) => p.x >= b[0] && p.x <= b[1] && p.y >= b[2] && p.y <= b[3] && p.z >= b[4] && p.z <= b[5];
                var made = new List<string>();
                for (int state = 0; state < states; state++)
                {
                    int level = states == 1 ? 99 : state;
                    var P = (Vector3[])P0.Clone();
                    var ops = rec["ops"].Where(o => ((int?)o["level"] ?? 0) <= level).ToList();
                    var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>[subs.Length];
                    // vertex ops first (on the original positions), then the faces
                    foreach (var o in ops)
                    {
                        string op = (string)o["op"];
                        if (op == "collapse")
                        {
                            var b = Num(o["box"]); float bas = (float)o["base"], fac = (float)o["factor"], cr = (float?)o["crumple"] ?? 0f; var lean = Num(o["lean"]) ?? new[] { 0f, 0f };
                            for (int v = 0; v < P0.Length; v++)
                            {
                                var p = P0[v]; if (!InBox(p, b) || p.y <= bas) continue;
                                float t = p.y - bas, w = Mathf.Min(1f, t * 2f);
                                P[v].y = bas + t * fac;
                                P[v].x += lean[0] * t + (float)((WreckNoise(p.x, p.y, p.z, 1) - 0.5) * 2 * cr * w);
                                P[v].z += lean[1] * t + (float)((WreckNoise(p.x, p.y, p.z, 2) - 0.5) * 2 * cr * w);
                            }
                        }
                        else if (op == "blast")
                        {
                            var c = Num(o["at"]); float rad = (float)o["radius"], push = (float)o["push"]; var cv = new Vector3(c[0], c[1], c[2]);
                            for (int v = 0; v < P0.Length; v++)
                            {
                                var d = P0[v] - cv; float L = d.magnitude; if (L >= rad || L < 1e-5f) continue;
                                float w = (1f - L / rad) * (1f - L / rad) * (float)(0.6 + 0.8 * WreckNoise(P0[v].x, P0[v].y, P0[v].z, 3));
                                P[v] += d / L * push * w;
                            }
                        }
                    }
                    int gone = 0, scorched = 0, doubledCount = 0;
                    for (int s = 0; s < subs.Length; s++)
                    {
                        tris[s] = new List<int>(); var t = subs[s];
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            int a = t[k], b2 = t[k + 1], c2 = t[k + 2];
                            Vector3 pa = P0[a], pb = P0[b2], pc = P0[c2], cen = (pa + pb + pc) / 3f;
                            bool isGone = false, dbl = false; int[] cell = null;
                            foreach (var o in ops)
                            {
                                string op = (string)o["op"];
                                if (op == "remove") { var b = Num(o["box"]); if (InBox(pa, b) && InBox(pb, b) && InBox(pc, b)) isGone = true; }
                                else if (op == "blast")
                                {
                                    var c = Num(o["at"]); var cv = new Vector3(c[0], c[1], c[2]); float hole = (float?)o["hole"] ?? 0f, rad = (float)o["radius"];
                                    float da = (pa - cv).magnitude, db = (pb - cv).magnitude, dc = (pc - cv).magnitude;
                                    if (hole > 0f && Mathf.Max(da, Mathf.Max(db, dc)) < hole) isGone = true;
                                    else if (hole > 0f && Mathf.Min(da, Mathf.Min(db, dc)) < rad * 0.8f) dbl = true;
                                }
                                else if (op == "scorch")
                                {
                                    bool inside = o["box"] != null ? InBox(cen, Num(o["box"])) : (cen - new Vector3((float)o["at"][0], (float)o["at"][1], (float)o["at"][2])).magnitude < (float)o["radius"];
                                    if (!inside) continue;
                                    double cx = Math.Floor(cen.x / 0.16), cy = Math.Floor(cen.y / 0.16), cz = Math.Floor(cen.z / 0.16);
                                    if (WreckNoise(cx, cy, cz, 5) < (double)(float)o["prob"]) cell = WreckScorch[(int)(WreckNoise(cx, cy, cz, 6) * WreckScorch.Length) % WreckScorch.Length];
                                }
                            }
                            if (isGone) { gone++; continue; }
                            Vector2 U(int i) => cell != null && kinds[s] > 0f ? new Vector2((cell[0] + 0.5f) / kinds[s], (cell[1] + 0.5f) / kinds[s]) : (i < uv0.Length ? uv0[i] : Vector2.zero);
                            if (cell != null) scorched++;
                            int n = verts.Count;
                            verts.Add(P[a]); verts.Add(P[b2]); verts.Add(P[c2]); uvs.Add(U(a)); uvs.Add(U(b2)); uvs.Add(U(c2));
                            tris[s].Add(n); tris[s].Add(n + 1); tris[s].Add(n + 2);
                            if (dbl)
                            {   // the inside of a torn vessel: the same triangle facing the other way, black
                                doubledCount++; n = verts.Count; var dark = kinds[s] > 0f ? new Vector2(7.5f / kinds[s], 7.5f / kinds[s]) : U(a);
                                verts.Add(P[c2]); verts.Add(P[b2]); verts.Add(P[a]); uvs.Add(dark); uvs.Add(dark); uvs.Add(dark);
                                tris[s].Add(n); tris[s].Add(n + 1); tris[s].Add(n + 2);
                            }
                        }
                    }
                    var mesh = new Mesh { name = st.PrefabName + "_broken" + state };
                    if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.subMeshCount = subs.Length;
                    for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(tris[s], s);
                    mesh.RecalculateNormals(); mesh.RecalculateBounds();
                    var linked = st.BrokenBuildStates[state].BuildState?.LinkedGameObjects;
                    var target = linked?.Where(g => g != null).Select(g => g.GetComponent<MeshFilter>()).FirstOrDefault(f => f != null);
                    if (target == null) { made.Add($"state {state}: NO object with a mesh to put it on"); continue; }
                    target.sharedMesh = mesh;
                    var tr = target.GetComponent<MeshRenderer>(); if (tr != null) tr.sharedMaterials = mats;
                    made.Add($"state {state} on '{target.name}': {verts.Count / 3} triangles, {gone} removed, {scorched} scorched, {doubledCount} doubled");
                }
                Plugin.Debug($"Wreck of {st.PrefabName} ({(string)rec["mode"]}): {string.Join("; ", made)}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Wreck of {st?.PrefabName} not made: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Audit line for the wreckage work: what a structure shows when it is broken. The game keeps a list of broken build states, each
        /// with the objects it switches on (decompiled Structure.BrokenBuildStates, LinkedGameObjects); a clone inherits its donor's, so
        /// the broken machine wears the DONOR's wrecked mesh until we replace it. Logged once per Regolith structure at registration.
        /// </summary>
        public static void DescribeBroken(Structure st)
        {
            try
            {
                if (st == null) return;
                var states = st.BrokenBuildStates;
                var parts = new List<string>();
                if (states != null)
                    for (int i = 0; i < states.Count; i++)
                    {
                        var linked = states[i].BuildState?.LinkedGameObjects;
                        parts.Add($"state {i}: " + (linked == null || linked.Count == 0 ? "no objects" : string.Join(", ", linked.Select(g =>
                        {
                            if (g == null) return "null";
                            var mf = g.GetComponent<MeshFilter>(); var r = g.GetComponent<Renderer>();
                            return $"{g.name} (mesh {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " " + mf.sharedMesh.vertexCount + "v" : "none")}; materials {(r != null ? string.Join("/", r.sharedMaterials.Select(m => m == null ? "none" : m.name)) : "none")})";
                        }))));
                    }
                Plugin.Debug($"Broken states of {st.PrefabName} ({st.GetType().Name}, wreckage {(st is IWreckage ? "IWreckage" : "none")}, indestructible {st.Indestructable}): {(parts.Count > 0 ? string.Join("; ", parts) : "NONE: it is removed outright when destroyed")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Broken states of {st?.PrefabName} not read: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Takes a connection off a machine that has no use for it (the Advanced Furnace's liquid output on the Chlorinator): out of
        /// the connection list, out of the device's own connection fields, and its cursor target switched off.</summary>
        public static void RemoveConnection(Structure st, string type, string role)
        {
            try
            {
                if (!(st is SmallGrid grid)) return;
                var old = grid.OpenEnds.FirstOrDefault(c => c.ConnectionType.ToString() == type && c.ConnectionRole.ToString() == role);
                if (old == null) { Plugin.Log.LogWarning($"[Regolith] Machine art: {st.PrefabName} has no {type}/{role} connection to remove."); return; }
                var cleared = new List<string>();
                for (var ty = st.GetType(); ty != null && ty != typeof(MonoBehaviour); ty = ty.BaseType)
                    foreach (var f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.FieldType != typeof(Connection)) continue;
                        var c = f.GetValue(st) as Connection;
                        if (c == null || !(ReferenceEquals(c, old) || (old.Transform != null && c.Transform == old.Transform))) continue;
                        EmptyField(grid, f); cleared.Add(f.Name);
                    }
                if (old.Collider != null) old.Collider.enabled = false;
                grid.OpenEnds.Remove(old);
                Plugin.Debug($"Machine art: {st.PrefabName} connection {type}/{role} removed (fields cleared: {(cleared.Count > 0 ? string.Join(", ", cleared) : "none")}); connections now {grid.OpenEnds.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: connection {type}/{role} of {st?.PrefabName} not removed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Replaces a machine's solid collision with boxes of our own (root space), for a body that no longer has the donor's shape. The
        /// donor's solid colliders on its root are switched off; triggers (click zones, slots, ports) are left alone. The first box is put
        /// on the root's own first box collider, which the game reads for placement; the rest go on a child.
        /// </summary>
        public static void SetCollision(Structure st, params Bounds[] boxes)
        {
            try
            {
                if (st == null || boxes.Length == 0) return;
                var own = st.GetComponents<Collider>().Where(c => !c.isTrigger).ToList();
                var first = own.OfType<BoxCollider>().FirstOrDefault();
                foreach (var c in own) if (c != first) c.enabled = false;
                int start = 0;
                if (first != null) { first.center = boxes[0].center; first.size = boxes[0].size; start = 1; }
                var go = new GameObject("RegolithCollision"); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                for (int i = start; i < boxes.Length; i++) { var bc = go.AddComponent<BoxCollider>(); bc.center = boxes[i].center; bc.size = boxes[i].size; }
                Plugin.Debug($"Machine art: {st.PrefabName} collision replaced: {boxes.Length} boxes ({(first != null ? "the first on the root's own box collider" : "no root box collider: all on a child")}), {own.Count - (first != null ? 1 : 0)} donor colliders switched off, layer {LayerMask.LayerToName(go.layer)}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: collision of {st?.PrefabName} not replaced: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Adds a solid upright octagonal drum (root space, y up) to a machine whose body has grown below the donor's own colliders (the Basic
        /// Kiln's brick base, which runs down to the floor where the Furnace stops 0.75 above it). The donor's colliders are left as they are.
        /// The boxes go on the donor's solid collider's layer, so the cursor, the analyser tablet and thrown items meet the base as they
        /// meet the rest of the machine. An octagon of apothem <paramref name="apothem"/> is two boxes, one turned 45 degrees.
        /// </summary>
        public static void AddDrumCollision(Structure st, float y0, float y1, float apothem)
        {
            try
            {
                if (st == null) return;
                var donor = st.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => !c.isTrigger);
                var go = new GameObject("RegolithDrumCollision"); go.transform.SetParent(st.transform, false);
                go.layer = donor != null ? donor.gameObject.layer : st.gameObject.layer;
                var size = new Vector3(2f * apothem, y1 - y0, 2f * apothem); var centre = new Vector3(0f, (y0 + y1) / 2f, 0f);
                var a = go.AddComponent<BoxCollider>(); a.center = centre; a.size = size;
                var turned = new GameObject("RegolithDrumCollision45"); turned.transform.SetParent(go.transform, false);
                turned.layer = go.layer; turned.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                var b = turned.AddComponent<BoxCollider>(); b.center = centre; b.size = size;
                Plugin.Debug($"Machine art: {st.PrefabName} drum collision added: y {y0:0.00}..{y1:0.00}, apothem {apothem:0.00}, layer {LayerMask.LayerToName(go.layer)} (copied from '{(donor != null ? donor.name : "root")}').");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: drum collision of {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// A second liquid port for a machine on a DeviceInputOutput body that takes a liquid IN as well as giving one out (the Gas Absorber on
        /// the Advanced Furnace). The donor keeps its liquid OUTPUT (PipeLiquid/Output2, OutputConnection2); a new liquid connection is added,
        /// PipeLiquid/Input2, held in InputConnection2, so the game resolves InputNetwork2 from it (DeviceInputOutput.CheckConnections reads
        /// the four connection fields). Its cursor target is a copy of the donor's own liquid port's. Call it BEFORE moving the donor's port.
        /// PROBE: an added liquid inlet has not been tried in game (the Acid Plant's added port is a gas outlet).
        /// </summary>
        public static void AddLiquidInlet(Structure st, Vector3 at, Vector3 intoMachine)
        {
            try
            {
                if (st == null) return;
                var grid = st as SmallGrid; var dev = st as Assets.Scripts.Objects.Pipes.DeviceInputOutput;
                if (grid == null || dev == null) { Plugin.Log.LogWarning($"[Regolith] Liquid inlet: {st.PrefabName} is not a small-grid input/output device; none added."); return; }
                var liquidOut = grid.OpenEnds.FirstOrDefault(c => c.ConnectionType == NetworkType.PipeLiquid && c.Collider != null);
                if (liquidOut == null) { Plugin.Log.LogWarning($"[Regolith] Liquid inlet: {st.PrefabName} has no liquid port with a cursor target to copy; none added."); return; }
                var go = UnityEngine.Object.Instantiate(liquidOut.Collider.gameObject, st.transform);
                go.name = "RegolithLiquidInletConnection";
                go.transform.localPosition = at;
                go.transform.localRotation = Quaternion.LookRotation(intoMachine, Vector3.up);
                var collider = go.GetComponent<Collider>();
                grid.OpenEnds.Add(new Connection(grid) { ConnectionType = NetworkType.PipeLiquid, ConnectionRole = ConnectionRole.Input2, Transform = go.transform, Collider = collider });
                var was = dev.InputConnection2;
                dev.InputConnection2 = new Connection(grid) { ConnectionType = NetworkType.PipeLiquid, ConnectionRole = ConnectionRole.Input2, Transform = go.transform, Collider = collider };
                Plugin.Log.LogInfo($"[Regolith] Liquid inlet on {st.PrefabName}: PipeLiquid/Input2 added at {at:0.00} facing {intoMachine:0.0} (InputConnection2 was {(was != null ? was.ConnectionType + "/" + was.ConnectionRole : "empty")}; cursor target copied from '{liquidOut.Collider.name}'); connections now {grid.OpenEnds.Count}: {string.Join(", ", grid.OpenEnds.Select(c => c.ConnectionType + "/" + c.ConnectionRole))}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Liquid inlet for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Adds a pipe connection to a machine whose class has none (the Lead-Acid Battery on the Station Battery, an electrical device): a new
        /// open end of the given type and role at <paramref name="at"/> (root space, on the small grid as the donor's own connections are),
        /// <paramref name="intoMachine"/> pointing from the pipe into the machine. Its cursor target is a copy of a real pipe port's
        /// (<paramref name="template"/>: a prefab that has a connection of that type), so it has the layer, tag and trigger the game expects.
        /// No device field holds it: the behaviour code finds it in OpenEnds and reads Connection.GetPipe(). PROBE: whether the game lets a
        /// pipe join an open end on a device that is not a pipe device has not been seen.
        /// </summary>
        public static void AddPipeConnection(Structure st, Thing template, NetworkType type, ConnectionRole role, Vector3 at, Vector3 intoMachine, string name)
        {
            try
            {
                var grid = st as SmallGrid;
                if (grid == null) { Plugin.Log.LogWarning($"[Regolith] Added connection: {st?.PrefabName} is not a small-grid machine; none added."); return; }
                var source = (template as SmallGrid)?.OpenEnds?.FirstOrDefault(c => c != null && c.ConnectionType == type && c.Collider != null);
                if (source == null) { Plugin.Log.LogWarning($"[Regolith] Added connection: {template?.PrefabName ?? "no template"} has no {type} connection with a cursor target to copy; none added to {st.PrefabName}."); return; }
                var go = UnityEngine.Object.Instantiate(source.Collider.gameObject, st.transform);
                go.name = name;
                go.transform.localPosition = at;
                go.transform.localRotation = Quaternion.LookRotation(intoMachine, Vector3.up);
                var collider = go.GetComponent<Collider>();
                grid.OpenEnds.Add(new Connection(grid) { ConnectionType = type, ConnectionRole = role, Transform = go.transform, Collider = collider });
                Plugin.Debug($"Added connection on {st.PrefabName} ({st.GetType().Name}): {type}/{role} at {at:0.00} facing {intoMachine:0.0}, cursor target '{name}' copied from {template.PrefabName}'s '{source.Collider.name}' (layer {LayerMask.LayerToName(go.layer)}, tag {go.tag}, collider {(collider != null ? collider.GetType().Name : "none")}); connections now {grid.OpenEnds.Count}: {string.Join(", ", grid.OpenEnds.Select(c => c.ConnectionType + "/" + c.ConnectionRole))}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Added connection for {st?.PrefabName} failed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Boiler ports for a machine on a DeviceInputOutput body that is cooled by water in, steam out (the Acid Plant on the Advanced Furnace).
        /// The donor's liquid OUTPUT (PipeLiquid/Output2) becomes the water INLET: its role changes to Input2 and the device's InputConnection2
        /// field takes it over, so the game fills InputNetwork2 from it. A new gas connection is added for the steam: Pipe/Output2, in
        /// OutputConnection2, so OutputNetwork2 is the steam line. The device class resolves all four networks from those fields in
        /// CheckConnections (decompiled DeviceInputOutput), and the fields hold their own copies of the connections, as the donor's do.
        /// <paramref name="steamAt"/> is on the small grid as the donor's own pipe ports are (they sit 0.19 inside their pipe's cell);
        /// <paramref name="intoMachine"/> points from the pipe into the machine. PROBE: an added pipe connection has not been tried in game.
        /// </summary>
        public static void AddBoilerPorts(Structure st, Vector3 steamAt, Vector3 intoMachine)
        {
            try
            {
                if (st == null) return;
                var grid = st as SmallGrid; var dev = st as Assets.Scripts.Objects.Pipes.DeviceInputOutput;
                if (grid == null || dev == null) { Plugin.Log.LogWarning($"[Regolith] Boiler ports: {st.PrefabName} is not a small-grid input/output device; none added."); return; }
                var water = grid.OpenEnds.FirstOrDefault(c => c.ConnectionType == NetworkType.PipeLiquid && c.ConnectionRole == ConnectionRole.Output2);
                var gasOut = grid.OpenEnds.FirstOrDefault(c => c.ConnectionType == NetworkType.Pipe && c.ConnectionRole == ConnectionRole.Output);
                if (water == null || gasOut == null || gasOut.Collider == null) { Plugin.Log.LogWarning($"[Regolith] Boiler ports: {st.PrefabName} lacks the donor's liquid output ({water != null}) or a gas output with a cursor target to copy ({gasOut?.Collider != null}); none added."); return; }

                water.ConnectionRole = ConnectionRole.Input2;
                var field = dev.OutputConnection2;
                if (field != null) field.ConnectionRole = ConnectionRole.Input2;
                dev.InputConnection2 = field ?? new Connection(grid) { ConnectionType = NetworkType.PipeLiquid, ConnectionRole = ConnectionRole.Input2, Transform = water.Transform, Collider = water.Collider };

                var go = UnityEngine.Object.Instantiate(gasOut.Collider.gameObject, st.transform); // a copy keeps the layer, tag and trigger the game's cursor expects of a pipe port
                go.name = "RegolithSteamConnection";
                go.transform.localPosition = steamAt;
                go.transform.localRotation = Quaternion.LookRotation(intoMachine, Vector3.up);
                var collider = go.GetComponent<Collider>();
                grid.OpenEnds.Add(new Connection(grid) { ConnectionType = NetworkType.Pipe, ConnectionRole = ConnectionRole.Output2, Transform = go.transform, Collider = collider });
                dev.OutputConnection2 = new Connection(grid) { ConnectionType = NetworkType.Pipe, ConnectionRole = ConnectionRole.Output2, Transform = go.transform, Collider = collider };
                Plugin.Log.LogInfo($"[Regolith] Boiler ports on {st.PrefabName}: water inlet = the donor's liquid stub at {st.transform.InverseTransformPoint(water.Transform.position):0.00} (PipeLiquid/Input2, InputConnection2 {(field != null ? "moved from OutputConnection2" : "made new")}); steam outlet added at {steamAt:0.00} facing {intoMachine:0.0} (Pipe/Output2, OutputConnection2), cursor target copied from '{gasOut.Collider.name}'; connections now {grid.OpenEnds.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Boiler ports for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// An empty named child at a point in root space. The behaviour code finds some places on a machine by name: "SaltOutlet" is where
        /// solid products leave (Crystalliser.OutletPoint) and where it looks for a chute to feed, so it belongs at the centre of the chute
        /// cell in front of the modelled outlet mouth.
        /// </summary>
        public static void AddMarker(Structure st, string name, Vector3 at)
        {
            try
            {
                if (st == null) return;
                var go = new GameObject(name);
                go.transform.SetParent(st.transform, false);
                go.transform.localPosition = at;
                Plugin.Debug($"Machine art: {st.PrefabName} marker '{name}' added at {at:0.00}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Machine art: marker '{name}' for {st?.PrefabName} not added: {e.Message}"); }
        }

        /// <summary>
        /// What each construction step after the kit needs, chosen to fit what that step makes appear (electronic parts should not make a silo body appear; metal sheets
        /// would make sense). The added build states had copied
        /// the Advanced Furnace's tools in order, whatever the stage showed. One step per build state after the first: the material (held, used
        /// up) and the tool (other hand); either may be null. Where a vanilla build state already asks for the same pair, its tool record is
        /// copied so the pair behaves as it does in the base game (which hand, whether the torch must be lit); the way out of each state
        /// (deconstruction tool and time) is kept as it was. Logs every state so the table can be read back from the log.
        /// </summary>
        public static void SetStageTools(IEnumerable<Thing> sources, Structure st, params (string material, int quantity, string tool)[] steps)
        {
            try
            {
                if (st == null || st.BuildStates == null) return;
                if (st.BuildStates.Count != steps.Length + 1) { Plugin.Log.LogWarning($"[Regolith] Stage tools: {st.PrefabName} has {st.BuildStates.Count} build states, the table gives {steps.Length} steps after the kit; not set."); return; }
                var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                var all = sources.Where(q => q != null).ToList();
                Item Find(string name) => name == null ? null : all.FirstOrDefault(q => q.PrefabName == name) as Item;
                for (int i = 0; i < steps.Length; i++)
                {
                    var (materialName, quantity, toolName) = steps[i];
                    Item material = Find(materialName), tool = Find(toolName);
                    if ((materialName != null && material == null) || (toolName != null && tool == null)) { Plugin.Log.LogWarning($"[Regolith] Stage tools: {st.PrefabName} step {i + 1}: {(material == null ? materialName : toolName)} not found; step left as it was."); continue; }
                    var was = st.BuildStates[i + 1].Tool;
                    ToolUse pattern = null; bool swapped = false;
                    if (material != null && tool != null)
                        foreach (var q in all)
                        {
                            if (!(q is Structure v) || v.BuildStates == null || v.PrefabName.StartsWith("StructureRegolith")) continue;
                            foreach (var b in v.BuildStates)
                            {
                                if (b?.Tool == null) continue;
                                if (b.Tool.ToolEntry == material && b.Tool.ToolEntry2 == tool) { pattern = b.Tool; break; }
                                if (b.Tool.ToolEntry == tool && b.Tool.ToolEntry2 == material) { pattern = b.Tool; swapped = true; break; }
                            }
                            if (pattern != null) break;
                        }
                    var now = (ToolUse)clone.Invoke(pattern ?? was, null);
                    // ToolEntry is the selected hand. The game's own welding steps hold the lit torch there and the sheets in the other: so do
                    // ours, also with a metal of our own that no vanilla step uses.
                    bool torchLeads = material != null && tool != null && toolName == "ItemWeldingTorch";
                    if (pattern == null && torchLeads) { now.ToolEntry = tool; now.EntryQuantity = 0; now.ToolEntry2 = material; now.EntryQuantity2 = quantity; }
                    else if (pattern == null) { now.ToolEntry = material ?? tool; now.EntryQuantity = material != null ? quantity : 0; now.ToolEntry2 = material != null ? tool : null; now.EntryQuantity2 = 0; }
                    else if (swapped) now.EntryQuantity2 = quantity; else now.EntryQuantity = quantity;
                    if (was != null) { now.ToolExit = was.ToolExit; now.ExitQuantity = was.ExitQuantity; now.ExitTime = was.ExitTime; }
                    st.BuildStates[i + 1].Tool = now;
                }
                Plugin.Debug($"Stage tools: {st.PrefabName}: " + string.Join(" | ", st.BuildStates.Select((b, i) =>
                    $"{i}: {b.Tool?.ToolEntry?.PrefabName ?? "none"} x{b.Tool?.EntryQuantity} + {b.Tool?.ToolEntry2?.PrefabName ?? "-"} x{b.Tool?.EntryQuantity2}, out with {b.Tool?.ToolExit?.PrefabName ?? "-"}")));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Stage tools for {st?.PrefabName} not set: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Audit line: every click zone of a machine (what it does, the object its collider is on, its centre and size in root space) and every slot's place.
        /// Read it against the model when a highlight box or a hand slot is reported off the part it belongs to.</summary>
        public static void DescribeZones(Structure st)
        {
            try
            {
                if (st == null || st.Interactables == null) return;
                var root = st.transform;
                string Zone(Interactable i)
                {
                    var c = i?.Collider; if (c == null) return $"{i?.Action}: no collider";
                    var centre = root.InverseTransformPoint(c is BoxCollider b ? c.transform.TransformPoint(b.center) : c.transform.position);
                    return $"{i.Action} '{c.name}' {centre:0.00}{(c is BoxCollider b2 ? $" size {Vector3.Scale(b2.size, c.transform.lossyScale):0.00}" : "")}";
                }
                Plugin.Debug($"Click zones of {st.PrefabName}: {string.Join(" | ", st.Interactables.Select(Zone))}. Slots: " +
                    string.Join(" | ", st.Slots.Select((s, k) => $"{k} {s?.Type} {(s?.Location != null ? root.InverseTransformPoint(s.Location.position).ToString("0.00") : "no place")}")) +
                    ". Connections: " + string.Join(" | ", (st is SmallGrid grid && grid.OpenEnds != null ? grid.OpenEnds : new List<Connection>()).Select(c => $"{c.ConnectionType}/{c.ConnectionRole} {(c.Transform != null ? root.InverseTransformPoint(c.Transform.position).ToString("0.00") : "-")}")));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Click zones of {st?.PrefabName} not listed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Makes every visible part of a machine that no build state owns show only when the machine is FINISHED. The game switches a state's
        /// LinkedGameObjects on in that state and off in every other (decompiled Structure.UpdateStateVisualizer), and leaves any child that no
        /// state lists switched on throughout: so what we add or move ourselves (levers, buttons, dials, lamps, a bin moved up to a feed head) and
        /// every child of a donor that had a single state (the Recycler's and Sorter's) stood in mid-air from the first construction stage
        /// (the Silo's first stage showed the feed chute floating above the legs and the lever and button on the bare frame).
        /// Walks the children of the root: one already listed by a state (or holding one that is) is left to the game; one that is hidden, has
        /// nothing to draw, or holds a collider a build state uses (the thing you hit to build) is left alone; the rest go on the finished state's
        /// list. Call once per machine after all its art is in place.
        /// </summary>
        public static void FinishedOnly(Structure st)
        {
            try
            {
                if (st == null || st.BuildStates == null || st.BuildStates.Count < 2) return;
                var owned = new HashSet<GameObject>();
                foreach (var b in st.BuildStates) if (b?.LinkedGameObjects != null) foreach (var g in b.LinkedGameObjects) if (g != null) owned.Add(g);
                if (st.BrokenBuildStates != null) foreach (var b in st.BrokenBuildStates) if (b.BuildState?.LinkedGameObjects != null) foreach (var g in b.BuildState.LinkedGameObjects) if (g != null) owned.Add(g);
                // A stage's own object is drawn through the state's Visualizer, not always through its linked list (the Advanced Furnace's first stage
                // object is not on any list). The first version of this put that object on the FINISHED list: stage one vanished and its mesh was
                // switched on over the finished machine (log: 'StructureAlloyFurnaceBuildState001' named on five machines). Stage objects
                // are the game's: every Visualizer's object, and anything with BuildState in its name, is left alone.
                foreach (var b in st.BuildStates) if (b?.Visualizer != null) owned.Add(b.Visualizer.gameObject);
                var buildColliders = new HashSet<Collider>(st.BuildStates.Where(b => b?.Colliders != null).SelectMany(b => b.Colliders).Where(c => c != null));
                var fin = st.BuildStates[st.BuildStates.Count - 1];
                if (fin.LinkedGameObjects == null) fin.LinkedGameObjects = new List<GameObject>();
                var added = new List<string>(); var skipped = new List<string>();
                void Walk(Transform parent)
                {
                    foreach (Transform t in parent)
                    {
                        var go = t.gameObject;
                        if (owned.Contains(go) || !go.activeSelf || go.name.IndexOf("BuildState", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (owned.Any(o => o.transform != t && o.transform.IsChildOf(t))) { Walk(t); continue; }   // holds a state's object: look inside it instead
                        if (!go.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled)) continue;
                        if (go.GetComponentsInChildren<Collider>(true).Any(c => buildColliders.Contains(c))) { skipped.Add(go.name); continue; }
                        fin.LinkedGameObjects.Add(go); added.Add(go.name);
                    }
                }
                Walk(st.transform);
                Plugin.Debug($"Finished-only parts: {st.PrefabName}: {added.Count} now shown only when finished ({string.Join(", ", added)})" +
                    (skipped.Count > 0 ? $"; LEFT VISIBLE in every stage because a build collider is on them: {string.Join(", ", skipped)}" : ""));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Finished-only parts of {st?.PrefabName} not set: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Gives a one-state machine (the Sorter's and Recycler's clones) intermediate construction stages. Appends <paramref name="added"/> states
        /// BEFORE the finished one, so the clone has the same count as the Advanced Furnace (3) and StagesFromBody can be given designed boxes.
        /// Each new state is a copy of the finished state (flags, colliders, draw data) with its own tool and materials taken from the
        /// <paramref name="template"/> machine's states: the first keeps the finished state's tool (the kit goes on it afterwards), later ones copy the template's
        /// stage tools, and the finished state takes the template's last tool. Drawing follows how the donor draws its body: by build-state draw data
        /// (the new states get a copy, meshes filled by StagesFromBody) or by a child body object (cloned as "BuildState_StageN" and linked to its state).
        /// PROBE: never tried in game; the log says which route was taken. Call straight after Clone, before ReplaceMeshes and StagesFromBody.
        /// </summary>
        /// <param name="bodyChild">The child object that carries the body mesh where the root has none (the Sorter's "BuildState1").</param>
        /// <summary>Which of the body object's own children a cloned stage keeps drawing: (child's name, stage index from 0) -> keep. Null: none. Set before
        /// AddBuildStates for a donor whose fittings hang under its body object (the Sorter: bins, arrows, icon, switch all sit under 'BuildState1').</summary>
        public static Func<string, int, bool> StageKeeps;
        public static void AddBuildStates(Structure st, Structure template, int added = 2, string bodyChild = null)
        {
            try
            {
                if (st == null) return;
                if (template == null || template.BuildStates == null || template.BuildStates.Count < added + 1) { Plugin.Log.LogWarning($"[Regolith] Build states: template for {st.PrefabName} lacks {added + 1} states; none added."); return; }
                if (st.BuildStates == null || st.BuildStates.Count != 1) { Plugin.Log.LogWarning($"[Regolith] Build states: {st.PrefabName} has {st.BuildStates?.Count ?? 0} states, not 1; none added."); return; }
                var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var drawField = typeof(BuildState).GetField("initialDrawData", flags);
                var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                var fin = st.BuildStates[0];
                bool viaDraw = drawField != null && ((Rendering.DrawData)drawField.GetValue(fin)).IsValid();
                var bodyFilter = bodyChild == null ? st.GetComponent<MeshFilter>() : st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == bodyChild);
                bool viaChild = !viaDraw && bodyFilter != null && bodyFilter.gameObject != st.gameObject;
                // Third way: the body is the ROOT object's own mesh (the Recycler). The root cannot be switched off per state, so its renderer is
                // toggled by the RootStaged component (RootStagedPatch) and each stage is a fresh child object holding a copy of the body mesh.
                var rootRenderer = st.GetComponent<MeshRenderer>();
                bool viaRoot = !viaDraw && !viaChild && bodyChild == null && st.GetComponent<MeshFilter>() != null && rootRenderer != null;
                if (!viaDraw && !viaChild && !viaRoot) { Plugin.Log.LogWarning($"[Regolith] Build states: {st.PrefabName} has no draw data, no body child and no root mesh renderer ({fin.LinkedGameObjects.Count} linked objects). None added."); return; }

                ToolUse CopyTool(ToolUse t) => t == null ? null : (ToolUse)clone.Invoke(t, null);
                var states = new List<BuildState>();
                for (int k = 0; k < added; k++)
                {
                    var bs = (BuildState)clone.Invoke(fin, null);
                    bs.RendererInstance = null;
                    bs.Colliders = new List<Collider>(fin.Colliders);          // shared: the current state's colliders are switched back on after the loop
                    bs.LinkedGameObjects = new List<GameObject>();
                    bs.Interactables = new List<Interactable>();
                    bs.StateMeshes = new List<Mesh>();
                    bs.Tool = k == 0 ? CopyTool(fin.Tool) : CopyTool(template.BuildStates[k].Tool) ?? CopyTool(fin.Tool);
                    if (viaChild)
                    {
                        var go = UnityEngine.Object.Instantiate(bodyFilter.gameObject, bodyFilter.transform.parent);
                        go.name = $"BuildState_Stage{k + 1}";
                        // The clone keeps the body object's colliders: they are what the pointer hits to carry on building, and they switch on and off with the object.
                        // (They were destroyed here, and the original is hidden before the last stage, so a half-built machine had nothing to click.)
                        // The clone is the body object WITH everything that hangs under it. On the Sorter that is the bins with their hazard lips, the
                        // direction arrows, the icon and the switch: each stage drew all of them over a half-built shell (Magnetic Separator, first stage:
                        // lips and arrows in the air, the switch fitted before there was a panel).
                        // A stage draws only the children StageKeeps names for it; the rest lose their renderers. Their colliders stay: with the
                        // body's own they are what the pointer hits to carry on building, and none of them is a click zone (the machine's
                        // interactables point at the ORIGINAL objects, which are off until the machine is finished).
                        var stripped = new List<string>(); var keptKids = new List<string>();
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r.gameObject == go) continue;
                            if (StageKeeps != null && StageKeeps(r.name, k)) { keptKids.Add(r.name); continue; }
                            stripped.Add(r.name);
                            var mf = r.GetComponent<MeshFilter>(); UnityEngine.Object.DestroyImmediate(r); if (mf != null) UnityEngine.Object.DestroyImmediate(mf);
                        }
                        foreach (var an in go.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
                        Plugin.Log.LogInfo($"[Regolith] Build states: {st.PrefabName} stage {k + 1} draws {(keptKids.Count > 0 ? string.Join(", ", keptKids) : "none")} of the body's fittings; not drawn: {(stripped.Count > 0 ? string.Join(", ", stripped) : "none")}.");
                        bs.LinkedGameObjects.Add(go);
                        bs.Visualizer = go.GetComponent<MeshRenderer>();
                    }
                    if (viaRoot)
                    {
                        var go = new GameObject($"BuildState_Stage{k + 1}");
                        go.transform.SetParent(st.transform, false);
                        go.layer = st.gameObject.layer;
                        go.AddComponent<MeshFilter>().sharedMesh = st.GetComponent<MeshFilter>().sharedMesh;
                        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = rootRenderer.sharedMaterials;
                        bs.LinkedGameObjects.Add(go);
                        bs.Visualizer = mr;
                    }
                    states.Add(bs);
                }
                if (viaRoot && st.GetComponent<Murk.Regolith.Patches.RootStaged>() == null) st.gameObject.AddComponent<Murk.Regolith.Patches.RootStaged>();
                if (viaChild && !fin.LinkedGameObjects.Contains(bodyFilter.gameObject)) fin.LinkedGameObjects.Add(bodyFilter.gameObject); // the body shows only in the finished state
                fin.Tool = CopyTool(template.BuildStates[template.BuildStates.Count - 1].Tool) ?? fin.Tool;
                var all = new List<BuildState>(states) { fin };
                st.BuildStates = all;
                Plugin.Log.LogInfo($"[Regolith] Build states: {st.PrefabName} now has {all.Count} (was 1), drawn {(viaDraw ? "by draw data" : viaRoot ? "from the root mesh (RootStaged), stages as new children" : $"by child '{bodyFilter.name}', stages cloned")}; tools: " +
                    string.Join(" | ", all.Select((b, i) => $"{i}: {b.Tool?.ToolEntry?.PrefabName ?? "none"} x{b.Tool?.EntryQuantity} + {b.Tool?.ToolEntry2?.PrefabName ?? "-"}")));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Build states for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Inserts one more construction stage just BEFORE the finished state of a machine that already has stages drawn by child objects
        /// (the Evaporation Chamber's "BuildState00", "BuildState01", then the body "BuildState02"): AddBuildStates only handles one-state
        /// machines. The new state is a copy of the last stage before the finished one, with a tool record of its own (SetStageTools
        /// fills it in) and a copy of that stage's object, named with <paramref name="suffix"/> so it sorts straight after it and
        /// StagesFromBody gives it the next set of boxes. The copy carries the stage object's own colliders, which switch on and off
        /// with the object: they are what the pointer hits to carry on building or to take the stage off again (the game toggles a
        /// state's collider LIST only for states drawn by draw data: decompiled Structure.UpdateStateVisualizer). Anything else the
        /// copied state links stays shared with it: the game shows an object linked to two states in both.
        /// A structure's save holds the build state's INDEX (Structure.DeserializeSave), so a machine saved finished before this was
        /// added loads one stage short of finished. Call before StagesFromBody and before SetStageTools.
        /// PROBE: not seen in game.
        /// </summary>
        public static void InsertBuildState(Structure st, string suffix)
        {
            try
            {
                if (st == null || st.BuildStates == null || st.BuildStates.Count < 2) { Plugin.Log.LogWarning($"[Regolith] Inserted build state: {st?.PrefabName} has {st?.BuildStates?.Count ?? 0} states; it needs at least 2. None added."); return; }
                var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                int at = st.BuildStates.Count - 1;
                var src = st.BuildStates[at - 1];
                var srcGo = src.Visualizer != null && src.Visualizer.gameObject != st.gameObject ? src.Visualizer.gameObject
                    : src.LinkedGameObjects?.FirstOrDefault(g => g != null && g.name.IndexOf("BuildState", StringComparison.OrdinalIgnoreCase) >= 0);
                if (srcGo == null) { Plugin.Log.LogWarning($"[Regolith] Inserted build state: {st.PrefabName}: state {at - 1} has no stage object of its own (visualizer {(src.Visualizer != null ? src.Visualizer.name : "none")}, {src.LinkedGameObjects?.Count ?? 0} linked objects). None added."); return; }
                var go = UnityEngine.Object.Instantiate(srcGo, srcGo.transform.parent);
                go.name = srcGo.name + suffix;
                go.transform.localPosition = srcGo.transform.localPosition; go.transform.localRotation = srcGo.transform.localRotation; go.transform.localScale = srcGo.transform.localScale;
                go.transform.SetSiblingIndex(srcGo.transform.GetSiblingIndex() + 1);
                go.SetActive(srcGo.activeSelf);
                var bs = (BuildState)clone.Invoke(src, null);
                bs.RendererInstance = null;
                bs.StateMeshes = new List<Mesh>(src.StateMeshes ?? new List<Mesh>());
                bs.Interactables = new List<Interactable>();
                bs.Tool = src.Tool == null ? null : (ToolUse)clone.Invoke(src.Tool, null);
                bs.LinkedGameObjects = (src.LinkedGameObjects ?? new List<GameObject>()).Select(g => g == srcGo ? go : g).ToList();
                if (!bs.LinkedGameObjects.Contains(go)) bs.LinkedGameObjects.Add(go);
                if (src.Visualizer != null && src.Visualizer.gameObject == srcGo) bs.Visualizer = go.GetComponent<Renderer>();
                var from = srcGo.GetComponentsInChildren<Collider>(true); var to = go.GetComponentsInChildren<Collider>(true);
                bs.Colliders = (src.Colliders ?? new List<Collider>()).Select(c => { int i = Array.IndexOf(from, c); return i >= 0 && i < to.Length ? to[i] : c; }).ToList();
                bool srcLinked = src.LinkedGameObjects != null && src.LinkedGameObjects.Contains(srcGo);
                st.BuildStates.Insert(at, bs);
                Plugin.Log.LogInfo($"[Regolith] Inserted build state: {st.PrefabName} now has {st.BuildStates.Count} states; new state {at} copies state {at - 1}, stage object '{go.name}' copied from '{srcGo.name}' " +
                    $"(active {srcGo.activeSelf}, on state {at - 1}'s linked list: {srcLinked}; {to.Length} colliders on the copy: {string.Join(", ", to.Select(c => c.GetType().Name + (c.isTrigger ? " trigger" : "") + (c.enabled ? "" : " off")))}); " +
                    $"state colliders {bs.Colliders.Count}, linked objects [{string.Join(", ", bs.LinkedGameObjects.Select(g => g == null ? "null" : g.name))}], render mode {bs.RenderMode}, visualizer {(bs.Visualizer != null ? bs.Visualizer.name : "none")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Inserted build state for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Gives a one-state piece a second, glazed state (the window walls). State 0 stays as the open frame; state 1 copies it and adds a glass pane object
        /// shown only from state 1, and its tool asks for <paramref name="sheets"/> of the glass item. The pane is a thin box over the opening, sized by
        /// <see cref="WindowPane"/> (root space; set by the art pass to match the model's opening) on the vanilla window's glass material.
        /// PROBE: never tried in game; the log says what was added.
        /// </summary>
        public static void AddGlazedState(Structure st, List<Thing> sources, string glassItem, int sheets, string frameItem = null, int frameSheets = 1)
        {
            try
            {
                if (st == null || st.BuildStates == null || st.BuildStates.Count != 1) { Plugin.Log.LogWarning($"[Regolith] Glazed state: {st?.PrefabName} has {st?.BuildStates?.Count ?? 0} states, not 1; none added."); return; }
                var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                var open = st.BuildStates[0];
                var glass = sources.FirstOrDefault(q => q != null && q.PrefabName == glassItem) as Item;
                var windowDonor = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureCompositeWindow");
                var glassMaterial = windowDonor?.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0)
                                    ?? windowDonor?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
                var pane = new GameObject("RegolithGlassPane");
                pane.transform.SetParent(st.transform, false);
                pane.layer = st.gameObject.layer;
                // The glass must show its pattern (the wire lines of the vanilla window glass, so a glazed opening is told from an open one
                // at a glance). The first pane was a box with no texture coordinates: every point read one texel, a plain tint. The pane now carries
                // coordinates at the vanilla window's own density (texture repeats per metre, measured from its glass mesh; 0.5 if that cannot be read).
                float density = 0.5f; string densityFrom = "default: the glass mesh could not be read";
                try
                {
                    var donorGlass = windowDonor?.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.sharedMaterial == glassMaterial)?.GetComponent<MeshFilter>()?.sharedMesh;
                    if (donorGlass != null && donorGlass.isReadable && donorGlass.uv != null && donorGlass.uv.Length == donorGlass.vertexCount)
                    {
                        var dv = donorGlass.vertices; var du = donorGlass.uv; var dt = donorGlass.triangles; double sum = 0; int n = 0;
                        for (int k = 0; k + 2 < dt.Length; k += 3)
                            for (int e = 0; e < 3; e++)
                            {
                                int a = dt[k + e], b = dt[k + (e + 1) % 3]; float len = (dv[a] - dv[b]).magnitude * Mathf.Abs(windowDonor.transform.lossyScale.x);
                                if (len > 0.05f) { sum += (du[a] - du[b]).magnitude / len; n++; }
                            }
                        if (n > 0 && sum / n > 0.05 && sum / n < 20) { density = (float)(sum / n); densityFrom = $"measured on {donorGlass.name}"; }
                    }
                }
                catch (Exception) { }
                pane.AddComponent<MeshFilter>().sharedMesh = PaneMesh(WindowPane.size, density);
                pane.transform.localPosition = WindowPane.centre;
                var mr = pane.AddComponent<MeshRenderer>(); if (glassMaterial != null) mr.sharedMaterial = glassMaterial;
                var framed = frameItem == null ? null : (BuildState)clone.Invoke(open, null);
                var glazed = (BuildState)clone.Invoke(open, null);
                glazed.RendererInstance = null;
                glazed.Colliders = new List<Collider>(open.Colliders);
                glazed.Interactables = new List<Interactable>();
                glazed.StateMeshes = new List<Mesh>();
                glazed.LinkedGameObjects = new List<GameObject> { pane };
                glazed.Visualizer = mr;
                glazed.RenderMode = BuildStateRenderMode.OnMineAndPreviousStates; // the cast frame stays drawn
                var tool = open.Tool == null ? null : (ToolUse)clone.Invoke(open.Tool, null);
                if (tool != null && glass != null) { tool.ToolEntry = glass; tool.EntryQuantity = sheets; tool.ToolEntry2 = null; tool.EntryQuantity2 = 0; tool.ToolExit = open.Tool?.ToolExit; tool.ExitQuantity = open.Tool?.ExitQuantity ?? 0; tool.ExitTime = open.Tool?.ExitTime ?? tool.ExitTime; } // the glass comes out with the crowbar, as the frame does
                glazed.Tool = tool ?? glazed.Tool;
                // Unglazed, the opening is OPEN (not solid, things can be thrown through, and it must not seal the room). The piece's one
                // solid box is replaced by four round the clear opening; the glass has its own collider on the pane object, which the game switches
                // on only in the glazed state. Air: the open state does not block it, the glazed state does.
                foreach (var c in st.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger && !c.transform.IsChildOf(pane.transform) && !c.name.StartsWith("BrokenState") && c.GetComponentInParent<Transform>() != null && !IsUnderBroken(c.transform, st.transform)).ToList()) UnityEngine.Object.DestroyImmediate(c);
                var frameGo = new GameObject("RegolithWindowFrame"); frameGo.transform.SetParent(st.transform, false); frameGo.layer = st.gameObject.layer;
                float hw = WindowClear.x / 2f, hh = WindowClear.y / 2f, cy = WindowPane.centre.y, cz = WindowPane.centre.z, t = WindowPanel.z, W = WindowPanel.x / 2f, H = WindowPanel.y / 2f;
                // The piece's own solid box cannot be destroyed (the log's "Window colliders" line still lists the ROOT object's box after the line above: Unity
                // refuses to remove a component another needs), and it covers the whole panel: a thrown rock bounced off the open window from both sides.
                // So it is not removed but USED: it becomes the first of the four frame boxes.
                var spare = st.GetComponents<BoxCollider>().Where(c => !c.isTrigger).ToList();
                var frame = new List<Collider>();
                void FrameBox(float x0, float x1, float y0, float y1) { BoxCollider b; if (spare.Count > 0) { b = spare[0]; spare.RemoveAt(0); b.enabled = true; } else b = frameGo.AddComponent<BoxCollider>(); b.center = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, cz); b.size = new Vector3(x1 - x0, y1 - y0, t); frame.Add(b); }
                foreach (var extra in spare.Skip(1)) extra.enabled = false;   // (none expected: the template has one)
                FrameBox(-W, -hw, -H, H); FrameBox(hw, W, -H, H); FrameBox(-hw, hw, -H, cy - hh); FrameBox(-hw, hw, cy + hh, H);
                var glassBox = pane.AddComponent<BoxCollider>(); glassBox.center = Vector3.zero; glassBox.size = WindowPane.size;
                open.Colliders = new List<Collider>(frame); glazed.Colliders = new List<Collider>(frame) { glassBox };
                if (framed != null)
                {
                    // The middle step (cast slab, then one iron sheet for the frame, then one glass sheet): a thin iron lining round the opening.
                    var ironItem = sources.FirstOrDefault(q => q != null && q.PrefabName == frameItem) as Item;
                    var ironMaterial = windowDonor?.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m != glassMaterial) ?? st.PaintableMaterial;
                    var lining = new GameObject("RegolithWindowIronFrame"); lining.transform.SetParent(st.transform, false); lining.layer = st.gameObject.layer;
                    // A FLAT frame, and one that stays (an earlier tube frame vanished at the final stage).
                    // A plate ring 8 mm thick lying on the opening's shoulder in the glass pocket: outer edge the pocket (0.70 x 0.90), inner edge 0.58 x 0.78,
                    // so 2 cm of it shows inside the clear opening from outside and the glass then seats against it. The pane is 8 mm further in for it.
                    float bar = 0.06f, depth = 0.008f, lw = 0.35f - bar / 2f, lh = 0.45f - bar / 2f;
                    var parts = new List<CombineInstance>();
                    void Bar(float cx, float cyy, float sx, float sy) { parts.Add(new CombineInstance { mesh = BoxMesh(new Vector3(sx, sy, depth)), transform = Matrix4x4.Translate(new Vector3(cx, cyy, 0f)) }); }
                    Bar(-lw, 0f, bar, 0.90f); Bar(lw, 0f, bar, 0.90f); Bar(0f, -lh, 0.70f - 2f * bar, bar); Bar(0f, lh, 0.70f - 2f * bar, bar);
                    var lm = new Mesh { name = "ironframe" }; lm.CombineMeshes(parts.ToArray(), true, true); lm.RecalculateBounds();
                    lining.AddComponent<MeshFilter>().sharedMesh = lm;
                    var lr = lining.AddComponent<MeshRenderer>(); if (ironMaterial != null) lr.sharedMaterial = ironMaterial;
                    lining.transform.localPosition = new Vector3(0f, cy, cz + 0.014f);   // on the shoulder, 6 mm outside the wall's mid-plane; the pane is 8 mm on the room side of it
                    framed.RendererInstance = null; framed.Colliders = new List<Collider>(frame); framed.Interactables = new List<Interactable>(); framed.StateMeshes = new List<Mesh>();
                    framed.LinkedGameObjects = new List<GameObject> { lining }; framed.Visualizer = lr;
                    glazed.LinkedGameObjects.Add(lining);   // the frame stays under the glass: an object linked to two states is shown in both
                    framed.RenderMode = BuildStateRenderMode.OnMineAndPreviousStates; framed.BlockAir = false;
                    var ftool = open.Tool == null ? null : (ToolUse)clone.Invoke(open.Tool, null);
                    if (ftool != null && ironItem != null) { ftool.ToolEntry = ironItem; ftool.EntryQuantity = frameSheets; ftool.ToolEntry2 = null; ftool.EntryQuantity2 = 0; ftool.ToolExit = open.Tool?.ToolExit; ftool.ExitQuantity = open.Tool?.ExitQuantity ?? 0; }
                    framed.Tool = ftool ?? framed.Tool;
                    lining.SetActive(false);
                }
                open.BlockAir = false; glazed.BlockAir = true;
                pane.SetActive(false);
                st.BuildStates = framed != null ? new List<BuildState> { open, framed, glazed } : new List<BuildState> { open, glazed };
                try
                {
                    // Diagnostic (a thrown item still could not pass an unglazed window): every collider left on the prefab and what each state switches on.
                    var all = st.GetComponentsInChildren<Collider>(true).Select(c => $"{c.GetType().Name} '{c.name}' trigger={c.isTrigger} enabled={c.enabled} layer={c.gameObject.layer}").ToList();
                    Plugin.Log.LogInfo($"[Regolith] Window colliders on {st.PrefabName} ({all.Count}): {string.Join("; ", all)}. State 0 colliders {open.Colliders.Count}, state 1 colliders {glazed.Colliders.Count}.");
                }
                catch (Exception) { }
                Plugin.Log.LogInfo($"[Regolith] Glazed state: {st.PrefabName} now has {st.BuildStates.Count} build states; the last needs {sheets} x {(glass != null ? glass.PrefabName : glassItem + " (NOT FOUND)")}; pane {WindowPane.size:0.00} at {WindowPane.centre:0.00}, material {(glassMaterial != null ? glassMaterial.name : "none")}, pattern {density:0.00} repeats per metre ({densityFrom}); open state: four frame colliders round a {WindowClear.x:0.00} x {WindowClear.y:0.00} opening, air not blocked; glazed: + the pane's collider, air blocked.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Glazed state for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>The glass pane of a window wall, in the piece's root space. The art pass sets these to match the opening in Wall_Window.obj.</summary>
        // From make_structures.py wall("window"): the opening is 0.70 x 0.90, centred 1.05 up the 2 m panel, with a 4 cm shoulder at the
        // mid-plane for the glass. The panel sits as Wall_Plain does (logged shift (0, -1, 0.06)), so the pane is centred 0.05 up at z 0.06, a hair
        // under the opening so its edges do not share a face with the reveal. The walls now stand as vanilla walls do (outer face on the cell face: StructureArt.PanelOuterFace), which puts the mid-plane at z 0.075.
        public static (Vector3 centre, Vector3 size) WindowPane = (new Vector3(0f, 0.05f, 0.052f), new Vector3(0.696f, 0.896f, 0.02f));   // z: the wall's mid-plane (0.06) less 8 mm. The glass is on the ROOM side of the iron frame, which lies on the shoulder on the outside (a wall's thickness runs outward: mitre_walls.py), so room pressure seats it.
        /// <summary>The window wall's panel (width, height, thickness) and the clear opening through it (the narrower side of the stepped reveal), for its collision.</summary>
        public static Vector3 WindowPanel = new Vector3(2f, 2f, 0.12f);   // the wall is 12 cm from the cell's face to its far face
        public static Vector2 WindowClear = new Vector2(0.62f, 0.82f);

        private static bool IsUnderBroken(Transform t, Transform root) { for (var p = t; p != null && p != root; p = p.parent) if (p.name.StartsWith("BrokenState")) return true; return false; }

        /// <summary>A thin glass pane with texture coordinates on its two faces: <paramref name="density"/> repeats of the glass texture per metre, centred.</summary>
        private static Mesh PaneMesh(Vector3 size, float density)
        {
            var m = new Mesh { name = "pane" }; var h = size / 2f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
            foreach (float z in new[] { -h.z, h.z })
            {
                int b0 = v.Count;
                foreach (var (x, y) in new[] { (-h.x, -h.y), (h.x, -h.y), (h.x, h.y), (-h.x, h.y) }) { v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(0.5f + x * density, 0.5f + y * density)); }
                tr.AddRange(z < 0 ? new[] { b0, b0 + 2, b0 + 1, b0, b0 + 3, b0 + 2 } : new[] { b0, b0 + 1, b0 + 2, b0, b0 + 2, b0 + 3 });
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tr, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private static Mesh BoxMesh(Vector3 size)
        {
            var m = new Mesh { name = "pane" };
            var h = size / 2f;
            var v = new[] { new Vector3(-h.x,-h.y,-h.z), new Vector3(h.x,-h.y,-h.z), new Vector3(h.x,h.y,-h.z), new Vector3(-h.x,h.y,-h.z),
                            new Vector3(-h.x,-h.y,h.z), new Vector3(h.x,-h.y,h.z), new Vector3(h.x,h.y,h.z), new Vector3(-h.x,h.y,h.z) };
            m.vertices = v;
            m.triangles = new[] { 0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4, 3,7,6, 3,6,2, 0,4,7, 0,7,3, 1,2,6, 1,6,5 };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Stationpedia and inventory pictures of our structures. A clone keeps its donor's thumbnail (the Chlorinator showed the Advanced Furnace's).
        /// For each StructureRegolith* prefab, a picture named after it in Art/Machines or Art/Structures replaces it; one without a picture keeps the donor's and is logged.
        /// </summary>
        public static void ApplyStructureThumbnails(IEnumerable<Thing> sources)
        {
            try
            {
                var dll = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                var folders = new[] { Path.Combine(dll, "Art", "Machines"), Path.Combine(dll, "Art", "Structures") };
                int done = 0; var missing = new List<string>();
                foreach (var st in sources.OfType<Structure>().Where(q => q != null && q.PrefabName != null && q.PrefabName.StartsWith("StructureRegolith")))
                {
                    // Stationpedia's build-state pictures use each state's own Thumbnail before the structure's, and a clone keeps the donor's: the build
                    // states showed the wrong machine. Cleared, they fall back to this structure's own picture.
                    if (st.BuildStates != null) foreach (var bs in st.BuildStates) if (bs != null) bs.Thumbnail = null;
                    string png = folders.Select(f => Path.Combine(f, st.PrefabName + ".png")).FirstOrDefault(File.Exists);
                    if (png == null) { missing.Add(st.PrefabName); continue; }
                    ItemArt.ApplyThumbnail(st, png); done++;
                }
                Plugin.Log.LogInfo($"[Regolith] Structure pictures: {done} applied; {missing.Count} keep their donor's ({string.Join(", ", missing)}).");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Structure pictures not applied: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Writes, for every Regolith structure, what each build state asks for (the item consumed or the tool needed, with quantity: 0 means a tool that is
        /// not used up), how long it takes, what deconstructing it returns and uses, and how many wreck states it has. Info level, once at start-up.
        /// </summary>
        /// <summary>One start-up line per device (vanilla and ours): its base power draw in watts, so machines can be compared and tuned.</summary>
        public static void LogDevicePower(IEnumerable<Thing> sources)
        {
            try
            {
                var rows = sources.OfType<Assets.Scripts.Objects.Pipes.Device>().Where(d => d != null && d.PrefabName != null && d.UsedPower > 0f).OrderBy(d => d.PrefabName).Select(d => $"{d.PrefabName}={d.UsedPower:0.#}");
                Plugin.Log.LogInfo("[Regolith] Device base power (W): " + string.Join("; ", rows));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Device power listing failed: {e.GetType().Name}: {e.Message}"); }
        }

        public static void LogBuildStages(IEnumerable<Thing> sources)
        {
            try
            {
                foreach (var st in sources.OfType<Structure>().Where(q => q != null && q.PrefabName != null && q.PrefabName.StartsWith("StructureRegolith")).OrderBy(q => q.PrefabName))
                {
                    if (st.BuildStates == null) continue;
                    string Item(Item i, int q) => i == null ? "-" : (q > 0 ? $"{q} x {i.PrefabName}" : $"tool {i.PrefabName}");
                    var rows = st.BuildStates.Select((b, i) => b?.Tool == null ? $"{i}: none" : $"{i}: needs {Item(b.Tool.ToolEntry, b.Tool.EntryQuantity)} + {Item(b.Tool.ToolEntry2, b.Tool.EntryQuantity2)} for {b.Tool.EntryTime:0} s; leaving it uses {(b.Tool.ToolExit != null ? b.Tool.ToolExit.PrefabName : "-")} x{b.Tool.ExitQuantity}");
                    Plugin.Debug($"Build stages of {st.PrefabName}: {string.Join(" | ", rows)}; wreck states {st.BrokenBuildStates?.Count ?? 0}.");
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Build stage listing failed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Call after a machine's art is complete, for one that had stages added (AddBuildStates). Everything the art added or the donor kept that belongs to the
        /// FINISHED machine (hazard decals, arrows, lamps, knobs, click zones for the dial and buttons) is linked to the last build state, so it is hidden while
        /// the machine is half built instead of floating in the air (separator stage 1: the decals floated). Objects with their own colliders or animators are left
        /// alone unless the art made them (names starting "Regolith"): the donor's doors, bins and switches have wiring the game expects.
        /// </summary>
        public static void LinkFinishedParts(Structure st)
        {
            try
            {
                if (st?.BuildStates == null || st.BuildStates.Count < 2) return;
                var fin = st.BuildStates[st.BuildStates.Count - 1];
                var linked = new HashSet<GameObject>(st.BuildStates.Where(b => b?.LinkedGameObjects != null).SelectMany(b => b.LinkedGameObjects).Where(g => g != null));
                var names = new List<string>();
                foreach (Transform child in st.transform)
                {
                    var go = child.gameObject;
                    if (linked.Contains(go) || go.name.StartsWith("BuildState") || go.name.StartsWith("BrokenState")) continue;
                    bool ours = go.name.StartsWith("Regolith");
                    bool visualOnly = go.GetComponentInChildren<Renderer>(true) != null && go.GetComponentInChildren<Collider>(true) == null && go.GetComponentInChildren<Animator>(true) == null;
                    if (!ours && !visualOnly) continue;
                    if (go.name.StartsWith("RegolithGlass")) continue;
                    fin.LinkedGameObjects.Add(go); names.Add(go.name);
                }
                Plugin.Log.LogInfo($"[Regolith] Finished-only parts of {st.PrefabName} ({names.Count}) linked to its last build state: {string.Join(", ", names)}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Finished-only parts of {st?.PrefabName} not linked: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Adds broken (wreck) states to a structure whose donor has none (the Advanced Furnace clones). Each is a child object
        /// "BrokenState00", "BrokenState01" ... holding a MeshFilter and MeshRenderer (empty until the art gives it a mesh, for example by naming it in
        /// ReplaceMeshes) plus a solid box over the footprint, linked to a new broken build state. The game shows broken state n while the structure is
        /// broken at index n (decompiled Structure.UpdateStateVisualizer): it switches on the state's linked objects and colliders.
        /// The tool is copied from the finished state's (the tool that clears it; the item handed back on clearing is dropped, so no kit comes out of a wreck).
        /// Materials come from <paramref name="materials"/>, normally the finished body's. PROBE: never tried in game; the log says what was added.
        /// </summary>
        public static void AddBrokenStates(Structure st, int count = 1, Material[] materials = null)
        {
            try
            {
                if (st == null || count < 1) return;
                if (st.BuildStates == null || st.BuildStates.Count == 0) { Plugin.Log.LogWarning($"[Regolith] Broken states: {st?.PrefabName} has no build states; none added."); return; }
                int had = st.BrokenBuildStates?.Count ?? 0;
                if (had > 0) { Plugin.Log.LogInfo($"[Regolith] Broken states: {st.PrefabName} already has {had}; none added."); return; }
                var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
                var fin = st.BuildStates[st.BuildStates.Count - 1];
                var list = new List<BrokenBuildState>();
                materials = materials ?? st.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterials;
                for (int i = 0; i < count; i++)
                {
                    var go = new GameObject($"BrokenState{i:00}");
                    go.transform.SetParent(st.transform, false);
                    go.layer = st.gameObject.layer;
                    go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>(); if (materials != null) mr.sharedMaterials = materials;
                    var box = go.AddComponent<BoxCollider>(); box.center = st.Bounds.center; box.size = st.Bounds.size; box.enabled = false;
                    go.SetActive(false);
                    var tool = fin.Tool == null ? null : (ToolUse)clone.Invoke(fin.Tool, null);
                    if (tool != null) { tool.ToolEntry = null; tool.ToolEntry2 = null; tool.EntryQuantity = 0; }
                    var bs = new BuildState { Tool = tool, Colliders = new List<Collider> { box }, LinkedGameObjects = new List<GameObject> { go }, Visualizer = mr, BlockAir = false };
                    list.Add(new BrokenBuildState { BuildState = bs, TotalReagentMixture = new Reagents.ReagentMixture() });
                }
                st.BrokenBuildStates = list;
                Plugin.Debug($"Broken states: {st.PrefabName} now has {count} (BrokenState00..): empty meshes, solid box {st.Bounds.size:0.0}, clearing tool {(fin.Tool?.ToolExit != null ? fin.Tool.ToolExit.PrefabName : "none")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Broken states for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>
        /// Changes the cells a machine occupies. The game works them out from the prefab's Bounds box (decompiled Structure.GetLocalGridBounds
        /// and GridBounds): this sets the box (root space), adds a solid collider filling it, recomputes the cell lists and logs them before
        /// and after. PROBE for the Precast Plant (TESTING.md section 58): whether the game then really reserves the extra cells is what the
        /// test run is for.
        /// </summary>
        /// <param name="solid">False: the cells are changed but no solid box is added over them (a ramp must stay walkable; its own colliders are its shape).</param>
        public static void SetFootprint(Structure st, Bounds box, bool solid = true)
        {
            try
            {
                if (st == null) return;
                string Cells(GridBounds g) => g == null || !g.IsValid() ? "none"
                    : $"{g._grids.Length} big [{string.Join(" ", g._grids.Select(c => c.ToVector3().ToString("0.0")))}], {g._gridsSmall.Length} small, small box {g.BoundsSmall.center:0.00}/{g.BoundsSmall.size:0.00}";
                var was = st.Bounds; string before = Cells(st.GridBounds);
                st.Bounds = box;
                var body = st.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => !c.isTrigger);
                string colliderNote = "no solid box added";
                if (solid)
                {
                    var go = new GameObject("RegolithFootprint");
                    go.transform.SetParent(st.transform, false);
                    go.layer = body != null ? body.gameObject.layer : st.gameObject.layer;
                    var bc = go.AddComponent<BoxCollider>(); bc.center = box.center; bc.size = box.size;
                    colliderNote = $"collider layer {LayerMask.LayerToName(go.layer)} (copied from '{(body != null ? body.name : "root")}')";
                }
                st.GridBounds = new GridBounds(st);
                Plugin.Debug($"Footprint probe {st.PrefabName}: Bounds {was.center:0.00}/{was.size:0.00} -> {box.center:0.00}/{box.size:0.00}; GridSize {st.GridSize}; cells before: {before}; after: {Cells(st.GridBounds)}; {colliderNote}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Footprint probe for {st?.PrefabName} failed: {e.GetType().Name}: {e.Message}"); }
        }


        /// <summary>
        /// Gives cells back after SetFootprint, for a machine that is not a box in plan (the Trace Gas Capture: a wide barrel in front of a
        /// narrow cabinet whose pipe and cables need the cells beside it). <paramref name="keep"/> is asked for each small cell's centre in
        /// root space. Placed machines take the prefab's GridBounds as it stands (decompiled Structure.SetPrefab), so the list is edited on
        /// the prefab. PROBE: whether the game then lets a pipe be built in a cell given back has not been tried.
        /// </summary>
        public static void TrimFootprint(Structure st, Func<Vector3, bool> keep)
        {
            try
            {
                var g = st?.GridBounds;
                if (g == null || !g.IsValid()) { Plugin.Log.LogWarning($"[Regolith] Footprint of {st?.PrefabName} not trimmed: no grid bounds."); return; }
                var before = g._gridsSmall;
                g._gridsSmall = before.Where(c => keep(c.ToVector3())).ToArray();
                Plugin.Log.LogInfo($"[Regolith] Footprint of {st.PrefabName} trimmed: {before.Length} small cells -> {g._gridsSmall.Length}; given back: {string.Join(" ", before.Where(c => !keep(c.ToVector3())).Select(c => c.ToVector3().ToString("0.0")))}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Footprint of {st?.PrefabName} not trimmed: {e.GetType().Name}: {e.Message}"); }
        }
        /// <summary>
        /// A chute, pipe or cable joins a device only if the cell the device's connection faces (the connection's position plus half a metre along its forward) is one of the device's own small
        /// cells (read from Connection.GetChute and SmallGrid.IsConnected). The game makes those cells from 0.9 of the structure's Bounds, so a port moved up on a taller body could face a cell
        /// outside them: the Silo's chute input at 2.5 m, with cells up to 2.0 m, never took anything from a chute. Every one of our devices is checked here and
        /// the missing cells are added; each addition is logged, so the log names every port that could not have connected.
        /// </summary>
        public static void EnsurePortCells(System.Collections.Generic.List<Thing> sources)
        {
            int checkedPorts = 0, added = 0, machines = 0;
            foreach (var q in sources)
            {
                if (!(q is Assets.Scripts.Objects.Pipes.Device device) || !Ours(device)) continue;
                int n = AddPortCells(device, out int ports, out var missing);
                machines++; checkedPorts += ports; added += n;
                if (n > 0) Plugin.Log.LogInfo($"[Regolith] Port cells added to {q.PrefabName}: {string.Join("; ", missing)}.");
            }
            Plugin.Log.LogInfo($"[Regolith] Port cells: {checkedPorts} ports on {machines} machines checked, {added} cells added.");
        }

        internal static bool Ours(Thing t) => t != null && t.PrefabName != null && t.PrefabName.StartsWith("StructureRegolith", StringComparison.Ordinal);

        private static readonly System.Collections.Generic.HashSet<string> _reportedInside = new System.Collections.Generic.HashSet<string>();

        /// <summary>Adds the faced cell of every port that has none among the device's small cells; returns how many were added.</summary>
        internal static int AddPortCells(Assets.Scripts.Objects.Pipes.Device device, out int ports, out System.Collections.Generic.List<string> missing)
        {
            ports = 0; missing = new System.Collections.Generic.List<string>();
            try
            {
                var g = device.GridBounds;
                if (g == null || !g.IsValid() || device.OpenEnds == null) return 0;
                var cells = g._gridsSmall.ToList();
                var have = new System.Collections.Generic.HashSet<Vector3Int>(cells.Select(c => Half(c.ToVector3())));
                foreach (var c in device.OpenEnds)
                {
                    if (c == null || c.Transform == null) continue;
                    ports++;
                    var at = device.transform.InverseTransformPoint(c.Transform.position);
                    var forward = device.transform.InverseTransformDirection(c.Transform.forward);
                    var facing = Half(at + forward.normalized * 0.5f);
                    if (have.Contains(facing)) continue;
                    if (have.Contains(Half(at)))   // the cell the chute or pipe would stand in belongs to the machine itself: nothing can be built there; not changed, reported
                    {
                        if (_reportedInside.Add($"{device.PrefabName} {c.ConnectionType}/{c.ConnectionRole}"))
                            Plugin.Log.LogWarning($"[Regolith] Port of {device.PrefabName} inside the machine's own cells: {c.ConnectionType}/{c.ConnectionRole} at {at:0.00}.");
                        continue;
                    }
                    var centre = new Vector3(facing.x * 0.5f, facing.y * 0.5f, facing.z * 0.5f);
                    cells.Add(new Assets.Scripts.GridSystem.Grid3(centre));
                    have.Add(facing);
                    missing.Add($"{c.ConnectionType}/{c.ConnectionRole} at {at:0.00} faces {centre:0.00}");
                }
                if (missing.Count > 0) g._gridsSmall = cells.ToArray();
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Port cells of {device?.PrefabName} not checked: {e.GetType().Name}: {e.Message}"); }
            return missing.Count;
        }

        private static Vector3Int Half(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x * 2f), Mathf.RoundToInt(v.y * 2f), Mathf.RoundToInt(v.z * 2f));

        /// <summary>
        /// An indicator lamp on a machine's console, in the game's own idiom: a flat rectangular lens like the Advanced Furnace's two pump
        /// indicators, in one of the game's paint colours. Lit, it wears that colour's emissive material (GameManager's colour swatches);
        /// unlit, grey. What lights it is decided by RegolithIndicator from <paramref name="kind"/>.
        /// </summary>
        /// <param name="lightRange">Above 0: the lamp also carries a point light of this range in <paramref name="lightColour"/>, on only while
        /// it is lit, so what it shines on shows it too (the Precast Plant's heating elements light the mould below them).</param>
        public static void AddIndicator(Structure st, string name, Vector3 centre, Vector3 size, string kind, string colour = "ColorYellow", float lightRange = 0f, Color? lightColour = null, float lightIntensity = 2f)
        {
            try
            {
                if (st == null) return;
                var go = new GameObject(name); go.transform.SetParent(st.transform, false); go.layer = st.gameObject.layer;
                go.transform.localPosition = centre;
                Vector3 h = size * 0.5f;
                var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
                foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
                {
                    Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up, v = Vector3.Cross(n, u);
                    int b = verts.Count;
                    foreach (var (su, sv) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                    {
                        var p = n + u * su + v * sv;
                        verts.Add(new Vector3(p.x * h.x, p.y * h.y, p.z * h.z)); norms.Add(n); uvs.Add(new Vector2(0.875f, 0.875f)); // the paint cell of a colour atlas (ramp 3,1)
                    }
                    tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                }
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var all = st.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).ToList();
                var start = all.FirstOrDefault(m => m.name == "ColorGray") ?? all.FirstOrDefault(m => m.name.StartsWith("Color")) ?? st.PaintableMaterial;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = start;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var lamp = go.AddComponent<RegolithIndicator>(); lamp.Kind = kind; lamp.Colour = colour;
                if (lightRange > 0f)
                {
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Point; light.range = lightRange; light.intensity = lightIntensity; light.color = lightColour ?? new Color(1f, 0.45f, 0.12f);
                    light.shadows = LightShadows.None; light.enabled = false;
                }
                Plugin.Debug($"Indicator '{name}' ({kind}, {colour}) added to {st.PrefabName} at {centre:0.000}, size {size:0.000}, starting material {(start != null ? start.name : "none")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Indicator for {st?.PrefabName} not added: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Takes a control off a machine that has no use for it: its meshes are blanked and its click zone switched off, so
        /// nothing is left to press (the Advanced Furnace's igniter button on the Electric Kiln, which has no fire to light).</summary>
        public static void RemoveControl(Structure st, InteractableType action, params string[] meshes)
        {
            try
            {
                if (st == null) return;
                Hide(st, meshes);
                int zones = 0;
                foreach (var i in st.Interactables)
                    if (i != null && i.Action == action && i.Collider != null) { i.Collider.enabled = false; zones++; }
                Plugin.Debug($"Control {action} removed from {st.PrefabName}: {meshes.Length} meshes blanked, {zones} click zones switched off.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Control {action} on {st?.PrefabName} not removed: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Blank some of a body's child meshes (e.g. the Sorter's filter icons), by object name.</summary>
        public static void Hide(Structure st, params string[] names)
        {
            foreach (var mf in st.GetComponentsInChildren<MeshFilter>(true))
                if (names.Contains(mf.name)) { mf.sharedMesh = new Mesh { name = "blank" }; Plugin.Debug($"Machine art: blanked {st.PrefabName}/{mf.name}."); }
        }
    }

    /// <summary>A console lamp (MachineArt.AddIndicator): lit while its machine is doing the thing named by Kind. The state is read from the
    /// machine's own Regolith state, which the host holds; a multiplayer client sees the lamp unlit (the same limit as the kiln's dial).</summary>
    /// <summary>Holds a part a fixed step away from where the game puts it. The game (an animator, or the machine's own code) may write the part's place at any
    /// time; after each such write this adds the step once. It tells a fresh write from its own by remembering the last place it set.</summary>
    internal class RegolithOffset : MonoBehaviour
    {
        public Vector3 Shift;
        private Vector3 _set; private bool _has;
        private void OnEnable() => Apply();
        private void LateUpdate() => Apply();
        private void Apply()
        {
            var now = transform.localPosition;
            if (_has && (now - _set).sqrMagnitude < 1e-10f) return;
            _set = now + Shift; _has = true; transform.localPosition = _set;
        }
    }

    /// <summary>Holds a part turned (MachineArt.TurnGroup). The part is turned on the prefab already; SetPos and SetRot are the place this last
    /// gave it. When the game (an animator, or the machine's own code) writes another place or turn, that fresh value is turned in its
    /// turn: place = Turn * place + Offset, rotation = Turn * rotation, each on its own. Five seconds after a built machine appears it
    /// writes one log line per prefab and part: where the part is, and how often the game rewrote it (0 = nothing drives this part).</summary>
    internal class RegolithPose : MonoBehaviour
    {
        public Quaternion Turn = Quaternion.identity, SetRot = Quaternion.identity;
        public Vector3 Offset, SetPos;
        public bool Has;
        private int _rewrites; private float _reportAt = -1f;
        private static readonly HashSet<string> Reported = new HashSet<string>();
        private void OnEnable() => Apply();
        private void LateUpdate()
        {
            Apply();
            if (_reportAt < 0f) _reportAt = Time.time + 5f;
            else if (_reportAt > 0f && Time.time >= _reportAt)
            {
                _reportAt = 0f;
                var st = GetComponentInParent<Structure>();
                if (st == null || st.ReferenceId == 0L || !Reported.Add(st.PrefabName + "/" + name)) return;
                var root = st.transform;
                Plugin.Log.LogInfo($"[Regolith] Turned part '{name}' of {st.PrefabName} in game: at {root.InverseTransformPoint(transform.position):0.00}, facing {root.InverseTransformDirection(transform.forward):0.0}; the game rewrote its place {_rewrites} times in 5 s.");
            }
        }
        private void Apply()
        {
            if (!Has) return;
            var p = transform.localPosition; var r = transform.localRotation; bool wrote = false;
            if ((p - SetPos).sqrMagnitude > 1e-10f) { SetPos = Turn * p + Offset; transform.localPosition = SetPos; wrote = true; }
            if (Quaternion.Angle(r, SetRot) > 0.01f) { SetRot = Turn * r; transform.localRotation = SetRot; wrote = true; }
            if (wrote) _rewrites++;
        }
    }

    internal class RegolithIndicator : MonoBehaviour
    {
        public string Kind = "", Colour = "ColorYellow";
        public const float HotKelvin = 900f; // "ReactorHot": the chamber temperature at which a reactor's glow slot lights
        public const float BedKelvin = 700f; // "BedWarm": the Acid Plant's catalyst bed is in its working window (700 K up)
        private Assets.Scripts.Objects.Pipes.Device _device;
        private MeshRenderer _renderer;
        private Material _lit, _unlit;
        private bool _resolved, _on;
        private float _next;

        private Light _light;

        private void Start() { _device = GetComponentInParent<Assets.Scripts.Objects.Pipes.Device>(); _renderer = GetComponent<MeshRenderer>(); _light = GetComponent<Light>(); if (_light != null) _light.enabled = false; }

        private bool Working()
        {
            if (Kind == "ReactorHot" || Kind == "BedWarm") // heat, not work: a bath stays hot after it is switched off
            {
                var hot = _device as Assets.Scripts.Objects.Pipes.DeviceAtmospherics;
                return hot != null && hot.ReferenceId != 0L && hot.InternalAtmosphere != null && hot.InternalAtmosphere.Temperature.ToFloat() >= (Kind == "BedWarm" ? BedKelvin : HotKelvin);
            }
            if (Kind == "AbsorberLiquid") { var vessel = _device as Assets.Scripts.Objects.Pipes.DeviceAtmospherics; return vessel != null && vessel.ReferenceId != 0L && vessel.InternalAtmosphere != null && vessel.InternalAtmosphere.LiquidVolumeRatio > 0.002f; } // a level, not work
            if (Kind == "AcidLevel") return _device != null && _device.ReferenceId != 0L && Murk.Regolith.Patches.LeadAcid.Is(_device) && Murk.Regolith.Patches.LeadAcid.Fraction(_device) > 0.02f; // a level, not work: it shows whether the bank is switched on or not
            if (_device == null || _device.ReferenceId == 0L || !_device.OnOff || !_device.Powered) return false;
            if (Kind == "PrecastCuring" && Murk.Regolith.Patches.PrecastPlant.Is(_device))
            {
                var s = Murk.Regolith.Patches.PrecastPlant.For(_device);
                lock (s) return s.JobLeft > 0f;
            }
            if (Kind == "PrecastHeating") return Murk.Regolith.Patches.PrecastCastingFx.Heating(_device);
            if (Kind == "KrollMelting") return Murk.Regolith.Patches.KrollRetort.StageOf(_device.ReferenceId) == Murk.Regolith.Patches.KrollRetort.Stage.Melting; // the electrodes are melting sponge
            if (Kind == "SiloRunning" || Kind == "SiloLevel")
            {
                if (!Murk.Regolith.Patches.Silo.Is(_device)) return false;
                var silo = Murk.Regolith.Patches.Silo.For(_device);
                lock (silo) return Kind == "SiloLevel" ? silo.Items >= 0.5f : silo.Request >= 0.5f && silo.Items >= 0.5f; // level: lit while it holds anything; running: the auger has a request to meet
            }
            if (Kind == "CoronaGlow") { lock (Murk.Regolith.Patches.KilnGasReactions.Last) return _device != null && Murk.Regolith.Patches.KilnGasReactions.Last.TryGetValue(_device.ReferenceId, out var glow) && glow.Rate > 1e-6f; } // the discharge is lit while the generator is making ozone
            if (Kind == "SeparatorField") return true; // the magnet is energised whenever the separator is switched on and powered
            return false;
        }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_renderer == null || Time.time < _next) return;
            _next = Time.time + 0.25f;
            if (!_resolved)
            {
                _resolved = true;
                try
                {
                    var swatch = Assets.Scripts.GameManager.GetColorSwatch(Colour);
                    var grey = Assets.Scripts.GameManager.GetColorSwatch("ColorGray");
                    _lit = swatch != null ? (swatch.Emissive != null ? swatch.Emissive : swatch.Normal) : null;
                    _unlit = grey != null ? grey.Normal : _renderer.sharedMaterial;
                    if (_lit == null) Plugin.Log.LogWarning($"[Regolith] Indicator: no colour swatch called {Colour}; the lamp will not light.");
                    if (_unlit != null) _renderer.sharedMaterial = _unlit;
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Indicator materials: {e.GetType().Name}: {e.Message}"); }
            }
            bool on = _lit != null && Working();
            if (on == _on) return;
            _on = on;
            _renderer.sharedMaterial = on ? _lit : _unlit;
            if (_light != null) _light.enabled = on;
        }
    }

    /// <summary>Turns its object about an axis while the machine it belongs to is on and powered.</summary>
    internal class DecorSpinner : MonoBehaviour
    {
        public Vector3 Axis = Vector3.forward;
        public float DegreesPerSecond = 90f;
        private Assets.Scripts.Objects.Pipes.Device _device;
        private float _speed;

        private void Start() { _device = GetComponentInParent<Assets.Scripts.Objects.Pipes.Device>(); }

        private void Update()
        {
            if (_device == null) return;
            bool working = _device.OnOff && _device.Powered;
            if (working && Murk.Regolith.Patches.PaddleDryer.Is(_device)) working = _device.ReferenceId != 0L && Murk.Regolith.Patches.PaddleDryer.Turning(_device); // its coupling turns only while it dries (the design)
            float target = working ? DegreesPerSecond : 0f;
            _speed = Mathf.MoveTowards(_speed, target, DegreesPerSecond * 1.5f * Time.deltaTime);
            if (_speed > 0.01f) transform.Rotate(Axis, _speed * Time.deltaTime, Space.Self);
        }
    }
}
