using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using HarmonyLib;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The air at a grid cell, on any game version. The 18 December 2026 update gave the game's SampleGlobalAtmosphere a second, optional parameter; a compiled call names one
    /// exact signature and fails on the other, so the method is looked up once at run time.
    /// </summary>
    internal static class GameAir
    {
        private delegate Atmosphere Old(AtmosphericsController controller, WorldGrid grid);

        private delegate Atmosphere New(AtmosphericsController controller, WorldGrid grid, bool allowCrewModules);

        private static readonly Func<AtmosphericsController, WorldGrid, Atmosphere> Sample = Find();

        public static Atmosphere SampleAir(this AtmosphericsController controller, WorldGrid grid) => Sample?.Invoke(controller, grid);

        private static Func<AtmosphericsController, WorldGrid, Atmosphere> Find()
        {
            var newer = AccessTools.DeclaredMethod(typeof(AtmosphericsController), "SampleGlobalAtmosphere", new[] { typeof(WorldGrid), typeof(bool) });
            if (newer != null)
            {
                var call = (New)Delegate.CreateDelegate(typeof(New), newer);
                return (controller, grid) => call(controller, grid, true); // true is the game's own default: inside a rocket's crew module, that module's air
            }
            var older = AccessTools.DeclaredMethod(typeof(AtmosphericsController), "SampleGlobalAtmosphere", new[] { typeof(WorldGrid) });
            if (older != null)
            {
                var call = (Old)Delegate.CreateDelegate(typeof(Old), older);
                return (controller, grid) => call(controller, grid);
            }
            Plugin.Log.LogError("[Regolith] The game's SampleGlobalAtmosphere was not found: machines and items cannot read the air around them.");
            return null;
        }
    }
}
