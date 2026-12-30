using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Stationpedia lists what a machine uses and makes from the class it was cloned from: the Leach Tank (a Water Purifier) cited charcoal,
    /// and every kiln-family machine says "all ores" in and, for the Advanced Furnace clones, "all ingots" out. This gives each
    /// of our machines the items its own recipes use and make. The same lists fill the "Used in" section of each item's page.
    /// </summary>
    internal static class PediaResources
    {
        public static bool Ours(Thing t) => t != null && t.PrefabName != null && t.PrefabName.StartsWith("StructureRegolith");

        private static Item Find(string name) => string.IsNullOrEmpty(name) ? null : Prefab.Find<Item>(Animator.StringToHash(name));

        private static void Add(List<Item> list, string name)
        {
            if (Murk.Regolith.Mining.PoppyChain.IsSecretItem(name)) return;   // the secret recipe is in no Stationpedia page
            var item = Find(name);
            if (item != null && !list.Contains(item)) list.Add(item);
        }

        /// <summary>Items a kiln-family machine takes in: its recipes' solid inputs, extra solids, fluxes, catalysts and fuel.</summary>
        public static List<Item> KilnInputs(FurnaceBase machine)
        {
            string group = Kiln.Group(machine);
            var list = new List<Item>();
            foreach (var r in KilnRecipes.AllIn(group).Concat(KilnRecipes.GasRecipes(group)).Distinct())
            {
                Add(list, r.Input);
                foreach (var k in r.With.Keys) Add(list, k);
                foreach (var k in r.Flux.Keys) Add(list, k);
                foreach (var k in r.Catalyst.Keys) Add(list, k);
            }
            if (group != "catalytic" && !Kiln.IsElectric(machine))
                foreach (var ore in Ore.AllOrePrefabs) if (ore is FuelOre && !list.Contains(ore)) list.Add(ore);
            return list.OrderBy(i => i.DisplayName, System.StringComparer.Ordinal).ToList();
        }

        /// <summary>Items a kiln-family machine gives out.</summary>
        public static List<Item> KilnOutputs(FurnaceBase machine)
        {
            string group = Kiln.Group(machine);
            var list = new List<Item>();
            foreach (var r in KilnRecipes.AllIn(group).Concat(KilnRecipes.GasRecipes(group)).Distinct())
                foreach (var k in r.SolidOut.Keys) Add(list, k);
            return list.OrderBy(i => i.DisplayName, System.StringComparer.Ordinal).ToList();
        }

        /// <summary>Items the Leach Tank takes in (salts, calcium sulphates, leachable minerals) and puts out (the leached residue and hydrated products).</summary>
        public static List<Item> LeachInputs()
        {
            var list = new List<Item>();
            foreach (var s in LeachTank.Salts.Values) Add(list, s.Item);
            foreach (var h in LeachTank.Hydrations.Values) Add(list, h.Item);
            foreach (var l in LeachTank.Leaches.Values) if (l.Item != Murk.Regolith.Mining.PoppyChain.StrawName) Add(list, l.Item);   // the secret recipe is in no Stationpedia page
            return list.OrderBy(i => i.DisplayName, System.StringComparer.Ordinal).ToList();
        }

        public static List<Item> LeachOutputs()
        {
            var list = new List<Item>();
            foreach (var h in LeachTank.Hydrations.Values) Add(list, h.Product);
            foreach (var l in LeachTank.Leaches.Values) { if (l.Item == Murk.Regolith.Mining.PoppyChain.StrawName) continue; Add(list, l.Residue); Add(list, l.Residue2); }
            return list.OrderBy(i => i.DisplayName, System.StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>The list behind the machine page's "Resources used" and each item page's "Used in".</summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.GetResourcesUsed))]
    internal static class KilnResourcesUsedPatch
    {
        private static void Postfix(FurnaceBase __instance, ref List<Item> __result)
        {
            if (!PediaResources.Ours(__instance)) return;
            try { __result = PediaResources.KilnInputs(__instance); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Stationpedia resources for {__instance.PrefabName}: {e.Message}"); }
        }
    }

    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.GetResourcesUsed))]
    internal static class LeachTankResourcesUsedPatch
    {
        private static void Postfix(WaterPurifier __instance, ref List<Item> __result)
        {
            if (!LeachTank.Is(__instance)) return;
            try { __result = PediaResources.LeachInputs(); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Stationpedia resources for the Leach Tank: {e.Message}"); }
        }
    }

    /// <summary>
    /// The page's own sections. A furnace is told to show "all ores" in (and drops every ore from the list) and the Advanced Furnace to show
    /// "all ingots" out; replace both with our machine's real items.
    /// </summary>
    [HarmonyPatch(typeof(Stationpedia), "AddResources")]
    internal static class PediaResourcesSectionPatch
    {
        private static void Postfix(Thing prefab, ref StationpediaPage page)
        {
            if (page == null) return;
            try
            {
                List<Item> items = null;
                if (prefab is FurnaceBase kiln && PediaResources.Ours(kiln)) items = PediaResources.KilnInputs(kiln);
                else if (LeachTank.Is(prefab)) items = PediaResources.LeachInputs();
                if (items == null) return;
                page.ResourcesUsed.Clear();
                foreach (var item in items) page.ResourcesUsed.Add(StationCategoryInsert.MakeAsResource(prefab, item));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Stationpedia resources section for {prefab?.PrefabName}: {e.Message}"); }
        }
    }

    [HarmonyPatch(typeof(Stationpedia), "AddCreates")]
    internal static class PediaCreatesSectionPatch
    {
        private static void Postfix(Thing prefab, ref StationpediaPage page)
        {
            if (page == null) return;
            try
            {
                List<Item> items = null;
                if (prefab is FurnaceBase kiln && PediaResources.Ours(kiln)) items = PediaResources.KilnOutputs(kiln);
                else if (LeachTank.Is(prefab)) items = PediaResources.LeachOutputs();
                if (items == null) return;
                page.ProducedThingsInserts.Clear();
                foreach (var item in items) page.ProducedThingsInserts.Add(new StationCategoryInsert(prefab, item));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Stationpedia produced section for {prefab?.PrefabName}: {e.Message}"); }
        }
    }
}
