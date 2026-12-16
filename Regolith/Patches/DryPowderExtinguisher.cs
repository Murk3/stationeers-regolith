using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The dry-powder extinguisher (charge 50 items, rate 2.5 a second). A clone of the
    /// vanilla fire extinguisher (same recipe: 5 steel, 20 s, 1000 energy in the Tool Manufacturer), but its one slot takes a stack of powder instead of a gas canister: monoammonium
    /// phosphate or sodium bicarbonate, one type at a time (a slot holds one stack, so loading one swaps the other out), at most the stack limit of 50. While the trigger is held
    /// it uses 2.5 items a second (about 20 s from a full charge) and puts out burning air like the vanilla extinguisher does (the game's own Atmosphere.Extinguish, same
    /// strength). Monoammonium phosphate also puts out burning things the extinguisher is aimed at (the vanilla attack path, which asks IsSuppressingFire); sodium bicarbonate is
    /// for burning air only (bicarbonate fights flames in the air, the phosphate coats burning solids). The propellant, corrosion by the powder and metal
    /// fires are not modelled. The vanilla extinguisher drives all of this from a gas canister it reads from Slots[0]; those parts are replaced here for this item only.
    /// </summary>
    internal static class DryPowder
    {
        /// <summary>Items sprayed a second (a 50-item charge lasts about 20 s).</summary>
        public const float ItemsPerSecond = 2.5f;

        public static bool Is(Thing t) => t != null && t.PrefabName == Murk.Regolith.Content.ContentRegistry.DryPowderExtinguisherName;

        public static Stackable Powder(Thing extinguisher) => extinguisher != null && extinguisher.Slots != null && extinguisher.Slots.Count > 0 ? extinguisher.Slots[0].Occupant as Stackable : null;

        public static bool CoatsSolids(Stackable powder) => powder != null && powder.PrefabName == Murk.Regolith.Content.ContentRegistry.MonoammoniumPhosphateName;

        private static readonly MethodInfo SetSuppressing = AccessTools.PropertySetter(typeof(FireExtinguisher), "IsSuppressingFire");
        public static void Suppressing(FireExtinguisher e, bool value) { try { SetSuppressing?.Invoke(e, new object[] { value }); } catch { } }
    }

    /// <summary>Carries the trigger state and the part-item owed for one dry-powder extinguisher (the vanilla trigger loop only knows gas canisters).</summary>
    internal sealed class DryPowderSprayer : MonoBehaviour
    {
        public bool Requested;
        public float Owed;
        private FireExtinguisher _extinguisher;

        private void Awake() { _extinguisher = GetComponent<FireExtinguisher>(); }

        private void Update()
        {
            if (!Requested || _extinguisher == null) return;
            bool stop = !KeyManager.GetMouse("Primary") || KeyManager.GetButton(KeyMap.SwapHands) || GameManager.GameState != Assets.Scripts.GridSystem.GameState.Running || _extinguisher.BeingDestroyed || DryPowder.Powder(_extinguisher) == null;
            if (stop)
            {
                Requested = false;
                if (_extinguisher.Activate == 1) Thing.Interact(_extinguisher.InteractActivate, 0);
                return;
            }
            if (_extinguisher.Activate == 0) Thing.Interact(_extinguisher.InteractActivate, 1);
        }
    }

    /// <summary>The trigger: this item runs its own loop (DryPowderSprayer); the vanilla one would shut it off at once as there is no canister.</summary>
    [HarmonyPatch(typeof(FireExtinguisher), nameof(FireExtinguisher.OnUsePrimary))]
    internal static class DryPowderUse
    {
        [HarmonyPrefix]
        private static bool Prefix(FireExtinguisher __instance)
        {
            if (!DryPowder.Is(__instance)) return true;
            var sprayer = __instance.GetComponent<DryPowderSprayer>();
            if (sprayer != null) sprayer.Requested = true;
            return false;
        }
    }

    /// <summary>Each atmospheric tick while it sprays: put out burning air, use the powder.</summary>
    [HarmonyPatch(typeof(FireExtinguisher), nameof(FireExtinguisher.OnAtmosphericTick))]
    internal static class DryPowderTick
    {
        [HarmonyPrefix]
        private static bool Prefix(FireExtinguisher __instance)
        {
            if (!DryPowder.Is(__instance)) return true;
            try
            {
                var powder = DryPowder.Powder(__instance);
                var sprayer = __instance.GetComponent<DryPowderSprayer>();
                if (__instance.Activate != 1 || powder == null || powder.Quantity <= 0 || sprayer == null) { DryPowder.Suppressing(__instance, false); return false; }
                DryPowder.Suppressing(__instance, DryPowder.CoatsSolids(powder));   // the vanilla attack path puts out the burning thing aimed at only while this is true
                var atmosphere = AtmosphericsController.World?.CloneGlobalAtmosphere(new WorldGrid(__instance.RootParent.Position), 0L);
                atmosphere?.Extinguish(__instance.SupressTicks, FireExtinguisher.ExtraEnergyToRemove);
                sprayer.Owed += DryPowder.ItemsPerSecond * GameManager.GameTickSpeedSeconds;
                while (sprayer.Owed >= 1f && powder != null && powder.Quantity > 0)
                {
                    sprayer.Owed -= 1f;
                    if (GameManager.RunSimulation) powder.Quantity -= 1;   // the game destroys an emptied stack
                    else break;
                }
            }
            catch (System.Exception e) { Plugin.Debug("Dry powder extinguisher tick failed: " + e.Message); }
            return false;
        }
    }

    /// <summary>The vanilla spray effect asks the (absent) canister whether to emit; here it is the trigger and some powder.</summary>
    [HarmonyPatch(typeof(FireExtinguisher), "ShouldEmitParticles")]
    internal static class DryPowderParticles
    {
        [HarmonyPrefix]
        private static bool Prefix(FireExtinguisher __instance, ref bool __result)
        {
            if (!DryPowder.Is(__instance)) return true;
            __result = __instance.Activate == 1 && DryPowder.Powder(__instance) != null;
            return false;
        }
    }

    /// <summary>The slot shows how much powder is left.</summary>
    [HarmonyPatch(typeof(FireExtinguisher), nameof(FireExtinguisher.GetQuantityText))]
    internal static class DryPowderQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(FireExtinguisher __instance, ref string __result)
        {
            if (!DryPowder.Is(__instance)) return true;
            var powder = DryPowder.Powder(__instance);
            __result = powder != null ? powder.GetQuantityText() : string.Empty;
            return false;
        }
    }
}
