using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Painting. The game paints a structure by swapping every renderer material that equals the prefab's PaintableMaterial for a colour-swatch
    /// material. Our cast-concrete pieces have their own textured materials, so nothing matches and the paint did nothing. Instead, tint a copy of the
    /// piece's own texture with the swatch colour, so the cast texture stays and takes the paint.
    /// The aluminium and titanium pieces (materials named RegolithMetal...) keep their bolts and lines the same way and also take the paint's finish,
    /// metallic or not; they have no bare look, so the colour they are built in is drawn as paint too.
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), new[] { typeof(int), typeof(bool) })]
    internal static class PieceColourPatch
    {
        private static readonly Dictionary<(Material, int), Material> Cache = new Dictionary<(Material, int), Material>(); // (original material, colour as 0xRRGGBB)
        /// <summary>The white (colour index 6) the game gives a piece as it is placed; kept as the plain cast texture (placed marscrete must stay brown).</summary>
        private const int PlacementWhite = 6;
        /// <summary>Set when marscrete starts brown (ContentRegistry): then white is a real coat; if the brown swatch was not found, the old rule stays.</summary>
        internal static bool BrownDefault;
        private static readonly Dictionary<Material, Material> Original = new Dictionary<Material, Material>();

        private const string MetalName = "RegolithMetal";

        /// <summary>
        /// The parts of a powered door frame's picture that paint leaves alone, as it does the composite door's keypad and sockets:
        /// the keypad and the two cable sockets, which the art draws as blocks in the part
        /// of the picture where the opening is. Picture coordinates, from the bottom left; measured from tex_doorframe_titanium and _aluminium.
        /// </summary>
        private static readonly Rect[] DoorFittings =
        {
            Rect.MinMaxRect(0.451f, 0.448f, 0.550f, 0.708f),   // keypad
            Rect.MinMaxRect(0.369f, 0.149f, 0.432f, 0.222f),   // a socket
            Rect.MinMaxRect(0.569f, 0.149f, 0.632f, 0.222f),   // the other
        };

        /// <summary>
        /// The parts of the titanium plumbing's picture (tex_pipe_titanium) that paint leaves alone (otherwise painting a pipe turned its silver rings and bolts the paint colour too): the collars with
        /// their bolt row and the junction ball (v 0.30 to 0.60: forged metal, weld beads and clamp bands), and the bottom strip's end faces, spigots, necks and the burst hole (u 0 to 0.5, v 0 to 0.10).
        /// Measured from the texture and the UVs of all the titanium models; the bodies and the insulated jackets (the rest) take the paint. A junction ball stays unpainted, as it shares the collar's band.
        /// </summary>
        private static readonly Rect[] PipeFittings =
        {
            Rect.MinMaxRect(0f, 0.30f, 1f, 0.60f),
            Rect.MinMaxRect(0f, 0f, 0.5f, 0.10f),
        };

        private static bool IsMetal(Material m) => m != null && m.name.StartsWith(MetalName, StringComparison.Ordinal);

        /// <summary>Only our own metal materials are touched: a door's screen, lettering and glass keep theirs.</summary>
        private static bool PaintMetal(Thing piece, int index)
        {
            var renderers = piece.GetComponentsInChildren<Renderer>(true);
            if (!Array.Exists(renderers, r => Array.Exists(r.sharedMaterials, IsMetal))) return false;
            var swatch = piece.CustomColor;
            if (swatch?.Normal == null) return true;
            var colour = swatch.Color.r + swatch.Color.g + swatch.Color.b > 0.001f ? swatch.Color : SwatchColour(swatch.Normal, index);
            colour.a = 1f;
            bool metallic = swatch.Normal.IsKeywordEnabled("_METALLICGLOSSMAP");
            Color32 c32 = colour;
            int key = (metallic ? 1 << 24 : 0) | c32.r << 16 | c32.g << 8 | c32.b;
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!IsMetal(mats[i])) continue;
                    var m = Original.TryGetValue(mats[i], out var orig) ? orig : mats[i];
                    if (!Cache.TryGetValue((m, key), out var coat))
                    {
                        coat = new Material(m) { name = m.name + "_paint" + key.ToString("X7") };
                        if (m.GetTexture("_MainTex") is Texture main && main != null) coat.SetTexture("_MainTex", Multiply(main, colour, keepStrongColours: true, unpainted: main.name.StartsWith("tex_doorframe", StringComparison.Ordinal) ? DoorFittings : main.name == "tex_pipe_titanium" ? PipeFittings : null));
                        if (!metallic)
                        {
                            coat.DisableKeyword("_METALLICGLOSSMAP");
                            coat.SetTexture("_MetallicGlossMap", null);
                            coat.SetFloat("_Metallic", 0f);
                            coat.SetFloat("_Glossiness", swatch.Normal.HasProperty("_Glossiness") ? swatch.Normal.GetFloat("_Glossiness") : 0.5f);
                        }
                        Cache[(m, key)] = coat;
                        Original[coat] = m;
                    }
                    mats[i] = coat; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(Thing __instance, int index)
        {
            try
            {
                if (!(__instance is Structure) || __instance.PrefabName == null || !__instance.PrefabName.StartsWith("StructureRegolith")) return;
                if (__instance.PrefabName.StartsWith(FlameRetardantCladding.Prefix, StringComparison.Ordinal)) return;   // a vanilla cladding body: the game paints it itself, and its mark must stay as drawn
                if (PaintMetal(__instance, index)) return;
                // Only for pieces the game could not paint itself (our cast concrete, whose textured material matches nothing). A machine on a
                // vanilla body IS painted by the game: its paintable slot is on the game's colour texture array. Running this on one replaced
                // every material with a grey-scaled copy: the Rock Crusher's icons and yellow parts went grey, its shell lost the paint and
                // its window pane material was replaced too (2026-11-16).
                foreach (var r0 in __instance.GetComponentsInChildren<Renderer>(true))
                    foreach (var m0 in r0.sharedMaterials)
                        if (m0 != null && m0.mainTexture is Texture2DArray) return;
                var swatch = __instance.CustomColor;
                if (swatch?.Normal == null) return;
                // Unpainted. The game calls this for a piece as it is placed or loaded, with the colour of the prefab's own PaintableMaterial
                // (grey, index 1, for a wall or a frame). That is not a coat of paint, but this patch treated it as one: every cast wall and
                // foundation was redrawn as its texture's brightness times grey, which took the brown out of marscrete (a ramp was unaffected:
                // the stairs a ramp is cloned from get no such call). In its default colour a piece wears its own cast texture, untouched; painting it back to that colour strips the paint.
                if (swatch.Normal == __instance.PaintableMaterial || (!BrownDefault && index == PlacementWhite))
                {
                    foreach (var r in __instance.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials; bool changed = false;
                        for (int i = 0; i < mats.Length; i++)
                            if (mats[i] != null && Original.TryGetValue(mats[i], out var plain)) { mats[i] = plain; changed = true; }
                        if (changed) r.sharedMaterials = mats;
                    }
                    return;
                }
                // The swatch's own nominal colour, as the Paint Blender mod established: ColorSwatch.Color is right for the game's paints and is
                // set for every mixed colour too. The colour texture array (slice = colour index) is the fallback if a swatch has none.
                var sampled = SwatchColour(swatch.Normal, index);
                var colour = swatch.Color.r + swatch.Color.g + swatch.Color.b > 0.001f ? swatch.Color : sampled;
                colour.a = 1f;
                Color32 c32 = colour;
                int key = c32.r << 16 | c32.g << 8 | c32.b; // tinted copies are remembered by colour, not index: mixed colours reuse indices between saves
                Plugin.Debug($"Paint {__instance.PrefabName}: colour index {index} = swatch colour {swatch.Color}, array sample {sampled}, using {colour}.");
                foreach (var r in __instance.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        if (Original.TryGetValue(m, out var orig)) m = orig;
                        if (!Cache.TryGetValue((m, key), out var tinted))
                        {
                            tinted = new Material(m) { name = m.name + "_paint" + key.ToString("X6") };
                            if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") is Texture main && main != null)
                                tinted.SetTexture("_MainTex", Multiply(main, colour, keepRoadLines: __instance.PrefabName.Contains("Road")));
                            Cache[(m, key)] = tinted;
                            Original[tinted] = m;
                        }
                        mats[i] = tinted;
                    }
                    r.sharedMaterials = mats;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not paint " + __instance.PrefabName + ": " + e.Message);
            }
        }

        /// <summary>
        /// The paint's colour. A swatch material's colour property is plain white for every paint (the colour is in its texture), which is
        /// why this patch never coloured anything. Read it where the game keeps it: slice [index] of the colour texture array every painted
        /// machine draws from (this also covers colours added at run time by other mods), sampled in the middle of the paint ramp. Falls
        /// back to the swatch's own atlas texture, then to its colour property.
        /// </summary>
        private static Color SwatchColour(Material swatch, int index)
        {
            Color result = Color.white; bool found = false;
            var arrayMat = Assets.Scripts.GameManager.GetTextureArrayColorMaterial();
            var array = arrayMat != null ? arrayMat.mainTexture as Texture2DArray : null;
            var atlas = swatch.HasProperty("_MainTex") ? swatch.GetTexture("_MainTex") as Texture2D : null;
            if ((array != null && index >= 0 && index < array.depth) || atlas != null)
            {
                // The atlas is 4 x 2 paint cells across its top half; at 8 x 8, pixel (5, 6) from the bottom left is inside the third cell of the top row.
                var rt = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32);
                var prev = RenderTexture.active;
                try
                {
                    if (array != null && index >= 0 && index < array.depth) Graphics.Blit(array, rt, index, 0);
                    else Graphics.Blit(atlas, rt);
                    RenderTexture.active = rt;
                    var px = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                    px.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                    result = px.GetPixel(5, 6); result.a = 1f; found = true;
                    UnityEngine.Object.Destroy(px);
                }
                finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
            }
            if (!found)
                foreach (var p in new[] { "_Color", "_BaseColor", "_Tint" })
                    if (swatch.HasProperty(p)) { var c = swatch.GetColor(p); if (c.r + c.g + c.b > 0.001f) { result = c; break; } }

            return result;
        }
        /// <param name="keepStrongColours">Leave clearly coloured points (a door's hazard stripes and status lamp) as drawn.</param>
        /// <param name="keepRoadLines">Leave a road's white markings unpainted: they are the only points well above the picture's
        /// average brightness (1.37 times it or more; the concrete itself stays under 1.17).</param>
        private static Texture2D Multiply(Texture source, Color tint, bool keepStrongColours = false, bool keepRoadLines = false, Rect[] unpainted = null)
        {
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true);
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                var px = copy.GetPixels();
                // The cast's light and dark variation is kept, rescaled around its own average brightness, then given the paint's colour: white reads as
                // white and black as black, still rough, and every colour comes out as the paint is rather than muddy.
                float mean = 0f; int n = 0;
                for (int i = 0; i < px.Length; i += 7) { mean += px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f; n++; }
                mean = Mathf.Max(mean / Mathf.Max(n, 1), 0.02f);
                for (int i = 0; i < px.Length; i++)
                {
                    if (unpainted != null)
                    {
                        var at = new Vector2((i % source.width + 0.5f) / source.width, (i / source.width + 0.5f) / source.height);
                        if (Array.Exists(unpainted, r => r.Contains(at))) continue;
                    }
                    if (keepStrongColours && Mathf.Max(px[i].r, px[i].g, px[i].b) - Mathf.Min(px[i].r, px[i].g, px[i].b) > 0.3f) continue;
                    float rel = (px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f) / mean;
                    if (keepRoadLines && rel > 1.28f) continue;
                    px[i] = new Color(Mathf.Clamp01(rel * tint.r), Mathf.Clamp01(rel * tint.g), Mathf.Clamp01(rel * tint.b), px[i].a);
                }
                copy.SetPixels(px);
                copy.Apply(true);
                copy.wrapMode = TextureWrapMode.Repeat;
                if (keepRoadLines) { copy.filterMode = FilterMode.Trilinear; copy.anisoLevel = 16; } // as the road's own picture (Content/ItemArt.cs)
                return copy;
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
        }
    }
}
