using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Replaces the placeholder look of our items with the meshes and thumbnails made by Art/blender/make_items.py, if the files
    /// are in the mod folder (Art/Items/&lt;PrefabName&gt;.obj and .png). An item with no art file keeps its tinted iron ore look.
    /// The mesh is read at startup (a small OBJ reader, so no asset bundle or Unity project is needed), fitted to the size and
    /// centre of the mesh it replaces so colliders and the physics scale stay right, and put on every mesh of the prefab.
    /// </summary>
    internal static class ItemArt
    {
        private static string _folder;
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        private static string Folder
        {
            get
            {
                if (_folder == null)
                {
                    var dll = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                    _folder = Path.Combine(dll, "Art", "Items");
                }
                return _folder;
            }
        }

        public static void Apply(Thing prefab, string artName = null)
        {
            try
            {
                string name = artName ?? prefab.PrefabName;
                var obj = Path.Combine(Folder, name + ".obj");
                if (File.Exists(obj)) ApplyMesh(prefab, name, obj);
                var png = Path.Combine(Folder, name + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
                var tex = Path.Combine(Folder, name + "_tex.png");
                if (File.Exists(tex)) ApplyTexture(prefab, tex);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Art for {prefab.PrefabName} not applied: {e.Message}");
            }
        }

        /// <summary>
        /// Kits in the vanilla style (Art/blender/make_kits.py): the mesh is UV-mapped onto the game's own flat-colour palette
        /// (spaceships_dif), so the kit wears that vanilla material untouched instead of a texture of ours. Without an art file the
        /// kit keeps the look of the vanilla kit it was copied from.
        /// </summary>
        public static void ApplyKit(Thing prefab, Material palette, string artName = null)
        {
            try
            {
                string name = artName ?? prefab.PrefabName;
                var obj = Path.Combine(Folder, name + ".obj");
                if (!File.Exists(obj) || palette == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Kit art for {prefab.PrefabName} not applied (file {File.Exists(obj)}, palette material {palette != null}).");
                    return;
                }
                ApplyMesh(prefab, name, obj, matchThinAxis: true);
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                    r.sharedMaterials = new[] { palette };
                FitHighlight(prefab);
                var png = Path.Combine(Folder, name + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Kit art for {prefab.PrefabName} not applied: {e.Message}");
            }
        }

        /// <summary>
        /// A model drawn in the vanilla prefab's own root frame (the dry-powder extinguisher: its spray point, slot and colliders are the vanilla item's and stay put). The mesh
        /// replaces the root's exactly as read (no re-centring, no scaling, colliders untouched), every renderer takes the game's palette material, and the .png is the thumbnail.
        /// </summary>
        public static void ApplyInPlace(Thing prefab, Material palette)
        {
            try
            {
                var obj = Path.Combine(Folder, prefab.PrefabName + ".obj");
                if (!File.Exists(obj) || palette == null) { Plugin.Log.LogWarning($"[Regolith] Art for {prefab.PrefabName} not applied (file {File.Exists(obj)}, palette material {palette != null})."); return; }
                var mesh = ReadObj(obj, prefab.PrefabName + "_art");
                foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) f.sharedMesh = mesh;
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterials = new[] { palette };
                var png = Path.Combine(Folder, prefab.PrefabName + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
                Plugin.Log.LogInfo($"[Regolith] Art for {prefab.PrefabName} applied in place (bounds {mesh.bounds.min:0.000} .. {mesh.bounds.max:0.000}).");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Art for {prefab.PrefabName} not applied: {e.Message}"); }
        }

        /// <summary>
        /// Gives an item the mesh and material of a vanilla item (a metal product wears the vanilla ingot, as every vanilla ingot shares one
        /// mesh and differs only by material colour). Nothing of the game's is shipped: the mesh and material are taken from the loaded
        /// prefab. The material is a copy with its colour multiplied, which is how the game tells its own ingots apart.
        /// </summary>
        public static void ApplyVanillaLook(Thing prefab, Thing source, Color colour, float size = 1f)
        {
            try
            {
                if (source == null) { Plugin.Log.LogWarning($"[Regolith] Vanilla look for {prefab.PrefabName} not applied: source prefab not found."); return; }
                var srcFilter = source.GetComponentInChildren<MeshFilter>(true);
                var srcRenderer = srcFilter != null ? srcFilter.GetComponent<Renderer>() : null;
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (srcFilter == null || srcFilter.sharedMesh == null || srcRenderer == null || filters.Length == 0 || filters[0].sharedMesh == null) return;

                var src = srcFilter.sharedMesh;
                var ob = filters[0].sharedMesh.bounds;
                float f = size * Mathf.Abs(srcFilter.transform.lossyScale.x) / Mathf.Max(0.0001f, Mathf.Abs(filters[0].transform.lossyScale.x));
                Mesh fitted;
                if (src.isReadable)
                {
                    fitted = UnityEngine.Object.Instantiate(src);
                    fitted.name = prefab.PrefabName + "_art";
                    var verts = fitted.vertices;
                    var sb = src.bounds;
                    for (int i = 0; i < verts.Length; i++) verts[i] = (verts[i] - sb.center) * f + ob.center;
                    fitted.vertices = verts;
                    fitted.RecalculateBounds();
                    FitColliders(prefab, filters[0].transform, fitted, true);
                }
                else
                {
                    fitted = src; // cannot be resized or measured; used as it is
                    Plugin.Log.LogInfo($"[Regolith] Art: {source.PrefabName} mesh is not readable; {prefab.PrefabName} wears it unscaled and keeps its colliders.");
                }
                foreach (var mf in filters) mf.sharedMesh = fitted;

                var mats = new Material[srcRenderer.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = srcRenderer.sharedMaterials[i];
                    if (m == null) continue;
                    var copy = new Material(m) { name = prefab.PrefabName + "_" + m.name };
                    if (copy.HasProperty("_Color"))
                    {
                        var baseColour = m.GetColor("_Color");
                        copy.SetColor("_Color", new Color(baseColour.r * colour.r, baseColour.g * colour.g, baseColour.b * colour.b, baseColour.a));
                        Plugin.Debug($"Art: {prefab.PrefabName} wears {source.PrefabName}'s material '{m.name}' (shader {m.shader.name}, colour {baseColour} -> {copy.GetColor("_Color")}).");
                    }
                    mats[i] = copy;
                }
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterials = mats;

                var png = Path.Combine(Folder, prefab.PrefabName + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Vanilla look for {prefab.PrefabName} not applied: {e.Message}");
            }
        }
        /// <summary>
        /// Rock lumps and crystals: the item wears a vanilla ore or ice lump (its mesh, and its material with the normal map that belongs
        /// to that mesh), with OUR diffuse texture (and specular, for the ore shader) painted to that mesh by Art/blender/make_lumps.py.
        /// The mesh and material come from the loaded game; no vanilla texture is tinted or shipped. The item keeps its own colliders and scale.
        /// </summary>
        /// <param name="artName">Find the art files (Items/&lt;artName&gt;_tex.png, _mesh.obj, _spec.png and the icon) under this name instead of the prefab's own: one set of files shared by many generated items.</param>
        /// <param name="multiply">Multiply every pixel of the texture by this colour (the shared neutral grey texture takes the product's colour); the icon is tinted by the caller.</param>
        public static void ApplyLump(Thing prefab, Thing source, bool boxCollider = false, bool ownTint = false, string artName = null, Color? multiply = null, string sharedSpec = null)
        {
            try
            {
                string name = artName ?? prefab.PrefabName;
                var texPath = Path.Combine(Folder, name + "_tex.png");
                var srcFilter = source != null ? source.GetComponentInChildren<MeshFilter>(true) : null;
                var srcRenderer = srcFilter != null ? srcFilter.GetComponent<Renderer>() : null;
                if (!File.Exists(texPath) || srcFilter == null || srcFilter.sharedMesh == null || srcRenderer == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Lump art for {name} not applied (texture {File.Exists(texPath)}, source {(source != null ? source.PrefabName : "none")}, mesh {srcFilter != null}).");
                    return;
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!tex.LoadImage(File.ReadAllBytes(texPath))) return;
                if (multiply.HasValue)
                {
                    var mc = multiply.Value; var px = tex.GetPixels32();
                    for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)Mathf.Clamp(px[i].r * mc.r, 0f, 255f), (byte)Mathf.Clamp(px[i].g * mc.g, 0f, 255f), (byte)Mathf.Clamp(px[i].b * mc.b, 0f, 255f), px[i].a);
                    tex.SetPixels32(px); tex.Apply(true);
                }
                tex.name = prefab.PrefabName + "_art"; tex.wrapMode = TextureWrapMode.Repeat;
                // A mineral whose crystal form no vanilla lump has (cubes of galena, octahedra of magnetite: Art/blender/make_crystals.py) brings its
                // OWN mesh, Items/<name>_mesh.obj, modelled in the item's root frame in metres. It still borrows the source's material for the shader.
                Mesh own = null;
                var ownPath = Path.Combine(Folder, name + "_mesh.obj");
                if (File.Exists(ownPath)) own = ReadObj(ownPath, name + "_mesh");
                Texture2D spec = null;
                var specPath = Path.Combine(Folder, name + "_spec.png");
                if (sharedSpec != null && !File.Exists(specPath)) specPath = Path.Combine(Folder, sharedSpec + "_spec.png"); // no sheen map of its own: another item's
                if (File.Exists(specPath))
                {
                    spec = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (spec.LoadImage(File.ReadAllBytes(specPath))) { spec.name = name + "_spec"; spec.wrapMode = TextureWrapMode.Repeat; } else spec = null;
                }

                // The size on screen is the mesh times the transform it hangs on. Give our mesh object the same placement, turn and scale
                // (relative to the item's root) as the vanilla item's, so ours is exactly the vanilla item's size before the item's own scale.
                var srcRoot = source.transform;
                var relPos = srcRoot.InverseTransformPoint(srcFilter.transform.position);
                var relRot = Quaternion.Inverse(srcRoot.rotation) * srcFilter.transform.rotation;
                var sl = srcFilter.transform.lossyScale; var rl = srcRoot.lossyScale;
                var relScale = new Vector3(sl.x / Mathf.Max(1e-4f, rl.x), sl.y / Mathf.Max(1e-4f, rl.y), sl.z / Mathf.Max(1e-4f, rl.z));
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    mf.sharedMesh = own != null ? own : srcFilter.sharedMesh;
                    if (mf.transform != prefab.transform && mf.transform.parent == prefab.transform)
                    {
                        if (own != null) { mf.transform.localPosition = Vector3.zero; mf.transform.localRotation = Quaternion.identity; mf.transform.localScale = Vector3.one; } // our mesh is already in the root's frame
                        else { mf.transform.localPosition = relPos; mf.transform.localRotation = relRot; mf.transform.localScale = relScale; }
                    }
                    else if (srcFilter.transform != srcRoot)
                        Plugin.Log.LogInfo($"[Regolith] Art: {name}: mesh object is not a direct child of the item, so {source.PrefabName}'s mesh placement (scale {relScale}) could not be copied.");
                }
                var wb = srcFilter.sharedMesh.bounds.size; var ts = prefab.transform.localScale.x;
                Plugin.Debug($"Art: {name} size in game {wb.x * relScale.x * ts:F3} x {wb.y * relScale.y * ts:F3} x {wb.z * relScale.z * ts:F3} m (vanilla {source.PrefabName} {wb.x * relScale.x:F3} x {wb.y * relScale.y:F3} x {wb.z * relScale.z:F3}, item scale {ts:F2}, mesh scale {relScale}).");
                var mats = new Material[srcRenderer.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = srcRenderer.sharedMaterials[i];
                    if (m == null) continue;
                    var copy = new Material(m) { name = name + "_" + m.name };
                    if (copy.HasProperty("_MainTex")) copy.SetTexture("_MainTex", tex);
                    if (spec != null && copy.HasProperty("_SpecularTex")) copy.SetTexture("_SpecularTex", spec);
                    if (own != null)
                    {
                        // The source's normal map is laid out for the source's shape: on our mesh it would be noise across flat crystal faces.
                        var cleared = new List<string>();
                        foreach (var normalProp in new[] { "_Normal", "_BumpMap", "_NormalMap", "_SpecMap", "_Thickness" }) // the last two are the ice shader's: its own specular and thickness maps, laid out for the donor too
                            if (copy.HasProperty(normalProp) && copy.GetTexture(normalProp) != null) { copy.SetTexture(normalProp, null); cleared.Add(normalProp); }
                        var ob = own.bounds.size;
                        Plugin.Debug($"Art: {name} wears its own mesh ({own.vertexCount} vertices, {ob.x:F3} x {ob.y:F3} x {ob.z:F3} m) on {source.PrefabName}'s material (shader {m.shader.name}); maps of the donor's shape cleared: {(cleared.Count > 0 ? string.Join(", ", cleared) : "none found")}.");
                    }
                    // The borrowed material can carry the vanilla item's own colour in a colour property (the ice shader glows with it where
                    // light comes through: Magnesium Sulphate on the Nitrice lump showed green in the shade). Any clearly coloured property
                    // takes the hue of our texture instead, keeping its own brightness and alpha; greys and whites are left alone.
                    var ours = AverageColour(tex);
                    var sh = m.shader;
                    for (int pi = 0; pi < sh.GetPropertyCount(); pi++)
                    {
                        if (sh.GetPropertyType(pi) != UnityEngine.Rendering.ShaderPropertyType.Color) continue;
                        var prop = sh.GetPropertyName(pi);
                        var was = m.GetColor(prop);
                        Color.RGBToHSV(was, out _, out float sat, out float val);
                        string note = "kept";
                        if (ownTint && sat > 0.15f && val > 0.02f && prop != "_EmissionColor")
                        {
                            float peak = Mathf.Max(ours.r, ours.g, ours.b, 0.001f);
                            var now = new Color(ours.r / peak * val, ours.g / peak * val, ours.b / peak * val, was.a);
                            copy.SetColor(prop, now);
                            note = $"-> {now}";
                        }
                        Plugin.Debug($"Art: {name} material colour {prop} = {was} {note}.");
                    }
                    mats[i] = copy;
                    Plugin.Debug($"Art: {name} wears {source.PrefabName}'s lump (shader {m.shader.name}, textures [{string.Join(",", m.GetTexturePropertyNames())}]).");
                }
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterials = mats;

                if (boxCollider)
                {
                    // A bag is not a round lump: give it a box the size of the borrowed mesh (its bounds are known even when the mesh is not readable).
                    var meshSpace = prefab.GetComponentInChildren<MeshFilter>(true).transform;
                    var mb = srcFilter.sharedMesh.bounds;
                    foreach (var old in prefab.GetComponentsInChildren<Collider>(true))
                    {
                        if (old.isTrigger) continue;
                        var go = old.gameObject; var pm = old.sharedMaterial;
                        var b = new Bounds(go.transform.InverseTransformPoint(meshSpace.TransformPoint(mb.center)), Vector3.zero);
                        for (int i = 0; i < 8; i++)
                        {
                            var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                            b.Encapsulate(go.transform.InverseTransformPoint(meshSpace.TransformPoint(corner)));
                        }
                        UnityEngine.Object.DestroyImmediate(old);
                        var bc = go.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size; bc.sharedMaterial = pm;
                    }
                }

                BlueprintFrom(prefab, source);
                FitHighlight(prefab);

                var png = Path.Combine(Folder, name + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Lump art for {prefab.PrefabName} not applied: {e.Message}");
            }
        }
        /// <summary>
        /// Metal ingots: the item wears a vanilla ingot (its mesh and its material) in a colour of its own. This is how the game itself
        /// tells its ingots apart: Copper and Steel share one mesh and one set of textures and differ only in the material's colour
        /// (machine dump: both wear "steel generic scratched diffuse"). So the material is a copy with our colour set; no texture is
        /// altered or shipped. The icon is our own render of that ingot in that colour (Art/blender/make_ingots.py).
        /// </summary>
        public static void ApplyIngot(Thing prefab, Thing source, Color colour)
        {
            try
            {
                string name = prefab.PrefabName;
                var srcFilter = source != null ? source.GetComponentInChildren<MeshFilter>(true) : null;
                var srcRenderer = srcFilter != null ? srcFilter.GetComponent<Renderer>() : null;
                if (srcFilter == null || srcFilter.sharedMesh == null || srcRenderer == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Ingot art for {name} not applied (source {(source != null ? source.PrefabName : "none")}, mesh {srcFilter != null}).");
                    return;
                }
                var srcRoot = source.transform;
                var relPos = srcRoot.InverseTransformPoint(srcFilter.transform.position);
                var relRot = Quaternion.Inverse(srcRoot.rotation) * srcFilter.transform.rotation;
                var sl = srcFilter.transform.lossyScale; var rl = srcRoot.lossyScale;
                var relScale = new Vector3(sl.x / Mathf.Max(1e-4f, rl.x), sl.y / Mathf.Max(1e-4f, rl.y), sl.z / Mathf.Max(1e-4f, rl.z));
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    mf.sharedMesh = srcFilter.sharedMesh;
                    if (mf.transform != prefab.transform && mf.transform.parent == prefab.transform)
                    {
                        mf.transform.localPosition = relPos; mf.transform.localRotation = relRot; mf.transform.localScale = relScale;
                    }
                }
                var mats = new Material[srcRenderer.sharedMaterials.Length];
                string was = "";
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = srcRenderer.sharedMaterials[i];
                    if (m == null) continue;
                    var copy = new Material(m) { name = name + "_" + m.name };
                    if (copy.HasProperty("_Color")) { was = m.GetColor("_Color").ToString(); copy.SetColor("_Color", colour); }
                    mats[i] = copy;
                }
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterials = mats;
                // an ingot is a brick, not a round lump: a box the size of the borrowed mesh
                var meshSpace = prefab.GetComponentInChildren<MeshFilter>(true).transform;
                var mb = srcFilter.sharedMesh.bounds;
                foreach (var old in prefab.GetComponentsInChildren<Collider>(true))
                {
                    if (old.isTrigger) continue;
                    var go = old.gameObject; var pm = old.sharedMaterial;
                    var b = new Bounds(go.transform.InverseTransformPoint(meshSpace.TransformPoint(mb.center)), Vector3.zero);
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        b.Encapsulate(go.transform.InverseTransformPoint(meshSpace.TransformPoint(corner)));
                    }
                    UnityEngine.Object.DestroyImmediate(old);
                    var bc = go.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size; bc.sharedMaterial = pm;
                }
                BlueprintFrom(prefab, source);
                FitHighlight(prefab);
                var png = Path.Combine(Folder, name + ".png");
                if (File.Exists(png)) ApplyThumbnail(prefab, png);
                Plugin.Debug($"Ingot art: {name} wears {source.PrefabName}'s ingot in colour {colour} (that ingot's own colour {was}); icon {(File.Exists(png) ? "ours" : "MISSING")}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Ingot art for {prefab.PrefabName} not applied: {e.Message}"); }
        }

        /// <summary>
        /// The green outline shown when an item is about to be put down is not the item's own mesh: the game draws it from the prefab's
        /// Blueprint object (a mesh and a list of outline edges). An item copied from iron ore keeps iron ore's. Give ours an outline of its
        /// own model: a copy of the blueprint carrying our mesh and that mesh's hard edges.
        /// </summary>
        internal static void BlueprintFromMesh(Thing prefab, Mesh mesh, Transform meshSpace)
        {
            try
            {
                if (prefab.Blueprint == null || !mesh.isReadable) return;
                var bp = UnityEngine.Object.Instantiate(prefab.Blueprint, prefab.transform.parent);
                bp.name = prefab.PrefabName + "_blueprint";
                var src = mesh.vertices; var tris = mesh.triangles;
                var rootVerts = new Vector3[src.Length];
                for (int i = 0; i < src.Length; i++) rootVerts[i] = prefab.transform.InverseTransformPoint(meshSpace.TransformPoint(src[i]));
                foreach (var mf in bp.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var copy = new Mesh { name = prefab.PrefabName + "_blueprint_" + mf.name };
                    var verts = new Vector3[rootVerts.Length];
                    for (int i = 0; i < verts.Length; i++) verts[i] = mf.transform.InverseTransformPoint(bp.transform.TransformPoint(rootVerts[i]));
                    copy.vertices = verts; copy.normals = mesh.normals; copy.uv = mesh.uv; copy.triangles = tris;
                    copy.RecalculateBounds();
                    mf.sharedMesh = copy;
                }
                var wf = bp.GetComponent<Wireframe>();
                if (wf != null)
                {
                    var b = new Bounds(rootVerts[0], Vector3.zero);
                    foreach (var v in rootVerts) b.Encapsulate(v);
                    wf.BlueprintBounds = b;
                    wf.WireframeEdges = StructureArt.HardEdges(rootVerts, tris, b.center);
                }
                bp.transform.localScale = prefab.transform.localScale;
                prefab.Blueprint = bp;
                Plugin.Debug($"Art: {prefab.PrefabName} put-down outline rebuilt from its own model ({(wf != null ? wf.WireframeEdges.Count : 0)} edges).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Could not rebuild the put-down outline of {prefab.PrefabName}: {e.Message}");
            }
        }

        /// <summary>An item that wears a vanilla item's mesh also takes that item's put-down outline (scaled like the item).</summary>
        internal static void BlueprintFrom(Thing prefab, Thing source)
        {
            try
            {
                if (source == null || source.Blueprint == null) { Plugin.Log.LogInfo($"[Regolith] Art: {prefab.PrefabName}: {(source != null ? source.PrefabName : "source")} has no put-down outline to take."); return; }
                float scale = prefab.transform.localScale.x;
                if (Mathf.Abs(scale - 1f) < 0.001f) prefab.Blueprint = source.Blueprint;
                else
                {
                    var bp = UnityEngine.Object.Instantiate(source.Blueprint, prefab.transform.parent);
                    bp.name = prefab.PrefabName + "_blueprint";
                    bp.transform.localScale = bp.transform.localScale * scale;
                    prefab.Blueprint = bp;
                }
                Plugin.Debug($"Art: {prefab.PrefabName} takes {source.PrefabName}'s put-down outline (scale {scale:0.00}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Could not set the put-down outline of {prefab.PrefabName}: {e.Message}");
            }
        }
        /// <summary>
        /// The green highlight box drawn round an item under the cursor is Thing.Bounds: a box stored on the prefab, in the item's own space, with
        /// the prefab's own scale already in it. Our items are copies of iron ore and kept iron ore's box whatever model they were given (the
        /// highlight on Clay was far smaller than the lump). Refit it to the meshes the item now wears.
        /// </summary>
        internal static void FitHighlight(Thing prefab)
        {
            try
            {
                var root = prefab.transform;
                bool any = false; var b = new Bounds();
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var q = Vector3.Scale(root.InverseTransformPoint(mf.transform.TransformPoint(corner)), root.localScale);
                        if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q);
                    }
                }
                if (!any) return;
                var was = prefab.Bounds;
                prefab.Bounds = b;
                Plugin.Debug($"Art: {prefab.PrefabName} highlight box {was.size.x:F3} x {was.size.y:F3} x {was.size.z:F3} -> {b.size.x:F3} x {b.size.y:F3} x {b.size.z:F3} (centre {b.center:0.000}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Could not refit the highlight box of {prefab.PrefabName}: {e.Message}");
            }
        }
        /// <summary>The overall colour of one of our own textures (a coarse sample is enough).</summary>
        private static Color AverageColour(Texture2D tex)
        {
            float r = 0, g = 0, b = 0; int n = 0;
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    var c = tex.GetPixelBilinear((x + 0.5f) / 16f, (y + 0.5f) / 16f);
                    r += c.r; g += c.g; b += c.b; n++;
                }
            return new Color(r / n, g / n, b / n, 1f);
        }

        /// <summary>The game's flat-colour palette material, taken from a vanilla kit that wears it.</summary>
        public static Material FindPalette(List<Thing> sources)
        {
            foreach (var kitName in new[] { "ItemKitRecycler", "ItemKitSorter", "ItemKitFurnace", "ItemKitSolarPanel" })
            {
                var kit = sources.Find(q => q != null && q.PrefabName == kitName);
                if (kit == null) continue;
                foreach (var r in kit.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.mainTexture != null && m.mainTexture.name == "spaceships_dif") return m;
            }
            return null;
        }
        /// <summary>Flat or boxy things (moulds, kits, sacks) get a box collider; the rest a convex mesh collider of their own shape.</summary>
        private static bool UseBox(string name) => name.Contains("Mould") || name.StartsWith("ItemKit") || name.EndsWith("Bag") || name.EndsWith("Cement") || name.EndsWith("Plaster");

        /// <summary>
        /// The iron ore colliders do not match a flat tray or a sack: the item would balance on the ore's rounded shape and sit at odd angles
        /// with the model sunk in the floor. Replace them with ones that fit the new mesh.
        /// </summary>
        private static void FitColliders(Thing prefab, Transform meshSpace, Mesh mesh, bool box)
        {
            foreach (var old in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (old.isTrigger) continue;
                var go = old.gameObject;
                var material = old.sharedMaterial;
                var space = go.transform;

                // the mesh is in the mesh child's space; express it in this collider's space
                var verts = mesh.vertices;
                if (space != meshSpace)
                    for (int i = 0; i < verts.Length; i++) verts[i] = space.InverseTransformPoint(meshSpace.TransformPoint(verts[i]));

                UnityEngine.Object.DestroyImmediate(old);
                if (box)
                {
                    var b = new Bounds(verts[0], Vector3.zero);
                    foreach (var v in verts) b.Encapsulate(v);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = b.center; bc.size = b.size; bc.sharedMaterial = material;
                }
                else
                {
                    var m = new Mesh { name = mesh.name + "_collider" };
                    m.vertices = verts; m.triangles = mesh.triangles;
                    var mc = go.AddComponent<MeshCollider>();
                    mc.convex = true; mc.sharedMesh = m; mc.sharedMaterial = material;
                }
            }
        }

        private static void ApplyMesh(Thing prefab, string name, string path, bool matchThinAxis = false)
        {
            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0) return;
            var original = filters[0].sharedMesh;
            if (original == null) return;

            if (!Cache.TryGetValue(name, out var mesh))
            {
                mesh = ReadObj(path, name);
                Cache[name] = mesh;
            }

            // fit to the mesh being replaced: same longest side, same centre
            var ob = original.bounds;
            var nb = mesh.bounds;
            float scale = Mathf.Max(ob.size.x, ob.size.y, ob.size.z) / Mathf.Max(0.0001f, Mathf.Max(nb.size.x, nb.size.y, nb.size.z));
            // Our kits are modelled lying flat (thin along y). A vanilla kit modelled thin along z (the wall kit) gets ours turned to match,
            // so it rests and sits in the hand the way the kit it replaces does.
            if (matchThinAxis && ob.size.z < 0.5f * Mathf.Min(ob.size.x, ob.size.y) && nb.size.y < Mathf.Min(nb.size.x, nb.size.z))
            {
                var turned = UnityEngine.Object.Instantiate(mesh);
                var tv = turned.vertices; var tn = turned.normals;
                for (int i = 0; i < tv.Length; i++) { tv[i] = new Vector3(tv[i].x, -tv[i].z, tv[i].y); tn[i] = new Vector3(tn[i].x, -tn[i].z, tn[i].y); }
                turned.vertices = tv; turned.normals = tn; turned.RecalculateBounds();
                mesh = turned; nb = mesh.bounds;
                scale = Mathf.Max(ob.size.x, ob.size.y, ob.size.z) / Mathf.Max(0.0001f, Mathf.Max(nb.size.x, nb.size.y, nb.size.z));
                Plugin.Debug($"Art: {name} turned to lie in the xy plane like the kit it replaces.");
            }            // Kits are modelled in real metres to the vanilla pallet's size. Fitting them to the kit they were copied from made the
            // Electric Kiln kit far too big (the Advanced Furnace kit is a long bundle), so they keep their own size.
            if (matchThinAxis)
            {
                float ls = Mathf.Abs(filters[0].transform.lossyScale.x);
                scale = ls > 0.0001f ? 1f / ls : 1f;
                Plugin.Debug($"Art: {name} kept at its modelled size ({nb.size.x:F3} x {nb.size.y:F3} x {nb.size.z:F3} m; the kit it replaces is {ob.size.x:F3} x {ob.size.y:F3} x {ob.size.z:F3}).");
            }
            var fitted = UnityEngine.Object.Instantiate(mesh);
            fitted.name = name + "_art";
            var verts = fitted.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] = (verts[i] - nb.center) * scale + ob.center;
            fitted.vertices = verts;
            fitted.RecalculateBounds();

            foreach (var f in filters) f.sharedMesh = fitted;
            FitColliders(prefab, filters[0].transform, fitted, UseBox(name) || matchThinAxis); // kits, moulds and sacks are boxy
            if (matchThinAxis) BlueprintFromMesh(prefab, fitted, filters[0].transform); // kits and moulds: the put-down outline follows the new model
            Plugin.Debug($"Art: {name} mesh applied ({fitted.vertexCount} vertices).");
        }

        /// <summary>A painted texture in place of the tinted iron-ore one, on every material of the prefab (they are private copies made when the prefab was cloned).</summary>
        internal static void ApplyTexture(Thing prefab, string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return;
            tex.name = prefab.PrefabName + "_art";
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            // A road is looked along, almost flat to the eye: without anisotropic filtering its lines smear a few metres off.
            if (prefab.PrefabName.Contains("Road")) { tex.filterMode = FilterMode.Trilinear; tex.anisoLevel = 16; }
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_MainTex")) continue;
                    m.SetTexture("_MainTex", tex);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                }
            Plugin.Debug($"Art: {prefab.PrefabName} texture applied.");
        }

        internal static void ApplyThumbnail(Thing prefab, string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return;
            tex.name = prefab.PrefabName + "_thumb";
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            prefab.Thumbnail = sprite;
            if (prefab.Thumbnails != null)
                for (int i = 0; i < prefab.Thumbnails.Length; i++) prefab.Thumbnails[i] = sprite;
        }

        /// <summary>
        /// Read one of the mod's models. A released build holds them already converted (Tools/pack_models.py, run by the release script, under the same file names);
        /// a model straight from the art folder is Wavefront text. The text reader is minimal: v, vt, vn and f (fans for polygons). Blender writes right-handed Y-up;
        /// Unity wants x mirrored and the winding reversed. The converter does the same, so both give the same mesh.
        /// </summary>
        internal static Mesh ReadObj(string path, string name)
        {
            var packed = ReadPackedModel(path, name);
            if (packed != null) return packed;
            var pos = new List<Vector3>();
            var uv = new List<Vector2>();
            var nrm = new List<Vector3>();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            var lookup = new Dictionary<string, int>();
            var ci = CultureInfo.InvariantCulture;

            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (line.Length < 2 || line[0] == '#') continue;
                var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                switch (p[0])
                {
                    case "v": pos.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "vt": uv.Add(new Vector2(float.Parse(p[1], ci), float.Parse(p[2], ci))); break;
                    case "vn": nrm.Add(new Vector3(-float.Parse(p[1], ci), float.Parse(p[2], ci), float.Parse(p[3], ci))); break;
                    case "f":
                        var idx = new List<int>();
                        for (int i = 1; i < p.Length; i++)
                        {
                            if (!lookup.TryGetValue(p[i], out int at))
                            {
                                var c = p[i].Split('/');
                                at = verts.Count;
                                verts.Add(pos[int.Parse(c[0], ci) - 1]);
                                uvs.Add(c.Length > 1 && c[1].Length > 0 ? uv[int.Parse(c[1], ci) - 1] : Vector2.zero);
                                norms.Add(c.Length > 2 && c[2].Length > 0 ? nrm[int.Parse(c[2], ci) - 1] : Vector3.up);
                                lookup[p[i]] = at;
                            }
                            idx.Add(at);
                        }
                        for (int i = 1; i + 1 < idx.Count; i++) { tris.Add(idx[0]); tris.Add(idx[i + 1]); tris.Add(idx[i]); } // reversed winding
                        break;
                }
            }

            return BuildModel(name, verts, uvs, norms, tris);
        }

        /// <summary>"RGLM1", a zero, two int32 counts (vertices, indices), then positions, uvs and normals as float32 and the triangle indices as int32, little endian. Null if the file is not one.</summary>
        private static Mesh ReadPackedModel(string path, string name)
        {
            using (var file = File.OpenRead(path))
            {
                var head = new byte[6];
                if (file.Read(head, 0, 6) != 6 || head[0] != 'R' || head[1] != 'G' || head[2] != 'L' || head[3] != 'M' || head[4] != '1' || head[5] != 0) return null;
            }
            var data = File.ReadAllBytes(path);
            int count = BitConverter.ToInt32(data, 6), indices = BitConverter.ToInt32(data, 10);
            if (count < 0 || indices < 0 || 14L + 32L * count + 4L * indices != data.Length) throw new InvalidDataException($"{Path.GetFileName(path)} is not a whole packed model");
            var f = new float[8 * count];
            Buffer.BlockCopy(data, 14, f, 0, 32 * count);
            var t = new int[indices];
            Buffer.BlockCopy(data, 14 + 32 * count, t, 0, 4 * indices);
            var verts = new List<Vector3>(count); var uvs = new List<Vector2>(count); var norms = new List<Vector3>(count);
            int u = 3 * count, n = 5 * count;
            for (int i = 0; i < count; i++)
            {
                verts.Add(new Vector3(f[3 * i], f[3 * i + 1], f[3 * i + 2]));
                uvs.Add(new Vector2(f[u + 2 * i], f[u + 2 * i + 1]));
                norms.Add(new Vector3(f[n + 3 * i], f[n + 3 * i + 1], f[n + 3 * i + 2]));
            }
            return BuildModel(name, verts, uvs, norms, new List<int>(t));
        }

        private static Mesh BuildModel(string name, List<Vector3> verts, List<Vector2> uvs, List<Vector3> norms, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
