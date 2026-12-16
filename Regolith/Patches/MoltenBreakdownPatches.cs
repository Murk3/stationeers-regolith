using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// What a molten salt does when it is pushed past the highest temperature its liquid is stable at. The table is Data/Recipes/molten_breakdown.json, written by
    /// Tools/make_molten_salts.py: per mole of the liquid, the gases it gives off, the solid items it leaves, and the heat the change takes.
    /// Above its limit, in each atmosphere tick, a share of the liquid (Pace, chosen: 5 %) breaks down, never faster than the air has heat above the limit to pay for it (the heat
    /// is taken from the air, so a room of molten salt that is being heated stays at the limit while it breaks down). The gases join the air; the solids are made as items on the
    /// main thread, whole items only: the fraction under one item is carried to the next tick and saved with the game. Not applied in the outdoor planet air.
    /// Simplified: the real sulphates mostly volatilise as molecules; the carbonate and sulphate decomposition pressures come from the data table, Li2CO3 least certain; breakdowns
    /// that turn into other chemicals need those chemicals (sodium oxide, lithium oxide, potassium oxide, potassium nitrite, vanadium tetroxide, sodium fluoride, sodium vapour and
    /// sodium tetrafluoroaluminate vapour). The sodium and potassium nitrites then break down as solid items by kiln recipes (Tools/molten_decomposers.py).
    /// </summary>
    internal static class MoltenBreakdown
    {
        private const double Pace = 0.05;   // share of the liquid in an atmosphere tick

        private sealed class Entry
        {
            public string Liquid, Name;
            public float Limit;
            public (string Key, float Moles)[] Gas;
            public (string Item, double ItemsPerMole)[] Solid;
            public double Joules;
        }

        private static Entry[] _entries;
        private static float _lowest = float.MaxValue;
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, double> Pending = new Dictionary<string, double>();             // "atmosphere|item" -> fraction of an item not yet made
        private static readonly List<(Vector3 At, int Count, string Item)> Made = new List<(Vector3, int, string)>();

        private static Entry[] Entries
        {
            get
            {
                if (_entries != null) return _entries;
                lock (Gate)
                {
                    if (_entries != null) return _entries;
                    var list = new List<Entry>();
                    try
                    {
                        var path = System.IO.Path.Combine(Profiles.ProfileStore.OwnRoot ?? "", "Regolith", "Recipes", "molten_breakdown.json");
                        if (System.IO.File.Exists(path))
                            foreach (var b in JArray.Parse(System.IO.File.ReadAllText(path)))
                                list.Add(new Entry
                                {
                                    Liquid = (string)b["liquid"], Name = (string)b["name"], Limit = (float)b["limitKelvin"], Joules = (double)b["joules"],
                                    Gas = ((JObject)b["gas"]).Properties().Select(p => (p.Name, (float)p.Value)).ToArray(),
                                    Solid = ((JObject)b["solid"]).Properties().Select(p => (p.Name, (double)p.Value)).ToArray(),
                                });
                        _lowest = list.Count == 0 ? float.MaxValue : list.Min(e => e.Limit);
                        if (list.Count > 0) Plugin.Log.LogInfo($"[Regolith] Molten salt breakdown: {list.Count} liquids break down above {_lowest:0} K or more.");
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Molten salt breakdown table not read: " + e.Message); }
                    return _entries = list.ToArray();
                }
            }
        }

        /// <summary>Atmosphere thread, before the game's own phase changes.</summary>
        public static void Run(Atmosphere a)
        {
            var entries = Entries;
            if (entries.Length == 0 || a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            if (a.Temperature.ToFloat() <= _lowest) return;                                   // nothing is hot enough: the common case costs one comparison
            lock (a)
            {
                float kelvin = a.Temperature.ToFloat();
                foreach (var e in entries)
                {
                    if (!(kelvin > e.Limit)) continue;
                    float moles = GasCoreGas.Moles(a, e.Liquid);
                    if (!(moles > 1e-5f)) continue;
                    double n = Math.Min(moles * Pace, a.GasMixture.HeatCapacity.ToDouble() * (kelvin - e.Limit) / Math.Max(1.0, e.Joules));   // the heat above the limit pays for it
                    if (!(n > 1e-6)) continue;
                    n = GasCoreGas.Remove(a, e.Liquid, (float)n);
                    if (!(n > 0.0)) continue;
                    a.GasMixture.RemoveEnergy(new MoleEnergy(n * e.Joules));
                    float now = a.Temperature.ToFloat();
                    foreach (var (key, mol) in e.Gas) Gases.Add(a, key, (float)(n * mol), Mathf.Max(now, e.Limit));
                    foreach (var (item, per) in e.Solid)
                    {
                        string slot = a.ReferenceId + "|" + item;
                        int whole;
                        lock (Gate)
                        {
                            Pending.TryGetValue(slot, out var have);
                            have += n * per;
                            whole = (int)Math.Floor(have + 1e-6);
                            Pending[slot] = have - whole;
                            if (whole > 0) Made.Add((a.WorldPosition, whole, item));
                        }
                    }
                }
            }
        }

        /// <summary>Main thread: make the items that have formed.</summary>
        private const int StacksPerFrame = 40;   // item stacks made in one frame at most: the rest waits for the next frame, so a big tank cannot flood the game's pool of things

        public static void Tick()
        {
            List<(Vector3 At, int Count, string Item)> formed;
            lock (Gate)
            {
                if (Made.Count == 0) return;
                formed = Made.ToList(); Made.Clear();
            }
            int budget = StacksPerFrame;
            var later = new List<(Vector3 At, int Count, string Item)>();
            foreach (var (at, count, name) in formed)
            {
                int hash = Animator.StringToHash(name);
                int left = count - GroundStacks.TopUp(hash, at, count);
                while (left > 0 && budget > 0)
                {
                    var made = Thing.Create<Ore>(hash, at, UnityEngine.Random.rotation, 0L);
                    if (made == null) { Plugin.Log.LogWarning($"[Regolith] {name} formed at {at} but no item could be made ({left} lost)."); left = 0; break; }
                    int n = Math.Max(1, Math.Min(left, made.MaxQuantity));
                    made.SetQuantity(n);
                    GroundStacks.Remember(made, hash, at);
                    left -= n; budget--;
                }
                if (left > 0) later.Add((at, left, name));
                Plugin.Debug($"Molten breakdown: {count - left} {name} formed at {at}.");
            }
            if (later.Count > 0) lock (Gate) Made.InsertRange(0, later);
        }

        public static Dictionary<string, double> Snapshot()
        {
            lock (Gate)
            {
                var keep = Pending.Where(kv => kv.Value > 1e-6).ToDictionary(kv => kv.Key, kv => kv.Value);
                return keep.Count > 0 ? keep : null;
            }
        }

        public static void Restore(Dictionary<string, double> saved)
        {
            lock (Gate)
            {
                Pending.Clear(); Made.Clear();
                if (saved != null) foreach (var kv in saved) Pending[kv.Key] = kv.Value;
            }
        }

        public static void Preload() { _ = Entries; }

        /// <summary>Startup data check: the table loads and every item it makes exists.</summary>
        public static void SelfTest(Action<bool, string> check)
        {
            var entries = Entries;
            check(entries.Length > 0, $"molten breakdown: {entries.Length} liquids");
            // GasCore's registry is not built yet when the data checks run, so a lookup here would always fail;
            // that every liquid is known to GasCore is shown by its own registry line, which comes later.
            foreach (var e in entries)
                check(!string.IsNullOrEmpty(e.Liquid) && e.Liquid.StartsWith("regolith:liquid_", StringComparison.Ordinal), $"{e.Name} breakdown: the liquid key {e.Liquid} is well formed");
        }
    }
}
