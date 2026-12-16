using System;
using Assets.Scripts.Objects;
using Murk.Regolith.Mining;
using Murk.Regolith.Patches;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Loads the tables that are otherwise read on first use, while the game is still starting and on the main thread.
    /// The first use can come from a simulation thread, and the profile loader is not safe to run there.
    /// </summary>
    internal static class Preload
    {
        public static void Arm()
        {
            Prefab.OnPrefabsLoaded += () => Run("recipes", () =>
            {
                foreach (var _ in Precipitates.All) break;
                KilnRecipes.TryGet(KilnRecipes.KilnGroup, Animator.StringToHash(ContentRegistry.SpodumeneName), out var _);
            });
            WorldManager.OnGameDataLoaded += () =>
            {
                Run("world profiles", Profiles.ProfileStore.Touch);
                Run("pipe chemistry", Neutralisation.Preload);
                Run("molten salt breakdown", MoltenBreakdown.Preload);
            };
        }

        private static void Run(string what, Action load)
        {
            try { load(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not load {what} at startup: {e.Message}"); }
        }
    }
}
