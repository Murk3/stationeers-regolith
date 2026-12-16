using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using System.Reflection;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game's pipe check for a gas machine (DeviceInputOutput.AssessError and IsOperable) puts it in error unless BOTH the inlet and the outlet are piped, and a
    /// machine in error moves no gas in. The vanilla furnaces are used with the outlet left open (they fill and the pressure just cannot be released), and that is
    /// what the player expects of ours (the Chlorinator took no chlorine until its outlet was piped). For the kiln-engine machines the outlet is
    /// optional: only an unpiped inlet is an error. The pressure rating still protects an unvented chamber.
    /// </summary>
    internal static class PipeNeeds
    {
        /// <summary>True when the inlet must be piped: every kiln-engine machine except the Electrolyser, which makes its own gas and takes none, and the Membrane Cell, which is fed liquid.</summary>
        public static bool NeedsInlet(Thing t) => Kiln.Group(t) != "electrolyser" && Kiln.Group(t) != "membrane";   // the Membrane Cell has no gas input at all (liquid feed): it must not demand one (it would have errored until a pipe was joined to its unused port)
        public static bool InletOk(DeviceInputOutput d) => !NeedsInlet(d) || d.IsInputValid;
    }

    [HarmonyPatch(typeof(DeviceInputOutput), nameof(DeviceInputOutput.AssessError))]
    internal static class OutletOptionalAssessPatch
    {
        private static bool Prefix(DeviceInputOutput __instance)
        {
            if (!Kiln.Is(__instance)) return true;
            bool noInput = !PipeNeeds.InletOk(__instance);
            if (GameManager.RunSimulation && __instance.HasErrorState)
            {
                if (__instance.Error == 0 && noInput) OnServer.Interact(__instance.InteractError, 1);
                else if ((__instance.Error == 1 && !noInput) || !__instance.OnOff || !__instance.Powered) OnServer.Interact(__instance.InteractError, 0);
            }
            return false;
        }
    }

    [HarmonyPatch]
    internal static class OutletOptionalOperablePatch
    {
        private static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(DeviceInputOutput), "IsOperable");

        private static bool Prefix(DeviceInputOutput __instance, ref bool __result)
        {
            if (!Kiln.Is(__instance)) return true;
            bool ok = PipeNeeds.InletOk(__instance);
            if (__instance.Error == 1)
            {
                if (!ok) { __result = false; return false; }
                if (GameManager.RunSimulation && __instance.HasErrorState) OnServer.Interact(__instance.InteractError, 0);
                __result = true; return false;
            }
            if (ok) { __result = true; return false; }
            if (GameManager.RunSimulation && __instance.HasErrorState) OnServer.Interact(__instance.InteractError, 1);
            __result = false; return false;
        }
    }
}
