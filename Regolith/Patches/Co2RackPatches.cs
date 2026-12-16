using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// CO2 Rack: a passive wall frame of lithium hydroxide "curtain" (DESIGN-NOTES-UNUSED-SALTS.md). No power or pipes. Hold
    /// Lithium Hydroxide and use it on the rack to load it (up to 10). In a sealed room it takes carbon dioxide out of the air: 2 LiOH + CO2 -> Li2CO3 + H2O(g), giving off water vapour and
    /// heat, at a rate that follows the CO2 pressure and the charge left. Real hung curtains use about 85 % of the hydroxide, so per item: 1.775 mol CO2 taken, 1.311 Lithium Carbonate and
    /// 0.15 unused Lithium Hydroxide handed back as whole items, 1.775 mol steam and 89.5 kJ per mole of CO2 into the room.
    /// Rate: the real curtain takes about 7 g CO2 an hour per 100 g at 3 kPa; the game's players breathe out about 19 times what a person does, and the rack is scaled to match.
    /// Not modelled: the slower take-up in dry air and the 92 % capacity in a cold room. It does nothing outside a sealed room.
    /// Air Rack: the same rack also takes Sodium Peroxide, one reagent at a time (a rack holds
    /// one kind until it is used up). 2 Na2O2 + 2 CO2 -> 2 Na2CO3 + O2: per mole of CO2 taken 0.5 mol of oxygen is given to the room, 224.0 kJ of heat (formation enthalpies, NIST: -513.21 for
    /// Na2O2, -393.51 for CO2, -1130.7 for Na2CO3), and sodium carbonate and the peroxide left unreacted are handed back. No real absorption rate or
    /// utilisation for sodium peroxide was found, so the rate and the 85 % used are the lithium hydroxide rack's, unsourced. Not modelled: the moisture the real reaction may
    /// need (not confirmed), the coating of carbonate that limits it, and the real fire hazard of the peroxide (violent with water, ignites paper, wood and oils).
    /// </summary>
    internal static class Co2Racks
    {
        public const float ChargeCap = 10f;
        /// <summary>The rack's filled-pouch children (StructureArt.AddPouches): one is shown per item of charge, rounded up, from the bottom.</summary>
        public const string PouchPrefix = "RackPouch";
        public const float MolCo2PerItem = 1.7745f, CarbonatePerItem = 1.3112f, UnusedPerItem = 0.15f;
        public const float JoulesPerMol = 89500f;
        /// <summary>Sodium peroxide, per 100 g item: 1.2824 mol, 85 % used (as the lithium hydroxide curtain's): 1.0900 mol CO2, 1.1553 items of sodium carbonate (105.99 g/mol), 0.15 items left.</summary>
        public const float PeroxideMolPerItem = 100f / 77.978f, PeroxideUsed = 0.85f;
        public const float PeroxideCo2PerItem = PeroxideMolPerItem * PeroxideUsed, SodaPerItem = PeroxideCo2PerItem * 105.989f / 100f, PeroxideUnusedPerItem = 1f - PeroxideUsed;
        public const float OxygenPerCo2 = 0.5f, PeroxideJoulesPerMol = 224000f;
        public const int Lithium = 0, Peroxide = 1;
        public static float Co2PerItem(int kind) => kind == Peroxide ? PeroxideCo2PerItem : MolCo2PerItem;
        public static string ReagentPrefab(int kind) => kind == Peroxide ? ContentRegistry.SodiumPeroxideName : ContentRegistry.LithiumHydroxideName;
        public static string ReagentName(int kind) => Prefab.Find<Thing>(Animator.StringToHash(ReagentPrefab(kind)))?.DisplayName ?? ReagentPrefab(kind);
        /// <summary>Which reagent an item is for the rack: 0 lithium hydroxide, 1 sodium peroxide, -1 neither.</summary>
        public static int KindOf(Thing item) => item == null ? -1 : item.PrefabName == ContentRegistry.LithiumHydroxideName ? Lithium : item.PrefabName == ContentRegistry.SodiumPeroxideName ? Peroxide : -1;
        /// <summary>Moles of CO2 a second, per kPa of CO2, per item of charge: 7 g/h at 3 kPa (real) times 19 (the game's breathing).</summary>
        public static float MolPerSecondPerKPaItem = 7f / 44.01f / 3600f / 3f * 19f;

        public class State
        {
            [JsonProperty("kind")] public int Kind;              // the reagent in the rack: 0 lithium hydroxide (also every save made before the peroxide), 1 sodium peroxide
            [JsonProperty("soda")] public float Soda;            // sodium carbonate made (peroxide) and not yet a whole item
            [JsonProperty("peroxideUnused")] public float PeroxideUnused;   // unreacted peroxide not yet a whole item
            [JsonProperty("charge")] public float Charge;        // items of the reagent (see Kind) not yet used
            [JsonProperty("carbonate")] public float Carbonate;  // Lithium Carbonate made and not yet a whole item
            [JsonProperty("unused")] public float Unused;        // unused hydroxide not yet a whole item
            [JsonIgnore] public float LastKPa, LastRate;
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static bool Is(Thing t) => t != null && t.PrefabName == ContentRegistry.Co2RackName;
        /// <summary>A rack or an oxygen candle burner: both stand off a face on the same support rule and one to a face.</summary>
        public static bool IsMounted(Thing t) => Is(t) || OxygenCandles.Is(t);

        /// <summary>
        /// What holds a rack up: a frame (or foundation) filling the cell behind it, or a wall of that cell standing on the face between. The rack hangs
        /// on the inside edge of its own cell, facing in.
        /// </summary>
        public static Structure Support(Structure rack)
        {
            Vector3 at = rack.ThingTransformPosition, forward = rack.ThingTransform.forward;
            var behind = rack.GridController?.GetCell(at - forward * 1f);
            if (behind == null) return null;
            Structure found = null;
            foreach (var s in behind.AllStructures)
            {
                if (s == null || s == rack || IsMounted(s) || CladdingBackingPatch.IsCladding(s)) continue;
                bool holds = s is global::Objects.Structures.Frame
                    || (s is Wall && (s.ThingTransformPosition - at).sqrMagnitude < 0.01f && Mathf.Abs(Vector3.Dot(s.ThingTransform.forward, forward)) > 0.9f);
                if (!holds) continue;
                if (s.AllowMounting) return s;
                found = s;
            }
            return found;
        }

        public static State For(long id)
        {
            lock (States)
            {
                if (!States.TryGetValue(id, out var s)) States[id] = s = new State();
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot()
        {
            lock (States) return States.Where(kv => Thing.Find(kv.Key) is Structure && (kv.Value.Charge > 0f || kv.Value.Carbonate > 0f || kv.Value.Unused > 0f || kv.Value.Soda > 0f || kv.Value.PeroxideUnused > 0f)).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                if (saved != null) foreach (var kv in saved) States[kv.Key] = kv.Value;
            }
        }

        public static void Forget(long id) { lock (States) States.Remove(id); }

        /// <summary>Drop whole items beside the rack.</summary>
        public static void Give(Structure rack, string prefabName, int count)
        {
            if (count <= 0) return;
            var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(prefabName));
            if (prefab == null) return;
            var at = rack.ThingTransformPosition + rack.ThingTransform.forward * 0.4f;
            var made = Thing.Create<DynamicThing>(prefab, at, Quaternion.identity, 0L);
            if (made is Stackable stack) stack.SetQuantity(count);
        }

        /// <summary>Hand out the whole items waiting; with <paramref name="all"/> also the hydroxide still unused (the rack is being taken down).</summary>
        public static void Empty(Structure rack, State s, bool all)
        {
            int carbonate = Mathf.FloorToInt(s.Carbonate + 1e-4f);
            s.Carbonate = Mathf.Max(0f, s.Carbonate - carbonate);
            if (all) { if (s.Kind == Peroxide) s.PeroxideUnused += s.Charge; else s.Unused += s.Charge; s.Charge = 0f; }
            int unused = Mathf.FloorToInt(s.Unused + 1e-4f);
            s.Unused = Mathf.Max(0f, s.Unused - unused);
            Give(rack, ContentRegistry.LithiumCarbonateName, carbonate);
            Give(rack, ContentRegistry.LithiumHydroxideName, unused);
            int soda = Mathf.FloorToInt(s.Soda + 1e-4f);
            s.Soda = Mathf.Max(0f, s.Soda - soda);
            int peroxide = Mathf.FloorToInt(s.PeroxideUnused + 1e-4f);
            s.PeroxideUnused = Mathf.Max(0f, s.PeroxideUnused - peroxide);
            Give(rack, ContentRegistry.SodaAshName, soda);
            Give(rack, ContentRegistry.SodiumPeroxideName, peroxide);
        }
    }

    /// <summary>The rack's work, on the server about once a second. The room's air is changed through the game's queued atmosphere events, since this runs on the main thread.</summary>
    internal class Co2RackWork : MonoBehaviour
    {
        private Structure _rack;
        private float _next, _last;
        private List<GameObject> _pouches;

        private void ShowPouches(float charge)
        {
            if (_pouches == null) _pouches = transform.Cast<Transform>().Where(t => t.name.StartsWith(Co2Racks.PouchPrefix)).OrderBy(t => t.name, StringComparer.Ordinal).Select(t => t.gameObject).ToList();
            int full = Mathf.CeilToInt(charge - 1e-3f);
            for (int i = 0; i < _pouches.Count; i++) if (_pouches[i].activeSelf != i < full) _pouches[i].SetActive(i < full);
        }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            float dt = _last > 0f ? Mathf.Min(Time.time - _last, 3f) : 0f;
            _last = Time.time;
            if (!Assets.Scripts.GameManager.RunSimulation) return;
            if (_rack == null) _rack = GetComponent<Structure>();
            if (_rack == null || _rack.IsCursor || _rack.ReferenceId == 0L) return;
            if (_rack.IsBroken) { Co2Racks.Forget(_rack.ReferenceId); return; } // wrecked: what was in it is lost; the game has switched the pouches off
            if (!_rack.IsStructureCompleted) return;
            try
            {
                var s = Co2Racks.For(_rack.ReferenceId);
                s.LastRate = 0f;
                ShowPouches(s.Charge);
                // the air of the rack's own cell: its position is on the cell's face, which could read the cell behind
                var grid = new Assets.Scripts.GridSystem.WorldGrid(_rack.ThingTransformPosition + _rack.ThingTransform.forward);
                var air = AtmosphericsController.World?.SampleGlobalAtmosphere(grid);
                if (air == null) { s.LastKPa = 0f; return; }
                // in the open it works just the same (the chemistry does not depend on a sealed room): the planet's air is not drawn down,
                // and what comes off is let out at the rack, as the mod already does for solids reacting with the open air
                bool open = air.IsGlobalAtmosphere;
                float kelvin = air.Temperature.ToFloat(), litres = air.Volume.ToFloat();
                float co2 = air.GasMixture.CarbonDioxide.Quantity.ToFloat();
                s.LastKPa = litres > 0f ? co2 * 8.314f * kelvin / litres : 0f;
                if (s.Charge <= 1e-4f || dt <= 0f || !(co2 > 1e-4f)) return;
                float perItem = Co2Racks.Co2PerItem(s.Kind);
                float n = Mathf.Min(Co2Racks.MolPerSecondPerKPaItem * s.LastKPa * s.Charge * dt, co2 * 0.5f, s.Charge * perItem);
                if (n <= 1e-6f) return;

                var taken = new GasMixture(MoleQuantity.Zero);
                taken.CarbonDioxide.Add(new MoleQuantity(n), MoleEnergy.Zero);
                if (!open) global::Assets.Scripts.AtmosphericEventInstance.CreateRemove(air, taken);
                var given = new GasMixture(MoleQuantity.Zero);
                if (s.Kind == Co2Racks.Peroxide)
                {
                    float o2 = n * Co2Racks.OxygenPerCo2;
                    given.Oxygen.Add(new MoleQuantity(o2), MoleEnergy.Zero);
                    given.AddEnergy(new MoleEnergy(o2 * Gases.HeatPerMole("Oxygen") * kelvin + n * Co2Racks.PeroxideJoulesPerMol));
                }
                else
                {
                    given.Steam.Add(new MoleQuantity(n), MoleEnergy.Zero);
                    given.AddEnergy(new MoleEnergy(n * Gases.HeatPerMole("Steam") * kelvin + n * Co2Racks.JoulesPerMol));
                }
                if (open) global::Assets.Scripts.AtmosphericEventInstance.CloneGlobalAddGasMix(grid, given);
                else global::Assets.Scripts.AtmosphericEventInstance.CreateAdd(air, given);

                float items = Mathf.Min(s.Charge, n / perItem);
                s.Charge -= items;
                if (s.Kind == Co2Racks.Peroxide) { s.Soda += items * Co2Racks.SodaPerItem; s.PeroxideUnused += items * Co2Racks.PeroxideUnusedPerItem; }
                else { s.Carbonate += items * Co2Racks.CarbonatePerItem; s.Unused += items * Co2Racks.UnusedPerItem; }
                s.LastRate = n / dt;
                if (s.Charge <= 1e-3f) { s.Charge = 0f; Co2Racks.Empty(_rack, s, false); } // used up: hand the carbonate back
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] CO2 rack failed: " + e.Message); }
        }
    }

    /// <summary>Placing: the wall locker's support rule (something behind that accepts mounting), with the game's own words for a refusal.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CanConstruct))]
    internal static class Co2RackSupportPatch
    {
        private static void Postfix(Structure __instance, ref CanConstructInfo __result)
        {
            if (!__result.CanConstruct || !Co2Racks.IsMounted(__instance)) return;
            try
            {
                // one rack to a face of a cell, with the game's own words for a blocked place
                Vector3 at = __instance.ThingTransformPosition;
                var own = __instance.GridController?.GetCell(at + __instance.ThingTransform.forward * 1f);
                var other = own?.AllStructures.FirstOrDefault(s => s != null && s != __instance && Co2Racks.IsMounted(s) && (s.ThingTransformPosition - at).sqrMagnitude < 0.01f);
                if (other != null) { __result = CanConstructInfo.InvalidPlacement(Assets.Scripts.Localization2.GameStrings.PlacementBlockedByStructure.AsString(other.DisplayName)); return; }
                var support = Co2Racks.Support(__instance);
                if (support != null && support.AllowMounting) return;
                var why = new CanMountResult { result = support == null ? WallMountResult.InvalidMissingSupport : WallMountResult.InvalidNotMountable, support = support, offending = support };
                __result = CanConstructInfo.InvalidPlacement(why.ResultMessage());
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] CO2 rack placement check failed: " + e.Message); }
        }
    }

    /// <summary>Using Lithium Hydroxide or Sodium Peroxide on the rack loads it; the tool that takes the rack down first hands everything back.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
    internal static class Co2RackHandPatch
    {
        private static bool Prefix(Structure __instance, Attack attack, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!Co2Racks.Is(__instance) || !__instance.IsStructureCompleted) return true;
            try
            {
                var item = attack.SourceItem;
                if (item == null) return true;
                int kind = Co2Racks.KindOf(item);
                if (kind >= 0 && item is Stackable stack)
                {
                    var s = Co2Racks.For(__instance.ReferenceId);
                    bool other = s.Charge > 1e-3f && s.Kind != kind;   // a rack holds one reagent until it is used up
                    int room = other ? 0 : Mathf.FloorToInt(Co2Racks.ChargeCap - s.Charge + 1e-4f);
                    int take = Mathf.Min(room, stack.Quantity);
                    var message = new Thing.DelayedActionInstance { Duration = 0.5f, ActionMessage = other ? Loc.T("RegolithAirRackOther", "Holds {0}", Co2Racks.ReagentName(s.Kind), item.DisplayName)
                        : take > 0 ? Loc.T("RegolithAirRackLoad", "Load {0}", item.DisplayName) : Loc.T("RegolithCo2RackFull", "The rack is full") };
                    __result = message;
                    if (doAction && take > 0 && Assets.Scripts.GameManager.RunSimulation)
                    {
                        if (s.Charge <= 1e-3f) s.Kind = kind;
                        s.Charge += take;
                        if (take >= stack.Quantity) OnServer.Destroy(stack); else stack.SetQuantity(stack.Quantity - take);
                    }
                    return false;
                }
                var exit = __instance.BuildStates != null && __instance.BuildStates.Count > 0 ? __instance.BuildStates[0].Tool?.ToolExit : null;
                if (doAction && Assets.Scripts.GameManager.RunSimulation && exit != null && item.PrefabHash == exit.PrefabHash)
                {
                    Co2Racks.Empty(__instance, Co2Racks.For(__instance.ReferenceId), true);
                    Co2Racks.Forget(__instance.ReferenceId);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] CO2 rack use failed: " + e.Message); }
            return true;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class Co2RackTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!Co2Racks.Is(__instance) || (__instance is Structure rack && rack.IsBroken)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = Co2Racks.For(__instance.ReferenceId);
            string text = Loc.T("RegolithAirRackCharge", "{2}: {0:0.#} of {1:0}", s.Charge, Co2Racks.ChargeCap, Co2Racks.ReagentName(s.Kind));
            text += Loc.T("RegolithCo2RackRate", "\nCO2 here: {0:0.##} kPa. Taking {1:0.#} mol an hour.", s.LastKPa, s.LastRate * 3600f);
            if (s.Kind == Co2Racks.Peroxide && s.Charge > 0f) text += Loc.T("RegolithAirRackOxygen", "\nGiving {0:0.#} mol of oxygen an hour.", s.LastRate * Co2Racks.OxygenPerCo2 * 3600f);
            if (s.Charge <= 0f) text += Loc.T("RegolithAirRackEmpty", "\nLithium Hydroxide or Sodium Peroxide required");
            RegolithText.Append(ref __result, text);
        }
    }
}
