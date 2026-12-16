using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using Reagents;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Experimental: lets the Autolathe use the mod's light-metal ingots. The game's fabricator holds a fixed list of metal reagents (iron, copper, silver ... no aluminium)
    /// and only takes ingot-class items that carry them, so our ingots, which carry none, were refused. Here a fabricator keeps a side store of our ingots
    /// by item, takes them in at the import door, shows them under its contents, and a recipe listed in <see cref="Needs"/> also needs them
    /// (checked after the game's own test, taken off when the job completes). The vanilla reagents of the recipe are unchanged.
    /// Host-side state, saved in the sidecar.
    /// </summary>
    internal static class AutolatheExtras
    {
        /// <summary>Output item -> extra ingots (our items) per craft.</summary>
        public static readonly Dictionary<string, Dictionary<string, float>> Needs = new Dictionary<string, Dictionary<string, float>>
        {
            { ContentRegistry.BusBarAluminiumName, new Dictionary<string, float> { { ContentRegistry.AluminiumIngotName, 16f } } },
            // The metal hull walls: half an ingot for each frame kit and each sheet, and nothing of the game's own metals.
            { ContentRegistry.AluminiumWallKitName, new Dictionary<string, float> { { ContentRegistry.AluminiumIngotName, 0.5f } } },
            { ContentRegistry.AluminiumSheetsName, new Dictionary<string, float> { { ContentRegistry.AluminiumIngotName, 0.5f } } },
            { ContentRegistry.TitaniumWallKitName, new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 0.5f } } },
            { ContentRegistry.TitaniumSheetsName, new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 0.5f } } },
            { ContentRegistry.TitaniumDoorKitName, new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 1f } } }, // with 3 copper
            { ContentRegistry.AluminiumDoorKitName, new Dictionary<string, float> { { ContentRegistry.AluminiumIngotName, 1f } } }, // with 3 copper
            // Titanium plumbing, at the Pipe Bender: the vanilla recipe's iron or steel counted again in titanium ingots (see Content/TitaniumPlumbing.cs).
            { TitaniumPlumbing.KitName("ItemKitPipe"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 0.5f } } },
            { TitaniumPlumbing.KitName("ItemKitPipeLiquid"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 0.5f } } },
            { TitaniumPlumbing.KitName("ItemKitInsulatedPipe"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 1f } } },   // with 1 silicon
            { TitaniumPlumbing.KitName("ItemKitInsulatedLiquidPipe"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 1f } } },   // with 1 silicon
            { TitaniumPlumbing.KitName("ItemKitTank"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.KitName("ItemKitLiquidTank"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.KitName("ItemKitTankInsulated"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.KitName("ItemKitLiquidTankInsulated"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.NameOf("ItemGasCanisterSmart"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 15f } } },
            { TitaniumPlumbing.KitName("ItemKitPipeUtility"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },   // the vanilla 5 iron
            { TitaniumPlumbing.KitName("ItemKitPipeUtilityLiquid"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },
            { TitaniumPlumbing.KitName("ItemKitInsulatedPipeUtility"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },   // the vanilla 5 steel, with 1 silicon
            { TitaniumPlumbing.KitName("ItemKitInsulatedPipeUtilityLiquid"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },
            { TitaniumPlumbing.NameOf("ItemGasCanisterEmpty"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },   // the vanilla 5 iron
            { TitaniumPlumbing.NameOf("ItemLiquidCanisterEmpty"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 5f } } },
            { TitaniumPlumbing.NameOf("ItemLiquidCanisterSmart"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 15f } } },
            { TitaniumPlumbing.KitName("ItemKitDynamicCanister"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.KitName("ItemKitDynamicLiquidCanister"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 20f } } },
            { TitaniumPlumbing.KitName("ItemKitDynamicMKIILiquidCanister"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 35f } } },
            { TitaniumPlumbing.KitName("ItemKitDynamicGasTankAdvanced"), new Dictionary<string, float> { { ContentRegistry.TitaniumIngotName, 35f } } },
        };

        /// <summary>Every light-metal ingot of ours the Autolathe takes in, whether or not a recipe uses it yet (so they can be loaded, shown and ejected like its own metals).</summary>
        public static readonly HashSet<int> TakenHashes = new HashSet<int>(
            Needs.Values.SelectMany(d => d.Keys)
                .Concat(new[] { ContentRegistry.AluminiumIngotName, ContentRegistry.MagnesiumIngotName, ContentRegistry.TitaniumIngotName })
                .Distinct().Select(Animator.StringToHash));

        private static readonly Dictionary<long, Dictionary<string, float>> Stores = new Dictionary<long, Dictionary<string, float>>();

        public static Dictionary<string, float> For(Thing machine)
        {
            lock (Stores) { if (!Stores.TryGetValue(machine.ReferenceId, out var d)) Stores[machine.ReferenceId] = d = new Dictionary<string, float>(); return d; }
        }
        public static Dictionary<long, Dictionary<string, float>> Snapshot() { lock (Stores) return Stores.ToDictionary(kv => kv.Key, kv => new Dictionary<string, float>(kv.Value)); }
        public static void Restore(Dictionary<long, Dictionary<string, float>> saved) { lock (Stores) { Stores.Clear(); if (saved == null) return; foreach (var kv in saved) if (kv.Value != null) Stores[kv.Key] = kv.Value; } }

        /// <summary>
        /// The extras the job in hand needs, or null. The game asks with a bare recipe (its own metals only), and recipes that use none of those all look
        /// alike, so the job is told by what the printer is set to make.
        /// </summary>
        public static Dictionary<string, float> NeedsOf(Thing machine, Recipe recipe)
        {
            var printer = machine as SimpleFabricatorBase; // each printer holds its own recipe table
            var product = printer?.CurrentProduct;
            if (product == null || !Needs.TryGetValue(product.PrefabName, out var need)) return null;
            return printer.Recipes != null && printer.Recipes.TryGetValue(product, out var own) && own.Equals(recipe) ? need : null;
        }

        /// <summary>Puts one stack from a machine's side store into its (empty) export slot.</summary>
        public static void EjectOne(Thing machine, Slot slot)
        {
            var store = For(machine);
            string item = null; int qty = 0;
            lock (store) foreach (var kv in store) if (kv.Value >= 1f) { item = kv.Key; qty = Mathf.FloorToInt(kv.Value); break; }
            if (item == null) return;
            var prefab = Prefab.Find<Ore>(Animator.StringToHash(item));
            if (prefab == null) return;
            qty = Mathf.Min(qty, (int)prefab.MaxQuantity);
            var ore = Thing.Create<Ore>(prefab, slot.Location != null ? slot.Location : machine.transform);
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            OnServer.MoveToSlot(ore, slot);
            lock (store) store[item] = Mathf.Max(0f, store[item] - qty);
            Plugin.Log.LogInfo($"[Regolith] {machine.PrefabName} {machine.ReferenceId}: ejected {qty} {item} from its extra store.");
        }

        public static bool Has(Thing machine, Dictionary<string, float> need, float multiplier = 1f)
        {
            var store = For(machine);
            lock (store) foreach (var n in need) { store.TryGetValue(n.Key, out var have); if (have + 1e-4f < n.Value * multiplier) return false; }
            return true;
        }
    }

    /// <summary>
    /// The fabricator only starts closing its import door when the thing in the bin is an Ingot-class item (FabricatorBase.CanBeginImport asks for
    /// _importingIngot), so one of ours just sat in the bin with the door open. Say yes for our ingots.
    /// </summary>
    [HarmonyPatch(typeof(FabricatorBase), nameof(FabricatorBase.CanBeginImport), MethodType.Getter)]
    internal static class AutolatheCanBeginImportPatch
    {
        private static void Postfix(FabricatorBase __instance, ref bool __result)
        {
            if (__result || !(__instance is SimpleFabricatorBase) || !__instance.IsImportOpen) return;
            var thing = __instance.ImportingThing;
            if (thing != null && AutolatheExtras.TakenHashes.Contains(thing.PrefabHash)) __result = true;
        }
    }

    /// <summary>Take our ingots in at the import door.</summary>
    [HarmonyPatch(typeof(FabricatorBase), "OnImportClosingComplete")]
    internal static class AutolatheTakeIngotPatch
    {
        private static bool Prefix(FabricatorBase __instance)
        {
            if (!(__instance is SimpleFabricatorBase)) return true;
            var thing = __instance.ImportingThing;
            if (thing == null || !AutolatheExtras.TakenHashes.Contains(thing.PrefabHash)) return true;
            float qty = thing is Stackable s ? s.Quantity : 1f;
            var store = AutolatheExtras.For(__instance);
            lock (store) { store.TryGetValue(thing.PrefabName, out var have); store[thing.PrefabName] = have + qty; }
            Plugin.Log.LogInfo($"[Regolith] {__instance.PrefabName} {__instance.ReferenceId}: took {qty} {thing.PrefabName} into its extra store.");
            OnServer.Destroy(thing);
            OnServer.Interact(__instance.InteractImport, 0);
            return false;
        }
    }

    /// <summary>A recipe with extras is only possible while the store holds them.</summary>
    [HarmonyPatch(typeof(ReagentMixture), nameof(ReagentMixture.Contains), typeof(Recipe))]
    internal static class AutolatheContainsPatch
    {
        private static void Postfix(ReagentMixture __instance, Recipe recipe, ref bool __result)
        {
            if (!__result || !(__instance.Parent is SimpleFabricatorBase)) return;
            var need = AutolatheExtras.NeedsOf(__instance.Parent, recipe);
            if (need != null && !AutolatheExtras.Has(__instance.Parent, need)) __result = false;
        }
    }

    /// <summary>The job finishing takes the extras off the store.</summary>
    [HarmonyPatch(typeof(ReagentMixture), nameof(ReagentMixture.Subtract), typeof(Recipe), typeof(float))]
    internal static class AutolatheSubtractPatch
    {
        private static void Postfix(ReagentMixture __instance, Recipe recipe, float subtractMultiplier)
        {
            if (!(__instance.Parent is SimpleFabricatorBase)) return;
            var need = AutolatheExtras.NeedsOf(__instance.Parent, recipe);
            if (need == null) return;
            var store = AutolatheExtras.For(__instance.Parent);
            lock (store) foreach (var n in need) { store.TryGetValue(n.Key, out var have); store[n.Key] = Mathf.Max(0f, have - n.Value * subtractMultiplier); }
        }
    }

    /// <summary>
    /// Opening the machine ejects what it holds (the game drops its reagents as ingots, one stack per tick). Do the same for the side store:
    /// a stack of our ingot per tick into the export slot, after the game has had its turn, until the store is empty.
    /// </summary>
    [HarmonyPatch(typeof(SimpleFabricatorBase), "OnServerExportTick")]
    internal static class AutolatheEjectPatch
    {
        private static void Postfix(SimpleFabricatorBase __instance)
        {
            if (!(__instance is SimpleFabricatorBase) || !__instance.OnOff || !__instance.Powered || !__instance.IsStructureCompleted) return;
            if (!__instance.IsOpen || !__instance.IsNextExportReady || __instance.Activate != 0) return;
            var slot = __instance.ExportSlot;
            if (slot == null || slot.Occupant != null) return;
            AutolatheExtras.EjectOne(__instance, slot);
        }
    }

    /// <summary>
    /// The Recycler gives back half of what an item cost, but only in the game's own metals. The Aluminium Bus Bar also cost ingots of ours (see
    /// <see cref="AutolatheExtras.Needs"/>), so half of those go into the Recycler's side store as it takes the bar, and leave as ingots.
    /// The store is saved in the sidecar like the printers'.
    /// </summary>
    [HarmonyPatch(typeof(Recycler), "RecycleThing")]
    internal static class RecyclerExtrasBackPatch
    {
        private const float RecycleRatio = 0.5f; // the Recycler's own

        private static void Prefix(Recycler __instance, DynamicThing thing)
        {
            if (thing == null || thing.PrefabName == null || !AutolatheExtras.Needs.TryGetValue(thing.PrefabName, out var need)) return;
            if (thing is Stackable husk && husk.Quantity <= 0) return; // the game recycles a stack once more when it is empty, to destroy it
            var store = AutolatheExtras.For(__instance);
            lock (store) foreach (var n in need) { store.TryGetValue(n.Key, out var have); store[n.Key] = have + n.Value * RecycleRatio; }
        }
    }

    [HarmonyPatch(typeof(Recycler), "OnServerExportTick")]
    internal static class RecyclerExtrasEjectPatch
    {
        private static void Postfix(Recycler __instance)
        {
            if (!GameManager.RunSimulation || !__instance.OnOff || !__instance.Powered || !__instance.IsNextExportReady) return;
            var slot = __instance.ExportSlot;
            if (slot == null || slot.Occupant != null) return;
            AutolatheExtras.EjectOne(__instance, slot);
        }
    }

    /// <summary>The recipe list's tooltip lines (have / needed, one per metal): add ours, in the game's own colours.</summary>
    [HarmonyPatch(typeof(Assets.Scripts.UI.PrefabReference), "GetTooltipDescription")]
    internal static class AutolatheRecipeTooltipPatch
    {
        private static void Postfix(Assets.Scripts.UI.PrefabReference __instance, ref string __result)
        {
            var fabricator = Assets.Scripts.UI.InputPrefabs.Fabricator;
            var prefab = __instance.Prefab;
            if (fabricator == null || prefab == null || !AutolatheExtras.Needs.TryGetValue(prefab.PrefabName, out var need) || !(fabricator is Thing machine)) return;
            var store = AutolatheExtras.For(machine);
            var sb = new StringBuilder(__result ?? "");
            if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append('\n');
            lock (store)
                foreach (var n in need)
                {
                    store.TryGetValue(n.Key, out var have);
                    string name = RegolithText.NameOf(Animator.StringToHash(n.Key));
                    int open = name.IndexOf('('), close = name.LastIndexOf(')');
                    if (open >= 0 && close > open) name = name.Substring(open + 1, close - open - 1);
                    sb.Append(Loc.T("RegolithAutolatheNeed", "<color={0}>{1:0.#} g</color>/<color=yellow>{2:0.#} g</color> <color=#B566FF>{3}</color>\n", have + 1e-4f >= n.Value ? "yellow" : "red", have, n.Value, name));
                }
            __result = sb.ToString();
        }
    }

    /// <summary>Show the store under the machine's contents, and say what a recipe still lacks.</summary>
    [HarmonyPatch(typeof(FabricatorBase), nameof(FabricatorBase.GetPassiveTooltip))]
    internal static class AutolatheContentsTooltipPatch
    {
        private static void Postfix(FabricatorBase __instance, ref PassiveTooltip __result)
        {
            if (!(__instance is SimpleFabricatorBase)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            if (__result.Title == null || !__result.Title.Contains(Assets.Scripts.Localization.GetInterface("Contents"))) return; // the contents panel (Localization.GetInterface("Contents"))
            var store = AutolatheExtras.For(__instance);
            var sb = new StringBuilder();
            // The same line the game writes for its own metals: the name in the reagent purple, the amount in yellow, the unit after it.
            lock (store)
                foreach (var kv in store)
                {
                    if (kv.Value < 0.01f) continue;
                    string name = RegolithText.NameOf(Animator.StringToHash(kv.Key));
                    int open = name.IndexOf('('), close = name.LastIndexOf(')');
                    if (open >= 0 && close > open) name = name.Substring(open + 1, close - open - 1); // "Ingot (Aluminium)" -> "Aluminium"
                    sb.Append(Loc.T("RegolithAutolatheStored", "<color=#B566FF>{0}</color> <color=yellow>{1:0.#} g</color>\n", name, kv.Value));
                }
            if (sb.Length > 0)
            {
                string state = __result.State ?? "";
                if (state.Length > 0 && !state.EndsWith("\n")) state += "\n";
                __result.State = state + sb;
            }
        }
    }
}
