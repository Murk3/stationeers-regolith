using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Logic "Open" on a Regolith machine empties it: write 1 and everything it holds that can leave as an item (a stuck charge,
    /// stored ingredients, products waiting for a blocked export) is sent out of the machine's outlet, a stack a second, into a
    /// chute if one is there or onto the ground. The machine reads Open = 1 while it is emptying and goes back to 0 by itself
    /// when it is empty, so a program can write 1 and wait for 0. A partial stack of half an item or more leaves as one item; less than half is dropped.
    /// Liquids, gases, carbon fuel and the Precast Plant's water and sulphur stay in the machine.
    /// </summary>
    internal static class RegolithPurge
    {
        private static readonly Dictionary<long, Thing> Active = new Dictionary<long, Thing>();
        private static float _next;

        public static bool IsOpen(Thing t) { lock (Active) return Active.ContainsKey(t.ReferenceId); }

        public static void Request(Thing t)
        {
            lock (Active) Active[t.ReferenceId] = t;
            Plugin.Debug($"{t.PrefabName} {t.ReferenceId}: Open written, emptying the machine.");
        }

        public static void Cancel(Thing t) { lock (Active) Active.Remove(t.ReferenceId); }

        /// <summary>Main thread, once a second: send one stack out of each open machine.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;

            List<Thing> open;
            lock (Active) open = Active.Values.ToList();
            foreach (var machine in open)
            {
                if (machine == null || machine.ThingTransform == null) { lock (Active) Active.Remove(machine?.ReferenceId ?? 0); continue; }
                bool more;
                try { more = Drain(machine); }
                catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Emptying {machine.PrefabName} failed: {e.Message}"); more = false; }
                if (!more)
                {
                    lock (Active) Active.Remove(machine.ReferenceId);
                    Plugin.Debug($"{machine.PrefabName} {machine.ReferenceId}: empty, Open back to 0.");
                }
            }
        }

        /// <summary>Sends up to one stack out. True while the machine still has something to send.</summary>
        private static bool Drain(Thing m)
        {
            if (LeadAcid.Is(m)) return LeadAcid.DrainStep(m); // the lead-acid bank pumps its acid back out of its liquid port
            if (Kiln.Is(m))
            {
                var s = Kiln.For(m);
                lock (s)
                {
                    // Carbon fuel goes back out as the item it came in as (coal if that is not known).
                    if (s.Fuel >= 0.5f)
                    {
                        int fuelHash = s.FuelItem != 0 ? s.FuelItem : Animator.StringToHash("ItemCoalOre");
                        s.Pending.TryGetValue(fuelHash, out var waitingFuel);
                        s.Pending[fuelHash] = waitingFuel + Mathf.Round(s.Fuel);
                    }
                    s.Fuel = 0f;
                    return DrainHashes(m, s.Pending) || DrainHashes(m, s.Charges);
                }
            }
            if (LeachTank.Is(m)) { var s = LeachTank.For(m); lock (s) return DrainHashes(m, s.Pending) || DrainHashes(m, s.Charges); }
            if (BeltFilter.Is(m)) { var s = BeltFilter.For(m); lock (s) return DrainHashes(m, s.Pending) || DrainHashes(m, s.Charges); }
            if (PaddleDryer.Is(m)) { var s = PaddleDryer.For(m); lock (s) return DrainHashes(m, s.Pending) || DrainHashes(m, s.Charges); }
            if (Crystalliser.Is(m)) { var s = Crystalliser.For(m); lock (s) return DrainHashes(m, s.Pending); }
            if (PrecipitationTank.Is(m)) { var s = PrecipitationTank.For(m); lock (s) return DrainHashes(m, s.Pending); }
            if (Silo.Is(m))
            {
                var s = Silo.For(m);
                lock (s)
                {
                    if (s.Material == 0 || s.Items < 0.5f) { s.Items = 0f; s.Material = 0; s.Regions = null; return false; }
                    var held = new Dictionary<int, float> { { s.Material, s.Items } };
                    bool sent = DrainHashes(m, held, Silo.Blend(s));   // soil bags leave with the mix the silo holds
                    s.Items = held.TryGetValue(s.Material, out var left) ? left : 0f;
                    if (s.Items < 0.5f) { s.Items = 0f; s.Material = 0; s.Regions = null; }
                    s.Request = 0f;
                    return sent;
                }
            }
            if (RockCrusher.Is(m)) return DrainArray(m, RockCrusher.For(m), RockCrusher.Outputs) || RockCrusher.DrainAdditive(m, Send);
            if (Trommel.Is(m)) return DrainArray(m, Trommel.For(m), Trommel.Outputs);
            if (PrecastPlant.Is(m))
            {
                var s = PrecastPlant.For(m);
                lock (s)
                {
                    if (s.JobLeft > 0f) return (m.OnOff && m.Powered) || DrainNames(m, s.Pending); // let a running batch finish first; a stopped one gives up only what is already made
                    if (DrainNames(m, s.Pending)) return true;
                    if (s.Mould != null) { PrecastPlant.AddPending(s, s.Mould, 1f); s.Mould = null; return true; }
                    // Ingredients that are items (not the water and sulphur held in moles).
                    var items = s.Ingredients.Where(i => !i.Key.StartsWith("@")).ToDictionary(i => i.Key, i => i.Value);
                    bool sent = DrainNames(m, items);
                    foreach (var kv in items) s.Ingredients[kv.Key] = kv.Value;
                    return sent;
                }
            }
            return false;
        }

        private static bool DrainHashes(Thing m, Dictionary<int, float> held, Dictionary<string, float> regions = null)
        {
            foreach (var key in held.Keys.ToList())
            {
                float have = held[key];
                if (have < 0.999f) continue; // a part item stays in the machine: rounding it up would make matter out of nothing
                if (have < 1f) held[key] = have = 1f; // parts that add up to one must not stick just short of it
                var prefab = Prefab.Find<DynamicThing>(key);
                if (prefab == null) { held.Remove(key); continue; }
                held[key] = have - Send(m, prefab, have, regions);
                return true;
            }
            return false;
        }

        private static bool DrainNames(Thing m, Dictionary<string, float> held)
        {
            foreach (var key in held.Keys.ToList())
            {
                float have = held[key];
                if (have < 0.999f) continue;
                if (have < 1f) held[key] = have = 1f;
                var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(key));
                if (prefab == null) { held.Remove(key); continue; }
                held[key] = have - Send(m, prefab, have);
                return true;
            }
            return false;
        }

        private static bool DrainArray(Thing m, float[] totals, string[] names)
        {
            for (int i = 0; i < names.Length && i < totals.Length; i++)
            {
                if (totals[i] < 0.999f) continue;
                if (totals[i] < 1f) totals[i] = 1f;
                var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(names[i]));
                if (prefab == null) { totals[i] = 0f; continue; }
                totals[i] -= Send(m, prefab, totals[i]);
                return true;
            }
            return false;
        }

        /// <summary>One stack out of the machine's outlet; returns how many items left (0 when a chute is busy).</summary>
        private static int Send(Thing m, DynamicThing prefab, float have) => Send(m, prefab, have, null);

        private static int Send(Thing m, DynamicThing prefab, float have, Dictionary<string, float> regions)
        {
            return RegolithExport.Send(m, prefab, have, regions); // the machine's export port where it has one, the outlet point otherwise
        }
    }

    /// <summary>
    /// Opening the machine by hand (the lever on a kiln) empties it too, as opening a vanilla furnace does: everything inside
    /// comes out, whether finished product, unreacted charge or fuel. Same as writing Open = 1 by logic.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(Thing), nameof(Thing.OnInteractableUpdated))]
    internal static class RegolithManualOpenPatch
    {
        private static void Postfix(Thing __instance, Interactable interactable)
        {
            if (!GameManager.RunSimulation || interactable == null || interactable.Action != InteractableType.Open || interactable.State != 1) return;
            if (!RegolithLogic.Emptiable(__instance) || RegolithPurge.IsOpen(__instance)) return;
            RegolithPurge.Request(__instance);
        }
    }
}
