using System.Collections.Generic;
using System.Reflection.Emit;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Titanium plumbing's pressure rating. The game gives every pipe the same limit by its type (gas 60,795 kPa, liquid 6,079.5 kPa) in Pipe.MaxPressure, and its
    /// pipe networks stress, damage and burst their members by that value: the titanium pipes return three times it.
    /// </summary>
    [HarmonyPatch(typeof(Pipe), nameof(Pipe.MaxPressure), MethodType.Getter)]
    internal static class TitaniumPipePressurePatch
    {
        private static void Postfix(Pipe __instance, ref PressurekPa __result)
        {
            if (TitaniumPlumbing.Rated(__instance)) __result = __result * TitaniumPlumbing.PressureFactor;
        }
    }
}

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game's tanks (Tank, used by every tank and in-line tank) are damaged when the pressure across their wall reaches a fixed limit (Chemistry.Limits.MAXPressureGasPipe or
    /// ...LiquidPipe, read inside Tank.OnAtmosphericTick, not through a property). Each read of those two limits there is followed by a call that multiplies it for a titanium tank.
    /// </summary>
    [HarmonyPatch(typeof(Tank), nameof(Tank.OnAtmosphericTick))]
    internal static class TitaniumTankPressurePatch
    {
        public static PressurekPa Scale(PressurekPa limit, Tank tank) => TitaniumPlumbing.Rated(tank) ? limit * TitaniumPlumbing.PressureFactor : limit;

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var gas = AccessTools.Field(typeof(Chemistry.Limits), nameof(Chemistry.Limits.MAXPressureGasPipe));
            var liquid = AccessTools.Field(typeof(Chemistry.Limits), nameof(Chemistry.Limits.MAXPressureLiquidPipe));
            var scale = AccessTools.Method(typeof(TitaniumTankPressurePatch), nameof(Scale));
            var lines = new List<CodeInstruction>(code);
            int changed = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].LoadsField(gas) || lines[i].LoadsField(liquid))
                {
                    lines.Insert(i + 1, new CodeInstruction(OpCodes.Ldarg_0));
                    lines.Insert(i + 2, new CodeInstruction(OpCodes.Call, scale));
                    i += 2; changed++;
                }
            }
            if (changed != 2) Plugin.Log.LogWarning($"[Regolith] Titanium tank rating: found {changed} pressure limits in Tank.OnAtmosphericTick, expected 2; the tanks keep the vanilla limit if this is 0.");
            else Plugin.Log.LogInfo("[Regolith] Titanium tank rating in place (2 limits).");
            return lines;
        }
    }
}
