using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Diagnostic (verbose logging only) for "why is this placement refused": when a construction cursor is refused, log the game's reason and every structure around
    /// the cursor, with its class, collision type and whether it allows mounting, so a Regolith piece can be compared with the vanilla one it was cloned from.
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CanConstruct))]
    internal static class PlacementDiagnostics
    {
        private static readonly Dictionary<string, float> Last = new Dictionary<string, float>();

        [HarmonyPostfix]
        private static void Postfix(Structure __instance, CanConstructInfo __result)
        {
            try
            {
                if (__result.CanConstruct || !Settings.VerboseMachineLogging.Value || !__instance.IsCursor) return;
                string key = __instance.PrefabName + "|" + __result.ErrorMessage;
                if (Last.TryGetValue(key, out var t) && Time.unscaledTime - t < 3f) return;
                Last[key] = Time.unscaledTime;

                var pos = __instance.ThingTransformPosition;
                var near = Physics.OverlapSphere(pos, 1.6f, ~0, QueryTriggerInteraction.Ignore)
                    .Select(c => c.GetComponentInParent<Structure>()).Where(s => s != null && s != __instance).Distinct().Take(8)
                    .Select(s => $"{s.PrefabName} [{s.GetType().Name}, {s.StructureCollisionType}, mounting {s.AllowMounting}, at {s.ThingTransformPosition:0.0}]");
                Plugin.Log.LogInfo($"[Regolith] Placement refused: {__instance.PrefabName} [{__instance.GetType().Name}, {__instance.StructureCollisionType}, grid {__instance.GridSize}] at {pos:0.0}: \"{__result.ErrorMessage}\". Structures near the cursor: {string.Join("; ", near)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Placement diagnostic failed: " + e.Message);
            }
        }
    }

    /// <summary>
    /// The refusal reason shown on the placement tooltip does not always come from Structure.CanConstruct (devices have their own checks), so also read the cursor's
    /// tooltip text after each placement update and log it when it holds a red reason.
    /// </summary>
    [HarmonyPatch(typeof(InventoryManager), "PlacementMode")]
    internal static class PlacementTooltipLog
    {
        private static string _last; private static float _at;

        [HarmonyPostfix]
        private static void Postfix(InventoryManager __instance)
        {
            try
            {
                if (!Settings.VerboseMachineLogging.Value) return;
                var tip = Traverse.Create(__instance).Field("tooltip").GetValue<object>();
                var state = tip != null ? Traverse.Create(tip).Field("State").GetValue<string>() : null;
                var cursor = InventoryManager.ConstructionCursor;
                if (cursor == null) return;
                // the cursor structure's own verdict and the tooltip's red text (if any)
                string reason = state != null && state.Contains("<color=red>") ? state.Replace("\n", " | ") : null;
                var info = cursor.CanConstruct();
                if (reason == null && info.CanConstruct) return;
                string key = cursor.PrefabName + "|" + (reason ?? info.ErrorMessage);
                if (key == _last && Time.unscaledTime - _at < 3f) return;
                _last = key; _at = Time.unscaledTime;
                var pos = cursor.ThingTransformPosition;
                var near = Physics.OverlapSphere(pos, 1.6f, ~0, QueryTriggerInteraction.Ignore)
                    .Select(c => c.GetComponentInParent<Structure>()).Where(st => st != null && st != cursor).Distinct().Take(8)
                    .Select(st => $"{st.PrefabName} [{st.GetType().Name}, {st.StructureCollisionType}, mounting {st.AllowMounting}, at {st.ThingTransformPosition:0.00}]");
                Plugin.Log.LogInfo($"[Regolith] Placement cursor {cursor.PrefabName} [{cursor.GetType().Name}, {cursor.StructureCollisionType}, snap {cursor.PlacementType}, grid {cursor.GridSize}] at {pos:0.00}: CanConstruct={info.CanConstruct} \"{info.ErrorMessage}\"; tooltip: {reason ?? "(no red text)"}. Near: {string.Join("; ", near)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Placement tooltip diagnostic failed: " + e.Message);
            }
        }
    }
}
