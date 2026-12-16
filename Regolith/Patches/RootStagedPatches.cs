using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>Marks a machine whose finished body is its root object's own mesh and which has construction stages (MachineArt.AddBuildStates): the body shows only in the finished state.</summary>
    internal sealed class RootStaged : MonoBehaviour { }

    internal static class RootStagedVisual
    {
        public static void Apply(Structure s)
        {
            if (s == null || s.IsCursor || s.BuildStates == null) return;
            if (s.GetComponent<RootStaged>() == null) return;
            int index = s.CurrentBuildStateIndex;
            if (index < 0 || index >= s.BuildStates.Count) return; // broken states are handled by the game
            var r = s.GetComponent<MeshRenderer>();
            if (r != null) r.enabled = index == s.BuildStates.Count - 1;
        }
    }

    [HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
    internal static class RootStagedVisualizerPatch
    {
        private static void Postfix(Structure __instance) => RootStagedVisual.Apply(__instance);
    }

    [HarmonyPatch(typeof(Structure), "OnBuildStateUpdated")]
    internal static class RootStagedStatePatch
    {
        private static void Postfix(Structure __instance) => RootStagedVisual.Apply(__instance);
    }
}
