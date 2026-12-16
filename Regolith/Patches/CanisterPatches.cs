using HarmonyLib;
using Murk.Regolith.Mining;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// When dirt leaves a canister (the Terrain Manipulator placing it, later the Trommel emptying it), shrink every region's
    /// recorded share in proportion so the blend stays the same and the amounts keep adding up to the canister's total.
    /// </summary>
    [HarmonyPatch(typeof(global::Objects.DirtCanister), nameof(global::Objects.DirtCanister.RemoveDirt))]
    internal static class RemoveDirtPatch
    {
        private static void Postfix(global::Objects.DirtCanister __instance)
        {
            CanisterContents.Reconcile(__instance);
            Plugin.Debug($"Dirt removed; canister now holds: {CanisterContents.Describe(__instance)}");
        }
    }
}
