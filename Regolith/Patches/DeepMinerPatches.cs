using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Murk.Regolith.Profiles;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// With the setting on, some of what the Deep Miner brings up is Stone or a filled Soil Can instead of Dirty Ore, so the
    /// output belt is a mixed stream that a Sorter can split: Dirty Ore to a Centrifuge, Stone to the Rock Crusher, Soil Cans to
    /// the Trommel. The miner's own cycle time, power and region profiles are unchanged; only what each cycle delivers differs.
    /// Applies to the electric and the combustion Deep Miner.
    /// </summary>
    [HarmonyPatch(typeof(DeepMiner), "SpawnOre")]
    internal static class DeepMinerSpawnPatch
    {
        private static bool Prefix(DeepMiner __instance)
        {
            if (!Settings.DeepMinerStoneSoil.Value || !GameManager.RunSimulation || __instance.ExportSlot == null) return true;

            float roll = Random.value;
            Plugin.Debug($"Deep Miner {__instance.ReferenceId}: cycle roll {roll:0.00} (stone below {DeepMinerTuning.StoneChance:0.00}, soil below {DeepMinerTuning.StoneChance + DeepMinerTuning.SoilChance:0.00}), {__instance.GetType().Name}.");
            if (roll < DeepMinerTuning.StoneChance) return !SpawnStone(__instance);
            if (roll < DeepMinerTuning.StoneChance + DeepMinerTuning.SoilChance) return !SpawnSoil(__instance);
            return true; // Dirty Ore, as vanilla
        }

        private static bool SpawnStone(DeepMiner miner)
        {
            var prefab = Prefab.Find<Ore>(ContentRegistry.StoneHash);
            if (prefab == null) { Plugin.Log.LogWarning($"[Regolith] Deep Miner: no Stone prefab (hash {ContentRegistry.StoneHash}); delivering Dirty Ore instead."); return false; }
            var ore = Thing.Create<Ore>(prefab, miner.ExportSlot.Location);
            ore.ParentSlot = null;
            ore.SetQuantity(Mathf.Clamp(Mathf.RoundToInt(DeepMinerTuning.StoneQuantity), 1, (int)prefab.MaxQuantity));
            Murk.Regolith.Mining.StackRegions.Set(ore, Murk.Regolith.Profiles.ProfileStore.TagAt(miner.ThingTransform.position)); // which region it was mined in
            OnServer.MoveToSlot(ore, miner.ExportSlot);
            Murk.Regolith.Content.ContentRegistry.ApplyWorldColour(); // no-op unless the world changed
            Plugin.Debug($"Deep Miner {miner.ReferenceId}: brought up {ore.Quantity} Stone.");
            return true;
        }

        private static bool SpawnSoil(DeepMiner miner)
        {
            // A bag of soil, not a Soil Can: a can is an iron item, and one made from nothing could be emptied and recycled for iron.
            // The bag is used up by the Trommel and recycles into nothing.
            var prefab = Prefab.Find<Ore>(ContentRegistry.SoilBagHash);
            if (prefab == null) { Plugin.Log.LogWarning($"[Regolith] Deep Miner: no Soil Bag prefab (hash {ContentRegistry.SoilBagHash}); delivering Dirty Ore instead."); return false; }
            var bag = Thing.Create<Ore>(prefab, miner.ExportSlot.Location);
            bag.ParentSlot = null;
            bag.SetQuantity(Mathf.Clamp(Mathf.RoundToInt(DeepMinerTuning.SoilAmount), 1, (int)prefab.MaxQuantity));
            Murk.Regolith.Mining.StackRegions.Set(bag, Murk.Regolith.Profiles.ProfileStore.TagAt(miner.ThingTransform.position));
            OnServer.MoveToSlot(bag, miner.ExportSlot);
            Plugin.Debug($"Deep Miner {miner.ReferenceId}: brought up a bag of {bag.Quantity} soil.");
            return true;
        }
    }

    /// <summary>Deep Miner mix, read from the "deepMiner" section of yields.json.</summary>
    internal static class DeepMinerTuning
    {
        /// <summary>Share of cycles that deliver Stone instead of Dirty Ore.</summary>
        public static float StoneChance = 0.4f;
        /// <summary>Share of cycles that deliver a filled Soil Can instead of Dirty Ore.</summary>
        public static float SoilChance = 0.1f;
        /// <summary>Stone items in one delivery.</summary>
        public static float StoneQuantity = 8f;
        /// <summary>Soil in one delivered can (a Soil Can holds 100).</summary>
        public static float SoilAmount = 100f;

        public static void Apply(System.Collections.Generic.Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "stoneChance": StoneChance = Mathf.Clamp01(kv.Value); break;
                    case "soilChance": SoilChance = Mathf.Clamp01(kv.Value); break;
                    case "stoneQuantity": StoneQuantity = Mathf.Max(1f, kv.Value); break;
                    case "soilAmount": SoilAmount = Mathf.Max(1f, kv.Value); break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown deepMiner setting '{kv.Key}' ignored."); break;
                }
            }
            if (StoneChance + SoilChance > 1f) SoilChance = Mathf.Max(0f, 1f - StoneChance);
        }
    }
}
