using System;
using System.Globalization;
using System.Reflection;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.UI;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Gives every gas and liquid page in the Stationpedia (the game's own and GasCore's, which includes all of Regolith's chemicals) the
    /// same copyable hash line that item and device pages carry, so a player can paste it into IC10 for the gas ratio read (see GasLogic).
    /// The hash is Animator.StringToHash of the name that GasLogic looks up: the enum name for a vanilla gas, the GasCore key for any other.
    /// Done as a prefix on Stationpedia.Register, so it does not matter in what order the game and GasCore build their pages. Searching the
    /// pedia for the hash finds the page too (the game matches a search against PrefabHashString).
    /// </summary>
    internal static class GasPediaHash
    {
        private const string GasCorePagePrefix = "GasCoreGas"; // GasCore's page key: this plus the gas's stable hash as 8 hex digits

        public static void Install(Harmony harmony)
        {
            var register = AccessTools.Method(typeof(Stationpedia), "Register", new[] { typeof(StationpediaPage), typeof(bool) });
            if (register == null)
            {
                Plugin.Log.LogWarning("[Regolith] Gas page hashes not installed: Stationpedia.Register not found.");
                return;
            }
            harmony.Patch(register, prefix: new HarmonyMethod(typeof(GasPediaHash).GetMethod(nameof(RegisterPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static void RegisterPrefix(StationpediaPage page)
        {
            try
            {
                if (page == null || string.IsNullOrEmpty(page.Key)) return;
                PediaRecipes.Noticed(page, GasCorePagePrefix);
                if (page.PrefabHash != 0) return;
                string name = null;
                if (page.Key.StartsWith(GasCorePagePrefix, StringComparison.Ordinal))
                {
                    if (uint.TryParse(page.Key.Substring(GasCorePagePrefix.Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint stable))
                        name = GasCoreGas.KeyForStableHash(stable);
                }
                else if (page.Key.StartsWith("Gas", StringComparison.Ordinal) && page.GasType != Chemistry.GasType.Undefined)
                {
                    name = page.GasType.ToString(); // the game's own gas pages are keyed "Gas" + the enum name
                }
                if (name == null) return;
                int hash = Animator.StringToHash(name);
                page.PrefabHash = hash;
                page.PrefabHashString = hash.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not add a hash to a gas page: " + e.Message);
            }
        }
    }
}
