using System.Collections;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Art diagnostic (VerboseMachineLogging only): when a Recycler or one of our machines is painted, log what the game did to every
    /// renderer: its mesh and submesh count, each material slot (name, texture, whether it is the game's colour texture array), the
    /// colour index set on that slot, and the game's own list of paintable slots. Painting a Rock Crusher lost its fixed colours and
    /// did not colour its shell while a Recycler painted correctly; this shows the two side by side in the log.
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), new[] { typeof(int), typeof(bool) })]
    internal static class PaintDebugPatch
    {
        private static readonly int DiffuseIndex = Shader.PropertyToID("_DiffuseIndex");

        [HarmonyPriority(Priority.Last)] // after every other paint postfix (ours included), so the log shows the final state
        private static void Postfix(Thing __instance, int index)
        {
            try
            {
                if (!Settings.VerboseMachineLogging.Value || !(__instance is Structure st)) return;
                var name = st.PrefabName ?? "";
                if (name != "StructureRecycler" && !name.StartsWith("StructureRegolith")) return;
                var sb = new System.Text.StringBuilder();
                sb.Append($"[Regolith] Paint {name} #{st.ReferenceId} colour index {index}; PaintableMaterial {(st.PaintableMaterial != null ? st.PaintableMaterial.name : "none")}");
                var field = typeof(Thing).GetField("_customMaterials", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field?.GetValue(st) is IEnumerable maps)
                {
                    sb.Append("\n    paintable slots:");
                    foreach (var m in maps)
                    {
                        if (m is CustomColorMapping map) sb.Append($" [{map.name} slot {map.MaterialIndex} array {map.IsTextureArray}]");
                    }
                }
                var block = new MaterialPropertyBlock();
                foreach (var r in st.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    var mesh = mf != null ? mf.sharedMesh : null;
                    sb.Append($"\n    {r.name}: layer {r.gameObject.layer} sorting {r.sortingLayerID}/{r.sortingOrder} world bounds {r.bounds.center:0.00}/{r.bounds.size:0.00} local pos {r.transform.localPosition:0.00} scale {r.transform.lossyScale:0.00}");
                    sb.Append($"\n    {r.name}: enabled {r.enabled} active {r.gameObject.activeInHierarchy} tag {r.gameObject.tag} mesh {(mesh != null ? mesh.name + " submeshes " + mesh.subMeshCount + " [" + string.Join(",", Enumerable.Range(0, mesh.subMeshCount).Select(i => mesh.GetSubMesh(i).indexCount / 3)) + " tris]" : "none")}");
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        r.GetPropertyBlock(block, i);
                        string tex = m == null ? "-" : m.mainTexture == null ? "no texture" : m.mainTexture.name + (m.mainTexture is Texture2DArray ? " (ARRAY)" : "");
                        sb.Append($"\n        slot {i}: {(m != null ? m.name : "none")} / {tex} / shader {(m != null ? m.shader.name : "-")} / colour index on slot {(block.isEmpty ? "unset" : block.GetFloat(DiffuseIndex).ToString("0"))} / queue {(m != null ? m.renderQueue : -1)} (shader {(m != null ? m.shader.renderQueue : -1)})");
                    }
                }
                Plugin.Log.LogInfo(sb.ToString());
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Paint diagnostic failed: " + e.Message);
            }
        }
    }
}
