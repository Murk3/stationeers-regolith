using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;
using TerrainSystem;
using Trading;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Native sulphur as veins in the terrain, controlled per world by the world profile (not by GasCore). The vein is defined in GameData/mineables.xml (id
    /// <see cref="VeinId"/>, the closed Ice vein type for its look). The game picks veins for a 32-metre cluster from the world's list of Minables entries; this adds
    /// ours to that list for the current world, as the profile says: "nativeSulphurVeins": { "density": 0.15, "regions": [ ... ] }. Density is the vein count scale the
    /// vanilla entries use (the default surface ores are 0.6, rich deposits 1.5 to 2.5; a cluster gets 12 x density veins). With regions, only those regions get it.
    /// Mining a node of the vein drops Native Sulphur instead of ice. Only clusters not yet generated are affected, so an existing save gains the veins as new ground is explored.
    /// </summary>
    internal static class NativeSulphurVeins
    {
        public const string VeinId = "RegolithNativeSulphur", ClathrateVeinId = "RegolithMethaneClathrate";
        private static string _doneFor;

        /// <summary>Each vein we add: its id, the profile setting that places it, and the item a node of it drops.</summary>
        public static readonly (string Id, string Name, System.Func<VeinConfig> Config, string Item)[] Kinds =
        {
            (VeinId, "Native sulphur", () => ProfileStore.Current?.NativeSulphurVeins, ContentRegistry.NativeSulphurName),
            (ClathrateVeinId, "Methane clathrate", () => ProfileStore.Current?.MethaneClathrateVeins, ContentRegistry.MethaneClathrateName),
        };

        /// <summary>Adds (or refreshes) our Minables entries in the current world's list, from the current profile. Safe to call every time a cluster is generated.</summary>
        public static void EnsureInjected()
        {
            string world = WorldManager.CurrentWorldId;
            if (_doneFor == world) return;
            try
            {
                var data = WorldSetting.Current?.Data;
                if (data == null || data.MinablesData == null) return;
                _doneFor = world;
                foreach (var kind in Kinds) Inject(data, world, kind.Id, kind.Name, kind.Config());
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Our veins not added: " + e.Message);
            }
        }

        private static void Inject(WorldSettingData data, string world, string veinId, string label, VeinConfig cfg)
        {
            try
            {
                data.MinablesData.RemoveAll(m => m.VeinData.Any(v => v != null && v.Id == veinId));
                if (cfg == null || cfg.Density <= 0f)
                {
                    Plugin.Log.LogInfo($"[Regolith] {label} veins: none configured for world '{world}' (profile '{ProfileStore.Current?.World}').");
                    return;
                }
                if (!DataCollection.TryGet<VeinGenerationData>(veinId, out var vein) || vein == null)
                {
                    Plugin.Log.LogError($"[Regolith] {label} veins: vein '{veinId}' is not registered (GameData/mineables.xml not loaded?); none added.");
                    return;
                }
                var regions = cfg.Regions ?? new List<string>();
                if (regions.Count == 0) regions = new List<string> { null };
                foreach (var region in regions)
                {
                    var entry = new MinablesGenerationData { OreDensity = cfg.Density };
                    entry.VeinData.Add(vein);
                    if (region != null)
                    {
                        var condition = new RegionCondition { Id = region };
                        condition.Initialise();
                        entry.Conditions.Add(condition);
                    }
                    entry.CalculateTotalWeight();
                    data.MinablesData.Add(entry);
                }
                Plugin.Log.LogInfo($"[Regolith] {label} veins added to world '{world}': density {cfg.Density}, {(cfg.Regions == null || cfg.Regions.Count == 0 ? "everywhere" : "regions " + string.Join(", ", cfg.Regions))}.");
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] {label} veins not added: " + e.Message);
            }
        }
    }

    /// <summary>Before a cluster's veins are chosen, make sure the current world's list holds ours.</summary>
    [HarmonyPatch(typeof(VeinCluster), nameof(VeinCluster.Generate))]
    internal static class NativeSulphurVeinInjectPatch
    {
        private static void Prefix() => NativeSulphurVeins.EnsureInjected();
    }

    /// <summary>A node of our vein drops Native Sulphur, not the ice its template type would.</summary>
    [HarmonyPatch(typeof(Vein), nameof(Vein.TryMineServer))]
    internal static class NativeSulphurVeinDropPatch
    {
        private static void Postfix(Vein __instance, bool __result, ref Ore createdOre, Vector3 dropPosition)
        {
            if (!__result || createdOre == null || __instance.Data == null) return;
            string item = null;
            foreach (var kind in NativeSulphurVeins.Kinds) if (kind.Id == __instance.Data.Id) { item = kind.Item; break; }
            if (item == null) return;
            try
            {
                int quantity = Mathf.Max(1, createdOre.Quantity);
                OnServer.Destroy(createdOre);
                var sulphur = Thing.Create<Ore>(Animator.StringToHash(item), dropPosition, Random.rotation, 0L);
                if (sulphur == null) { Plugin.Log.LogWarning($"[Regolith] Vein drop: the {item} prefab was not found."); return; }
                sulphur.SetQuantity(Mathf.Clamp(quantity, 1, sulphur.MaxQuantity));
                createdOre = sulphur;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Native sulphur vein drop failed: " + e.Message); }
        }
    }

    /// <summary>
    /// Native Sulphur melts as the game's ice does: in air hotter than its melting point it turns, one item at a time, into liquid sulphur (3.119 mol each), which GasCore refreezes
    /// as ordinary Sulphur Ice when it cools. A one-way change. It is a component on the item because a plain ore item has no atmosphere tick; the logic mirrors PureIce.HandleIceMelting
    /// (the room or world air at the item, or a furnace's chamber when it sits in a furnace; nothing in a pack or a pipe).
    /// </summary>
    internal class NativeSulphurMelt : MonoBehaviour
    {
        /// <summary>Melting point of our sulphur species (388.4 K) plus one, as GasCore sets its own ice.</summary>
        public const float MeltKelvin = 389.4f;
        private Stackable _item;
        private float _next;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1.5f + Random.value;
            if (!Assets.Scripts.GameManager.RunSimulation) return;
            if (_item == null) _item = GetComponent<Stackable>();
            if (_item == null || _item.ReferenceId == 0L || _item.Quantity <= 0) return;
            try
            {
                Atmosphere atmosphere = null;
                var parent = _item.ParentSlot?.Parent;
                if (parent == null) atmosphere = AtmosphericsController.World?.SampleGlobalAtmosphere(_item.WorldGrid);
                else if (parent is FurnaceBase furnace) atmosphere = furnace.InternalAtmosphere;
                if (atmosphere == null || atmosphere.Temperature.ToFloat() <= MeltKelvin) return;
                GasCoreGas.QueueAdd(atmosphere, "regolith:liquid_sulphur", RockCrusher.MolSulphurPerItem, MeltKelvin, _item.WorldGrid);
                if (_item.Quantity <= 1) OnServer.Destroy(_item); else _item.SetQuantity(_item.Quantity - 1);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Native Sulphur melt failed: " + e.Message); }
        }
    }
}
