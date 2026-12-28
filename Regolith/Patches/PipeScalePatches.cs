using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Pipe scale (DESIGN-NOTES-PIPE-SCALE.md). Pigging a line clean is a possible later addition.
    ///
    /// A solution that boils outside the Crystalliser leaves what the Crystalliser would drop, its crystal water included; that water is held back from the steam
    /// (<see cref="Held"/>, used by SolutionHeat). The scale is kept in moles of the solution it came from, so water gives the same solution back.
    ///   pipes: each piece holds its share by volume. Canisters and free-standing tanks keep their own. Other machines' chambers, and rooms or open floor, give the salt
    ///   as items. The planet's own air is left out (a spill outdoors is a local air cell: items, as on any floor).
    ///   flush: liquid water that is not boiling takes back 1 % of the scale a second, as far as it has the solution's water.
    ///   take out: a pipe piece that is removed or bursts drops its scale as items; part-items pass to a neighbouring piece.
    ///   volume: 100 g of salt takes 0.1 L, a loose crust about half empty space (was the solid crystal's 0.05), and the pipe network holds that much less, so pressure and the liquid share rise as a line scales up.
    ///   damage: warned from 10 % of a piece's volume; from 25 % the piece is damaged toward bursting, reached at 95 %.
    /// Bleach has no solid of its own: taken out dry it is salt and sodium chlorate, what it breaks down into. Bicarbonate leaves soda monohydrate and gives off CO2.
    /// </summary>
    internal static class PipeScale
    {
        public const double ItemLitres = 0.1, WarnFill = 0.10, DamageFill = 0.25, BurstFill = 0.95, DissolveShare = 0.01;
        private const double LatentPerWater = 8000.0, HeatPerWater = 72.0;
        private const string Bleach = "regolith:bleach_solution", Bicarbonate = "regolith:sodium_bicarbonate_solution", Carbonate = "regolith:sodium_carbonate_solution";
        private const string Halide = "regolith:sodium_chloride_solution", Chlorate = "regolith:sodium_chlorate_solution", LithiumCarbonate = "regolith:lithium_carbonate_solution";
        private const double BicarbonateJoules = 19700.0;

        public class Store
        {
            [JsonProperty("moles")] public Dictionary<string, double> Moles = new Dictionary<string, double>();   // scale, by the solution it dissolves back into
            [JsonProperty("x")] public float X;
            [JsonProperty("y")] public float Y;
            [JsonProperty("z")] public float Z;
            [JsonIgnore] public int Missing;
            [JsonIgnore] public Vector3 At { get => new Vector3(X, Y, Z); set { X = value.x; Y = value.y; Z = value.z; } }
        }

        public class Saved
        {
            [JsonProperty("pieces")] public Dictionary<long, Store> Pieces = new Dictionary<long, Store>();      // pipes, canisters, tanks, machines, by ReferenceId
            [JsonProperty("spots")] public Dictionary<string, Store> Spots = new Dictionary<string, Store>();     // rooms and open floor, by place
        }

        private static readonly object Gate = new object();
        private static Saved _all = new Saved();
        private static readonly Dictionary<Atmosphere, Dictionary<string, double>> Pending = new Dictionary<Atmosphere, Dictionary<string, double>>(); // boiled in a pipe network, not yet shared out
        private static Dictionary<long, long[]> _members = new Dictionary<long, long[]>();                       // network atmosphere -> its pieces that hold scale
        private static readonly List<(Vector3 At, string Item, int Count, string Key, double Per)> Drops = new List<(Vector3, string, int, string, double)>();
        // the stack made last at each place for each salt: more of the same goes onto it (a new item every second filled the game's pool)
        private static readonly Dictionary<string, Ore> Heaps = new Dictionary<string, Ore>();
        private const int MovableLimit = 9900;   // the game holds 10,000 movable things (Thing.PhysicalPoolActive); past that a new one comes out broken
        private static float _next;

        private class Tick_ { public Atmosphere Air; public double Joules, Co2; public readonly Dictionary<string, double> Deposit = new Dictionary<string, double>(); public bool Boiled; }
        [ThreadStatic] private static Tick_ _now;
        [ThreadStatic] private static Tick_ _spare; // reused: this runs for every atmosphere on every tick

        public static bool On => Settings.PipeScale == null || Settings.PipeScale.Value;

        // ---- what each solution leaves ----

        /// <summary>The items a mole of this scale makes, or null for a liquid that leaves no scale.</summary>
        public static (string Item, double PerMole)[] ItemsOf(string key)
        {
            if (key.StartsWith(SolidKey, StringComparison.Ordinal)) return new[] { (key.Substring(SolidKey.Length), 1.0) };
            if (key == Bleach) return new[] { (ContentRegistry.HaliteName, 0.9740), (ContentRegistry.SodiumChlorateName, 0.3548) };
            if (key == LithiumCarbonate) return new[] { (ContentRegistry.LithiumCarbonateName, 0.7389) };
            foreach (var b in Crystalliser.Brines)
                if (b.Key == key && b.Gas == null && b.Mix == null) return new[] { (b.Salt, (double)b.SaltPerBrine) };
            return null;
        }

        /// <summary>Moles of water a mole of this scale keeps in its crystal: the solution's water less what the Crystalliser boils off.</summary>
        private static double CrystalWater(string key)
        {
            if (key == Bleach || key == LithiumCarbonate) return 0.0;
            foreach (var b in Crystalliser.Brines)
                if (b.Key == key && b.Gas == null && b.Mix == null) return Math.Max(0.0, Waters(key) - b.WaterPerBrine);
            return 0.0;
        }

        private static double Waters(string key) => GasCoreGas.SpecificHeat(key) / HeatPerWater;

        public static double Fill(Dictionary<string, double> moles, double litres)
        {
            double items = 0;
            foreach (var kv in moles)
            {
                var of = ItemsOf(kv.Key);
                if (of != null) items += kv.Value * of.Sum(i => i.PerMole);
            }
            return litres > 0 ? items * ItemLitres / litres : 0.0;
        }

        // ---- boiling (called from the solution boiling patch, on the atmosphere thread) ----

        /// <summary>Water the boiling solution keeps back in its scale, moles per mole, or -1 when this boiling leaves no scale (switched off, the planet's air, no scale for it).</summary>
        public static double Held(string key)
        {
            var now = _now;
            if (now == null || !On) return -1.0;
            if (key == Bicarbonate) return 0.0;
            return ItemsOf(key) == null ? -1.0 : CrystalWater(key);
        }

        /// <summary>This much of the solution boiled in the atmosphere now being processed.</summary>
        public static void Boiled(string key, double moles, double held, double kelvin)
        {
            var now = _now;
            if (now == null || !(moles > 0)) return;
            now.Boiled = true;
            now.Joules += held * LatentPerWater * moles;   // GasCore charged for boiling that water too: it did not boil
            string scale = key; double n = moles;
            if (key == Bicarbonate)
            {
                scale = Carbonate; n = moles * 0.5;        // 2 NaHCO3 gives Na2CO3.H2O + CO2
                now.Co2 += moles * 0.5;
                now.Joules -= moles * (BicarbonateJoules + 0.5 * Gases.HeatPerMole("CarbonDioxide") * kelvin);
            }
            now.Deposit.TryGetValue(scale, out var had);
            now.Deposit[scale] = had + n;
        }

        // ---- the atmosphere tick ----

        public static void Begin(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) { _now = null; return; }
            var t = _spare ?? (_spare = new Tick_());
            t.Air = a; t.Joules = 0; t.Co2 = 0; t.Boiled = false;
            if (t.Deposit.Count > 0) t.Deposit.Clear();
            _now = t;
        }

        public static void End(Atmosphere a)
        {
            var now = _now;
            _now = null;
            if (now == null || !ReferenceEquals(now.Air, a) || !On) return;
            if (!now.Boiled && _all.Pieces.Count == 0 && _all.Spots.Count == 0 && Pending.Count == 0) return; // nothing to leave and nothing to flush
            lock (a)
            {
                if (now.Boiled)
                {
                    if (now.Co2 > 1e-7) Gases.Add(a, "CarbonDioxide", (float)now.Co2, a.Temperature.ToFloat());
                    if (now.Joules > 0) a.GasMixture.AddEnergy(new MoleEnergy(now.Joules));
                    else if (now.Joules < 0) a.GasMixture.RemoveEnergy(new MoleEnergy(Math.Min(-now.Joules, a.GasMixture.TotalEnergy.ToDouble() * 0.5)));
                    lock (Gate)
                    {
                        Dictionary<string, double> into;
                        if (a.Mode == AtmosphereHelper.AtmosphereMode.Network)
                        {
                            if (!Pending.TryGetValue(a, out into)) Pending[a] = into = new Dictionary<string, double>();
                        }
                        else if (a.Thing != null) into = PieceAt(a.Thing.ReferenceId, a.WorldPosition).Moles;
                        else into = SpotAt(a.WorldPosition).Moles;
                        foreach (var kv in now.Deposit) Add(into, kv.Key, kv.Value);
                    }
                }
                else Flush(a);
            }
        }

        /// <summary>A salt that could not stay dissolved (an acid met a base with too little water: NeutralisationPatches.cs) is left as scale where it formed. The caller holds the atmosphere.</summary>
        public static void Leave(Atmosphere a, string key, double moles)
        {
            if (!(moles > 0)) return;
            lock (Gate)
            {
                Dictionary<string, double> into;
                if (a.Mode == AtmosphereHelper.AtmosphereMode.Network)
                {
                    if (!Pending.TryGetValue(a, out into)) Pending[a] = into = new Dictionary<string, double>();
                }
                else if (a.Thing != null) into = PieceAt(a.Thing.ReferenceId, a.WorldPosition).Moles;
                else into = SpotAt(a.WorldPosition).Moles;
                Add(into, key, moles);
            }
        }

        /// <summary>
        /// A precipitate formed in a pipe (NeutralisationPatches.cs): kept as whole items of that solid (counted in items, not moles), which water does not take back;
        /// they come out when the piece is removed or bursts. The caller holds the atmosphere.
        /// </summary>
        public static void LeaveSolid(Atmosphere a, string item, double items) => Leave(a, SolidKey + item, items);
        private const string SolidKey = "solid:";

        /// <summary>Whether a salt of this solution can be left as scale, and the water that scale keeps, moles per mole.</summary>
        public static bool Takes(string key) => ItemsOf(key) != null;
        public static double Crystal(string key) => CrystalWater(key);

        /// <summary>Liquid water that did not boil this tick takes scale back into solution. The caller holds the atmosphere.</summary>
        private static void Flush(Atmosphere a)
        {
            double water = a.GasMixture.Water.Quantity.ToDouble();
            if (!(water > 0.01)) return;
            lock (Gate)
            {
                var stores = StoresOf(a);
                if (stores.Count == 0) return;

                float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
                float kelvin = a.Temperature.ToFloat();
                foreach (var key in stores.SelectMany(s => s.Keys).Distinct().ToList())
                {
                    double total = stores.Sum(s => s.TryGetValue(key, out var m) ? m : 0.0);
                    if (!(total > 0) || key.StartsWith(SolidKey, StringComparison.Ordinal)) continue;   // a solid water does not take back
                    double takes = Waters(key) - CrystalWater(key);
                    if (!(takes > 0)) continue;
                    double n = total * Math.Min(1.0, DissolveShare * dt);
                    if (total < 0.001) n = total;
                    n = Math.Min(n, water * 0.95 / takes);
                    if (!(n > 1e-7)) continue;
                    a.GasMixture.Water.Remove(new MoleQuantity(n * takes));
                    GasCoreGas.Add(a, key, (float)n, kelvin);
                    water -= n * takes;
                    double left = 1.0 - n / total;
                    foreach (var s in stores)
                        if (s.TryGetValue(key, out var m))
                        {
                            if (m * left < 1e-7) s.Remove(key); else s[key] = m * left;
                        }
                }
            }
        }

        /// <summary>The scale this atmosphere touches: its network's pieces, or the tank's or canister's own. The caller holds Gate.</summary>
        private static List<Dictionary<string, double>> StoresOf(Atmosphere a)
        {
            var stores = new List<Dictionary<string, double>>();
            if (a.Mode == AtmosphereHelper.AtmosphereMode.Network)
            {
                if (_members.Count > 0 && _members.TryGetValue(a.ReferenceId, out var ids))
                    foreach (var id in ids) if (_all.Pieces.TryGetValue(id, out var piece)) stores.Add(piece.Moles);
                if (Pending.TryGetValue(a, out var waiting)) stores.Add(waiting);
            }
            else if (a.Thing != null) { if (_all.Pieces.TryGetValue(a.Thing.ReferenceId, out var own)) stores.Add(own.Moles); }
            else if (_all.Spots.Count > 0 && _all.Spots.TryGetValue(Place(a.WorldPosition), out var spot)) stores.Add(spot.Moles);
            return stores;
        }

        /// <summary>Whether there is any scale where this atmosphere is (what acid can get at: NeutralisationPatches.cs).</summary>
        public static bool Any(Atmosphere a)
        {
            if (_all.Pieces.Count == 0 && _all.Spots.Count == 0 && Pending.Count == 0) return false;
            lock (Gate) return StoresOf(a).Count > 0;
        }

        /// <summary>The scale of this kind there, in its own count (moles of the solution, or items for a solid).</summary>
        public static double Amount(Atmosphere a, string key)
        {
            lock (Gate) return StoresOf(a).Sum(s => s.TryGetValue(key, out var m) ? m : 0.0);
        }

        /// <summary>Takes up to this much of that scale away, from every piece in proportion; gives what was taken.</summary>
        public static double Take(Atmosphere a, string key, double amount)
        {
            lock (Gate)
            {
                var stores = StoresOf(a);
                double total = stores.Sum(s => s.TryGetValue(key, out var m) ? m : 0.0);
                if (!(total > 0) || !(amount > 0)) return 0.0;
                double taken = Math.Min(amount, total), left = 1.0 - taken / total;
                foreach (var s in stores)
                    if (s.TryGetValue(key, out var m))
                    {
                        if (m * left < 1e-7) s.Remove(key); else s[key] = m * left;
                    }
                return taken;
            }
        }

        private static void Add(Dictionary<string, double> into, string key, double moles)
        {
            into.TryGetValue(key, out var had);
            into[key] = had + moles;
        }

        private static string Place(Vector3 at) => $"{Mathf.RoundToInt(at.x)}|{Mathf.RoundToInt(at.y)}|{Mathf.RoundToInt(at.z)}";

        private static Store SpotAt(Vector3 at)
        {
            var key = Place(at);
            if (!_all.Spots.TryGetValue(key, out var s)) _all.Spots[key] = s = new Store { At = at };
            return s;
        }

        private static Store PieceAt(long id, Vector3 at)
        {
            if (!_all.Pieces.TryGetValue(id, out var s)) _all.Pieces[id] = s = new Store { At = at };
            return s;
        }

        // ---- main thread ----

        private static bool Running => GameManager.GameState == Assets.Scripts.GridSystem.GameState.Running && GameManager.RunSimulation;

        /// <summary>Shares out what boiled in each pipe network among its pieces, by volume.</summary>
        private static void ShareOut()
        {
            foreach (var kv in Pending.ToList())
            {
                var pipes = (kv.Key.AtmosphericsNetwork as PipeNetwork)?.StructureList.OfType<Pipe>().Where(p => p != null && p.IsBurst == PipeBurst.None).ToList();
                double litres = pipes?.Sum(p => p.Volume.ToDouble()) ?? 0.0;
                if (litres > 0)
                    foreach (var pipe in pipes)
                    {
                        var piece = PieceAt(pipe.ReferenceId, pipe.Position);
                        foreach (var m in kv.Value) Add(piece.Moles, m.Key, m.Value * pipe.Volume.ToDouble() / litres);
                    }
                else
                {
                    var spot = SpotAt(kv.Key.WorldPosition); // the network went before it could be shared out
                    foreach (var m in kv.Value) Add(spot.Moles, m.Key, m.Value);
                }
                Pending.Remove(kv.Key);
            }
        }

        /// <summary>Bleach scale that leaves a pipe or machine dry is salt and sodium chlorate.</summary>
        private static void DryOut(Dictionary<string, double> moles)
        {
            if (!moles.TryGetValue(Bleach, out var n)) return;
            moles.Remove(Bleach);
            Add(moles, Halide, n * 5.0 / 3.0);
            Add(moles, Chlorate, n / 3.0);
        }

        /// <summary>
        /// Where a room's salt appears (not in midair, which is the middle of the air cell it boiled in): at a liquid drain or a burst pipe in that cell,
        /// where the liquid is coming from, or else on whatever is underneath.
        /// </summary>
        private static Vector3 Outlet(Vector3 at)
        {
            try
            {
                var grid = new Assets.Scripts.GridSystem.WorldGrid(at);
                Thing burst = null;
                foreach (var c in Physics.OverlapSphere(at, 2f, ~0, QueryTriggerInteraction.Collide))
                {
                    var thing = c.GetComponentInParent<Thing>();
                    if (thing == null || !(thing.WorldGrid == grid) || (thing is Structure s && s.IsCursor)) continue;
                    if (thing is global::Objects.Pipes.PassiveLiquidDrain || thing is global::Objects.Electrical.LiquidDrain) return thing.Position;
                    if (thing is Pipe pipe && pipe.IsBurst != PipeBurst.None) burst = thing;
                }
                if (burst != null) return burst.Position;
                foreach (var hit in Physics.RaycastAll(at, Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                    if (hit.collider.GetComponentInParent<DynamicThing>() == null) return hit.point + Vector3.up * 0.2f;
            }
            catch (Exception e) { Plugin.Debug("Scale outlet search failed: " + e.Message); }
            return at;
        }

        private static void DropWhole(Store s, Vector3 at)
        {
            DryOut(s.Moles);
            foreach (var key in s.Moles.Keys.ToList())
            {
                var of = ItemsOf(key);
                if (of == null) continue;
                int whole = (int)Math.Floor(s.Moles[key] * of[0].PerMole + 1e-6);
                if (whole < 1) continue;
                Drops.Add((at, of[0].Item, whole, key, of[0].PerMole));
                double left = s.Moles[key] - whole / of[0].PerMole;
                if (left < 1e-7) s.Moles.Remove(key); else s.Moles[key] = left;
            }
        }

        /// <summary>A pipe piece is going (removed, destroyed or burst): whole items drop there, the rest passes to a neighbouring piece or waits at that place.</summary>
        public static void TakeOut(Pipe pipe)
        {
            // the network gets its whole volume back before the game takes this piece's off it, or a scaled line would be left with almost none for a moment; the next tick narrows it again
            if (pipe.PipeNetwork != null && Shrunk.Remove(pipe.PipeNetwork)) SetVolume(pipe.PipeNetwork, 0.0);
            lock (Gate)
            {
                ShareOut();
                if (!_all.Pieces.TryGetValue(pipe.ReferenceId, out var s)) return;
                _all.Pieces.Remove(pipe.ReferenceId);
                var at = pipe.Position;
                DropWhole(s, at);
                if (s.Moles.Count == 0) return;
                var next = pipe.PipeNetwork?.StructureList.OfType<Pipe>().FirstOrDefault(p => p != null && p != pipe && p.IsBurst == PipeBurst.None);
                var into = next != null ? PieceAt(next.ReferenceId, next.Position) : SpotAt(at);
                foreach (var kv in s.Moles) Add(into.Moles, kv.Key, kv.Value);
            }
        }

        // ---- the room the scale takes (main thread) ----

        private static readonly HashSet<PipeNetwork> Shrunk = new HashSet<PipeNetwork>();

        /// <summary>Narrows every network that holds scale, and gives back its volume to one that no longer does (flushed, or its scale taken out).</summary>
        private static void SetVolumes(Dictionary<PipeNetwork, double> taken)
        {
            foreach (var network in Shrunk.Where(n => !taken.ContainsKey(n)).ToList()) { SetVolume(network, 0.0); Shrunk.Remove(network); }
            foreach (var kv in taken) { SetVolume(kv.Key, kv.Value); Shrunk.Add(kv.Key); }
        }

        /// <summary>The network's volume is its pieces' sum (as the game makes it) less the scale; never under a twentieth of the whole.</summary>
        private static void SetVolume(PipeNetwork network, double scaleLitres)
        {
            var air = network?.Atmosphere;
            if (air == null || network.StructureList == null) return;
            double whole;
            lock (network.StructureList) whole = network.StructureList.OfType<global::Networks.INetworkedAtmospherics>().Sum(s => s.Volume.ToDouble());
            if (!(whole > 0)) return;
            double want = Math.Max(whole * (1.0 - BurstFill), whole - scaleLitres);
            lock (air)
                if (Math.Abs(air.Volume.ToDouble() - want) > 0.001) air.Volume = new VolumeLitres(want);
        }

        public static bool Keeps(Thing t) => t is Assets.Scripts.Objects.Pipes.Tank || t is Assets.Scripts.Objects.Items.GasCanister || t is Assets.Scripts.Objects.DynamicGasCanister;

        public static void Tick()
        {
            var made = new List<(Vector3 At, string Item, int Count, string Key, double Per)>();
            var hurt = new List<(Pipe Pipe, float Damage)>();
            if (Running && On && Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 1f;
                var burst = new List<Pipe>();
                var taken = new Dictionary<PipeNetwork, double>();   // litres of scale in each network
                lock (Gate)
                {
                    ShareOut();
                    var members = new Dictionary<long, List<long>>();
                    foreach (var kv in _all.Pieces.ToList())
                    {
                        var store = kv.Value;
                        if (store.Moles.Count == 0) { _all.Pieces.Remove(kv.Key); continue; }
                        var thing = Thing.Find<Thing>(kv.Key);
                        if (thing == null)
                        {
                            if (++store.Missing < 5) continue;
                            _all.Pieces.Remove(kv.Key);   // its thing is gone: the scale is left where it was
                            var spot = SpotAt(store.At);
                            foreach (var m in store.Moles) Add(spot.Moles, m.Key, m.Value);
                            continue;
                        }
                        store.Missing = 0;
                        store.At = thing.Position;
                        if (thing is Pipe pipe)
                        {
                            if (pipe.IsBurst != PipeBurst.None) { burst.Add(pipe); continue; }
                            var air = pipe.PipeNetwork?.Atmosphere;
                            if (air != null)
                            {
                                if (!members.TryGetValue(air.ReferenceId, out var list)) members[air.ReferenceId] = list = new List<long>();
                                list.Add(kv.Key);
                                taken.TryGetValue(pipe.PipeNetwork, out var litresSoFar);
                                taken[pipe.PipeNetwork] = litresSoFar + Math.Min(Fill(store.Moles, 1.0), pipe.Volume.ToDouble() * BurstFill);
                            }
                            double target = Math.Max(0.0, Math.Min(1.0, (Fill(store.Moles, pipe.Volume.ToDouble()) - DamageFill) / (BurstFill - DamageFill)));
                            if (target > pipe.DamageState.TotalRatio + 0.005f) hurt.Add((pipe, (float)(target - pipe.DamageState.TotalRatio) * pipe.DamageState.MaxDamage));
                        }
                        else if (!Keeps(thing)) DropWhole(store, thing.Position);
                    }
                    foreach (var kv in _all.Spots.ToList())
                    {
                        if (kv.Value.Moles.Count == 0) { _all.Spots.Remove(kv.Key); continue; }
                        int before = Drops.Count;
                        DropWhole(kv.Value, kv.Value.At);
                        if (Drops.Count > before)
                        {
                            var where = Outlet(kv.Value.At);
                            for (int i = before; i < Drops.Count; i++) { var d = Drops[i]; d.At = where; Drops[i] = d; }
                        }
                    }
                    _members = members.ToDictionary(m => m.Key, m => m.Value.ToArray());
                }
                foreach (var pipe in burst) TakeOut(pipe);
                SetVolumes(taken);
            }
            foreach (var (pipe, damage) in hurt)
                if (pipe != null) pipe.DamageState.Damage(ChangeDamageType.Increment, damage, DamageUpdateType.Brute);
            lock (Gate)
            {
                if (Drops.Count == 0) return;
                made.AddRange(Drops); Drops.Clear();
            }
            if (!Running) return;
            foreach (var (at, item, count, key, per) in made)
            {
                int hash = Animator.StringToHash(item), left = count;
                string place = Place(at) + "|" + item;
                while (left > 0)
                {
                    if (Heaps.TryGetValue(place, out var heap) && Takes(heap, hash, at))
                    {
                        int more = Math.Min(left, heap.MaxQuantity - heap.Quantity);
                        heap.SetQuantity(heap.Quantity + more);
                        left -= more;
                        continue;
                    }
                    if (Thing.PhysicalPoolActive.ActiveCount >= MovableLimit) break;
                    var thing = Thing.Create<Ore>(hash, at, UnityEngine.Random.rotation, 0L);
                    if (thing == null) break;
                    int n = Mathf.Clamp(left, 1, thing.MaxQuantity);
                    thing.SetQuantity(n);
                    left -= n;
                    Heaps[place] = thing;
                }
                if (left > 0)
                {
                    lock (Gate) Add(SpotAt(at).Moles, key, left / per);   // kept where it was, to try again
                    Plugin.Debug($"Scale: {left} {item} could not be made at {at} yet.");
                }
                Plugin.Debug($"Scale: {count - left} {item} dropped at {at}.");
            }
        }

        /// <summary>Whether that stack is still lying about under the place (it may have fallen a long way, but not been carried off) with room on it.</summary>
        private static bool Takes(Ore heap, int hash, Vector3 at)
        {
            if (heap == null || heap.IsBeingDestroyed || heap.PrefabHash != hash || heap.ParentSlot != null || heap.Quantity >= heap.MaxQuantity) return false;
            var off = heap.Position - at;
            return off.x * off.x + off.z * off.z < 9f;
        }

        public static string Describe(Pipe pipe)
        {
            if (!On) return null;
            Dictionary<string, double> moles;
            lock (Gate)
            {
                if (!_all.Pieces.TryGetValue(pipe.ReferenceId, out var s) || s.Moles.Count == 0) return null;
                moles = new Dictionary<string, double>(s.Moles);
            }
            // Only salts that read 0.1 of an item or more are listed; a pipe with none shows nothing.
            var salts = new StringBuilder();
            foreach (var kv in moles)
            {
                var of = ItemsOf(kv.Key);
                if (of == null) continue;
                foreach (var (item, per) in of)
                {
                    double items = kv.Value * per;
                    if (items < 0.05) continue;   // would read 0.0
                    salts.Append('\n').Append("<color=white>").Append(Prefab.Find(item)?.DisplayName ?? item).Append("</color> <color=yellow>").Append(items.ToString("0.0")).Append("</color>");
                }
            }
            if (salts.Length == 0) return null;
            // short lines, one salt to a line, colour by state (a red paragraph was hard to read)
            double fill = Fill(moles, pipe.Volume.ToDouble());
            string colour = fill >= DamageFill ? "#FF6B6B" : fill >= WarnFill ? "#FFC233" : "white";
            var text = new StringBuilder("<size=115%><color=").Append(colour).Append('>');
            text.Append(fill >= DamageFill ? Loc.T("RegolithScaleDamaging", "Scale: {0:0} % full, damaging pipe", fill * 100.0)
                                           : Loc.T("RegolithScaleFull", "Scale: {0:0} % full", fill * 100.0));
            text.Append("</color>");
            text.Append(salts);
            if (fill >= WarnFill) text.Append('\n').Append("<color=").Append(colour).Append('>').Append(Loc.T("RegolithScaleWarn", "Flush with water or remove")).Append("</color>");
            return text.Append("</size>").ToString();
        }

        // ---- saving ----

        public static Saved Snapshot()
        {
            lock (Gate)
            {
                ShareOut();
                var keep = new Saved();
                foreach (var kv in _all.Pieces) if (kv.Value.Moles.Count > 0) keep.Pieces[kv.Key] = kv.Value;
                foreach (var kv in _all.Spots) if (kv.Value.Moles.Count > 0) keep.Spots[kv.Key] = kv.Value;
                return keep.Pieces.Count + keep.Spots.Count > 0 ? keep : null;
            }
        }

        public static void Restore(Saved saved)
        {
            lock (Gate)
            {
                _all = saved ?? new Saved();
                if (_all.Pieces == null) _all.Pieces = new Dictionary<long, Store>();
                if (_all.Spots == null) _all.Spots = new Dictionary<string, Store>();
                Pending.Clear(); Drops.Clear(); Heaps.Clear(); _members = new Dictionary<long, long[]>(); Shrunk.Clear();
            }
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class PipeScaleStatePatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            PipeScale.Begin(__instance);
        }

        private static void Finalizer(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { PipeScale.End(__instance); }
            catch (Exception e) { Plugin.Debug("Pipe scale tick failed: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(Pipe), nameof(Pipe.OnDestroy))]
    internal static class PipeScaleRemovalPatch
    {
        private static void Prefix(Pipe __instance)
        {
            if (!PipeScale.On || __instance.IsCursor || !GameManager.RunSimulation || GameManager.GameState != Assets.Scripts.GridSystem.GameState.Running) return;
            try { PipeScale.TakeOut(__instance); }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Pipe scale could not be taken out: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(Pipe), nameof(Pipe.GetExtendedText))]
    internal static class PipeScaleHoverPatch
    {
        private static void Postfix(Pipe __instance, StringBuilder __result)
        {
            try
            {
                var line = PipeScale.Describe(__instance);
                if (line != null) __result?.AppendLine(line);
            }
            catch (Exception e) { Plugin.Debug("Pipe scale hover failed: " + e.Message); }
        }
    }
}
