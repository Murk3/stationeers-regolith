using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// A machine part-way through construction must tell the player how to carry on building or how to take it apart, not describe a working machine
    /// (the Kroll Retort's first stage showed "Feed: no liquid tetrachloride ... No cooling ... Stage: idle"). Every machine's tooltip
    /// text is added in its own patch, on a different base class each, so this runs last on every GetPassiveTooltip a structure declares and, for one of
    /// ours that is not finished, swaps in the construction tooltip the game's own Structure code writes: what the next stage needs, and what takes this one apart.
    /// </summary>
    [HarmonyPatch]
    internal static class BuildStageTooltipPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var seen = new HashSet<MethodBase>();
            foreach (var t in typeof(Structure).Assembly.GetTypes().Where(x => typeof(Structure).IsAssignableFrom(x)))
            {
                MethodInfo m = null;
                try { m = t.GetMethod("GetPassiveTooltip", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(Collider) }, null); } catch { }
                if (m != null && !m.IsAbstract && seen.Add(m)) yield return m;
            }
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Structure __instance, ref PassiveTooltip __result)
        {
            if (__instance == null || __instance.PrefabName == null || !__instance.PrefabName.StartsWith("StructureRegolith")) return;
            if (__instance.IsCursor || __instance.IsStructureCompleted || __instance.IsBroken) return;
            var build = new PassiveTooltip(true) { Title = __instance.DisplayName, Extended = __instance.GetExtendedText().ToString() };
            var next = __instance.NextBuildState;
            if (next?.Tool != null) build.ConstructString = next.Tool.GetToolsAsString();
            var current = __instance.CurrentBuildState;
            if (current?.Tool != null) build.DeconstructString = current.Tool.GetExitToolAsString();
            __result = build;
        }
    }
}
