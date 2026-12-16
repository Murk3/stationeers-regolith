#if REGOLITH_DEV
using HarmonyLib;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Test aid. The creative "spawn max stack" menu sets every spawned Dirt Canister (and so the Soil Can) to 8000, i.e. full,
    /// so there is no empty one to test mining with. With Debug.EmptySpawnedCanisters on, canisters spawned that way start empty.
    /// Only the spawn call is affected: saved canisters and mined dirt are untouched.
    /// </summary>
    [HarmonyPatch(typeof(OnServer), nameof(OnServer.SpawnDynamicThingMaxStack))]
    internal static class SpawnMaxStackPatch
    {
        public static bool InSpawn;

        private static void Prefix() => InSpawn = true;

        [HarmonyFinalizer]
        private static void Finalizer() => InSpawn = false;
    }

    [HarmonyPatch(typeof(global::Objects.DirtCanister), nameof(global::Objects.DirtCanister.CurrentCollectedDirt), MethodType.Setter)]
    internal static class SpawnedCanisterEmptyPatch
    {
        private const float SpawnFillValue = 8000f; // the literal OnServer.SpawnDynamicThingMaxStack assigns

        private static void Prefix(ref float value)
        {
            if (SpawnMaxStackPatch.InSpawn && Settings.EmptySpawnedCanisters.Value && System.Math.Abs(value - SpawnFillValue) < 0.5f)
            {
                value = 0f;
                Plugin.Debug("Spawned canister set to empty instead of 8000.");
            }
        }
    }
}
#endif
