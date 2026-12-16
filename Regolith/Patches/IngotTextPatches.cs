using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Vanilla ingots show their quantity in grams on the tooltip ("is at 50g"); ours are ore stacks that would say "Stack of 50". The number is the quantity held, as on a vanilla ingot.
    /// </summary>
    [HarmonyPatch(typeof(Stackable), nameof(Stackable.GetQuantityText))]
    internal static class IngotQuantityTextPatch
    {
        private static readonly int[] Hashes =
        {
            Animator.StringToHash(ContentRegistry.AluminiumIngotName),
            Animator.StringToHash(ContentRegistry.MagnesiumIngotName),
            Animator.StringToHash(ContentRegistry.TitaniumIngotName),
        };

        private static void Postfix(Stackable __instance, ref string __result)
        {
            if (__instance == null || System.Array.IndexOf(Hashes, __instance.PrefabHash) < 0) return;
            __result = $"{__instance.Quantity}g"; // as a vanilla ingot reads: the figure is the amount held, in grams
        }
    }

    /// <summary>
    /// The tooltip's second line comes from Item.GetExtendedText: a Stackable reads "Stack of N x Name", a Consumable (a vanilla ingot) reads
    /// "The Name is at 50g". Ours are stacks, so give them the vanilla ingot's wording.
    /// </summary>
    [HarmonyPatch(typeof(Assets.Scripts.Objects.Item), nameof(Assets.Scripts.Objects.Item.GetExtendedText))]
    internal static class IngotTooltipTextPatch
    {
        private static readonly int[] Hashes =
        {
            Animator.StringToHash(ContentRegistry.AluminiumIngotName),
            Animator.StringToHash(ContentRegistry.MagnesiumIngotName),
            Animator.StringToHash(ContentRegistry.TitaniumIngotName),
        };

        private static void Postfix(Assets.Scripts.Objects.Item __instance, ref System.Text.StringBuilder __result)
        {
            if (__instance == null || __result == null || !(__instance is Stackable stack) || System.Array.IndexOf(Hashes, __instance.PrefabHash) < 0) return;
            string was = Assets.Scripts.Localization2.GameStrings.ItemInSlotStack.AsString(__instance.ToTooltip(), Assets.Scripts.Util.StringManager.Get(stack.Quantity));
            string now = Assets.Scripts.Localization2.GameStrings.ItemInSlotValue.AsString(__instance.ToTooltip(), stack.GetQuantityText());
            __result.Replace(was, now);
        }
    }
}
