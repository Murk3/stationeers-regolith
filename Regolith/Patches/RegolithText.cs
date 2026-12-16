using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>The Trommel had no tooltip of its own: say what it does and what is waiting to leave, by item.</summary>
    [HarmonyLib.HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class TrommelTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!Trommel.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            string leaving = RegolithText.List(Trommel.Outputs, Trommel.For(__instance), Trommel.Outputs.Length);
            string iceWaiting = Murk.Regolith.Mining.IceSpecies.Describe(Murk.Regolith.Mining.IceSpecies.Trommel.For(__instance));
            if (iceWaiting.Length > 0) leaving = leaving.Length > 0 ? leaving + ", " + iceWaiting : iceWaiting;
            float backlog = Trommel.Backlog(__instance);
            string status = leaving.Length > 0 ? Loc.T("RegolithTrommelWaitingToLeave", "Waiting to leave: {0}", leaving) : Loc.T("RegolithTrommelEmpty", "Empty");
            if (backlog >= Trommel.BufferLimit) status += Loc.T("RegolithTrommelBackedUp", "\nOutputs backed up");
            RegolithText.Append(ref __result, status);
        }
    }

    /// <summary>
    /// Shared wording for the machines' tooltips. Rule: a tooltip never gives only a total of items (as in the Leach Tank's "Waiting to dissolve or hydrate: 4.3 / 60 items").
    /// Wherever a machine holds or owes items it names them.
    /// </summary>
    internal static class RegolithText
    {
        public static string NameOf(int prefabHash) => Prefab.Find<Thing>(prefabHash)?.DisplayName ?? Loc.T("RegolithItemFallback", "item");
        public static string NameOf(string prefabName) => Prefab.Find<Thing>(Animator.StringToHash(prefabName))?.DisplayName ?? prefabName;

        /// <summary>"Halite 3.2, Epsomite 1.1": the non-empty entries, largest first. Empty string when there are none.</summary>
        public static string List(IEnumerable<KeyValuePair<int, float>> byHash, float least = 0.05f) =>
            string.Join(", ", byHash.Where(kv => kv.Value >= least).OrderByDescending(kv => kv.Value).Select(kv => $"{NameOf(kv.Key)} {kv.Value:0.#}"));

        public static string List(IEnumerable<KeyValuePair<string, float>> byName, float least = 0.05f) =>
            string.Join(", ", byName.Where(kv => kv.Value >= least).OrderByDescending(kv => kv.Value).Select(kv => $"{NameOf(kv.Key)} {kv.Value:0.#}"));

        public static string List(string[] prefabNames, float[] amounts, int count, float least = 0.05f)
        {
            var parts = new List<KeyValuePair<string, float>>();
            for (int i = 0; i < count && i < prefabNames.Length && i < amounts.Length; i++) parts.Add(new KeyValuePair<string, float>(prefabNames[i], amounts[i]));
            return List(parts, least);
        }

        /// <summary>Adds a line to a tooltip's state text, once.</summary>
        public static void Append(ref PassiveTooltip tip, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!string.IsNullOrEmpty(tip.State) && tip.State.Contains(text)) return;
            tip.State = string.IsNullOrEmpty(tip.State) ? text : tip.State + "\n" + text;
        }
    }
}
