using System;
using System.IO;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Voxel;
using HarmonyLib;
using Murk.Regolith.Content;
using TerrainSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game draws every unmined vein from a per-type table of one mesh and one material (MinableType is a closed enum), so our Native Sulphur vein,
    /// which borrows the Ice type, was drawn as water ice. This gives that vein its own draw call: the ice call of each draw block is paired with a second
    /// one (our mesh and material) that the vein's nodes are added to instead, cleared with it and drawn after it. Water ice is untouched.
    ///
    /// Look: Art/Items/VeinNativeSulphur.obj (and VeinNativeSulphur_tex.png if given) when the art exists; otherwise the ice mesh with a sulphur yellow tint.
    /// The mining shake effect (a dummy object per type) still uses the ice dummy.
    /// </summary>
    internal static class VeinRender
    {
        private static readonly ConditionalWeakTable<InstancedIndirectDrawCall, InstancedIndirectDrawCall> Pairs = new ConditionalWeakTable<InstancedIndirectDrawCall, InstancedIndirectDrawCall>();
        [ThreadStatic] internal static bool Redirecting;
        private static Mesh _mesh;
        private static Material _material;
        private static Texture2D _texture, _spec;
        internal static Mesh Mesh => _mesh;
        internal static Texture2D Texture => _texture;
        private static bool _built;
        private static readonly object Gate = new object();
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static void Build()
        {
            if (_built && _material != null && _mesh != null) return;
            _built = false; // first time, or Unity unloaded what we made (a world reload)
            if (!VoxelTerrain.GetMineableInfo(MinableType.Ice, out var ice) || ice.mesh == null || ice.material == null) return;
            _built = true;
            _mesh = ice.mesh;
            _material = new Material(ice.material) { name = "RegolithNativeSulphurVein", hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var dir = Path.Combine(Path.GetDirectoryName(typeof(VeinRender).Assembly.Location) ?? "", "Art", "Items");
                var obj = Path.Combine(dir, "VeinNativeSulphur.obj");
                var tex = Path.Combine(dir, "VeinNativeSulphur_tex.png");
                bool hasMesh = File.Exists(obj), hasTex = File.Exists(tex);
                if (hasMesh)
                {
                    _mesh = ItemArt.ReadObj(obj, "VeinNativeSulphur");
                    _mesh.hideFlags = HideFlags.HideAndDontSave;
                    // Same size as the ice chunk: scale uniformly by the mean ratio of the two meshes' extents.
                    var a = ice.mesh.bounds.size; var b = _mesh.bounds.size;
                    float k = (a.x / Mathf.Max(b.x, 1e-4f) + a.y / Mathf.Max(b.y, 1e-4f) + a.z / Mathf.Max(b.z, 1e-4f)) / 3f;
                    var vs = _mesh.vertices;
                    for (int i = 0; i < vs.Length; i++) vs[i] *= k;
                    _mesh.vertices = vs;
                    _mesh.RecalculateBounds();
                }
                if (hasTex && _material.HasProperty(MainTexId))
                {
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
                    t.LoadImage(File.ReadAllBytes(tex));
                    _material.SetTexture(MainTexId, t);
                    _texture = t;
                    if (_material.HasProperty(ColorId)) _material.SetColor(ColorId, Color.white);
                }
                else if (!hasTex && _material.HasProperty(ColorId))
                {
                    _material.SetColor(ColorId, new Color(0.95f, 0.85f, 0.2f, 1f)); // fallback tint
                }
                var specPath = Path.Combine(dir, "VeinNativeSulphur_spec.png");
                if (File.Exists(specPath))
                {
                    _spec = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
                    _spec.LoadImage(File.ReadAllBytes(specPath));
                }
                else _spec = Matte();
                Dress(_material);
                Plugin.Log.LogInfo($"[Regolith] Native sulphur vein shine: specular map {(File.Exists(specPath) ? "own" : "none, all matte")}; ice material {Describe(ice.material)}.");
                Plugin.Log.LogInfo($"[Regolith] Native sulphur vein look: mesh {(hasMesh ? "own" : "ice")}, texture {(hasTex ? "own" : "none, yellow tint")}; ice shader '{ice.material.shader?.name}', ice mesh {ice.mesh.bounds.size}, props: color {ice.material.HasProperty(ColorId)}, maintex {ice.material.HasProperty(MainTexId)}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Native sulphur vein look not fully applied: " + e.Message); }
        }

        /// <summary>
        /// The ice material's own maps are laid out for the ice chunk and made our rock shine like ice: put our specular map (RGB shine, alpha smoothness) in
        /// their place and take the ice's normal map off.
        /// </summary>
        internal static void Dress(Material m)
        {
            if (_spec == null) _spec = Matte();
            foreach (var p in new[] { "_SpecularTex", "_SpecMap", "_SpecGlossMap" }) if (m.HasProperty(p)) m.SetTexture(p, _spec);
            foreach (var p in new[] { "_Normal", "_BumpMap", "_NormalMap", "_Thickness" }) if (m.HasProperty(p)) m.SetTexture(p, null);
        }

        private static Texture2D Matte()
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0.03f, 0.03f, 0.03f, 0.08f);
            t.SetPixels(pixels); t.Apply();
            return t;
        }

        private static string Describe(Material m)
        {
            var sh = m.shader; if (sh == null) return "no shader";
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                var name = sh.GetPropertyName(i); var type = sh.GetPropertyType(i);
                if (type == ShaderPropertyType.Texture) parts.Add(name + "=" + (m.GetTexture(name) != null ? m.GetTexture(name).name : "-"));
                else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range) parts.Add(name + "=" + m.GetFloat(name).ToString("0.##"));
            }
            return $"'{sh.name}' [{string.Join(", ", parts)}]";
        }

        /// <summary>
        /// True when Unity has destroyed the material a draw call made for itself. Our paired calls are held only in a weak table, so the game's unload of unused assets (on the way
        /// back to the menu) took their materials while the calls lived on, and every frame after a reload threw 'material cannot be null' (42,000 times in one session). Such a
        /// call is replaced by a new one.
        /// </summary>
        private static bool Unloaded(InstancedIndirectDrawCall call) => !ReferenceEquals(call.MaterialInstance, null) && call.MaterialInstance == null;

        /// <summary>Main thread only: Unity graphics objects (material, texture, GPU buffers) cannot be created on the render-job worker that adds the vein nodes.</summary>
        internal static InstancedIndirectDrawCall PairOf(InstancedIndirectDrawCall iceCall)
        {
            if (iceCall != null && _material != null && _mesh != null && Pairs.TryGetValue(iceCall, out var ours) && !Unloaded(ours)) return ours;
            lock (Gate)
            {
                if (iceCall != null && _material != null && _mesh != null && Pairs.TryGetValue(iceCall, out ours) && !Unloaded(ours)) return ours;
                Build();
                if (iceCall == null || _mesh == null || _material == null) return null;
                ours = new InstancedIndirectDrawCall(_mesh, _material, 0, 512);
                Pairs.Remove(iceCall);
                Pairs.Add(iceCall, ours);
                return ours;
            }
        }

        internal static bool TryPair(InstancedIndirectDrawCall iceCall, out InstancedIndirectDrawCall ours) => Pairs.TryGetValue(iceCall, out ours);
    }

    /// <summary>Our vein's nodes go to our own draw call instead of the ice one.</summary>
    [HarmonyPatch(typeof(Vein), nameof(Vein.AddToDrawCall))]
    internal static class VeinAddToDrawCallPatch
    {
        private static bool Prefix(Vein __instance, InstancedIndirectDrawCall drawCall, bool randomRotation, bool hideInTerrain)
        {
            if (VeinRender.Redirecting || __instance.Data == null || __instance.Data.Id != NativeSulphurVeins.VeinId || drawCall == null) return true;
            if (!VeinRender.TryPair(drawCall, out var ours)) return true; // not made yet (the main thread makes it when drawing); this pass draws as ice
            VeinRender.Redirecting = true;
            try { __instance.AddToDrawCall(ours, randomRotation, hideInTerrain); }
            finally { VeinRender.Redirecting = false; }
            return false;
        }
    }

    [HarmonyPatch(typeof(InstancedIndirectDrawCall), nameof(InstancedIndirectDrawCall.Clear))]
    internal static class VeinDrawCallClearPatch
    {
        private static void Postfix(InstancedIndirectDrawCall __instance)
        {
            if (VeinRender.TryPair(__instance, out var ours)) ours.Clear();
        }
    }

    /// <summary>Draws our calls after the game's: ice is index 3 of each block's draw calls.</summary>
    [HarmonyPatch(typeof(MinableDrawCallCollection), nameof(MinableDrawCallCollection.RenderMinables))]
    internal static class VeinRenderPatch
    {
        private static void Postfix(MinableDrawCallCollection __instance)
        {
            foreach (var block in __instance.DrawCallBlocks)
            {
                var ice = block?.DrawCalls != null && block.DrawCalls.Length > (int)MinableType.Ice ? block.DrawCalls[(int)MinableType.Ice] : null;
                if (ice == null) continue;
                var ours = VeinRender.PairOf(ice); // created here, on the main thread
                if (ours == null || ours.InstanceCount == 0) continue;
                ours.Draw(ours.Bounds, ShadowCastingMode.On);
                if (ours.MaterialInstance != null) ours.MaterialInstance.hideFlags = HideFlags.HideAndDontSave; // keep it through an unload
            }
        }
    }

    /// <summary>The hover tooltip names a vein by its type (Ice); our vein reads Native Sulphur.</summary>
    [HarmonyPatch(typeof(Assets.Scripts.Localization), nameof(Assets.Scripts.Localization.GetName), new[] { typeof(MinableType) })]
    internal static class VeinTooltipNamePatch
    {
        private static void Postfix(MinableType type, ref string __result)
        {
            if (type != MinableType.Ice) return;
            var vein = Assets.Scripts.CursorManager.CursorTerrain.CursorVein;
            if (vein?.Data == null || vein.Data.Id != NativeSulphurVeins.VeinId) return;
            var name = Assets.Scripts.Localization.GetThingName(ContentRegistry.NativeSulphurName);
            __result = string.IsNullOrEmpty(name) ? Loc.T("RegolithNativeSulphurVein", "Native Sulphur") : name;
        }
    }

    /// <summary>
    /// The mining shake moves one dummy object per type over the node being mined. The game shakes the ice dummy for our vein; this lets that run, then shows a
    /// sulphur copy of the dummy (our mesh and texture) in the same pose and hides the ice one. Main thread only, so it may create objects.
    /// </summary>
    internal static class VeinShake
    {
        private static MinableVisualiser _dummy;

        internal static void Apply(Vein vein)
        {
            var ice = VoxelTerrain.GetDummyObject(MinableType.Ice);
            if (ice == null) return;
            if (_dummy == null)
            {
                VeinRender.PairOf(null);
                if (VeinRender.Mesh == null) return;
                _dummy = UnityEngine.Object.Instantiate(ice, ice.transform.parent);
                _dummy.name = "RegolithNativeSulphurShake";
                foreach (var mf in _dummy.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = VeinRender.Mesh;
                foreach (var r in _dummy.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = new Material(r.sharedMaterial) { hideFlags = HideFlags.HideAndDontSave };
                    if (VeinRender.Texture != null && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", VeinRender.Texture);
                    if (VeinRender.Texture != null && m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                    VeinRender.Dress(m);
                    r.sharedMaterial = m;
                }
            }
            _dummy.SetActive(true);
            _dummy.Transform.position = ice.Transform.position;
            _dummy.Transform.rotation = ice.Transform.rotation;
            _dummy.Transform.localScale = ice.Transform.localScale;
            ice.SetActive(false);
        }

        internal static void Reset() { if (_dummy != null) _dummy.Reset(); }
    }

    [HarmonyPatch(typeof(Vein), nameof(Vein.Shake))]
    internal static class VeinShakePatch
    {
        private static void Postfix(Vein __instance)
        {
            if (__instance.Data != null && __instance.Data.Id == NativeSulphurVeins.VeinId) VeinShake.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(VoxelTerrain), nameof(VoxelTerrain.ResetDummyObjects))]
    internal static class VeinShakeResetPatch
    {
        private static void Postfix() => VeinShake.Reset();
    }
}
