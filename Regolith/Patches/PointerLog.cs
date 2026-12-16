using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Diagnostic, VerboseMachineLogging only: while the pointer is on a Regolith structure, one log line each time it moves to another collider,
    /// naming the collider, the control it works (or none) and the point hit in the machine's own space. For the dial click areas that miss over
    /// part of their box (TESTING.md section 126): whatever answers instead of the zone is named here.
    /// </summary>
    [HarmonyPatch(typeof(CursorManager), nameof(CursorManager.SetCursorTarget))]
    internal static class PointerLogPatch
    {
        private static Collider _last;

        private static void Postfix(CursorManager __instance)
        {
            if (!Settings.VerboseMachineLogging.Value) return;
            var collider = __instance.CursorTargetCollider;
            if (collider == _last) return;
            _last = collider;
            if (collider == null) return;
            var thing = collider.GetComponentInParent<Thing>();
            if (!(thing is Structure) || thing.PrefabName == null || !thing.PrefabName.StartsWith("StructureRegolith")) return;
            var control = thing.GetInteractable(collider);
            var at = thing.transform.InverseTransformPoint(CursorManager.CursorHit.point);
            Plugin.Log.LogInfo($"[Regolith] Pointer on {thing.PrefabName}: collider '{collider.name}'{(collider.isTrigger ? "" : " (solid)")}, control {(control != null ? control.Action.ToString() : "none")}, hit at {at:0.000}.");
        }
    }
}
