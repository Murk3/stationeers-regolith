using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Objects.Items;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Oxygen Candle Burner: a reusable burner for chemical oxygen candles, printed in the autolathe, no power or data, standing on a face as the Air Rack hangs on one (the same
    /// support rule: a frame in the cell behind it, or a wall or grating on the face). Sodium chlorate (up to 10) and iron (the candle's fuel) are loaded by using them on it; its one igniter
    /// button lights it. Once lit it burns by itself until the chlorate is gone (or the iron is: it burns 10 chlorate to each iron) and cannot be stopped (no source describes a way to stop a lit candle).
    /// Real candle: about 80-86 % sodium chlorate, 3.5-10 % iron powder as the fuel that keeps it going, 4 % barium peroxide to take up chlorine, glass-fibre binder;
    /// the bulk is stable at room temperature and the iron is what makes it sustain itself (plain chlorate needs 300-500 C kept up).
    /// Per 100 g item of chlorate burned, with its 0.1 item (10 g) of iron: 2 NaClO3 -> 2 NaCl + 3 O2 gives 1.4093 mol of oxygen and 0.549 item of salt (the kiln
    /// recipe's own figures); 3 Fe + 2 O2 -> Fe3O4 takes 0.1191 mol of that oxygen back and leaves 0.1381 item of Magnetite (which iron oxide forms is not in the sources: magnetite chosen);
    /// net 1.2902 mol of oxygen. Mass: 110 g in, 54.9 g of salt + 41.28 g of oxygen + 13.81 g of magnetite out. Heat: -42.96 kJ for the chlorate (-45.35 kJ per mol from the formation enthalpies,
    /// confirmed against sources) and -66.75 kJ for the iron (Fe3O4 -1118.4 kJ per mol, NIST value recalled from memory, not checked against a source): 109.7 kJ an item, 1.1 MJ for a full 10-and-1 charge, matching the
    /// sourced 0.8-1.1 MJ per kg. Rate: the real 53 L of oxygen a minute (0.0394 mol a second), unscaled, so a full charge burns about 5.5 minutes.
    /// The flame counts as a spark for the room's air while it burns (the game's own furnace igniter adds energy with a spark flag), so a room with flammable gas in it goes up. Not modelled: the barium
    /// peroxide chlorine trap, oil contamination and its explosion, and the case's heat to the touch (about 200 C measured).
    /// </summary>
    internal static class OxygenCandles
    {
        public const float ChlorateCap = 10f, IronCap = 1f, IronPerChlorate = 0.1f;
        /// <summary>Chlorate burned a second: 0.0394 mol of net oxygen a second over 1.2902 mol an item.</summary>
        public const float ChlorateBurnedPerSecond = 0.0394f / 1.2902f;
        public const float NetOxygenPerChlorate = 1.4093f - IronPerChlorate * (100f / 55.845f) * (2f / 3f);   // 1.2902 mol
        public const float JoulesPerChlorate = 42960f + IronPerChlorate * (100f / 55.845f) * (1118400f / 3f);  // 109.7 kJ
        public const float HalitePerChlorate = 0.549f, MagnetitePerIron = 1.3809f;   // items (100 g each)
        public const string IronName = "ItemIronIngot";

        public class State
        {
            [JsonProperty("chlorate")] public float Chlorate;       // items not yet burned
            [JsonProperty("iron")] public float Iron;               // items not yet burned
            [JsonProperty("lit")] public bool Lit;
            [JsonProperty("halite")] public float Halite;           // made and not yet a whole item
            [JsonProperty("magnetite")] public float Magnetite;
            [JsonIgnore] public float LastRate;
            [JsonIgnore] public bool Outside;
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static bool Is(Thing t) => t != null && t.PrefabName == ContentRegistry.OxygenCandleName;

        public static State For(long id) { lock (States) { if (!States.TryGetValue(id, out var s)) States[id] = s = new State(); return s; } }

        public static Dictionary<long, State> Snapshot()
        {
            lock (States) return States.Where(kv => Thing.Find(kv.Key) is Structure && (kv.Value.Chlorate > 0f || kv.Value.Iron > 0f || kv.Value.Lit || kv.Value.Halite > 0f || kv.Value.Magnetite > 0f)).ToDictionary(kv => kv.Key, kv => kv.Value);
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

        /// <summary>Drop whole items above the burner (its forward is the way it stands off its face).</summary>
        private static void Give(Structure burner, string prefabName, float count)
        {
            if (count <= 0.005f) return;
            var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(prefabName));
            if (prefab == null) return;
            var at = burner.ThingTransformPosition + burner.ThingTransform.forward * 0.95f;
            var made = Thing.Create<DynamicThing>(prefab, at, Quaternion.identity, 0L);
            if (made is Stackable stack) stack.SetQuantity(Mathf.Max(1, Mathf.RoundToInt(count)));
            else if (made is Consumable ingot) ingot.SetQuantity(Mathf.Min(count, ingot.MaxQuantity));   // an ingot is one item whose quantity can be part of an ingot
        }

        /// <summary>Hand out the whole items waiting: the salt and magnetite, and, taken down or burnt out early, the chlorate and iron not burned.</summary>
        public static void Empty(Structure burner, State s, bool all)
        {
            int halite = Mathf.FloorToInt(s.Halite + 1e-4f); s.Halite = Mathf.Max(0f, s.Halite - halite);
            int magnetite = Mathf.FloorToInt(s.Magnetite + 1e-4f); s.Magnetite = Mathf.Max(0f, s.Magnetite - magnetite);
            Give(burner, ContentRegistry.HaliteName, halite);
            Give(burner, ContentRegistry.MagnetiteName, magnetite);
            if (all)
            {
                int chlorate = Mathf.FloorToInt(s.Chlorate + 1e-4f); s.Chlorate = Mathf.Max(0f, s.Chlorate - chlorate);
                float iron = s.Iron; s.Iron = 0f;   // the iron comes back as an ingot with what is left of it in it
                Give(burner, ContentRegistry.SodiumChlorateName, chlorate);
                Give(burner, IronName, iron);
            }
        }

        /// <summary>The chlorate the iron in the burner can carry: ten to each item.</summary>
        public static float Burnable(State s) => Mathf.Min(s.Chlorate, s.Iron / IronPerChlorate);
    }

    /// <summary>The burner's work, on the server about once a second: burn, give the room its oxygen and heat (as a spark), hand out the residue.</summary>
    internal class OxygenCandleWork : MonoBehaviour
    {
        private Structure _burner;
        private float _next, _last;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            float dt = _last > 0f ? Mathf.Min(Time.time - _last, 3f) : 0f;
            _last = Time.time;
            if (!Assets.Scripts.GameManager.RunSimulation) return;
            if (_burner == null) _burner = GetComponent<Structure>();
            if (_burner == null || _burner.IsCursor || _burner.ReferenceId == 0L) return;
            if (_burner.IsBroken) { OxygenCandles.Forget(_burner.ReferenceId); return; }   // wrecked: what was in it is lost
            if (!_burner.IsStructureCompleted) return;
            try
            {
                var s = OxygenCandles.For(_burner.ReferenceId);
                s.LastRate = 0f;
                if (!s.Lit || dt <= 0f) return;
                float burn = Mathf.Min(OxygenCandles.Burnable(s), OxygenCandles.ChlorateBurnedPerSecond * dt);
                if (burn <= 1e-6f) { Finish(s); return; }
                var air = AtmosphericsController.World?.SampleGlobalAtmosphere(new Assets.Scripts.GridSystem.WorldGrid(_burner.ThingTransformPosition + _burner.ThingTransform.forward));
                s.Outside = air == null || air.IsGlobalAtmosphere;   // in the open the oxygen and heat are lost in the planet's air; the candle burns just the same
                if (!s.Outside)
                {
                    float oxygen = burn * OxygenCandles.NetOxygenPerChlorate, kelvin = air.Temperature.ToFloat();
                    var given = new GasMixture(MoleQuantity.Zero);
                    given.Oxygen.Add(new MoleQuantity(oxygen), MoleEnergy.Zero);
                    given.AddEnergy(new MoleEnergy(oxygen * Gases.HeatPerMole("Oxygen") * kelvin));
                    global::Assets.Scripts.AtmosphericEventInstance.CreateAdd(air, given);
                    // the heat of the burning, with the spark flag the game's own igniters use: a flammable room goes up
                    global::Assets.Scripts.AtmosphericEventInstance.CreateAddEnergy(air, new MoleEnergy(burn * OxygenCandles.JoulesPerChlorate), true);
                }
                s.Chlorate -= burn;
                s.Iron -= burn * OxygenCandles.IronPerChlorate;
                s.Halite += burn * OxygenCandles.HalitePerChlorate;
                s.Magnetite += burn * OxygenCandles.IronPerChlorate * OxygenCandles.MagnetitePerIron;
                s.LastRate = burn / dt;
                if (OxygenCandles.Burnable(s) <= 1e-4f) Finish(s);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Oxygen candle failed: " + e.Message); }
        }

        /// <summary>Burnt out (the chlorate or the iron is gone): it goes out, and what it made is handed out.</summary>
        private void Finish(OxygenCandles.State s)
        {
            s.Lit = false;
            if (s.Chlorate < 1e-3f) s.Chlorate = 0f;
            if (s.Iron < 1e-3f) s.Iron = 0f;
            OxygenCandles.Empty(_burner, s, false);
        }
    }

    /// <summary>The igniter button: lights the charge. Nothing to burn, or already lit, does nothing.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.InteractWith), new[] { typeof(Interactable), typeof(Interaction), typeof(bool) })]
    internal static class OxygenCandleIgniterPatch
    {
        private static bool Prefix(Thing __instance, Interactable interactable, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!OxygenCandles.Is(__instance) || interactable == null || interactable.Action != InteractableType.Activate) return true;
            try
            {
                var s = OxygenCandles.For(__instance.ReferenceId);
                bool can = !s.Lit && OxygenCandles.Burnable(s) > 1e-4f;
                __result = new Thing.DelayedActionInstance
                {
                    Duration = 0f,   // an instant press, not a timed action
                    ActionMessage = s.Lit ? Loc.T("RegolithCandleLit", "It is burning") : s.Chlorate <= 1e-4f ? Loc.T("RegolithCandleNothing", "Nothing to burn") : s.Iron <= 1e-4f ? Loc.T("RegolithCandleNoIron", "Iron Ingots required (1 per 10 chlorate)") : Loc.T("RegolithCandleLight", "Light the candle"),
                };
                if (!can) __result.IsDisabled = true;
                if (doAction && can && Assets.Scripts.GameManager.RunSimulation) { s.Lit = true; Plugin.Log.LogInfo($"[Regolith] Oxygen candle {__instance.ReferenceId} lit: chlorate {s.Chlorate:0.#}, iron {s.Iron:0.#}."); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Oxygen candle igniter failed: " + e.Message); }
            return false;
        }
    }

    /// <summary>Using sodium chlorate or iron on the burner loads it (not while it burns); the tool that takes it down first hands everything back.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
    internal static class OxygenCandleHandPatch
    {
        private static bool Prefix(Structure __instance, Attack attack, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!OxygenCandles.Is(__instance) || !__instance.IsStructureCompleted) return true;
            try
            {
                var item = attack.SourceItem;
                if (item == null) return true;
                bool chlorate = item.PrefabName == ContentRegistry.SodiumChlorateName, iron = item.PrefabName == OxygenCandles.IronName;
                if (iron && item is Consumable ingot)
                {
                    // An ingot is one item and cannot be split: take what the burner has room for off its quantity (all of it when it fits).
                    var s = OxygenCandles.For(__instance.ReferenceId);
                    float room = s.Lit ? 0f : Mathf.Max(0f, OxygenCandles.IronCap - s.Iron), take = Mathf.Min(room, ingot.Quantity);
                    bool can = take > 0.005f;
                    __result = new Thing.DelayedActionInstance
                    {
                        Duration = 0.5f,
                        ActionMessage = s.Lit ? Loc.T("RegolithCandleLit", "It is burning") : can ? Loc.T("RegolithAirRackLoad", "Load {0}", item.DisplayName) : Loc.T("RegolithCandleFull", "It is full of {0}", item.DisplayName)
                    };
                    if (doAction && can && Assets.Scripts.GameManager.RunSimulation)
                    {
                        s.Iron += take;
                        Plugin.Log.LogInfo($"[Regolith] Oxygen candle {__instance.ReferenceId} loaded {take:0.###} of {item.PrefabName}: chlorate {s.Chlorate:0.#}, iron {s.Iron:0.###}.");
                        if (take >= ingot.Quantity - 0.001f) OnServer.Destroy(ingot); else ingot.SetQuantity(ingot.Quantity - take);
                    }
                    return false;
                }
                if (chlorate && item is Stackable stack)
                {
                    var s = OxygenCandles.For(__instance.ReferenceId);
                    int room = s.Lit ? 0 : Mathf.FloorToInt(OxygenCandles.ChlorateCap - s.Chlorate + 1e-4f);
                    int take = Mathf.Min(room, stack.Quantity);
                    __result = new Thing.DelayedActionInstance
                    {
                        Duration = 0.5f,
                        ActionMessage = s.Lit ? Loc.T("RegolithCandleLit", "It is burning") : take > 0 ? Loc.T("RegolithAirRackLoad", "Load {0}", item.DisplayName) : Loc.T("RegolithCandleFull", "It is full of {0}", item.DisplayName)
                    };
                    if (doAction && take > 0 && Assets.Scripts.GameManager.RunSimulation)
                    {
                        s.Chlorate += take;
                        Plugin.Log.LogInfo($"[Regolith] Oxygen candle {__instance.ReferenceId} loaded {take} of {item.PrefabName}: chlorate {s.Chlorate:0.#}, iron {s.Iron:0.###}.");
                        if (take >= stack.Quantity) OnServer.Destroy(stack); else stack.SetQuantity(stack.Quantity - take);
                    }
                    return false;
                }
                var exit = __instance.BuildStates != null && __instance.BuildStates.Count > 0 ? __instance.BuildStates[0].Tool?.ToolExit : null;
                if (doAction && Assets.Scripts.GameManager.RunSimulation && exit != null && item.PrefabHash == exit.PrefabHash)
                {
                    OxygenCandles.Empty(__instance, OxygenCandles.For(__instance.ReferenceId), true);
                    OxygenCandles.Forget(__instance.ReferenceId);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Oxygen candle use failed: " + e.Message); }
            return true;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class OxygenCandleTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!OxygenCandles.Is(__instance) || (__instance is Structure burner && burner.IsBroken)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = OxygenCandles.For(__instance.ReferenceId);
            string text = Loc.T("RegolithCandleContents", "Sodium chlorate {0:0.#} of {1:0}, iron {2:0.#} of {3:0}", s.Chlorate, OxygenCandles.ChlorateCap, s.Iron, OxygenCandles.IronCap);
            if (s.Lit) text += s.Outside ? Loc.T("RegolithCandleBurningOutside", "\nBurning in the open: oxygen and heat lost") : Loc.T("RegolithCandleBurning", "\nBurning: giving {0:0.#} mol of oxygen an hour.", s.LastRate * OxygenCandles.NetOxygenPerChlorate * 3600f);
            else if (s.Chlorate > 0f && s.Iron <= 0f) text += "\n" + Loc.T("RegolithCandleNoIron", "Iron Ingots required (1 per 10 chlorate)");
            else if (s.Chlorate <= 0f) text += Loc.T("RegolithCandleLoadHint", "\nSodium Chlorate and Iron Ingots required");
            RegolithText.Append(ref __result, text);
        }
    }

    /// <summary>The burner is built on the beacon's class, which lists every beacon for the tablet and logic: the burner is not one.</summary>
    [HarmonyPatch(typeof(Assets.Scripts.Objects.Electrical.FixedBeacon), nameof(Assets.Scripts.Objects.Electrical.FixedBeacon.OnRegistered))]
    internal static class OxygenCandleNotATrackablePatch
    {
        private static void Postfix(Assets.Scripts.Objects.Electrical.FixedBeacon __instance)
        {
            if (OxygenCandles.Is(__instance)) Assets.Scripts.Objects.ITrackable.Trackables.Remove(__instance);
        }
    }
}
