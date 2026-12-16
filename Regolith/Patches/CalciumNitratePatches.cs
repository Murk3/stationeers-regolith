using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Calcium Nitrate melts in its own water (DESIGN-NOTES-CALCIUM-NITRATE.md, "Melting"). Real figures: Ca(NO3)2.4H2O melts at 42.7 C and takes 36.6 kJ per mole to melt,
    /// 15.5 kJ per 100 g item.
    /// Melting: an item in room or world air, or in a furnace chamber, hotter than that, turns into 0.4235 mol of liquid Molten Calcium Nitrate, drawing the 15.5 kJ from that air (the outdoor
    /// planet air is too big to change, so there it just melts). Not in a pack, a locker or a machine slot.
    /// Water: wherever the melt meets liquid water it is Calcium Nitrate Solution at once (1 + 3.52 water), giving off 5.1 kJ per mole.
    /// Freezing: the game only makes ice from a liquid in lumps of 50 mol, so in a room or on the floor the mod sets each whole item's worth back into an item itself and gives the 15.5 kJ back
    /// (never warming the air past the melting point; in thin air it takes several ticks). Anything under one item stays liquid, and is kept out of the game's own freezing of that air.
    /// Pipes and machine chambers are left to the game: frozen melt in a pipe damages it, as ice does.
    /// Boiling (DESIGN-NOTES-CALCIUM-NITRATE.md, "Boiling off and breaking down"): in a room or on the floor above 405 K, while the steam there is below the boiling
    /// pressure, each whole dry item's worth of melt gives off its four waters and sets as Anhydrous Calcium Nitrate, drawing the heat from that air (never cooling it below 405 K).
    /// A kiln does the same by recipe (kiln.json). Melt in a pipe is left as it is: no item can form there.
    ///
    /// Calcium Chloride Hexahydrate does the same: melts at 29 C taking 40.5 kJ per mole (18.5 kJ an item, 0.4565 mol), is Calcium Chloride Solution
    /// (1 + 2 water) where it meets water, giving off 24 kJ per mole (the dilute-solution figure), and above 473 K boils dry to Anhydrous Calcium Chloride (6 water, 105.1 kJ per mole).
    /// Left out: it really melts slightly incongruently, supercools by about 12 degrees, and loses its water in steps.
    /// </summary>
    internal sealed class SaltMelt
    {
        public static readonly SaltMelt CalciumNitrate = new SaltMelt
        {
            Name = "Calcium nitrate", Melt = "regolith:liquid_calcium_nitrate", Solution = "regolith:calcium_nitrate_solution",
            Item = ContentRegistry.CalciumNitrateName, DryItem = ContentRegistry.CalciumNitrateAnhydrousName,
            MolesPerItem = 0.4235, MeltKelvin = 315.9f, FreezeKelvin = 315.85f, FusionJoulesPerMole = 36600.0, WaterPerMelt = 7.52 - 4.0,
            // boiling: the same figures as the kiln recipe boil-molten-calcium-nitrate (kiln.json); the heat counts the water at the game's 8 kJ per mole
            BoilKelvin = 405f, MolesPerDryItem = 100.0 / 164.087, WaterBoiledPerMole = 4.0, BoilJoulesPerMole = 46300.0,
            // dissolving the crystal takes 31.5 kJ per mole (formation enthalpies from memory: -2132.3, -957.6, -285.8) and melting it 36.6, so the melt meeting water gives off the difference
            MixingJoulesPerMole = 5100.0,
        };

        public static readonly SaltMelt CalciumChloride = new SaltMelt
        {
            Name = "Calcium chloride", Melt = "regolith:liquid_calcium_chloride_hydrate", Solution = "regolith:calcium_chloride_solution",
            Item = ContentRegistry.CalciumChlorideName, DryItem = ContentRegistry.CalciumChlorideAnhydrousName,
            MolesPerItem = 0.4565, MeltKelvin = 302.2f, FreezeKelvin = 302.15f, FusionJoulesPerMole = 40500.0, WaterPerMelt = 8.0 - 6.0,
            BoilKelvin = 473f, MolesPerDryItem = 100.0 / 110.98, WaterBoiledPerMole = 6.0, BoilJoulesPerMole = 105100.0,
            MixingJoulesPerMole = 24000.0,
        };

        // Ammonium nitrate holds no water, so it has nothing to boil off: hot enough, the melt decomposes instead (MoltenNitrate, Patches/ItemHeatPatches.cs). Melting point and heats are sourced.
        // The solid changes crystal form three times on the way up (7.5 kJ per mole), charged with the 5.9 of melting: 13.4. Meeting water, the melt takes up
        // the cold of dissolving less that: 25.7 - 13.4 = 12.3 kJ per mole drawn from around it.
        public static readonly SaltMelt AmmoniumNitrate = new SaltMelt
        {
            Name = "Ammonium nitrate", Melt = MoltenNitrate.Melt, Solution = "regolith:ammonium_nitrate_solution",
            Item = ContentRegistry.AmmoniumNitrateName,
            MolesPerItem = 1.2494, MeltKelvin = 442.8f, FreezeKelvin = 442.75f, FusionJoulesPerMole = 13400.0, WaterPerMelt = 2.314,
            MixingJoulesPerMole = -12300.0,
        };

        private static readonly SaltMelt[] BuiltIn = { CalciumNitrate, CalciumChloride, AmmoniumNitrate };
        private static SaltMelt[] _all;
        private static Dictionary<string, SaltMelt> _byItem;
        private static readonly object LoadGate = new object();

        /// <summary>
        /// The three salts above, and every salt in Data/Recipes/molten_salts.json (written by Tools/make_molten_salts.py: one liquid for each salt that really melts).
        /// A table salt melts at its real melting point drawing its heat of fusion, sets back into the item below it giving the heat back, and where Boils is set the liquid is left
        /// to GasCore above its freezing point so that it boils and condenses by its own curve; below it only the part of an item is held aside from the game's own freezing.
        /// </summary>
        public static SaltMelt[] All
        {
            get
            {
                if (_all != null) return _all;
                lock (LoadGate)
                {
                    if (_all != null) return _all;
                    var list = new List<SaltMelt>(BuiltIn);
                    try
                    {
                        var path = System.IO.Path.Combine(Profiles.ProfileStore.OwnRoot ?? "", "Regolith", "Recipes", "molten_salts.json");
                        if (System.IO.File.Exists(path))
                            foreach (var s in JArray.Parse(System.IO.File.ReadAllText(path)))
                                list.Add(new SaltMelt
                                {
                                    Name = (string)s["name"], Melt = (string)s["melt"], Item = (string)s["item"], SaveKey = (string)s["name"],
                                    MolesPerItem = (double)s["molesPerItem"], MeltKelvin = (float)s["meltKelvin"], FreezeKelvin = (float)s["freezeKelvin"],
                                    FusionJoulesPerMole = (double)s["fusionJoulesPerMole"], Boils = (bool?)s["boils"] ?? false,
                                });
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Molten salt table not read: " + e.Message); }
                    var byItem = new Dictionary<string, SaltMelt>();
                    foreach (var s in list) byItem[s.Item] = s;
                    _byItem = byItem;
                    if (list.Count > BuiltIn.Length) Plugin.Log.LogInfo($"[Regolith] Molten salts: {list.Count - BuiltIn.Length} more salts melt ({string.Join(", ", list.Skip(BuiltIn.Length).Select(s => s.Name))}).");
                    return _all = list.ToArray();
                }
            }
        }

        /// <summary>The salt an item melts as (built-in or table), or null.</summary>
        public static SaltMelt ForItem(string prefab) { var _ = All; return _byItem != null && _byItem.TryGetValue(prefab, out var s) ? s : null; }

        /// <summary>True for a table salt (the three built-in ones keep their own watcher classes and save fields).</summary>
        public bool InTable => SaveKey != null;

        /// <summary>Heat part-way through melting or setting, by salt name, for the table salts.</summary>
        public static Dictionary<string, Heat> SnapshotTable()
        {
            Dictionary<string, Heat> saved = null;
            foreach (var s in All)
            {
                if (!s.InTable) continue;
                var h = s.Snapshot();
                if (h != null) (saved ?? (saved = new Dictionary<string, Heat>()))[s.SaveKey] = h;
            }
            return saved;
        }

        public static void RestoreTable(Dictionary<string, Heat> saved)
        {
            foreach (var s in All)
            {
                if (!s.InTable) continue;
                Heat h = null;
                if (saved != null) saved.TryGetValue(s.SaveKey, out h);
                s.Restore(h);
            }
        }

        public string Name, Melt, Solution, Item, DryItem, SaveKey;
        /// <summary>The liquid also boils by GasCore's own curve (the halides), so it is held aside from the game only below its freezing point.</summary>
        public bool Boils;
        public double MolesPerItem, FusionJoulesPerMole, WaterPerMelt, MolesPerDryItem, WaterBoiledPerMole, BoilJoulesPerMole, MixingJoulesPerMole;
        public float MeltKelvin, FreezeKelvin, BoilKelvin;
        private double JoulesPerItem => FusionJoulesPerMole * MolesPerItem;
        private double BoilJoulesPerDryItem => BoilJoulesPerMole * MolesPerDryItem;
        private const float SteamA = 1.39e8f, SteamB = 5720f; // boiling pressure of the water, kPa: a x exp(-b / T)

        public class Heat
        {
            [JsonProperty("items")] public Dictionary<long, double> Items = new Dictionary<long, double>();   // melting heat drawn so far, by item
            [JsonProperty("rooms")] public Dictionary<long, double> Rooms = new Dictionary<long, double>();   // freezing heat given back so far, by atmosphere
            [JsonProperty("boiling")] public Dictionary<long, double> Boiling = new Dictionary<long, double>(); // boiling heat drawn so far toward the next dry item, by atmosphere
        }

        private const int StacksPerFrame = 40;   // item stacks made in one frame at most; the rest waits for the next frame
        private readonly object Gate = new object();
        private Heat _heat = new Heat();
        private readonly Dictionary<long, Atmosphere> Requests = new Dictionary<long, Atmosphere>();   // items in hot air, and the air
        private readonly List<long> Melted = new List<long>();                                          // items to take one from (main thread)
        private readonly List<(Vector3 At, int Count, string Name)> Made = new List<(Vector3, int, string)>(); // items to make (main thread)
        private volatile int _requests;

        /// <summary>False if no salt has anything to do in this air: nothing melting, no heat held over, and no liquid but water.</summary>
        public static bool AnythingIn(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return false;
            foreach (var salt in All)
                if (salt._requests > 0 || salt._heat.Rooms.Count > 0 || salt._heat.Boiling.Count > 0) return true;
            lock (a) return a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() > 1e-9;
        }

        public Heat Snapshot()
        {
            lock (Gate)
            {
                var keep = new Heat();
                foreach (var kv in _heat.Items) if (kv.Value > 0) keep.Items[kv.Key] = kv.Value;
                foreach (var kv in _heat.Rooms) if (kv.Value > 0) keep.Rooms[kv.Key] = kv.Value;
                foreach (var kv in _heat.Boiling) if (kv.Value > 0) keep.Boiling[kv.Key] = kv.Value;
                return keep.Items.Count + keep.Rooms.Count + keep.Boiling.Count > 0 ? keep : null;
            }
        }

        public void Restore(Heat saved)
        {
            lock (Gate)
            {
                _heat = saved ?? new Heat();
                if (_heat.Items == null) _heat.Items = new Dictionary<long, double>();
                if (_heat.Rooms == null) _heat.Rooms = new Dictionary<long, double>();
                if (_heat.Boiling == null) _heat.Boiling = new Dictionary<long, double>();
                Requests.Clear(); Melted.Clear(); Made.Clear(); _requests = 0;
            }
        }

        /// <summary>Main thread: this item sits in air hot enough to melt it (null: it no longer does).</summary>
        public void Ask(long item, Atmosphere air)
        {
            lock (Gate)
            {
                if (air == null) Requests.Remove(item);
                else if (!Melted.Contains(item)) Requests[item] = air;
                _requests = Requests.Count;
            }
        }

        /// <summary>Main thread: use up the items that have melted and make the ones that have set or boiled dry.</summary>
        public void Tick()
        {
            List<long> melted; List<(Vector3 At, int Count, string Name)> formed;
            lock (Gate)
            {
                if (Melted.Count == 0 && Made.Count == 0) return;
                melted = Melted.ToList(); Melted.Clear();
                formed = Made.ToList(); Made.Clear();
            }
            foreach (var id in melted)
            {
                var item = Thing.Find<Stackable>(id);
                if (item == null) continue;
                if (item.Quantity <= 1) OnServer.Destroy(item); else item.SetQuantity(item.Quantity - 1);
            }
            int budget = StacksPerFrame;
            var later = new List<(Vector3 At, int Count, string Name)>();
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
                Plugin.Debug($"{Name}: {count - left} {name} formed from the melt at {at}.");
            }
            if (later.Count > 0) lock (Gate) Made.InsertRange(0, later);
        }

        /// <summary>
        /// Atmosphere tick, before the game's own phase changes: draw heat for items melting in this air, let the melt meet water, and in a room or on the floor set whole items.
        /// Returns the melt held aside from the game's freezing (moles), with its temperature, for <see cref="After"/>.
        /// </summary>
        public (float Moles, float Kelvin) Before(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return default;
            if (_requests > 0) DrawMelting(a);
            lock (a)
            {
                if (a.TotalMolesLiquids.ToDouble() - a.GasMixture.Water.Quantity.ToDouble() <= 1e-9) { ReturnHeat(a); ReturnBoilHeat(a); return default; }
                float melt = GasCoreGas.Moles(a, Melt);
                if (!(melt > 1e-5f)) { ReturnHeat(a); ReturnBoilHeat(a); return default; }
                if (Solution != null) melt -= Dissolve(a, melt);
                if (a.Mode != AtmosphereHelper.AtmosphereMode.World) return default;
                if (DryItem != null) melt -= Boil(a, melt);
                if (Boils && a.Temperature.ToFloat() >= FreezeKelvin) return default;   // above its freezing point GasCore boils and condenses it by its own curve
                melt -= Freeze(a, melt);
                if (!(melt > 1e-5f)) return default;
                float kelvin = a.Temperature.ToFloat();
                return (GasCoreGas.Remove(a, Melt, melt), kelvin);
            }
        }

        public void After(Atmosphere a, (float Moles, float Kelvin) held)
        {
            if (a == null || !(held.Moles > 0f)) return;
            lock (a) GasCoreGas.Add(a, Melt, held.Moles, held.Kelvin);
        }

        private float Dissolve(Atmosphere a, float melt)
        {
            double water = a.GasMixture.Water.Quantity.ToDouble();
            double n = Math.Min(melt, water / WaterPerMelt);
            if (!(n > 1e-5)) return 0f;
            float kelvin = a.Temperature.ToFloat();
            float taken = GasCoreGas.Remove(a, Melt, (float)n);
            if (!(taken > 0f)) return 0f;
            a.GasMixture.Water.Remove(new MoleQuantity(taken * WaterPerMelt));
            GasCoreGas.Add(a, Solution, taken, kelvin);   // the solution's heat figure is the two liquids' added together
            if (MixingJoulesPerMole >= 0) a.GasMixture.AddEnergy(new MoleEnergy(taken * MixingJoulesPerMole));
            else a.GasMixture.RemoveEnergy(new MoleEnergy(Math.Min(-taken * MixingJoulesPerMole, a.GasMixture.TotalEnergy.ToDouble() * 0.5))); // never takes more than half of what is there
            return taken;
        }

        /// <summary>Sets whole items from the melt while the air is below its melting point, giving each one's heat back. Returns the moles used.</summary>
        private float Freeze(Atmosphere a, float melt)
        {
            int whole = (int)Math.Floor(melt / MolesPerItem + 1e-6);
            if (whole < 1) { ReturnHeat(a); return 0f; }
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin < FreezeKelvin)) return 0f;
            double given;
            lock (Gate) _heat.Rooms.TryGetValue(a.ReferenceId, out given);
            double room = a.GasMixture.HeatCapacity.ToDouble() * (FreezeKelvin - kelvin);
            double q = Math.Min(room, whole * JoulesPerItem - given);
            if (q > 0) { a.GasMixture.AddEnergy(new MoleEnergy(q)); given += q; }
            int set = Math.Min(whole, (int)Math.Floor((given + 1.0) / JoulesPerItem));
            float used = 0f;
            if (set > 0)
            {
                used = GasCoreGas.Remove(a, Melt, (float)(set * MolesPerItem));
                given -= set * JoulesPerItem;
            }
            lock (Gate)
            {
                _heat.Rooms[a.ReferenceId] = Math.Max(0.0, given);
                if (set > 0) Made.Add((a.WorldPosition, set, Item));
            }
            return used;
        }

        /// <summary>Boils whole dry items' worth of melt while the air is above its boiling point, drawing each one's heat: its water leaves as steam. Returns the moles used.</summary>
        private float Boil(Atmosphere a, float melt)
        {
            int whole = (int)Math.Floor(melt / MolesPerDryItem + 1e-6);
            if (whole < 1) { ReturnBoilHeat(a); return 0f; }
            float kelvin = a.Temperature.ToFloat();
            if (!(kelvin > BoilKelvin)) return 0f;
            // no further than the steam already there leaves room for under the boiling pressure
            float spare = SteamA * Mathf.Exp(-SteamB / kelvin) - Gases.PartialKPa(a, "Steam", kelvin);
            double fits = spare * a.Volume.ToFloat() / (8.314 * kelvin) / (WaterBoiledPerMole * MolesPerDryItem);
            int limit = (int)Math.Min(whole, Math.Floor(fits));
            if (limit < 1) return 0f;
            double drawn;
            lock (Gate) _heat.Boiling.TryGetValue(a.ReferenceId, out drawn);
            double q = Math.Min(a.GasMixture.HeatCapacity.ToDouble() * (kelvin - BoilKelvin), limit * BoilJoulesPerDryItem - drawn);
            if (q > 0) { a.GasMixture.RemoveEnergy(new MoleEnergy(q)); drawn += q; }
            int set = Math.Min(limit, (int)Math.Floor((drawn + 1.0) / BoilJoulesPerDryItem));
            float used = 0f;
            if (set > 0)
            {
                float now = a.Temperature.ToFloat();
                used = GasCoreGas.Remove(a, Melt, (float)(set * MolesPerDryItem));
                Gases.Add(a, "Steam", used * (float)WaterBoiledPerMole, now);
                drawn -= set * BoilJoulesPerDryItem;
            }
            lock (Gate)
            {
                _heat.Boiling[a.ReferenceId] = Math.Max(0.0, drawn);
                if (set > 0) Made.Add((a.WorldPosition, set, DryItem));
            }
            return used;
        }

        /// <summary>Heat drawn toward a dry item that can no longer form (the melt flowed away or met water) is given back.</summary>
        private void ReturnBoilHeat(Atmosphere a)
        {
            if (_heat.Boiling.Count == 0) return;   // the common case, without taking the lock (a stale read only delays the return by a tick)
            double drawn;
            lock (Gate)
            {
                if (_heat.Boiling.Count == 0 || !_heat.Boiling.TryGetValue(a.ReferenceId, out drawn)) return;
                _heat.Boiling.Remove(a.ReferenceId);
            }
            if (drawn > 0) a.GasMixture.AddEnergy(new MoleEnergy(drawn));
        }

        /// <summary>Heat given back toward an item that is no longer there to set (the melt flowed away or met water) is taken out again.</summary>
        private void ReturnHeat(Atmosphere a)
        {
            if (_heat.Rooms.Count == 0) return;
            double given;
            lock (Gate)
            {
                if (_heat.Rooms.Count == 0 || !_heat.Rooms.TryGetValue(a.ReferenceId, out given)) return;
                _heat.Rooms.Remove(a.ReferenceId);
            }
            if (given > 0) a.GasMixture.RemoveEnergy(new MoleEnergy(given));
        }

        private void DrawMelting(Atmosphere a)
        {
            List<long> here = null;
            lock (Gate)
                foreach (var kv in Requests)
                    if (ReferenceEquals(kv.Value, a)) (here ?? (here = new List<long>())).Add(kv.Key);
            if (here == null) return;
            lock (a)
                foreach (var item in here)
                {
                    float kelvin = a.Temperature.ToFloat();
                    if (!(kelvin > MeltKelvin)) return;
                    double drawn;
                    lock (Gate) _heat.Items.TryGetValue(item, out drawn);
                    double q = Math.Min(a.GasMixture.HeatCapacity.ToDouble() * (kelvin - MeltKelvin), JoulesPerItem - drawn);
                    if (q > 0) { a.GasMixture.RemoveEnergy(new MoleEnergy(q)); drawn += q; }
                    bool done = drawn >= JoulesPerItem - 1.0;
                    if (done) GasCoreGas.Add(a, Melt, (float)MolesPerItem, MeltKelvin);
                    lock (Gate)
                    {
                        if (done) { _heat.Items.Remove(item); Requests.Remove(item); Melted.Add(item); _requests = Requests.Count; }
                        else _heat.Items[item] = drawn;
                    }
                }
        }
    }

    /// <summary>On each item of a salt that melts: watches the air it sits in, as the game's ice does (room or world air, or a furnace's chamber; nothing in a pack or a pipe).</summary>
    internal abstract class SaltMeltWatch : MonoBehaviour
    {
        protected abstract SaltMelt Salt { get; }
        /// <summary>False for an item that stays solid where it is although the air is hot enough.</summary>
        protected virtual bool Melts(Stackable item, Thing parent) => true;
        private Stackable _item;
        private float _next;
        private bool _asked;

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1f + UnityEngine.Random.value;
            if (!GameManager.RunSimulation) return;
            if (_item == null) _item = GetComponent<Stackable>();
            if (_item == null || _item.ReferenceId == 0L || _item.Quantity <= 0) return;
            try
            {
                Atmosphere air = null;
                var parent = _item.ParentSlot?.Parent;
                if (parent == null) air = AtmosphericsController.World?.SampleGlobalAtmosphere(_item.WorldGrid);
                else if (parent is FurnaceBase furnace) air = furnace.InternalAtmosphere;
                if (!Melts(_item, parent)) air = null;
                if (air == null ||!(air.Temperature.ToFloat() > Salt.MeltKelvin))
                {
                    if (_asked) { Salt.Ask(_item.ReferenceId, null); _asked = false; }
                    return;
                }
                if (air.IsGlobalAtmosphere)
                {
                    GasCoreGas.QueueAdd(air, Salt.Melt, (float)Salt.MolesPerItem, Salt.MeltKelvin, _item.WorldGrid);
                    if (_item.Quantity <= 1) OnServer.Destroy(_item); else _item.SetQuantity(_item.Quantity - 1);
                    return;
                }
                Salt.Ask(_item.ReferenceId, air); _asked = true;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] {Salt.Name} melt failed: " + e.Message); }
        }

        private void OnDestroy()
        {
            if (_asked && _item != null) Salt.Ask(_item.ReferenceId, null);
        }
    }

    /// <summary>The watcher for the table salts: the salt is found from the item's own prefab name.</summary>
    internal class TableSaltMelt : SaltMeltWatch
    {
        private SaltMelt _salt;
        protected override SaltMelt Salt => _salt ?? (_salt = SaltMelt.ForItem(GetComponent<Thing>().PrefabName));
        // an item a kiln recipe works on keeps being processed there instead of melting in the chamber (the recipes run hot, some above the melting point)
        protected override bool Melts(Stackable item, Thing parent) => parent == null || !(parent is FurnaceBase && (Murk.Regolith.Mining.KilnRecipes.ForInput(item.PrefabHash).Count > 0 || Murk.Regolith.Mining.KilnRecipes.IsReagent(item.PrefabHash)));
    }

    internal class CalciumNitrateMelt : SaltMeltWatch { protected override SaltMelt Salt => SaltMelt.CalciumNitrate; }
    internal class CalciumChlorideMelt : SaltMeltWatch { protected override SaltMelt Salt => SaltMelt.CalciumChloride; }
    internal class AmmoniumNitrateMelt : SaltMeltWatch
    {
        protected override SaltMelt Salt => SaltMelt.AmmoniumNitrate;
        // a loose pile big enough to detonate holds together until it does (ItemHeatWatch); a furnace chamber melts any amount, which is how it gets into pipes and tanks
        protected override bool Melts(Stackable item, Thing parent) => parent != null || (!ItemHeat.IsSpent(item) && !ItemHeat.EnoughToDetonate(ItemHeat.Pile(item)));
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class SaltMeltStatePatch
    {
        private static void Prefix(Atmosphere __instance, out (float Moles, float Kelvin)[] __state)
        {
            __state = null;
            if (!GameManager.RunSimulation) return;
            // before any melt is held aside below, or molten ammonium nitrate in a room would never be seen
            try { MoltenNitrate.Decompose(__instance); }
            catch (Exception e) { Plugin.Debug("Molten ammonium nitrate tick failed: " + e.Message); }
            try { MoltenBreakdown.Run(__instance); }
            catch (Exception e) { Plugin.Debug("Molten salt breakdown tick failed: " + e.Message); }
            if (!SaltMelt.AnythingIn(__instance)) return;
            __state = new (float Moles, float Kelvin)[SaltMelt.All.Length];
            for (int i = 0; i < SaltMelt.All.Length; i++)
            {
                try { __state[i] = SaltMelt.All[i].Before(__instance); }
                catch (Exception e) { Plugin.Debug($"{SaltMelt.All[i].Name} tick failed: " + e.Message); }
            }
        }

        // a finalizer, so the melt held aside goes back even if the game's phase change throws
        private static void Finalizer(Atmosphere __instance, (float Moles, float Kelvin)[] __state)
        {
            if (__state == null) return;
            for (int i = 0; i < SaltMelt.All.Length; i++) SaltMelt.All[i].After(__instance, __state[i]);
        }
    }
}
