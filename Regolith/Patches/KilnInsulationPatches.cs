using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using HarmonyLib;
using Murk.Regolith.Mining;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Basic Kiln is lagged: the heat its chamber loses to the world (by radiation and by convection) is scaled down, so a coal
    /// fire can reach clinker temperature even in a thin, cold atmosphere.
    /// </summary>
    [HarmonyPatch(typeof(AtmosphereHelper), nameof(AtmosphereHelper.CalculateThingEntropy))]
    internal static class KilnRadiationPatch
    {
        private static void Postfix(Thing thing, ref MoleEnergy __result)
        {
            if (Kiln.Is(thing)) __result = new MoleEnergy(__result.ToDouble() * KilnTuning.HeatLossFactor);
        }
    }

    [HarmonyPatch(typeof(AtmosphereHelper), nameof(AtmosphereHelper.CalculateThingConvection))]
    internal static class KilnConvectionPatch
    {
        private static void Postfix(Thing thing, ref MoleEnergy __result)
        {
            if (Kiln.Is(thing)) __result = new MoleEnergy(__result.ToDouble() * KilnTuning.HeatLossFactor);
        }
    }
}
