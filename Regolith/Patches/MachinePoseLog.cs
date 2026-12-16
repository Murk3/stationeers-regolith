using System;
using System.Linq;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Diagnostic for the machine add-ons: when one of our machines starts, log how it is posed in the world and where its body mesh and our add-on really are,
    /// so a mismatch between them can be seen as numbers instead of guessed from screenshots. Only with verbose logging on.
    /// </summary>
    [HarmonyPatch(typeof(Structure), "Start")]
    internal static class MachinePoseLog
    {
        [HarmonyPostfix]
        private static void Postfix(Structure __instance)
        {
            try
            {
                if (!Settings.VerboseMachineLogging.Value || __instance == null || __instance.PrefabName == null || !__instance.PrefabName.StartsWith("StructureRegolith")) return;
                var decor = __instance.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("RegolithDecor_"));
                if (decor == null) return;
                var root = __instance.transform;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[Regolith] Pose {__instance.PrefabName}: root pos {root.position:0.00} euler {root.eulerAngles:0} scale {root.lossyScale:0.00}; parent {(root.parent != null ? root.parent.name : "none")} euler {(root.parent != null ? root.parent.eulerAngles : Vector3.zero):0}");
                foreach (var r in __instance.GetComponentsInChildren<Renderer>(false))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    sb.AppendLine($"    renderer {r.name} (mesh {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "none")}) enabled {r.enabled} euler {r.transform.eulerAngles:0} world-bounds centre {r.bounds.center:0.00} size {r.bounds.size:0.00}");
                }
                Plugin.Log.LogInfo(sb.ToString().TrimEnd());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Pose log failed: " + e.Message);
            }
        }
    }
}
