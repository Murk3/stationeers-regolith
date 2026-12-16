using System;
using System.Collections.Generic;
using HarmonyLib;
using Murk.Regolith.Mining;
using Murk.Regolith.Profiles;
using Trading;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Our traders charge 10% more for another world's Stone than for the Stone of the world the game is on. Only what the player pays changes;
    /// what a trader pays for Stone does not. Done where the price is read rather than in the listing, which is shared by all worlds and is part
    /// of the checksum the game compares saved traders against.
    /// </summary>
    internal static class StoneImportPrice
    {
        private const float Premium = 1.10f;
        private static readonly Dictionary<TransactionData, string> HomeOf = new Dictionary<TransactionData, string>();

        public static void Clear() => HomeOf.Clear();

        /// <summary>Called for each listing our traders sell; keeps the ones that are a world's Stone.</summary>
        public static void Note(SellData listing, string prefab)
        {
            if (WorldStones.TryTag(Animator.StringToHash(prefab), out var tag) && WorldStones.TryWorldOfTag(tag, out var world))
                HomeOf[listing] = world;
        }

        public static float Charge(TransactionData listing, float price) =>
            HomeOf.TryGetValue(listing, out var home) && !string.Equals(home, ProfileStore.Current.World, StringComparison.OrdinalIgnoreCase) ? price * Premium : price;
    }

    [HarmonyPatch(typeof(TransactionData), nameof(TransactionData.GetCost))]
    internal static class StoneImportPricePatch
    {
        private static void Postfix(TransactionData __instance, ref float __result) => __result = StoneImportPrice.Charge(__instance, __result);
    }
}
