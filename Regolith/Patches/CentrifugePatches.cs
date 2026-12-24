using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Our items go straight through the Centrifuge and the Combustion Centrifuge: from the input to the output, unchanged. The game counts every ore as centrifugable,
    /// so without this our ore-type items (stone, sand, chemicals, ingots, moulds) are used up one at a time for nothing, sponge iron comes back as something else,
    /// and anything that is not an ore (Soil Can) stays in the input.
    /// </summary>
    internal static class CentrifugePass
    {
        public static bool Passes(DynamicThing thing) => thing != null && ContentRegistry.OurPrefabs.Contains(thing.PrefabHash);

        /// <summary>Moves a waiting item to the output, which then ejects it as it does any product. It waits in the input while the output is busy.</summary>
        public static void Move(Centrifuge centrifuge)
        {
            if (!centrifuge.IsStructureCompleted || !centrifuge.OnOff || !centrifuge.Powered) return;
            var thing = centrifuge.ImportingThing;
            if (!Passes(thing)) return;
            if (centrifuge.IsImportClosed) OnServer.Interact(centrifuge.InteractImport, 0); // a save made before this change can hold one in the shut drum
            if (centrifuge.IsNextExportReady) OnServer.MoveToSlot(thing, centrifuge.ExportSlot);
        }

        /// <summary>The same for the Combustion Centrifuge, a separate class of device in the game.</summary>
        public static void Move(CombustionCentrifuge centrifuge)
        {
            if (!centrifuge.IsStructureCompleted || !centrifuge.OnOff || !centrifuge.Powered) return;
            var thing = centrifuge.ImportingThing;
            if (!Passes(thing)) return;
            if (centrifuge.IsImportClosed) OnServer.Interact(centrifuge.InteractImport, 0);
            if (centrifuge.IsNextExportReady) OnServer.MoveToSlot(thing, centrifuge.ExportSlot);
        }
    }

    /// <summary>Before the tick (an item already waiting) and after it (one the tick has just taken off the chute).</summary>
    [HarmonyPatch(typeof(Centrifuge), "OnServerImportTick")]
    internal static class CentrifugePassTickPatch
    {
        private static void Prefix(Centrifuge __instance) => CentrifugePass.Move(__instance);
        private static void Postfix(Centrifuge __instance) => CentrifugePass.Move(__instance);
    }

    /// <summary>The drum does not shut on an item that is only passing through.</summary>
    [HarmonyPatch(typeof(Centrifuge), nameof(Centrifuge.CanBeginImport), MethodType.Getter)]
    internal static class CentrifugePassDoorPatch
    {
        private static void Postfix(Centrifuge __instance, ref bool __result)
        {
            if (__result && CentrifugePass.Passes(__instance.ImportingThing)) __result = false;
        }
    }

    [HarmonyPatch(typeof(CombustionCentrifuge), "OnServerImportTick")]
    internal static class CombustionCentrifugePassTickPatch
    {
        private static void Prefix(CombustionCentrifuge __instance) => CentrifugePass.Move(__instance);
        private static void Postfix(CombustionCentrifuge __instance) => CentrifugePass.Move(__instance);
    }

    [HarmonyPatch(typeof(CombustionCentrifuge), nameof(CombustionCentrifuge.CanBeginImport), MethodType.Getter)]
    internal static class CombustionCentrifugePassDoorPatch
    {
        private static void Postfix(CombustionCentrifuge __instance, ref bool __result)
        {
            if (__result && CentrifugePass.Passes(__instance.ImportingThing)) __result = false;
        }
    }
}
