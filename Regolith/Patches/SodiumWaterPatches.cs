using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Sodium lying where there is liquid water (archive/DESIGN-NOTES-SODIUM-WATER.md). The reaction really combusts, so it can act as a fire source.
    /// Na + H2O -> NaOH + 1/2 H2, no catalyst. Per 100 g item (4.35 mol): takes 13.22 mol of water, leaves 4.35 mol of Sodium Hydroxide Solution and 2.175 mol of hydrogen, and gives off 705 kJ
    /// (source-checked: NaOH in 2 H2O, -447.4 kJ/mol). The heat goes in with a spark, the game's own way of lighting a room (as a road flare does), so whatever fuel and oxidiser are there
    /// burn, the reaction's hydrogen included. One item a second from a stack; with less water than an item needs, the sodium waits. Only loose items: not in a pack, locker or machine.
    /// </summary>
    internal static class SodiumWater
    {
        private const string Solution = "regolith:sodium_hydroxide_solution";
        private const double WaterPerItem = 13.22, SolutionPerItem = 4.35, HydrogenPerItem = 2.175, JoulesPerItem = 705000.0;

        private static readonly object Gate = new object();
        private static readonly Dictionary<long, Atmosphere> Requests = new Dictionary<long, Atmosphere>(); // loose sodium in air with enough water, and the air
        private static readonly List<long> Used = new List<long>();                                          // items to take one from (main thread)
        private static volatile int _requests;

        public static void Clear() { lock (Gate) { Requests.Clear(); Used.Clear(); _requests = 0; } }

        /// <summary>Main thread: this item lies in water (null: it no longer does).</summary>
        public static void Ask(long item, Atmosphere air)
        {
            lock (Gate)
            {
                if (air == null) Requests.Remove(item); else Requests[item] = air;
                _requests = Requests.Count;
            }
        }

        /// <summary>Main thread: use up the sodium that has reacted.</summary>
        public static void Tick()
        {
            List<long> used;
            lock (Gate)
            {
                if (Used.Count == 0) return;
                used = Used.ToList(); Used.Clear();
            }
            foreach (var id in used)
            {
                var item = Thing.Find<Stackable>(id);
                if (item == null) continue;
                if (item.Quantity <= 1) OnServer.Destroy(item); else item.SetQuantity(item.Quantity - 1);
            }
        }

        /// <summary>Atmosphere tick: one item for each stack waiting in this air.</summary>
        public static void React(Atmosphere a)
        {
            if (_requests == 0 || a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            List<long> here;
            lock (Gate) here = Requests.Where(kv => kv.Value == a).Select(kv => kv.Key).ToList();
            foreach (var id in here)
            {
                lock (a)
                {
                    if (a.GasMixture.Water.Quantity.ToDouble() < WaterPerItem || !GasCoreGas.Has(Solution)) return;
                    float kelvin = a.Temperature.ToFloat();
                    a.GasMixture.Water.Remove(new MoleQuantity(WaterPerItem));
                    GasCoreGas.Add(a, Solution, (float)SolutionPerItem, kelvin);
                    a.GasMixture.Hydrogen.Add(new MoleQuantity(HydrogenPerItem), new MoleEnergy(HydrogenPerItem * Gases.HeatPerMole("Hydrogen") * kelvin));
                }
                global::Assets.Scripts.AtmosphericEventInstance.CreateAddEnergy(a, new MoleEnergy(JoulesPerItem), spark: true);
                lock (Gate) { Requests.Remove(id); _requests = Requests.Count; Used.Add(id); } // asked again by the item a second later
                Plugin.Debug($"Sodium: one item reacted with water in atmosphere {a.ReferenceId}.");
            }
        }
    }

    /// <summary>On each Sodium item: once a second, is it lying loose where there is enough liquid water?</summary>
    internal class SodiumWaterWatch : MonoBehaviour
    {
        private Stackable _item;
        private float _next;
        private bool _asked;

        private void Update()
        {
            if (_next == 0f) { _next = Time.time + UnityEngine.Random.value * 1f; return; } // start at a random point, so they do not all run on one frame
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            if (!GameManager.RunSimulation) return;
            if (_item == null) _item = GetComponent<Stackable>();
            if (_item == null || _item.ReferenceId == 0L || _item.Quantity <= 0) return;
            try
            {
                var air = _item.ParentSlot?.Parent == null ? AtmosphericsController.World?.SampleGlobalAtmosphere(_item.WorldGrid) : null;
                bool wet = air != null && !air.IsGlobalAtmosphere && air.GasMixture.Water.Quantity.ToDouble() > 1e-3;
                if (wet) { SodiumWater.Ask(_item.ReferenceId, air); _asked = true; }
                else if (_asked) { SodiumWater.Ask(_item.ReferenceId, null); _asked = false; }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Sodium in water failed: " + e.Message); }
        }

        private void OnDestroy()
        {
            if (_asked && _item != null) SodiumWater.Ask(_item.ReferenceId, null);
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class SodiumWaterStatePatch
    {
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { SodiumWater.React(__instance); }
            catch (Exception e) { Plugin.Debug("Sodium tick failed: " + e.Message); }
        }
    }
}
