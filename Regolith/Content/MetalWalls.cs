using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Aluminium and titanium hull walls: the game's steel wall (frame from the kit, then one sheet; its stress, failure, wreck
    /// and repair) wearing our models, in 1x1 and 2x2, with a large window and a porthole (a glass sheet more), all on the one kit's mouse wheel.
    /// A 2x2 is one piece that blocks four faces and takes two kits and two sheets. Aluminium holds 450 kPa with 500 health, titanium 1,000 kPa with
    /// 900; a window or porthole holds 0.8 of its wall's pressure. Each metal also has a powered door and a manual hatch in three looks (the game's composite door and manual hatch
    /// wearing our parts), as tough as its wall; the door holds
    /// what the wall does, and so does the titanium hatch (the aluminium hatch holds 500).
    /// </summary>
    internal static class MetalWalls
    {
        private class Metal
        {
            public string Name, DoorKit, Kit, Sheets, Wall, Window, Porthole, Model, Texture, Texture2x2, WindowTexture, PortholeTexture;
            public string Paint; // the spray can whose paint the pieces are built in
            public float KPa, Health;
            public float HatchKPa; // aluminium's is above its wall's: the game's own manual hatch holds 500
        }

        private static readonly Metal[] Metals =
        {
            new Metal { Name = "Aluminium", DoorKit = ContentRegistry.AluminiumDoorKitName, Kit = ContentRegistry.AluminiumWallKitName, Sheets = ContentRegistry.AluminiumSheetsName,
                        Wall = "StructureRegolithAluminiumHullWall", Window = "StructureRegolithAluminiumHullWindow", Porthole = "StructureRegolithAluminiumHullPorthole",
                        Model = "Wall_HullAluminium", Texture = "tex_hullaluminium", Texture2x2 = "tex_hullaluminium2x2", WindowTexture = "tex_hullaluminiumwindow",
                        PortholeTexture = "tex_hullaluminiumporthole", KPa = 450f, HatchKPa = 500f, Health = 500f, Paint = Silver },
            new Metal { Name = "Titanium", DoorKit = ContentRegistry.TitaniumDoorKitName, Kit = ContentRegistry.TitaniumWallKitName, Sheets = ContentRegistry.TitaniumSheetsName,
                        Wall = "StructureRegolithTitaniumHullWall", Window = "StructureRegolithTitaniumHullWindow", Porthole = "StructureRegolithTitaniumHullPorthole",
                        Model = "Wall_Hull", Texture = "tex_hull_titanium", Texture2x2 = "tex_hull2x2_titanium", WindowTexture = "tex_hullwindow_titanium",
                        PortholeTexture = "tex_hullporthole_titanium", KPa = 1000f, HatchKPa = 1000f, Health = 900f, Paint = Obsidian },
        };

        internal const string Silver = "ItemSprayCanMetallicSilver", Obsidian = "ItemSprayCanMetallicObsidian";

        private const float WindowShare = 0.8f;

        /// <summary>The wall models stand on their bottom edge, centred in depth; the game's wall is x and y -1..1 about the face's middle, 0 to 13 cm into the cell.</summary>
        private static readonly Vector3 OnTheFace = new Vector3(0f, -1f, 0.065f);

        /// <summary>Names of the 2x2 pieces (Patches/MetalWallPlacement.cs keeps other things off their four faces).</summary>
        public static readonly HashSet<int> LargeHashes = new HashSet<int>(Metals.Select(m => Animator.StringToHash(m.Wall + "2x2")));

        private static Material _silver;
        private static Texture2D _sheen;

        internal static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");

        public static void Register(List<Thing> sources, Material palette)
        {
            foreach (var metal in Metals)
            {
                try { Add(sources, palette, metal); }
                catch (Exception e) { Plugin.Log.LogError($"[Regolith] {metal.Wall} not registered: {e}"); }
            }
        }

        private static void Add(List<Thing> sources, Material palette, Metal metal)
        {
            var sheets = ContentRegistry.Clone<Thing>(sources, "ItemSteelSheets", metal.Sheets, s =>
            {
                if (s is Ore ore) ore.CreatedReagentMixture = new Reagents.ReagentMixture(); // not steel any more
            }) as Item;
            var kit = ContentRegistry.Clone<MultiConstructor>(sources, "ItemKitWallFlat", metal.Kit, k => k.Constructables = new List<Structure>());
            if (sheets == null || kit == null) { Plugin.Log.LogWarning($"[Regolith] {metal.Wall}: sheets {sheets != null}, kit {kit != null}; not registered."); return; }
            var shiny = Shiny(palette, metal.Sheets);
            ItemArt.ApplyKit(sheets, shiny);
            ItemArt.ApplyKit(kit, shiny);
            BuiltIn(sources, metal.Paint, kit);

            // the mouse wheel's order: wall, 2x2, window, porthole
            foreach (int size in new[] { 1, 2 })
                Offer(kit, Wall(sources, metal, kit, sheets, metal.Wall + (size > 1 ? "2x2" : ""), metal.Model + (size > 1 ? "_2x2" : ""), size > 1 ? metal.Texture2x2 : metal.Texture, size, metal.KPa));
            foreach (var (name, model, texture, pane, half) in new[]
            {
                (metal.Window, metal.Model + "Window", metal.WindowTexture, "Wall_HullWindow_pane", 0.70f),
                (metal.Porthole, metal.Model + "Porthole", metal.PortholeTexture, "Wall_HullPorthole_pane", 0.44f),
            })
            {
                var window = Wall(sources, metal, kit, sheets, name, model, texture, 1, metal.KPa * WindowShare);
                if (window != null) Glaze(window, sources, pane, half);
                Offer(kit, window);
            }
        }

        /// <summary>The kit palette in the metallic finish, for our sheets and kits.</summary>
        internal static Material Shiny(Material palette, string label) => palette == null ? null : Metallic(label, palette.mainTexture) ?? palette;

        /// <summary>
        /// Built in silver (aluminium) or obsidian (titanium), not white. The game takes a placed piece's colour from its kit and an
        /// unpainted saved one's from its own PaintableMaterial, so both are set (as marscrete is set to brown). Patches/PieceColourPatches.cs draws it.
        /// </summary>
        internal static void BuiltIn(List<Thing> sources, string can, Thing thing)
        {
            var paint = (sources.FirstOrDefault(q => q != null && q.PrefabName == can) as SprayCan)?.PaintMaterial;
            if (paint == null) { Plugin.Log.LogWarning($"[Regolith] {thing.PrefabName}: no paint from {can}; it keeps its donor's colour."); return; }
            thing.PaintableMaterial = paint;
        }

        private static void Offer(MultiConstructor kit, Structure piece)
        {
            if (piece != null) kit.Constructables.Add(piece);
        }

        private static bool Present(string name, params string[] files)
        {
            var missing = files.Where(f => !File.Exists(Path.Combine(Folder, f + ".obj"))).ToList();
            if (missing.Count > 0) Plugin.Log.LogWarning($"[Regolith] {name}: no model {string.Join(", ", missing)}; not registered.");
            return missing.Count == 0;
        }

        private static Structure Wall(List<Thing> sources, Metal metal, MultiConstructor kit, Item sheets, string name, string model, string texture, int size, float kPa)
        {
            var files = new[] { model, model + "_frame", "Broken_" + model };
            if (!Present(name, files)) return null;

            return ContentRegistry.CloneStructure(sources, "StructureWallFlat", name, st =>
            {
                var shift = OnTheFace + new Vector3(size > 1 ? 1f : 0f, 0f, 0f); // a 2x2 grows from the first face to the right and upward
                var material = Finish(name, texture, st);
                var meshes = new Dictionary<string, Mesh>
                {
                    { "WallFlat", Load(files[0], shift) },
                    { "WallFlatBuildState01", Load(files[1], shift) },
                    { "WallFlatRuptured", Load(files[2], shift) },
                };
                var replaced = new List<string>();
                foreach (var filter in st.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!meshes.TryGetValue(filter.name, out var mesh)) continue;
                    filter.sharedMesh = mesh;
                    Wear(filter, material);
                    replaced.Add(filter.name);
                }
                if (replaced.Count != meshes.Count) Plugin.Log.LogWarning($"[Regolith] {name}: only {string.Join(", ", replaced)} found on the donor wall.");
                var body = meshes["WallFlat"];
                StructureArt.ReplaceBlueprint(st, body, body.vertices, name);

                st.maxPressureDelta = kPa;
                st.ThingHealth = metal.Health;
                BuiltIn(sources, metal.Paint, st);

                int each = size > 1 ? 2 : 1; // a 2x2 takes two kits and two sheets
                var states = st.BuildStates;
                if (states != null && states.Count >= 2 && states[0].Tool != null && states[1].Tool != null)
                {
                    states[0].Tool.ToolEntry = kit; states[0].Tool.EntryQuantity = each;
                    states[1].Tool.ToolEntry = sheets; states[1].Tool.EntryQuantity = each;
                    foreach (var state in states) if (state.Tool.ExitQuantity > 0) state.Tool.ExitQuantity = each;
                }
                else Plugin.Log.LogWarning($"[Regolith] {name}: the donor wall has {states?.Count ?? 0} build states, expected 2.");
                RepairWith(st, sheets, each);

                if (size > 1) Widen(st);
                Plugin.Log.LogInfo($"[Regolith] {name}: {kPa:0} kPa, health {metal.Health:0}; kit x{each} then {metal.Sheets} x{each}; finish {(material != null ? material.shader.name : "the donor's")}.");
            });
        }

        /// <summary>The donors are repaired with a welding torch and two sheets of their own metal: the same with ours.</summary>
        private static void RepairWith(Structure st, Item sheets, int times)
        {
            var was = st.RepairTools;
            if (was == null || was.ToolEntry2 == null) return;
            st.RepairTools = new ToolBasic { ToolEntry = was.ToolEntry, ToolEntry2 = sheets, EntryTime = was.EntryTime, EntryQuantity = was.EntryQuantity, EntryQuantity2 = was.EntryQuantity2 * times };
        }

        internal static void Wear(MeshFilter filter, Material material)
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterials = new[] { material };
        }

        internal static Mesh Load(string file, Vector3 shift)
        {
            var mesh = ItemArt.ReadObj(Path.Combine(Folder, file + ".obj"), file);
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] += shift;
            mesh.vertices = v;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>
        /// The door parts are written in the game's own axes (each about the vanilla part it replaces), so the loader's left-right mirroring is undone:
        /// the leaves would otherwise change places.
        /// </summary>
        private static Mesh LoadAsDrawn(string file)
        {
            var mesh = ItemArt.ReadObj(Path.Combine(Folder, file + ".obj"), file);
            var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles;
            for (int i = 0; i < v.Length; i++) v[i].x = -v[i].x;
            for (int i = 0; i < n.Length; i++) n[i].x = -n[i].x;
            for (int i = 0; i + 2 < t.Length; i += 3) { int swap = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = swap; }
            mesh.vertices = v; mesh.normals = n; mesh.triangles = t;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        internal static Texture2D Picture(string name)
        {
            var path = Path.Combine(Folder, name + ".png");
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return null;
            tex.name = name; tex.wrapMode = TextureWrapMode.Repeat; tex.filterMode = FilterMode.Bilinear;
            return tex;
        }

        /// <summary>
        /// A metallic finish built the way the game's silver spray paint is (the Standard specular shader used first did not
        /// look like metal in game): a copy of the metallic paint's own material wearing our picture, with the paint's metal and shine values
        /// (240 and 130 of 255, read from its map) over the whole of it.
        /// </summary>
        internal static Material Metallic(string label, Texture picture)
        {
            if (_silver == null) _silver = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name == "ColorWhiteMetallic");
            if (_silver == null) { Plugin.Log.LogWarning($"[Regolith] {label}: the game's metallic paint material was not found; no metallic finish."); return null; }
            if (_sheen == null)
            {
                _sheen = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "RegolithSheen" };
                _sheen.SetPixels32(Enumerable.Repeat(new Color32(240, 240, 240, 130), 16).ToArray());
                _sheen.Apply();
            }
            var material = new Material(_silver) { name = "RegolithMetal_" + label };
            material.SetTexture("_MainTex", picture);
            material.SetTexture("_MetallicGlossMap", _sheen);
            material.SetFloat("_GlossMapScale", 1f);
            material.EnableKeyword("_METALLICGLOSSMAP");
            return material;
        }

        private static Material Finish(string name, string texture, Structure st)
        {
            var picture = Picture(texture);
            if (picture == null) { Plugin.Log.LogWarning($"[Regolith] {name}: texture {texture} missing."); return null; }
            return Metallic(texture, picture);
        }

        /// <summary>Make a copy of a 1x1 wall block four faces, with bounds to match. Its colliders are the caller's business.</summary>
        internal static bool CoverFourFaces(Structure st)
        {
            var field = typeof(Structure).GetField("blockingGrids", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) { Plugin.Log.LogError($"[Regolith] {st.PrefabName}: no blockingGrids field; it would seal one face only."); return false; }
            field.SetValue(st, Murk.Regolith.Patches.WallFaces.Four.ToArray());

            var bounds = st.Bounds;
            st.Bounds = new Bounds(bounds.center + new Vector3(1f, 1f, 0f), new Vector3(bounds.size.x + 2f, bounds.size.y + 2f, bounds.size.z));
            return true;
        }

        /// <summary>Make a copy of the 1x1 wall cover four faces: the faces it blocks, its bounds and its colliders.</summary>
        private static void Widen(Structure st)
        {
            if (!CoverFourFaces(st)) return;
            var middle = new Vector3(1f, 1f, 0f);

            foreach (var box in st.GetComponentsInChildren<BoxCollider>(true))
            {
                if (box.size.x < 1.5f || box.size.y < 1.5f) continue;
                box.center += box.transform.InverseTransformVector(st.transform.TransformVector(middle));
                box.size = new Vector3(box.size.x * 2f, box.size.y * 2f, box.size.z);
            }
            foreach (var brace in st.GetComponentsInChildren<CapsuleCollider>(true)) // the unfinished frame's diagonal
            {
                brace.center += brace.transform.InverseTransformVector(st.transform.TransformVector(middle));
                brace.height *= 2f;
            }
        }

        /// <summary>
        /// A third state for a window or porthole wall: one glass sheet. Before it the opening is open (not solid, no air seal). The two states keep
        /// separate colliders, because the game switches a state's colliders off whenever another state is the current one.
        /// </summary>
        private static void Glaze(Structure st, List<Thing> sources, string paneFile, float half)
        {
            var states = st.BuildStates;
            var glass = sources.FirstOrDefault(q => q != null && q.PrefabName == "ItemGlassSheets") as Item;
            var window = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureCompositeWindow");
            var body = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "WallFlat");
            var solid = body?.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => !c.isTrigger);
            if (states == null || states.Count != 2 || glass == null || solid == null || !Present(st.PrefabName, paneFile))
            {
                Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: not glazed (states {states?.Count ?? 0}, glass {glass != null}, wall collider {solid != null}).");
                return;
            }
            var glassMaterial = window?.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0)
                                ?? window?.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name.IndexOf("pane", StringComparison.OrdinalIgnoreCase) >= 0);

            var pane = new GameObject("RegolithHullPane");
            pane.transform.SetParent(st.transform, false);
            pane.layer = solid.gameObject.layer;
            pane.AddComponent<MeshFilter>().sharedMesh = Load(paneFile, OnTheFace);
            var paneRenderer = pane.AddComponent<MeshRenderer>();
            if (glassMaterial != null) paneRenderer.sharedMaterial = glassMaterial;
            var whole = pane.AddComponent<BoxCollider>();
            whole.center = pane.transform.InverseTransformPoint(solid.transform.TransformPoint(solid.center));
            whole.size = solid.size;

            // the wall's one solid box becomes the first of four round the opening
            var c = solid.center; float depth = solid.size.z;
            var frame = new List<Collider>();
            void Strip(BoxCollider box, float x0, float x1, float y0, float y1) { box.center = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, c.z); box.size = new Vector3(x1 - x0, y1 - y0, depth); frame.Add(box); }
            Strip(solid, -1f, -half, -1f, 1f);
            Strip(solid.gameObject.AddComponent<BoxCollider>(), half, 1f, -1f, 1f);
            Strip(solid.gameObject.AddComponent<BoxCollider>(), -half, half, -1f, -half);
            Strip(solid.gameObject.AddComponent<BoxCollider>(), -half, half, half, 1f);

            var open = states[1];
            var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            var glazed = (BuildState)clone.Invoke(open, null); // takes the finished wall's air and light flags
            glazed.RendererInstance = null;
            glazed.Interactables = new List<Interactable>();
            glazed.StateMeshes = new List<Mesh>();
            glazed.LinkedGameObjects = new List<GameObject>(open.LinkedGameObjects ?? new List<GameObject>()) { pane };
            glazed.Visualizer = paneRenderer;
            glazed.RenderMode = BuildStateRenderMode.OnMineAndPreviousStates;
            glazed.Colliders = new List<Collider> { whole };
            var tool = (ToolUse)clone.Invoke(open.Tool, null);
            tool.ToolEntry = glass; tool.EntryQuantity = 1; tool.ToolEntry2 = null; tool.EntryQuantity2 = 0; tool.ExitQuantity = 1;
            glazed.Tool = tool;

            open.RenderMode = BuildStateRenderMode.OnMineAndPreviousStates; // the wall stays drawn under the glass
            open.Colliders = frame;
            open.BlockAir = false; open.AlwaysBlockAir = false;
            pane.SetActive(false);
            st.BuildStates = new List<BuildState> { states[0], open, glazed };
            Plugin.Log.LogInfo($"[Regolith] {st.PrefabName}: glazed with 1 {glass.PrefabName}; opening {2f * half:0.00} m; glass material {(glassMaterial != null ? glassMaterial.name : "none")}.");
        }

        // ---- titanium doors -----------------------------------------------------------------------------------------------------------

        /// <summary>Each metal's powered door and manual hatches on one kit. Called after the pass that finishes our machines, which must not touch a door's parts.</summary>
        public static void RegisterDoors(List<Thing> sources, Material palette)
        {
            foreach (var metal in Metals)
            {
                try
                {
                    var sheets = sources.FirstOrDefault(q => q != null && q.PrefabName == metal.Sheets) as Item;
                    var kit = ContentRegistry.Clone<MultiConstructor>(sources, "ItemKitDoor", metal.DoorKit, k => k.Constructables = new List<Structure>());
                    if (sheets == null || kit == null) { Plugin.Log.LogWarning($"[Regolith] {metal.Name} doors not registered: sheets {sheets != null}, kit {kit != null}."); continue; }
                    ItemArt.ApplyKit(kit, Shiny(palette, metal.DoorKit));
                    BuiltIn(sources, metal.Paint, kit);
                    Offer(kit, PoweredDoor(sources, metal, kit, sheets));
                    // Three looks of one hatch (the rectangular, a smaller round one without a window and a larger round one with a window, all functionally the same): the same donor, cost and colliders (the round ones hold a little more).
                    // The way through stays the donor's rectangle.
                    foreach (var look in Hatches) Offer(kit, Hatch(sources, metal, kit, sheets, look));
                }
                catch (Exception e) { Plugin.Log.LogError($"[Regolith] {metal.Name} doors not registered: {e}"); }
            }
        }

        /// <summary>The metal's own picture of a door part where the art pass has made one, else the titanium one (the paint recolours either).</summary>
        private static string DoorPicture(Metal metal, string part)
        {
            string own = part + "_" + metal.Name.ToLowerInvariant();
            return File.Exists(Path.Combine(Folder, own + ".png")) ? own : part + "_titanium";
        }

        private static Material DoorFinish(Structure st, string texture) => Finish(st.PrefabName, texture, st);

        private static void Strengthen(Structure st, List<Thing> sources, Metal metal, MultiConstructor kit, Item sheets)
        {
            st.maxPressureDelta = metal.KPa;
            st.ThingHealth = metal.Health;
            BuiltIn(sources, metal.Paint, st);
            st.UpgradePrefab = null; // the composite door can be turned into the game's glass door: not ours
            if (st.BuildStates != null && st.BuildStates.Count > 0 && st.BuildStates[0].Tool != null) st.BuildStates[0].Tool.ToolEntry = kit;
            RepairWith(st, sheets, 1);
        }

        /// <summary>Put a part on a child of the donor, found by name.</summary>
        private static bool Part(Structure st, string child, Mesh mesh, Material material)
        {
            var filter = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == child && f.gameObject != st.gameObject);
            if (filter == null) { Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: the donor has no part '{child}'."); return false; }
            filter.sharedMesh = mesh;
            Wear(filter, material);
            return true;
        }

        /// <summary>The hatch's window (the game's has one, and the first model of ours had none): glass in the opening the leaf's model leaves, riding on
        /// the leaf. In the leaf's own space, like the leaf. Skipped while there is no pane model.</summary>
        private static void PaneInLeaf(Structure st, List<Thing> sources, string leafName, string paneFile)
        {
            if (!File.Exists(Path.Combine(Folder, paneFile + ".obj"))) return;
            var leaf = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == leafName);
            var glass = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureCompositeDoor")?.GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r => r.name == "Glass")?.sharedMaterials.FirstOrDefault(m => m != null && m.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0);
            if (leaf == null || glass == null) { Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: no window pane (leaf {leaf != null}, glass {glass != null})."); return; }
            var pane = new GameObject("RegolithHatchPane");
            pane.transform.SetParent(leaf.transform, false);
            pane.layer = leaf.gameObject.layer;
            pane.AddComponent<MeshFilter>().sharedMesh = LoadAsDrawn(paneFile);
            pane.AddComponent<MeshRenderer>().sharedMaterial = glass;
        }

        /// <summary>
        /// Moves both hand wheels up the leaf. The click zones ride on them. The game's open and close animation sets the wheels' places from its own
        /// keyframes (one list closed, one open), so those move by as much; they are this copy's own, not the vanilla hatch's.
        /// </summary>
        private static void RaiseWheel(Structure st, float up)
        {
            var wheels = st.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Handle1" || t.name == "Handle2").ToList();
            foreach (var wheel in wheels) wheel.localPosition += Vector3.up * up;
            int keys = 0;
            foreach (var anim in st.GetComponentsInChildren<BinaryTransformAnimComponent>(true))
                foreach (var list in new[] { "state0", "state1" })
                    if (AccessTools.Field(typeof(BinaryTransformAnimComponent), list)?.GetValue(anim) is AnimKeyFrameCollection frames)
                        foreach (var key in frames.AnimData)
                            if (wheels.Contains(key.transform)) { key.position += Vector3.up * up; keys++; }
            if (wheels.Count == 2 && keys == 4) Plugin.Log.LogInfo($"[Regolith] {st.PrefabName}: wheels raised {up:0.00} m (2 wheels, 4 keyframes).");
            else Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: wheels not moved as expected ({wheels.Count} wheels, {keys} keyframes).");
        }

        /// <summary>
        /// The placement preview is the finished piece as it stands, put together from its parts: a door kept the vanilla door's preview, so a round
        /// hatch showed a square one. A round rim is made of short edges, so shorter ones are drawn than for a wall.
        /// </summary>
        private static void Ghost(Structure st, MeshFilter body, params string[] parts)
        {
            var filters = st.GetComponentsInChildren<MeshFilter>(true).Where(f => f.gameObject != st.gameObject && parts.Contains(f.name)).ToList();
            if (body != null) filters.Insert(0, body);
            var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            foreach (var filter in filters)
            {
                var part = filter.sharedMesh;
                if (part == null || !part.isReadable) continue;
                int first = verts.Count;
                foreach (var v in part.vertices) verts.Add(st.transform.InverseTransformPoint(filter.transform.TransformPoint(v)));
                foreach (var n in part.normals) normals.Add(st.transform.InverseTransformDirection(filter.transform.TransformDirection(n)));
                uvs.AddRange(part.uv);
                foreach (var i in part.triangles) tris.Add(first + i);
            }
            if (verts.Count == 0 || normals.Count != verts.Count || uvs.Count != verts.Count)
            {
                Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: placement preview left as the donor's ({filters.Count} parts, {verts.Count} points).");
                return;
            }
            var whole = new Mesh { name = st.PrefabName + "_ghost" };
            if (verts.Count > 65000) whole.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            whole.SetVertices(verts); whole.SetNormals(normals); whole.SetUVs(0, uvs); whole.SetTriangles(tris, 0);
            whole.RecalculateBounds();
            StructureArt.ReplaceBlueprint(st, whole, whole.vertices, st.PrefabName, shortestEdge: 0.07f, mostEdges: 1200);
        }

        private static Structure PoweredDoor(List<Thing> sources, Metal metal, MultiConstructor kit, Item sheets)
        {
            string name = "StructureRegolith" + metal.Name + "Door";
            if (!Present(name, "Door_Powered", "Door_Powered_leafL", "Door_Powered_leafR", "Broken_Door_Powered", "Door_Powered_build1", "Door_Powered_build2", "Door_Powered_build2_sheet")) return null;
            return ContentRegistry.CloneStructure(sources, "StructureCompositeDoor", name, st =>
            {
                var frame = DoorFinish(st, DoorPicture(metal, "tex_doorframe"));
                var leaf = DoorFinish(st, DoorPicture(metal, "tex_doorleaf"));
                var rootFilter = st.GetComponent<MeshFilter>();
                if (rootFilter != null) { rootFilter.sharedMesh = LoadAsDrawn("Door_Powered"); Wear(rootFilter, frame); }
                Part(st, "InteriorDoor1", LoadAsDrawn("Door_Powered_leafL"), leaf);
                Part(st, "InteriorDoor2", LoadAsDrawn("Door_Powered_leafR"), leaf); // the donor's glass pane sits in this leaf's window

                var wreck = frame == null ? null : new Material(frame) { name = "RegolithMetalWreck" };
                foreach (var child in new[] { "CompositeDoorBrokenState01", "CompositeDoorBrokenState02", "CompositeDoorDestroyed" })
                {
                    var filter = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == child);
                    if (filter == null) continue;
                    var mesh = LoadAsDrawn("Broken_Door_Powered"); // drawn about the door's middle: moved into the child's own space
                    var v = mesh.vertices;
                    for (int i = 0; i < v.Length; i++) v[i] = filter.transform.InverseTransformPoint(st.transform.TransformPoint(v[i]));
                    mesh.vertices = v; mesh.RecalculateBounds();
                    filter.sharedMesh = mesh;
                    Wear(filter, wreck);
                }

                // kit, wrench, a sheet of its metal, glass sheet (the donor has no glass step: one is put in before the finished state)
                var removal = st.BuildStates?.LastOrDefault()?.Tool?.ToolExit;
                MachineArt.InsertBuildState(st, "_Sheet");
                MachineArt.SetStageTools(sources, st, (null, 0, "ItemWrench"), (metal.Sheets, 1, "ItemWeldingTorch"), ("ItemGlassSheets", 1, null));
                // the half-built stages (after InsertBuildState, so the sheet stage's own object exists): skeleton, skeleton with its collar, plated frame
                var bare = DoorFinish(st, DoorPicture(metal, "tex_doorbuild"));
                Part(st, "CompositeDoorBuildState01", LoadAsDrawn("Door_Powered_build1"), bare);
                Part(st, "CompositeDoorBuildState02", LoadAsDrawn("Door_Powered_build2"), bare);
                Part(st, "CompositeDoorBuildState02_Sheet", LoadAsDrawn("Door_Powered_build2_sheet"), frame);
                if (st.BuildStates != null && st.BuildStates.Count == 4)
                {
                    foreach (int i in new[] { 2, 3 })
                        if (st.BuildStates[i].Tool != null) { st.BuildStates[i].Tool.ToolExit = removal; st.BuildStates[i].Tool.ExitQuantity = 1; }
                }
                Strengthen(st, sources, metal, kit, sheets);
                Ghost(st, rootFilter, "InteriorDoor1", "InteriorDoor2");
                Plugin.Log.LogInfo($"[Regolith] {name}: {metal.KPa:0} kPa, health {metal.Health:0}, {st.BuildStates?.Count} build states.");
            });
        }

        private class HatchLook
        {
            public string Suffix, Model, FramePicture, LeafPicture;
            public bool Window;
            public float WheelUp; // the small round door is centred, so its wheel goes to the middle too
            public float ExtraKPa; // a round door spreads the load: +100 without a window, +50 with one
        }

        private static readonly HatchLook[] Hatches =
        {
            new HatchLook { Suffix = "Hatch", Model = "Door_Hatch", FramePicture = "tex_doorhatchframe", LeafPicture = "tex_doorhatchleaf", Window = true },
            new HatchLook { Suffix = "HatchRoundA", ExtraKPa = 100f, WheelUp = 0.28f, Model = "Door_HatchRoundA", FramePicture = "tex_doorhatchroundA_frame", LeafPicture = "tex_doorhatchroundA_leaf" },
            new HatchLook { Suffix = "HatchRoundB", ExtraKPa = 50f, Model = "Door_HatchRoundB", FramePicture = "tex_doorhatchroundB_frame", LeafPicture = "tex_doorhatchroundB_leaf", Window = true },
        };

        private static Structure Hatch(List<Thing> sources, Metal metal, MultiConstructor kit, Item sheets, HatchLook look)
        {
            string name = "StructureRegolith" + metal.Name + look.Suffix, model = look.Model;
            // the three share one pair of wheels
            if (!Present(name, model, model + "_leaf", "Door_Hatch_wheel1", "Door_Hatch_wheel2", "Broken_" + model, model + "_build0")) return null;
            if (look.Window && !Present(name, model + "_pane")) return null;
            return ContentRegistry.CloneStructure(sources, "StructureManualHatch", name, st =>
            {
                var frame = DoorFinish(st, DoorPicture(metal, look.FramePicture));
                var leaf = DoorFinish(st, DoorPicture(metal, look.LeafPicture));
                Part(st, "StructureManualHatch", LoadAsDrawn(model), frame);
                Part(st, "Hatch_Door", LoadAsDrawn(model + "_leaf"), leaf);
                Part(st, "Handle1", LoadAsDrawn("Door_Hatch_wheel1"), leaf);
                Part(st, "Handle2", LoadAsDrawn("Door_Hatch_wheel2"), leaf);
                Part(st, "StructureManualHatchBuildstate0", LoadAsDrawn(model + "_build0"), DoorFinish(st, DoorPicture(metal, "tex_doorbuild")));
                if (look.Window) PaneInLeaf(st, sources, "Hatch_Door", model + "_pane");
                if (look.WheelUp != 0f) RaiseWheel(st, look.WheelUp);

                MachineArt.SetStageTools(sources, st, (metal.Sheets, 1, "ItemWeldingTorch"));
                Strengthen(st, sources, metal, kit, sheets);
                st.maxPressureDelta = metal.HatchKPa + look.ExtraKPa;
                Ghost(st, null, "StructureManualHatch", "Hatch_Door", "Handle1", "Handle2"); // after the wheels have been placed

                if ((st.BrokenBuildStates == null || st.BrokenBuildStates.Count == 0) && frame != null)
                {
                    MachineArt.AddBrokenStates(st, 1, new[] { new Material(frame) { name = "RegolithMetalWreck" } });
                    var shown = st.BrokenBuildStates != null && st.BrokenBuildStates.Count > 0 ? st.BrokenBuildStates[0].BuildState.LinkedGameObjects.FirstOrDefault() : null;
                    if (shown?.GetComponent<MeshFilter>() is MeshFilter filter) filter.sharedMesh = LoadAsDrawn("Broken_" + model);
                }
                Plugin.Log.LogInfo($"[Regolith] {name}: {st.maxPressureDelta:0} kPa, health {metal.Health:0}, {st.BuildStates?.Count} build states, wreck {(st.BrokenBuildStates?.Count ?? 0)}.");
            });
        }
    }
}
