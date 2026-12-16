using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// What heat and fire do to the mod's loose items (fire, plus ammonium nitrate that explodes).
    /// A. Only real fuels burn: every other item of ours loses the ignition temperatures it inherited from the game's ore (ContentRegistry).
    /// B. An item with a reaction in the kiln that needs only heat does it where it lies, once the air is hot enough: one item a second, the kiln's gases, solids and heat (an endothermic one
    ///    draws the heat from the air first, never cooling it below the reaction's temperature). Limits on the recipe (temperature window, pressure, gases, equilibrium) apply as in a kiln.
    /// C. A fuel with oxygen about it, at its ignition temperature, burns to its real products, with a spark that lights whatever else is there. The kiln's own roasting figures are used
    ///    where it has them; otherwise the figures below (formation enthalpies from memory; water vapour at the game's figure). Black ash, a mixture, still burns the game's way.
    /// Ammonium nitrate: a pile of 10 items or more detonates in air at 570 K or hotter, or when any other explosion reaches it. A pile is the loose stacks linked by gaps of 1 m or less, and
    /// each stack of it makes its own blast. Radius against the game's 4 m dynamite, taken as a 200 g stick, with the nitrate at 0.4 of TNT: about 2.2 m for one item, 4.7 m for 1 kg and
    /// 8 m for a full 5 kg stack. Smaller piles melt (SaltMelt, Patches/CalciumNitratePatches.cs), and the melt decomposes (MoltenNitrate, below).
    /// Loose items only: nothing happens to what is in a pack, a locker or a machine.
    /// </summary>
    internal static class ItemHeat
    {
        public const int DetonationStack = 10;
        public const float DetonationKelvin = 570f;
        public const float PoolMetres = 1f;                 // stacks this close count together
        private const float GameIgnitionKelvin = 573.15f;   // the game's own ores light at this; used for fuels with no kiln recipe of their own

        public class Burn
        {
            public float IgnitionKelvin, Oxygen, Joules;
            public Dictionary<string, float> Gases = new Dictionary<string, float>();
            public Dictionary<string, float> Solids = new Dictionary<string, float>();
        }

        private static Burn Own(float oxygen, float joules, Dictionary<string, float> gases, Dictionary<string, float> solids) =>
            new Burn { IgnitionKelvin = GameIgnitionKelvin, Oxygen = oxygen, Joules = joules, Gases = gases ?? new Dictionary<string, float>(), Solids = solids ?? new Dictionary<string, float>() };

        private static Dictionary<string, Burn> _own;
        private static Dictionary<string, Burn> OwnBurns => _own ?? (_own = new Dictionary<string, Burn>
        {
            // per 100 g item
            { ContentRegistry.MagnesiumIngotName, Own(2.0572f, 2475200f, null, new Dictionary<string, float> { { ContentRegistry.MagnesiaName, 1.6583f } }) },        // Mg + 1/2 O2 -> MgO
            { ContentRegistry.TitaniumSpongeName, Own(2.0891f, 1972100f, null, new Dictionary<string, float> { { ContentRegistry.RutileName, 1.6685f } }) },         // Ti + O2 -> TiO2
            { ContentRegistry.SpongeIronName, Own(1.3430f, 737900f, null, new Dictionary<string, float> { { "ItemIronOre", 1.4297f } }) },                           // 4 Fe + 3 O2 -> 2 Fe2O3
            { ContentRegistry.NiningeriteName, Own(2.6610f, 979900f, new Dictionary<string, float> { { "regolith:sulphur_dioxide", 1.7740f } }, new Dictionary<string, float> { { ContentRegistry.MagnesiaName, 0.7150f } }) },   // MgS + 3/2 O2 -> MgO + SO2
            { ContentRegistry.CalciumSulphideName, Own(2.0792f, 622800f, new Dictionary<string, float> { { "regolith:sulphur_dioxide", 1.3862f } }, new Dictionary<string, float> { { ContentRegistry.QuicklimeName, 0.7774f } }) }, // CaS + 3/2 O2 -> CaO + SO2
            { ContentRegistry.UreaName, Own(2.4975f, 1025600f, new Dictionary<string, float> { { "CarbonDioxide", 1.6650f }, { "Steam", 3.3300f }, { "Nitrogen", 1.6650f } }, null) }, // CO(NH2)2 + 3/2 O2 -> CO2 + 2 H2O + N2
        });

        /// <summary>The items that burn to real products (C). Black ash keeps the game's burning and is not here.</summary>
        private static HashSet<string> _fuels;
        private static HashSet<string> Fuels => _fuels ?? (_fuels = new HashSet<string>
        {
            ContentRegistry.SodiumName, ContentRegistry.MagnesiumIngotName, ContentRegistry.TitaniumSpongeName, ContentRegistry.SpongeIronName, ContentRegistry.NativeSulphurName,
            ContentRegistry.PyriteName, ContentRegistry.PyrrhotiteName, ContentRegistry.TroiliteName, ContentRegistry.GreigiteName, ContentRegistry.MarcasiteName,
            ContentRegistry.ChalcopyriteName, ContentRegistry.BorniteName, ContentRegistry.GalenaName, ContentRegistry.PentlanditeName, ContentRegistry.NiningeriteName,
            ContentRegistry.CalciumSulphideName, ContentRegistry.UreaName,
        });

        // These have behaviour of their own when warmed, so the heat-only reactions are not run for them.
        private static bool MeltsInstead(string prefab) =>
            prefab == ContentRegistry.CalciumNitrateName || prefab == ContentRegistry.CalciumChlorideName || prefab == ContentRegistry.NativeSulphurName || prefab == ContentRegistry.AmmoniumNitrateName
            || SaltMelt.ForItem(prefab) != null;   // a salt of the molten salts table melts instead of reacting

        public static Burn BurnOf(string prefab, int hash)
        {
            if (!Fuels.Contains(prefab)) return null;
            if (OwnBurns.TryGetValue(prefab, out var own)) return own;
            // the kiln's roasting or burning of it: oxygen and the solid alone
            var r = KilnRecipes.ForInput(hash).LastOrDefault(x => x.GasIn.Count == 1 && x.GasIn.ContainsKey("Oxygen") && x.With.Count == 0 && x.FuelPerItem <= 0f && x.Catalyst.Count == 0);
            return r == null ? null : new Burn { IgnitionKelvin = r.MinKelvin, Oxygen = r.GasIn["Oxygen"], Joules = -r.Enthalpy, Gases = r.GasOut, Solids = r.SolidOut };
        }

        private static bool HeatOnly(KilnRecipe r) => r.GasIn.Count == 0 && r.With.Count == 0 && r.FuelPerItem <= 0f && r.Catalyst.Count == 0 && !r.GasOnly;

        public static bool HasAnything(string prefab, int hash) =>
            prefab == ContentRegistry.AmmoniumNitrateName || Fuels.Contains(prefab) || (!MeltsInstead(prefab) && KilnRecipes.ForInput(hash).Any(HeatOnly));

        /// <summary>The heat-only reaction this air allows, hottest first, as a kiln picks.</summary>
        public static KilnRecipe HeatRecipe(string prefab, int hash, Atmosphere air, float kelvin)
        {
            if (MeltsInstead(prefab)) return null;
            float kPa = air.PressureGassesAndLiquids.ToFloat();
            foreach (var r in KilnRecipes.ForInput(hash))
            {
                if (!HeatOnly(r) || kelvin < r.MinKelvin || kelvin > r.MaxKelvin || kPa < r.MinKPa || kPa > r.MaxKPa) continue;
                if (r.GasMax.Any(l => Gases.Moles(air, l.Key) > l.Value) || r.GasMin.Any(n => Gases.Moles(air, n.Key) < n.Value)) continue;
                if (r.Atmosphere != null && KilnAtmosphereTickPatch.Protected(air, r.Atmosphere) != r.Atmosphere.Holds) continue;
                if (r.Eq != null && Gases.PartialKPa(air, r.Eq.Gas, kelvin) >= r.EquilibriumKPa(kelvin)) continue;
                return r;
            }
            return null;
        }

        // ---- requests from items (main thread), carried out on the atmosphere thread ----

        public class Request { public Atmosphere Air; public string Prefab; public int Hash; public Vector3 At; }

        public class Saved
        {
            [JsonProperty("drawn")] public Dictionary<long, double> Drawn = new Dictionary<long, double>();     // heat drawn so far toward an item's reaction
            [JsonProperty("carry")] public Dictionary<string, double> Carry = new Dictionary<string, double>(); // parts of product items not yet whole
        }

        private static readonly object Gate = new object();
        private static Saved _saved = new Saved();
        private static readonly Dictionary<long, Request> Requests = new Dictionary<long, Request>();
        private static readonly List<(long Item, Vector3 At, Dictionary<string, float> Solids)> Done = new List<(long, Vector3, Dictionary<string, float>)>();
        private static volatile int _requests;

        public static Saved Snapshot() { lock (Gate) return _saved.Drawn.Count + _saved.Carry.Count == 0 ? null : new Saved { Drawn = new Dictionary<long, double>(_saved.Drawn), Carry = new Dictionary<string, double>(_saved.Carry) }; }

        public static void Restore(Saved saved)
        {
            lock (Gate)
            {
                _saved = saved ?? new Saved();
                if (_saved.Drawn == null) _saved.Drawn = new Dictionary<long, double>();
                if (_saved.Carry == null) _saved.Carry = new Dictionary<string, double>();
                Requests.Clear(); Done.Clear(); _requests = 0;
                Blasts.Clear(); Spent.Clear();
            }
        }

        public static void Ask(long item, Request r)
        {
            lock (Gate)
            {
                if (r == null) Requests.Remove(item); else Requests[item] = r;
                _requests = Requests.Count;
            }
        }

        /// <summary>Main thread: use up the items that reacted and set down what they left.</summary>
        public static void Tick()
        {
            Explode();
            List<(long Item, Vector3 At, Dictionary<string, float> Solids)> done;
            lock (Gate)
            {
                if (Done.Count == 0) return;
                done = Done.ToList(); Done.Clear();
            }
            foreach (var (id, at, solids) in done)
            {
                var item = Thing.Find<Stackable>(id);
                if (item != null) { if (item.Quantity <= 1) OnServer.Destroy(item); else item.SetQuantity(item.Quantity - 1); }
                Give(at, solids);
            }
        }

        private static void Give(Vector3 at, Dictionary<string, float> solids)
        {
            if (solids == null) return;
            foreach (var kv in solids)
            {
                string key = kv.Key + "@" + Mathf.RoundToInt(at.x / 4f) + "," + Mathf.RoundToInt(at.y / 4f) + "," + Mathf.RoundToInt(at.z / 4f);
                int whole;
                lock (Gate)
                {
                    _saved.Carry.TryGetValue(key, out var carried);
                    carried += kv.Value;
                    whole = (int)Math.Floor(carried + 1e-6);
                    if (carried - whole > 1e-6) _saved.Carry[key] = carried - whole; else _saved.Carry.Remove(key);
                }
                if (whole < 1) continue;
                int hash = Animator.StringToHash(kv.Key);
                whole -= GroundStacks.TopUp(hash, at, whole);
                if (whole < 1) continue;
                var made = Thing.Create<Stackable>(Prefab.Find<Stackable>(hash), at + Vector3.up * 0.15f, UnityEngine.Random.rotation, 0L);
                if (made == null) { Plugin.Log.LogWarning($"[Regolith] {kv.Key} formed at {at} but no item could be made ({whole} lost)."); continue; }
                made.SetQuantity(whole);
                GroundStacks.Remember(made, hash, at);
            }
        }

        /// <summary>Atmosphere tick: one item of each stack waiting in this air.</summary>
        public static void React(Atmosphere a)
        {
            if (_requests == 0 || a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            List<KeyValuePair<long, Request>> here;
            lock (Gate) here = Requests.Where(kv => ReferenceEquals(kv.Value.Air, a)).ToList();
            foreach (var kv in here)
            {
                var q = kv.Value;
                lock (a)
                {
                    float kelvin = a.Temperature.ToFloat();
                    var burn = BurnOf(q.Prefab, q.Hash);
                    if (burn != null && kelvin >= burn.IgnitionKelvin && Gases.Moles(a, "Oxygen") >= burn.Oxygen)
                    {
                        Gases.Remove(a, "Oxygen", burn.Oxygen);
                        foreach (var g in burn.Gases) Gases.Add(a, g.Key, g.Value, kelvin);
                        global::Assets.Scripts.AtmosphericEventInstance.CreateAddEnergy(a, new MoleEnergy(burn.Joules), spark: true);
                        Finish(kv.Key, q, burn.Solids);
                        continue;
                    }
                    var r = HeatRecipe(q.Prefab, q.Hash, a, kelvin);
                    if (r == null) continue;
                    if (r.Enthalpy > 0f)
                    {
                        double drawn;
                        lock (Gate) _saved.Drawn.TryGetValue(kv.Key, out drawn);
                        double take = Math.Min(a.GasMixture.HeatCapacity.ToDouble() * (kelvin - r.MinKelvin), r.Enthalpy - drawn);
                        if (take > 0) { a.GasMixture.RemoveEnergy(new MoleEnergy(take)); drawn += take; }
                        if (drawn < r.Enthalpy - 1.0) { lock (Gate) _saved.Drawn[kv.Key] = drawn; continue; }
                    }
                    else a.GasMixture.AddEnergy(new MoleEnergy(-r.Enthalpy));
                    float now = a.Temperature.ToFloat();
                    foreach (var g in r.GasOut) Gases.Add(a, g.Key, g.Value, now);
                    Finish(kv.Key, q, r.SolidOut);
                }
            }
        }

        private static void Finish(long item, Request q, Dictionary<string, float> solids)
        {
            lock (Gate)
            {
                _saved.Drawn.Remove(item);
                Requests.Remove(item); _requests = Requests.Count;   // asked again by the item a second later
                Done.Add((item, q.At, solids));
            }
        }

        // ---- outdoors, in the shared planet air: it is too big to change, so gases are only added to it ----

        public static void ReactOutdoors(Stackable item, Atmosphere air, float kelvin)
        {
            var burn = BurnOf(item.PrefabName, item.PrefabHash);
            Dictionary<string, float> gases, solids;
            if (burn != null && kelvin >= burn.IgnitionKelvin && Gases.Moles(air, "Oxygen") >= burn.Oxygen) { gases = burn.Gases; solids = burn.Solids; }
            else
            {
                var r = HeatRecipe(item.PrefabName, item.PrefabHash, air, kelvin);
                if (r == null) return;
                gases = r.GasOut; solids = r.SolidOut;
            }
            var at = item.ThingTransformPosition;
            foreach (var g in gases) Release(air, g.Key, g.Value, kelvin, item.WorldGrid);
            if (item.Quantity <= 1) OnServer.Destroy(item); else item.SetQuantity(item.Quantity - 1);
            Give(at, solids);
        }

        /// <summary>Queue a gas into the air from the main thread.</summary>
        public static void Release(Atmosphere air, string name, float moles, float kelvin, WorldGrid grid)
        {
            if (air == null || moles <= 0f) return;
            if (name.Contains(":")) { GasCoreGas.QueueAdd(air, name, moles, kelvin, grid); return; }
            if (!Enum.TryParse(name, out Chemistry.GasType type)) { Plugin.Log.LogWarning($"[Regolith] Unknown gas '{name}' not released."); return; }
            var mix = new GasMixture(MoleQuantity.Zero);
            var q = new MoleQuantity(moles);
            switch (name)
            {
                case "Oxygen": mix.Oxygen.Add(q, MoleEnergy.Zero); break;
                case "Nitrogen": mix.Nitrogen.Add(q, MoleEnergy.Zero); break;
                case "CarbonDioxide": mix.CarbonDioxide.Add(q, MoleEnergy.Zero); break;
                case "Steam": mix.Steam.Add(q, MoleEnergy.Zero); break;
                case "Water": mix.Water.Add(q, MoleEnergy.Zero); break;
                case "NitrousOxide": mix.NitrousOxide.Add(q, MoleEnergy.Zero); break;
                case "Methane": mix.Methane.Add(q, MoleEnergy.Zero); break;
                case "Hydrogen": mix.Hydrogen.Add(q, MoleEnergy.Zero); break;
                case "HydrochloricAcid": mix.HydrochloricAcid.Add(q, MoleEnergy.Zero); break;
                case "Pollutant": mix.Pollutant.Add(q, MoleEnergy.Zero); break;
                default: Plugin.Log.LogWarning($"[Regolith] Gas '{name}' cannot be released from an item."); return;
            }
            mix.AddEnergy(new MoleEnergy(moles * Mole.SpecificHeat(type).ToDouble() * kelvin));
            if (air.IsGlobalAtmosphere) global::Assets.Scripts.AtmosphericEventInstance.CloneGlobalAddGasMix(grid, mix);
            else global::Assets.Scripts.AtmosphericEventInstance.CreateAdd(air, mix);
        }

        // ---- the ammonium nitrate heap ----

        public static float BlastRadius(int items) => 4f * Mathf.Pow(items * 0.1f * 0.4f / 0.25f, 1f / 3f);

        // Everything below is on the main thread (item watchers, the game's explosions, Tick).
        internal static readonly HashSet<Stackable> Nitrate = new HashSet<Stackable>();      // every ammonium nitrate stack in the world
        private static readonly HashSet<Stackable> Spent = new HashSet<Stackable>();         // set off, not yet blown up
        private static readonly List<(Stackable Heap, Vector3 At, int Items, WorldGrid Grid, Atmosphere Air, float Kelvin)> Blasts =
            new List<(Stackable, Vector3, int, WorldGrid, Atmosphere, float)>();

        private static bool Loose(Stackable s) => s != null && s.ReferenceId != 0L && s.Quantity > 0 && !s.BeingDestroyed && s.ParentSlot?.Parent == null && !Spent.Contains(s);

        /// <summary>This stack and every loose one linked to it by gaps of 1 m or less.</summary>
        public static List<Stackable> Pile(Stackable first)
        {
            var pile = new List<Stackable> { first };
            for (int i = 0; i < pile.Count; i++)
            {
                var at = pile[i].ThingTransformPosition;
                foreach (var other in Nitrate)
                    if (Loose(other) && !pile.Contains(other) && (other.ThingTransformPosition - at).sqrMagnitude <= PoolMetres * PoolMetres) pile.Add(other);
            }
            return pile;
        }

        public static bool EnoughToDetonate(List<Stackable> pile) => pile.Sum(s => s.Quantity) >= DetonationStack;

        public static bool IsSpent(Stackable s) => Spent.Contains(s);

        /// <summary>Set off every stack of a pile: each makes its own blast, sized to itself, on the next frame.</summary>
        public static void SetOff(List<Stackable> pile)
        {
            foreach (var s in pile)
            {
                if (!Spent.Add(s)) continue;
                var air = AtmosphericsController.World?.SampleGlobalAtmosphere(s.WorldGrid);
                Blasts.Add((s, s.ThingTransformPosition, s.Quantity, s.WorldGrid, air, air == null ? 0f : air.Temperature.ToFloat()));
            }
        }

        /// <summary>Another explosion, of any kind: it sets off each pile of 10 or more that has a stack inside its radius.</summary>
        public static void Shock(Vector3 at, float radius)
        {
            if (Nitrate.Count == 0) return;
            foreach (var s in Nitrate.ToList())
            {
                if (!Loose(s) || (s.ThingTransformPosition - at).sqrMagnitude > radius * radius) continue;
                var pile = Pile(s);
                if (EnoughToDetonate(pile)) SetOff(pile);
            }
        }

        private static void Explode()
        {
            if (Blasts.Count == 0) return;
            var now = Blasts.ToList(); Blasts.Clear();   // a pile these set off goes on the next frame
            foreach (var b in now)
                if (b.Heap != null && !b.Heap.BeingDestroyed) OnServer.Destroy(b.Heap);
            Spent.RemoveWhere(s => s == null || s.BeingDestroyed);
            foreach (var b in now)
            {
                float radius = BlastRadius(b.Items);
                Plugin.Log.LogInfo($"[Regolith] Ammonium nitrate: {b.Items} items detonated at {b.At}, radius {radius:0.0} m.");
                global::Explosion.Explode(1000f, b.At, radius, float.MaxValue, mineTerrain: true);   // the game's dynamite force; digs terrain (and Stone drops, Patches/ExplosionPatches.cs)
                // the decomposition's own gases and heat (kiln.json, decompose-ammonium-nitrate)
                float hot = Mathf.Max(b.Kelvin, 1500f);
                Release(b.Air, "Nitrogen", 1.2494f * b.Items, hot, b.Grid);
                Release(b.Air, "Oxygen", 0.6247f * b.Items, hot, b.Grid);
                Release(b.Air, "Steam", 2.4988f * b.Items, hot, b.Grid);
            }
        }
    }

    [HarmonyPatch(typeof(global::Explosion), nameof(global::Explosion.Explode))]
    internal static class NitrateShockPatch
    {
        // before the game's damage, so a stack that dynamite would destroy still counts
        private static void Prefix(Vector3 pos, float radius)
        {
            if (!GameManager.RunSimulation) return;
            try { ItemHeat.Shock(pos, radius); }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Ammonium nitrate shock failed: " + e.Message); }
        }
    }

    /// <summary>On each of the mod's items that heat can do something to: once a second, look at the air it lies in.</summary>
    internal class ItemHeatWatch : MonoBehaviour
    {
        private Stackable _item;
        private float _next;
        private bool _asked, _looked;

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
                if (!_looked)
                {
                    _looked = true;
                    if (!ItemHeat.HasAnything(_item.PrefabName, _item.PrefabHash)) { enabled = false; return; }
                }
                var air = _item.ParentSlot?.Parent == null ? AtmosphericsController.World?.SampleGlobalAtmosphere(_item.WorldGrid) : null;
                float kelvin = air == null ? 0f : air.Temperature.ToFloat();
                if (air == null || kelvin < 140f) { Drop(); return; }
                if (_item.PrefabName == ContentRegistry.AmmoniumNitrateName)
                {
                    if (kelvin < ItemHeat.DetonationKelvin || ItemHeat.IsSpent(_item)) return;
                    var pile = ItemHeat.Pile(_item);
                    if (ItemHeat.EnoughToDetonate(pile)) ItemHeat.SetOff(pile);
                    return;
                }
                if (air.IsGlobalAtmosphere) { Drop(); ItemHeat.ReactOutdoors(_item, air, kelvin); return; }
                var burn = ItemHeat.BurnOf(_item.PrefabName, _item.PrefabHash);
                bool due = (burn != null && kelvin >= burn.IgnitionKelvin) || ItemHeat.HeatRecipe(_item.PrefabName, _item.PrefabHash, air, kelvin) != null;
                if (!due) { Drop(); return; }
                ItemHeat.Ask(_item.ReferenceId, new ItemHeat.Request { Air = air, Prefab = _item.PrefabName, Hash = _item.PrefabHash, At = _item.ThingTransformPosition });
                _asked = true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Item heat failed: " + e.Message); }
        }

        private void Drop()
        {
            if (!_asked) return;
            ItemHeat.Ask(_item.ReferenceId, null);
            _asked = false;
        }

        // kept for the pooling and shock of ammonium nitrate, which need to find the stacks near one another
        private void OnEnable()
        {
            var s = GetComponent<Stackable>();
            if (s != null && s.PrefabName == ContentRegistry.AmmoniumNitrateName) ItemHeat.Nitrate.Add(s);
        }

        private void OnDisable()
        {
            var s = GetComponent<Stackable>();
            if (s != null) ItemHeat.Nitrate.Remove(s);
        }

        private void OnDestroy()
        {
            if (_asked && _item != null) ItemHeat.Ask(_item.ReferenceId, null);
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class ItemHeatStatePatch
    {
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { ItemHeat.React(__instance); MoltenSulphur.Burn(__instance); }
            catch (Exception e) { Plugin.Debug("Item heat tick failed: " + e.Message); }
        }
    }

    /// <summary>
    /// Molten sulphur burns as the solid does: S(l) + O2 -> SO2 from 520 K, the item's ignition temperature, sparking whatever else is there. No catalyst. As fast as a
    /// burning stack of the item, 3.119 mol (100 g) a second in each room, pipe or tank, less where the oxygen is short. Heat: 296.8 kJ per mole from the solid plus 1.7 of melting.
    /// </summary>
    internal static class MoltenSulphur
    {
        private const string Melt = "regolith:liquid_sulphur";
        private const float IgnitionKelvin = 520f, MolesPerSecond = 3.119f;
        private const double JoulesPerMole = 298500.0;

        public static void Burn(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            lock (a)
            {
                if (a.TotalMolesLiquids.ToDouble() <= 1e-9 || a.Temperature.ToFloat() < IgnitionKelvin) return;
                float n = Mathf.Min(GasCoreGas.Moles(a, Melt), Gases.Moles(a, "Oxygen"), MolesPerSecond * AtmosphericsManager.Instance.TickSpeedSeconds);
                if (!(n > 1e-4f)) return;
                float kelvin = a.Temperature.ToFloat();
                n = GasCoreGas.Remove(a, Melt, n);
                if (!(n > 0f)) return;
                Gases.Remove(a, "Oxygen", n);
                Gases.Add(a, "regolith:sulphur_dioxide", n, kelvin);
                global::Assets.Scripts.AtmosphericEventInstance.CreateAddEnergy(a, new MoleEnergy(n * JoulesPerMole), spark: true);
            }
        }
    }

    /// <summary>
    /// Molten ammonium nitrate decomposes wherever it is, pipes, tanks and canisters included: slowly from 480 K to nitrous oxide and water, and all at once from 570 K to nitrogen,
    /// oxygen and water. In a closed vessel that is the game's own overpressure, which bursts it as a burning fuel tank bursts. Per mole: 49.4 and 131.5 kJ (the kiln's heats plus the 13.4 the
    /// melt took up). No catalyst. The slow rate, 1 % of what is there each tick, is a chosen value.
    /// </summary>
    internal static class MoltenNitrate
    {
        public const string Melt = "regolith:liquid_ammonium_nitrate";

        public static void Decompose(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            lock (a)
            {
                if (a.TotalMolesLiquids.ToDouble() <= 1e-9 || a.Temperature.ToFloat() < 480f) return;
                float melt = GasCoreGas.Moles(a, Melt);
                if (!(melt > 1e-5f)) return;
                float kelvin = a.Temperature.ToFloat();
                bool violent = kelvin >= ItemHeat.DetonationKelvin;
                float n = GasCoreGas.Remove(a, Melt, violent ? melt : melt * 0.01f);
                if (!(n > 0f)) return;
                a.GasMixture.AddEnergy(new MoleEnergy(n * (violent ? 131500.0 : 49400.0)));
                if (violent) { Gases.Add(a, "Nitrogen", n, kelvin); Gases.Add(a, "Oxygen", n * 0.5f, kelvin); }
                else Gases.Add(a, "NitrousOxide", n, kelvin);
                Gases.Add(a, "Steam", n * 2f, kelvin);
            }
        }
    }
}
