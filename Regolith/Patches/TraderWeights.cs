using System;
using System.Collections.Generic;
using Assets.Scripts;
using HarmonyLib;
using Murk.Regolith.Content;
using Trading;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game picks a trader for a contact slot with equal odds. Where one of ours that has a weight (Data/Recipes/trade.json) is among
    /// the candidates, make the pick here instead, by weight, and hand the game the result. A trader asked for by name is left alone.
    /// </summary>
    [HarmonyPatch(typeof(ContactSlot), nameof(ContactSlot.TryGenerateNewContact))]
    internal static class TraderWeightPatch
    {
        private static readonly Random Roll = new Random();
        private static bool _warned;

        private static void Prefix(ContactSlot __instance, ref TraderData traderData, bool force)
        {
            if (traderData != null || Traders.Weights.Count == 0) return;
            if (!force && __instance.CurrentContact != null) return; // the slot is taken: the game will not pick anything
            try
            {
                var data = __instance.ContactSlotData;
                if (data == null || data.TraderSelectData != null) return; // a slot that names its own traders
                var candidates = new List<TraderData>();
                bool weighted = false;
                float total = 0f;
                foreach (var t in TraderData.AllTraderData)
                {
                    bool fits = t.SlotTypes.Count == 0;
                    foreach (var slot in t.SlotTypes) if (slot.SlotIdHash == data.IdHash) { fits = true; break; }
                    if (!fits) continue;
                    candidates.Add(t);
                    if (Traders.Weights.TryGetValue(t.IdHash, out var w)) { weighted = true; total += w; }
                    else total += 1f;
                }
                if (!weighted || total <= 0f) return;
                double at = Roll.NextDouble() * total;
                foreach (var t in candidates)
                {
                    at -= Traders.Weights.TryGetValue(t.IdHash, out var w) ? w : 1f;
                    if (at < 0) { traderData = t; return; }
                }
                traderData = candidates[candidates.Count - 1];
            }
            catch (Exception e)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning("[Regolith] Trader weighting skipped: " + e.Message); }
            }
        }
    }
}
