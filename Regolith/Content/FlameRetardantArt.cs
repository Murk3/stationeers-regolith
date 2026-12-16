using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The flame-in-a-shield mark on the flame-retardant cladding, shown in one corner and surviving painting. The pieces are clones of the vanilla composite cladding, so the mark is a separate small raised
    /// plate (Art/Structures/Cladding_Symbol.obj and tex_retardant_symbol.png) standing on the main outward face of each shape. Paint swaps only the material the vanilla piece paints (its PaintableMaterial),
    /// so the plate keeps its own material.
    /// The plate's model: in the OBJ's own frame (Blender, exported Y up) it lies in the XY plane, 0.36 m square, centred on the origin, facing +Z with its relief rising toward +Z, its top toward +Y.
    /// Its pose on each shape is in <see cref="Poses"/>, measured from the vanilla meshes (the whole 0.36 m square lying on the shape's main outward face, as high and as far into a corner as it will go).
    /// </summary>
    internal static class FlameRetardantArt
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");

        public const string ModelName = "Cladding_Symbol", TextureName = "tex_retardant_symbol";

        /// <summary>For each shape (the vanilla prefab name without "StructureCompositeCladding"): where the mark's centre stands in the piece's own frame and the way it faces.
        /// The Panel has two, one on each face: it is seen from both sides.</summary>
        private static readonly Dictionary<string, (Vector3 Pos, Vector3 Normal)[]> Poses = new Dictionary<string, (Vector3, Vector3)[]>
        {
            ["Panel"] = new[] { (new Vector3(0.800f, 0.800f, 0.134f), new Vector3(0f, 0f, 1f)), (new Vector3(-0.800f, 0.800f, -0.004f), new Vector3(0f, 0f, -1f)) },
            ["Angled"] = new[] { (new Vector3(0.800f, 1.000f, -0.864f), new Vector3(0f, 0.707f, 0.707f)) },
            ["AngledLong"] = new[] { (new Vector3(0.800f, 0.694f, -1.005f), new Vector3(0f, 0.892f, 0.451f)) },
            ["AngledCorner"] = new[] { (new Vector3(0.468f, 0.604f, -0.800f), new Vector3(-0.707f, 0.707f, 0f)) },
            ["AngledCornerLong"] = new[] { (new Vector3(-0.861f, -0.726f, 2.280f), new Vector3(-0.707f, 0.707f, 0f)) },
            ["AngledCornerLongR"] = new[] { (new Vector3(-0.666f, 0.802f, -0.800f), new Vector3(0.707f, 0.707f, 0f)) },
            ["AngledCornerInner"] = new[] { (new Vector3(0.864f, 1.000f, 0.800f), new Vector3(-0.707f, 0.707f, 0f)) },
            ["AngledCornerInnerLong"] = new[] { (new Vector3(1.020f, 0.665f, 2.800f), new Vector3(-0.451f, 0.892f, 0f)) },
            ["AngledCornerInnerLongL"] = new[] { (new Vector3(0.864f, 1.000f, 2.800f), new Vector3(-0.707f, 0.707f, 0f)) },
            ["AngledCornerInnerLongR"] = new[] { (new Vector3(-0.864f, 1.000f, -0.280f), new Vector3(0.707f, 0.707f, 0f)) },
        };

        public static IEnumerable<string> Shapes => Poses.Keys;

        /// <summary>The shape's main outward face (the first mark's place and facing): what is behind that face, from the side the piece exists in, is what the piece protects.</summary>
        public static (Vector3 Pos, Vector3 Normal) Front(string shape) => Poses[shape][0];

        private static Mesh _mesh;
        private static Material _material;
        private static bool _tried, _missing;

        /// <summary>True when the model and texture are in the mod folder.</summary>
        public static bool HaveArt => File.Exists(Path.Combine(Folder, ModelName + ".obj")) && File.Exists(Path.Combine(Folder, TextureName + ".png"));

        /// <summary>Stand the mark on the piece. Returns false (and logs once) when the art is not there yet.</summary>
        public static bool Apply(Structure piece, string shape)
        {
            if (!Poses.TryGetValue(shape, out var poses)) return false;
            if (!_tried)
            {
                _tried = true;
                if (!HaveArt) { _missing = true; Plugin.Log.LogWarning($"[Regolith] Flame-retardant cladding: no mark yet ({ModelName}.obj / {TextureName}.png missing in Art/Structures); the pieces carry none."); }
                else _mesh = ItemArt.ReadObj(Path.Combine(Folder, ModelName + ".obj"), ModelName);
            }
            if (_missing || _mesh == null) return false;
            if (_material == null)
            {
                var body = piece.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m != piece.PaintableMaterial) ?? piece.PaintableMaterial;
                if (body == null) { _missing = true; Plugin.Log.LogWarning("[Regolith] Flame-retardant cladding: no material to copy for the mark."); return false; }
                _material = new Material(body) { name = "RegolithFlameRetardantMark" };   // the vanilla cladding's own shader, so it lights and shadows as the piece does
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (tex.LoadImage(File.ReadAllBytes(Path.Combine(Folder, TextureName + ".png")))) { tex.name = TextureName; tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear; _material.SetTexture("_MainTex", tex); }
                if (_material.HasProperty("_Color")) _material.SetColor("_Color", Color.white);
            }
            int k = 0;
            foreach (var (pos, normal) in poses)
            {
                var go = new GameObject("RegolithFlameMark" + k++);
                go.transform.SetParent(piece.transform, false);
                go.layer = piece.gameObject.layer;
                var n = normal.normalized;
                var up = Vector3.up - Vector3.Dot(Vector3.up, n) * n;   // the top of the mark is the way up the face runs
                if (up.sqrMagnitude < 1e-4f) up = Vector3.forward - Vector3.Dot(Vector3.forward, n) * n;
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.LookRotation(n, up.normalized);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _material;
            }
            return true;
        }
    }
}
