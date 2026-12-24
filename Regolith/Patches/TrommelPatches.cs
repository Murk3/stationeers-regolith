using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Trommel, placeholder body: a copy of the vanilla Sorter (chute in, two chute outs, power and data).
    /// A canister goes in and is emptied into running totals; sand leaves on Output (undersize), gravel and tailings
    /// on Output2 (oversize) together with the empty canister. Anything else goes straight to Output2.
    /// </summary>
    internal static class Trommel
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.TrommelName);

        // Per machine (by ReferenceId): leftover fractions of sand, gravel, tailings.
        private static readonly Dictionary<long, float[]> Totals = new Dictionary<long, float[]>();

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>Items waiting to leave the machine; it stops taking canisters above this so a blocked output backs the chute up.</summary>
        public const float BufferLimit = 100f;

        public static float Backlog(Thing t) { float sum = 0f; foreach (var v in For(t)) sum += v; return sum + IceSpecies.ItemsWaiting(IceSpecies.Trommel.For(t)); }

        public static float[] For(Thing t)
        {
            lock (Totals)   // the logic tick reads through here while the main thread adds machines
            {
                if (!Totals.TryGetValue(t.ReferenceId, out var a)) Totals[t.ReferenceId] = a = new float[Outputs.Length];
                return a;
            }
        }

        public static Dictionary<long, float[]> Snapshot()
        {
            var copy = new Dictionary<long, float[]>();
            lock (Totals) foreach (var kv in Totals) copy[kv.Key] = (float[])kv.Value.Clone();
            return copy;
        }

        public static void Restore(Dictionary<long, float[]> saved)
        {
            lock (Totals)
            {
                Totals.Clear();
                if (saved == null) return;
                foreach (var kv in saved)
                    if (kv.Value != null && kv.Value.Length > 0)
                    {
                        var padded = new float[Outputs.Length]; // older saves had three totals
                        System.Array.Copy(kv.Value, padded, System.Math.Min(kv.Value.Length, padded.Length));
                        Totals[kv.Key] = padded;
                    }
            }
        }

        public static readonly string[] Outputs =
        {
            ContentRegistry.SandName, ContentRegistry.GravelName, ContentRegistry.TailingsName, ContentRegistry.ClayName,
            ContentRegistry.GypsumName, ContentRegistry.AnhydriteName, ContentRegistry.EpsomiteName, ContentRegistry.HaliteName,
            ContentRegistry.PyriteName, ContentRegistry.TroiliteName, ContentRegistry.LimestoneName, ContentRegistry.PerchlorateName,
            ContentRegistry.AnorthiteName, ContentRegistry.IlmeniteName, "ItemCopperOre", "ItemLeadOre", "ItemNickelOre", "ItemSilverOre", "ItemGoldOre", "ItemCobaltOre", ContentRegistry.FluoriteName,
            ContentRegistry.AluniteName, "ItemCoalOre",
            ContentRegistry.ChalcopyriteName, ContentRegistry.BorniteName, ContentRegistry.MalachiteName, ContentRegistry.GalenaName, ContentRegistry.PentlanditeName, ContentRegistry.NiterName, ContentRegistry.AmmoniumSulphateName, ContentRegistry.AmmoniumChlorideName, ContentRegistry.ApatiteName, ContentRegistry.KieseriteName, ContentRegistry.JarositeName, ContentRegistry.MagnetiteName, ContentRegistry.OlivineName, ContentRegistry.AugiteName, ContentRegistry.LithiumCarbonateName, ContentRegistry.OrthopyroxeneName, ContentRegistry.SerpentineName, ContentRegistry.MagnesiteName, ContentRegistry.DolomiteName, ContentRegistry.SylviteName, ContentRegistry.LautariteName, ContentRegistry.SodiumBromideName, ContentRegistry.PyrrhotiteName, ContentRegistry.GreigiteName, ContentRegistry.MarcasiteName, ContentRegistry.SideriteName, ContentRegistry.AlbiteName, ContentRegistry.OrthoclaseName, ContentRegistry.BoraxName, ContentRegistry.NiningeriteName, ContentRegistry.BassaniteName, ContentRegistry.CalciumSulphideName, ContentRegistry.MethaneClathrateName, ContentRegistry.AmmoniaHydrateName, "ItemSiliconOre", Mining.Minerals.DirtyOre, ContentRegistry.SodiumSulphateName, ContentRegistry.GlaubersSaltName, ContentRegistry.BischofiteName, ContentRegistry.VanadiferousMagnetiteName, ContentRegistry.SphaleriteName, ContentRegistry.SpodumeneName,
        };
    }

    [HarmonyPatch(typeof(Sorter), "OnServerExportTick")]
    internal static class TrommelExportPatch
    {
        private static bool Prefix(Sorter __instance)
        {
            if (!Trommel.Is(__instance)) return true;
            if (!FullStacks.MayPutOut(__instance, __instance.OnOff, __instance.Powered)) return false;

            if (__instance.OnOff) TakeInput(__instance);
            if (__instance.IsNextExportReady) Emit(__instance, 0, __instance.ExportSlot, __instance.ExportConnection); // sand, undersize
            if (__instance.IsNextExport2Ready) EmitOversize(__instance);                                              // gravel, tailings
            if (!__instance.OnOff)
            {
                if (__instance.CanBeginExport2) OnServer.Interact(__instance.InteractExport2, 1); // the Sorter opens this door only while it is on
                if (__instance.IsNextExportReady && __instance.IsNextExport2Ready && __instance.ExportSlot.Occupant == null && __instance.ExportSlot2.Occupant == null) FullStacks.Finished(__instance);
            }
            if (__instance.CanBeginExport) OnServer.Interact(__instance.InteractExport, 1);
            return false; // Output2's own tick still runs and opens its door
        }

        private static void TakeInput(Sorter m)
        {
            var thing = m.ImportingThing;
            if (!m.CanCompleteImport || thing == null || !m.IsNextExport2Ready) return;
            bool soilBag = thing.PrefabHash == ContentRegistry.SoilBagHash && thing is Stackable;
            if ((thing is global::Objects.DirtCanister || soilBag) && Trommel.Backlog(m) >= Trommel.BufferLimit) return; // output backed up: wait

            if (soilBag)
            {
                // A bag of soil (what the Deep Miner delivers) is tipped into the drum and the empty bag is used up with it.
                float bagged = ((Stackable)thing).Quantity;
                Screen(m, bagged, "a bag of soil", StackRegions.Fractions(thing));
                OnServer.Destroy(thing);
                return;
            }

            if (thing is global::Objects.DirtCanister can)
            {
                float soil = can.CurrentCollectedDirt;
                if (soil > 0f)
                {
                    Screen(m, soil, can.PrefabName, CanisterContents.Fractions(can));
                    can.RemoveDirt(soil);
                }
            }
            // Empty canisters and anything else leave on the oversize side.
            OnServer.MoveToSlot(thing, m.ExportSlot2);
        }

        /// <summary>Screen soil into sand, gravel, the soil's own minerals, and tailings.</summary>
        private static void Screen(Sorter m, float soil, string from, Dictionary<string, float> regions = null)
        {
            FullStacks.Fed(m);
            var t = Trommel.For(m);
            // The soil's minerals (clay, gypsum, salts, ...) are screened out of what would otherwise be tailings. Soil from each region is
            // screened with that region's own composition, in proportion to how much of the canister came from there.
            if (regions == null || regions.Count == 0) regions = new Dictionary<string, float> { { Profiles.ProfileStore.Current.World + ":" + Profiles.ProfileStore.DefaultRegion, 1f } };
            // Ice first (DESIGN-NOTES-ICE-IN-GROUND.md): each region's ice share leaves as ice items, and only the rest of the soil is screened as before.
            var iceMoles = IceSpecies.Trommel.For(m);
            float remaining = 0f;
            foreach (var region in regions)
            {
                var layer = Profiles.ProfileStore.LayerForTag(region.Key);
                float part = soil * region.Value;
                float ice = IceSpecies.Fraction(layer?.Soil);
                // the soil's free silica comes off first, as sand and a very little silicon ore (Minerals.Silica)
                float silica = Minerals.SoilShare(Minerals.Silica, layer);
                t[0] += part * silica * (1f - Minerals.SilicaOreFromSoil);
                t[System.Array.IndexOf(Trommel.Outputs, "ItemSiliconOre")] += part * silica * Minerals.SilicaOreFromSoil;
                float rest = 1f - ice - silica;
                IceSpecies.Add(iceMoles, layer?.Soil, 1f, part);
                float pool = part * rest * Yields.TrommelTailings;
                if (ice > 0f)
                {
                    // Icy soil (minerals first, icy soil only): the minerals the profile lists come out in full, as far as the soil that is not ice
                    // allows; sand and gravel share what is left in their usual ratio. Without this, the fixed pool starved the minerals of an ice-rich soil.
                    float asked = 0f;
                    foreach (var kv in Minerals.Items)
                        if (System.Array.IndexOf(Trommel.Outputs, kv.Value) >= 0) asked += part * Minerals.SoilShare(kv.Key, layer);
                    pool = Mathf.Max(pool, Mathf.Min(asked, part * rest));
                }
                float grit = part * rest - pool; // sand and gravel
                float gritShare = Yields.TrommelSand + Yields.TrommelGravel;
                t[0] += gritShare > 0f ? grit * Yields.TrommelSand / gritShare : 0f;
                t[1] += gritShare > 0f ? grit * Yields.TrommelGravel / gritShare : 0f;
                remaining += pool;
            }
            foreach (var region in regions)
            {
                var layer = Profiles.ProfileStore.LayerForTag(region.Key);
                float part = soil * region.Value;
                foreach (var kv in Minerals.Items)
                {
                    int slot = System.Array.IndexOf(Trommel.Outputs, kv.Value);
                    if (slot < 0) continue;
                    float share = Mathf.Min(part * Minerals.SoilShare(kv.Key, layer), remaining);
                    t[slot] += share * Minerals.ItemsPer(kv.Value);
                    remaining -= share;
                }
            }
            t[2] += remaining;
            Plugin.Debug($"Trommel {m.ReferenceId}: screened {soil:0.##} soil from {from}; totals sand {t[0]:0.00} gravel {t[1]:0.00} tailings {t[2]:0.00}");
        }

        private static void EmitOversize(Sorter m)
        {
            if (m.ExportSlot2.Occupant != null) return;
            if (Emit(m, 1, m.ExportSlot2, m.ExportConnection2)) return;
            for (int i = 3; i < Trommel.Outputs.Length; i++)
                if (Emit(m, i, m.ExportSlot2, m.ExportConnection2)) return;
            if (IceSpecies.Emit(m, IceSpecies.Trommel.For(m), m.ExportConnection2.Transform, m.ExportSlot2)) return; // ice from icy soil, 50 mol an item
            Emit(m, 2, m.ExportSlot2, m.ExportConnection2);
        }

        /// <summary>One stack per export cycle once a running total has reached a whole item.</summary>
        private static bool Emit(Sorter m, int index, Slot slot, Connection connection)
        {
            var totals = Trommel.For(m);
            int whole = Mathf.FloorToInt(totals[index] + 1e-4f);
            if (whole < 1 || slot == null || slot.Occupant != null) return false;
            if (FullStacks.Holds(m, Trommel.Outputs[index], totals[index], Trommel.Backlog(m), Trommel.BufferLimit)) return false;

            var prefab = Prefab.Find<Ore>(Animator.StringToHash(Trommel.Outputs[index]));
            if (prefab == null)
            {
                Plugin.Log.LogError($"[Regolith] Trommel cannot find prefab {Trommel.Outputs[index]}.");
                return false;
            }
            int qty = Mathf.Min(whole, (int)prefab.MaxQuantity);
            var ore = Thing.Create<Ore>(prefab, connection.Transform);
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            Mining.Minerals.Fill(ore);
            OnServer.MoveToSlot(ore, slot);
            totals[index] -= qty;
            Plugin.Debug($"Trommel {m.ReferenceId}: output {qty} {Trommel.Outputs[index]}.");
            return true;
        }
    }
}
