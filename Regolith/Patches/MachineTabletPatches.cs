using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The atmosphere tablet for machines that keep a liquid inside but have no internal atmosphere at all (the Precast Plant, on the Water Purifier body, and the lead-acid bank, on the Station
    /// Battery's): pointed at one it fell through to the room or the world. It is given a picture of the store instead, as the Precipitation Tank and Crystalliser are. The picture is display only.
    /// </summary>
    [HarmonyPatch(typeof(AtmosAnalyser), "GetScannedAtmosphere")]
    internal static class StoreTabletPatch
    {
        private const float RoomKelvin = 293.15f;

        private static void Postfix(AtmosAnalyser __instance, ref Atmosphere __result)
        {
            var thing = CursorManager.CursorThing;
            if (thing == null || (!PrecastPlant.Is(thing) && !LeadAcid.Is(thing))) return;
            if (__instance.RootParentHuman == null || __instance.RootParentHuman != InventoryManager.ParentHuman) return;
            if (Murk.Regolith.Multiplayer.IsClient) return; // the stores are host-side state
            try { __result = PrecastPlant.Is(thing) ? Precast(thing) : Bank(thing); }
            catch (System.Exception e) { Plugin.Debug("Store tablet readout failed: " + e.Message); }
        }

        private static Atmosphere View(Thing machine, float litres) =>
            new Atmosphere { Volume = new VolumeLitres(litres), GasMixture = GasMixtureHelper.Create(), Mode = AtmosphereHelper.AtmosphereMode.Thing, Thing = machine };

        /// <summary>Adds one stored liquid to the picture, at its temperature.</summary>
        private static void Put(Atmosphere view, string key, float moles, float kelvin)
        {
            if (moles > 1e-4f) Gases.Add(view, key, moles, kelvin);
        }

        /// <summary>The plant's water and molten-sulphur stores (its solid ingredients are on the tooltip). The stores keep no temperature: each is shown at the temperature it was last piped in at.</summary>
        private static Atmosphere Precast(Thing plant)
        {
            const string sulphur = "regolith:liquid_sulphur";
            var s = PrecastPlant.For(plant);
            var view = View(plant, PrecastRecipes.CapFor(PrecastRecipes.WaterKey) * PrecipitationTank.LitresPerMole("Water")
                                 + PrecastRecipes.CapFor(PrecastRecipes.Sulphur) * PrecipitationTank.LitresPerMole(sulphur));
            lock (s)
            {
                s.Ingredients.TryGetValue(PrecastRecipes.WaterKey, out var water);
                s.Ingredients.TryGetValue(PrecastRecipes.Sulphur, out var molten);
                Put(view, "Water", water, s.WaterKelvin > 1f ? s.WaterKelvin : RoomKelvin);
                Put(view, sulphur, molten, s.SulphurKelvin > 1f ? s.SulphurKelvin : RoomKelvin);
            }
            return view;
        }

        /// <summary>The bank's acid, at room temperature (the store keeps no temperature, and it is pumped back out at room temperature).</summary>
        private static Atmosphere Bank(Thing bank)
        {
            var s = LeadAcid.For(bank);
            var view = View(bank, LeadAcidTuning.AcidMoles * LeadAcid.LitresPerMole);
            lock (s) Put(view, LeadAcid.AcidKey, s.Acid, RoomKelvin);
            return view;
        }
    }

    /// <summary>
    /// The Leach Tank and Belt Filter (on the Water Purifier body) keep only solids: water or acid passes from the inlet pipe to the outlet pipe. The tablet pointed at one reads its inlet pipe
    /// (what it is drawing from), under the machine's name; with no inlet pipe it shows the name and no figures. Before, it read the room or the world.
    /// </summary>
    internal static class InletTablet
    {
        public static bool Is(Thing t) => LeachTank.Is(t) || BeltFilter.Is(t);

        public static Atmosphere Inlet(Thing t) => (t as DeviceInputOutput)?.InputNetwork?.Atmosphere;
    }

    [HarmonyPatch(typeof(AtmosAnalyser), "GetScannedAtmosphere")]
    internal static class InletTabletPatch
    {
        private static void Postfix(AtmosAnalyser __instance, ref Atmosphere __result)
        {
            var thing = CursorManager.CursorThing;
            if (thing == null || !InletTablet.Is(thing)) return;
            if (__instance.RootParentHuman == null || __instance.RootParentHuman != InventoryManager.ParentHuman) return;
            __result = InletTablet.Inlet(thing);
        }
    }

    /// <summary>The tablet titles a pipe's reading with the network; here it is the machine that was pointed at.</summary>
    [HarmonyPatch(typeof(AtmosAnalyser), "PrepareText")]
    internal static class InletTabletTitlePatch
    {
        private static readonly AccessTools.FieldRef<AtmosAnalyser, string> Title = AccessTools.FieldRefAccess<AtmosAnalyser, string>("_selectedText");

        private static void Postfix(AtmosAnalyser __instance)
        {
            var thing = CursorManager.CursorThing;
            if (thing == null || !InletTablet.Is(thing) || __instance.ScannedAtmosphere != InletTablet.Inlet(thing)) return;
            Title(__instance) = thing.DisplayName.ToUpper();
        }
    }
}
