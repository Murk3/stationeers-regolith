using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Crystalliser, placeholder body: a copy of the vanilla Evaporation Chamber (liquid in, gas out, heat in, power, data).
    /// Brine is drawn from the liquid input into the machine's own store, where GasCore never sees it (GasCore would boil it
    /// and throw the salt away). A heater boils it off: the water leaves as steam on the gas output, and the salt drops out
    /// as items, which are put on the ground under the machine (the body has no chute).
    /// </summary>
    internal static class Crystalliser
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.CrystalliserName);

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>Boiling stops while the steam line is above this. It is the machine's wheel (the chamber's own pressure setting, also
        /// logic Setting); a machine whose wheel has never been turned (0) uses the default.</summary>
        public static float SteamLimitKPa(EvaporationChamber machine)
        {
            float set = (float)machine.OutputSetting;
            return set > 0.5f ? set : CrystalliserTuning.MaxOutputKPa;
        }

        public const float BoilKelvin = 373.15f;      // the steam leaves at this
        public const float AssumedBrineKelvin = 293.15f; // for brine already in the store when a save is loaded (the store's temperature is not saved)

        public class Brine
        {
            public string Key;            // GasCore liquid
            public string Salt;           // item that crystallises out
            public float SaltPerBrine;    // salt items per brine mole (one brine mole holds one mole of salt; an item is 100 g)
            public float WaterPerBrine;   // moles of water boiled off per brine mole
            public string Gas;            // a gas the solute gives off as it breaks down on boiling (null: none); it leaves with the steam
            public float GasPerBrine;     // moles of it per brine mole
            public float ReactionJoules;  // heat that breakdown takes, per brine mole (a real figure, on top of the water)
            public string NamedAfter;     // item the brine is named after in the tooltip, where that is not the salt that comes out
            public string OtherMix;       // a second precipitate id for the same brine with a different mother liquor (lithium carbonate from the chloride route)
            public string Mix;            // precipitate id: this brine crystallises as that precipitate's Wet item, together with its mother liquor taken from the other brines held (CrystalliseMix)
            /// <summary>
            /// Joules to boil that water off one brine mole arriving at this temperature, at the game's own water figures: heating it to boiling (72 J/mol/K; nothing for brine already hotter) and
            /// then the latent 8,000 J per mole (DESIGN-NOTES-CHEMISTRY.md).
            /// </summary>
            public float JoulesPerBrine(float brineKelvin) => WaterPerBrine * ((float)Murk.Regolith.Content.SolutionLiquids.GameWaterLatent
                + Murk.Regolith.Content.SolutionLiquids.GameWaterSpecificHeat * Mathf.Max(0f, BoilKelvin - brineKelvin)) + ReactionJoules;
            public float LitresPerBrine;  // liquid volume of one brine mole
        }

        /// <summary>The brines the Crystalliser takes.</summary>
        public static readonly Brine[] Brines =
        {
            new Brine { Key = "regolith:sodium_chloride_solution", Salt = ContentRegistry.HaliteName, SaltPerBrine = 0.5844f, WaterPerBrine = 9f, LitresPerBrine = 0.184f },
            // Sodium bromide crystallises anhydrous (102.894 g/mol, 1.02894 items per mole); 6.29 mol of water per mole of solution (boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:sodium_bromide_solution", Salt = ContentRegistry.SodiumBromideName, SaltPerBrine = 1.02894f, WaterPerBrine = 6.29f, LitresPerBrine = 0.145f },
            // Calcium iodate crystallises anhydrous (389.88 g/mol, 3.8988 items per mole); 9,017 mol of water per mole of solution (boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:calcium_iodate_solution", Salt = ContentRegistry.LautariteName, SaltPerBrine = 3.8988f, WaterPerBrine = 9017f, LitresPerBrine = 162.53f },
            new Brine { Key = "regolith:perchlorate_solution", Salt = ContentRegistry.PerchlorateName, SaltPerBrine = 3.386f, WaterPerBrine = 12f, LitresPerBrine = 0.26f },
            // Magnesium sulphate crystallises from the boiling solution (373 K here) as the monohydrate, kieserite: above about 340 K the one-water crystal is the stable one, and the dry salt
            // only comes from heating it. 138.38 g/mol, 1.3838 items per mole; 19 - 1 = 18 mol of water boiled off per mole of brine.
            new Brine { Key = "regolith:magnesium_sulphate_solution", Salt = ContentRegistry.KieseriteName, SaltPerBrine = 1.3838f, WaterPerBrine = 18f, LitresPerBrine = 0.37f },
            // Phase 6A. The hexahydrates keep six waters in the crystal, so the water boiled off is what is left of the solution's (16 and 8 per brine mole).
            new Brine { Key = "regolith:aluminium_chloride_solution", Salt = ContentRegistry.AluminiumChlorideName, SaltPerBrine = 2.414f, WaterPerBrine = 10f, LitresPerBrine = 0.33f },
            new Brine { Key = "regolith:calcium_chloride_solution", Salt = ContentRegistry.CalciumChlorideName, SaltPerBrine = 2.19f, WaterPerBrine = 2f, LitresPerBrine = 0.18f },
            // Soda: sodium carbonate crystallises from hot solution as the monohydrate (124.0 g/mol, 1.240 items per mole), which keeps one water: 27.4 - 1 = 26.4 mol boiled off per mole of brine (26.4 x 8 kJ).
            new Brine { Key = "regolith:sodium_carbonate_solution", Salt = ContentRegistry.SodaMonohydrateName, SaltPerBrine = 1.240f, WaterPerBrine = 26.4f, LitresPerBrine = 0.50f },
            // Potassium sulphate crystallises anhydrous (174.26 g/mol, 1.7426 items per mole); the solution holds 87.1 mol of water per mole (87.1 boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:potassium_sulphate_solution", Salt = ContentRegistry.PotassiumSulphateName, SaltPerBrine = 1.7426f, WaterPerBrine = 87.1f, LitresPerBrine = 1.61f },
            // The sulphate route: aluminium sulphate crystallises as Al2(SO4)3.18H2O (666.4 g/mol, 6.664 items per mole); 52.2 - 18 = 34.2 mol of water boiled off per mole of brine (34.2 x 8 kJ).
            new Brine { Key = "regolith:aluminium_sulphate_solution", Salt = ContentRegistry.AluminiumSulphateName, SaltPerBrine = 6.664f, WaterPerBrine = 34.2f, LitresPerBrine = 0.99f },
            // Sodium sulphate crystallises anhydrous from hot solution (142.04 g/mol, 1.4204 items per mole); the solution holds 40.4 mol of water per mole (19.5 g per 100 g of water, 40.4 boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:sodium_sulphate_solution", Salt = ContentRegistry.SodiumSulphateName, SaltPerBrine = 1.4204f, WaterPerBrine = 40.4f, LitresPerBrine = 0.737f },
            // Saltpetre and potash crystallise anhydrous (101.1 and 74.55 g/mol: 1.011 and 0.7455 items per mole); the solutions hold 17.76 and 12.17 mol of water per mole (boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:potassium_nitrate_solution", Salt = ContentRegistry.NiterName, SaltPerBrine = 1.011f, WaterPerBrine = 17.76f, LitresPerBrine = 0.351f },
            new Brine { Key = "regolith:potassium_chloride_solution", Salt = ContentRegistry.SylviteName, SaltPerBrine = 0.7455f, WaterPerBrine = 12.17f, LitresPerBrine = 0.251f },
            // Calcium nitrate crystallises as the four-water salt (236.15 g/mol, 2.3615 items per mole); the solution holds 7.52 mol of water per mole (121.2 g of the dry salt per 100 g of water at 20 C), so 3.52 are boiled off (x 8 kJ).
            new Brine { Key = "regolith:calcium_nitrate_solution", Salt = ContentRegistry.CalciumNitrateName, SaltPerBrine = 2.3615f, WaterPerBrine = 3.52f, LitresPerBrine = 0.19f },
            // Ammonium phosphates crystallise anhydrous: monoammonium (115.03 g/mol, 1.1503 items per mole, 17.3 mol of water per mole of solution) and diammonium (132.06 g/mol, 1.3206, 12.64 mol).
            new Brine { Key = "regolith:monoammonium_phosphate_solution", Salt = ContentRegistry.MonoammoniumPhosphateName, SaltPerBrine = 1.1503f, WaterPerBrine = 17.3f, LitresPerBrine = 0.356f },
            new Brine { Key = "regolith:diammonium_phosphate_solution", Salt = ContentRegistry.DiammoniumPhosphateName, SaltPerBrine = 1.3206f, WaterPerBrine = 12.64f, LitresPerBrine = 0.281f },
            // Caustic soda crystallises anhydrous (40.0 g/mol, 0.4 items per mole); the saturated solution holds 2.04 mol of water per mole (boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:sodium_hydroxide_solution", Salt = ContentRegistry.SodiumHydroxideName, SaltPerBrine = 0.4f, WaterPerBrine = 2.04f, LitresPerBrine = 0.0536f },
            // Magnesium chloride crystallises as the hexahydrate, bischofite (203.30 g/mol, 2.033 items per mole); the solution holds 9.73 mol of water per mole, so 3.73 are boiled off (x 8 kJ).
            new Brine { Key = "regolith:magnesium_chloride_solution", Salt = ContentRegistry.BischofiteName, SaltPerBrine = 2.033f, WaterPerBrine = 3.73f, LitresPerBrine = 0.202f },
            // Ammonium chloride crystallises anhydrous (53.49 g/mol, 0.5349 items per mole); the solution holds 7.98 mol of water per mole (37.2 g per 100 g of water, boiled off at the game's 8 kJ per mole of water).
            new Brine { Key = "regolith:ammonium_chloride_solution", Salt = ContentRegistry.AmmoniumChlorideName, SaltPerBrine = 0.5349f, WaterPerBrine = 7.98f, LitresPerBrine = 0.184f },
            new Brine { Key = "regolith:ammonium_nitrate_solution", Salt = ContentRegistry.AmmoniumNitrateName, SaltPerBrine = 0.8004f, WaterPerBrine = 2.314f, LitresPerBrine = 0.093f },
            // The salts of acid and base mixed, as the hot evaporator gives them (sourced): all anhydrous but trisodium phosphate, taken as the hexahydrate (sources disagree).
            new Brine { Key = "regolith:sodium_nitrate_solution", Salt = ContentRegistry.SodiumNitrateName, SaltPerBrine = 0.8499f, WaterPerBrine = 5.18f, LitresPerBrine = 0.128f },
            new Brine { Key = "regolith:monosodium_phosphate_solution", Salt = ContentRegistry.MonosodiumPhosphateName, SaltPerBrine = 1.1998f, WaterPerBrine = 7.01f, LitresPerBrine = 0.176f },
            new Brine { Key = "regolith:disodium_phosphate_solution", Salt = ContentRegistry.DisodiumPhosphateName, SaltPerBrine = 1.4196f, WaterPerBrine = 65.7f, LitresPerBrine = 1.205f },
            new Brine { Key = "regolith:trisodium_phosphate_solution", Salt = ContentRegistry.TrisodiumPhosphateName, SaltPerBrine = 2.7203f, WaterPerBrine = 59.0f, LitresPerBrine = 1.214f },
            new Brine { Key = "regolith:sodium_iodide_solution", Salt = ContentRegistry.SodiumIodideName, SaltPerBrine = 1.4989f, WaterPerBrine = 4.67f, LitresPerBrine = 0.123f },
            new Brine { Key = "regolith:sodium_sulphite_solution", Salt = ContentRegistry.SodiumSulphiteName, SaltPerBrine = 1.2604f, WaterPerBrine = 22.6f, LitresPerBrine = 0.427f },
            // Sodium metavanadate (121.93 g/mol, 35.07 waters a mole: about 19.3 g in 100 g of water, from memory) and sodium nitrite (69.0 g/mol, 4.52 waters: 84.8 g in 100 g, from memory). Boiled dry, the anhydrous salt.
            new Brine { Key = "regolith:sodium_metavanadate_solution", Salt = ContentRegistry.SodiumMetavanadateName, SaltPerBrine = 1.2193f, WaterPerBrine = 35.07f, LitresPerBrine = 0.655f },
            new Brine { Key = "regolith:sodium_nitrite_solution", Salt = ContentRegistry.SodiumNitriteName, SaltPerBrine = 0.69f, WaterPerBrine = 4.52f, LitresPerBrine = 0.106f },
            new Brine { Key = "regolith:lithium_chloride_solution", Salt = ContentRegistry.LithiumChlorideName, SaltPerBrine = 0.4239f, WaterPerBrine = 2.8f, LitresPerBrine = 0.072f },
            new Brine { Key = "regolith:ammonium_sulphate_solution", Salt = ContentRegistry.AmmoniumSulphateName, SaltPerBrine = 1.3214f, WaterPerBrine = 9.65f, LitresPerBrine = 0.247f },
            // Sodium bicarbonate does not survive boiling (steam-stripped like this at trona plants): 2 NaHCO3(aq) gives Na2CO3.H2O + CO2. Per mole: 0.5 mol of monohydrate
            // (124.0 g/mol, 0.620 items), 0.5 mol of carbon dioxide, and all 48.57 mol of the solution's water as steam (the water the reaction makes is the monohydrate's). The breakdown
            // takes 19,700 J: 0.5 x (-1431.3) + 0.5 x (-393.5) - (-932.1) kJ. Catalyst: none.
            new Brine { Key = "regolith:sodium_bicarbonate_solution", Salt = ContentRegistry.SodaMonohydrateName, SaltPerBrine = 0.620f, WaterPerBrine = 48.57f, LitresPerBrine = 0.905f,
                        Gas = "CarbonDioxide", GasPerBrine = 0.5f, ReactionJoules = 19700f, NamedAfter = ContentRegistry.SodiumBicarbonateName },
            // Sodium chlorate crystallises anhydrous (106.44 g/mol, 1.0644 items per mole; 21.3 waters).
            // Lithium sulphate crystallises as the monohydrate (127.96 g/mol, 1.2796 items), keeping one of the solution's 17.5 waters. Sodium aluminate dries anhydrous (81.97 g/mol, 0.8197 items; 14 waters).
            new Brine { Key = "regolith:sodium_chlorate_solution", Salt = ContentRegistry.SodiumChlorateName, SaltPerBrine = 1.0644f, WaterPerBrine = 21.3f, LitresPerBrine = 0.423f },
            new Brine { Key = "regolith:calcium_hypochlorite_solution", Salt = ContentRegistry.BleachingPowderName, SaltPerBrine = 1.2698f, WaterPerBrine = 22.1f, LitresPerBrine = 0.44f },
            new Brine { Key = "regolith:calcium_chlorate_solution", Salt = ContentRegistry.CalciumChlorateName, SaltPerBrine = 2.4301f, WaterPerBrine = 4f, LitresPerBrine = 0.185f },
            // Sodium perchlorate (122.44 g/mol, 1.2244 items per mole; 20.3 waters), made from chlorate solution in the Electrolyzer.
            new Brine { Key = "regolith:sodium_perchlorate_solution", Salt = ContentRegistry.SodiumPerchlorateName, SaltPerBrine = 1.2244f, WaterPerBrine = 20.3f, LitresPerBrine = 0.415f },
            // Lithium hydroxide crystallises as the monohydrate (41.96 g/mol, 0.4196 items per mole), keeping one of the solution's 10.4 waters.
            new Brine { Key = "regolith:lithium_hydroxide_solution", Salt = ContentRegistry.LithiumHydroxideMonohydrateName, SaltPerBrine = 0.4196f, WaterPerBrine = 9.4f, LitresPerBrine = 0.188f },
            new Brine { Key = "regolith:lithium_sulphate_solution", Salt = ContentRegistry.LithiumSulphateName, SaltPerBrine = 1.2796f, WaterPerBrine = 16.5f, LitresPerBrine = 0.364f },
            new Brine { Key = "regolith:sodium_aluminate_solution", Salt = ContentRegistry.SodiumAluminateName, SaltPerBrine = 0.8197f, WaterPerBrine = 14f, LitresPerBrine = 0.2532f },
            // Lithium carbonate wash liquor. It does not crystallise alone: a Wet Lithium Carbonate carries sodium sulphate and soda liquor, so the
            // machine takes those from its store in the item's proportions (Data/Chemistry/precipitates.json) and waits while either is missing. Per wet item: 1.353 mol of the lithium brine
            // crystallises (its 308.4 mol of water a mole leave as steam) and 0.0036 mol of it, 0.0432 mol of sodium sulphate solution and 0.0052 mol of soda solution go into the item whole.
            // Last in this list so that the sodium brines in the same pipe are drawn in first; it is boiled before the others (below), so they are not boiled dry while it needs them.
            new Brine { Key = "regolith:lithium_carbonate_solution", Salt = "ItemRegolithWetLithiumCarbonate", SaltPerBrine = 0.7391f, WaterPerBrine = 308.4f, LitresPerBrine = 5.59f,
                        Mix = "lithium_carbonate", OtherMix = "lithium_carbonate_chloride", NamedAfter = ContentRegistry.LithiumCarbonateName },
        };

        /// <summary>The brine that crystallises as a wet item with its mother liquor (null if the list has none).</summary>
        public static readonly Brine MixBrine = System.Array.Find(Brines, b => b.Mix != null);

        /// <summary>
        /// Wet items a brine store can make now from the mix brine and the liquors a wet item carries: the scarcest one sets it. Also gives the entry and the mix brine's moles per item.
        /// </summary>
        public static float MixPossible(State state, out Precipitate entry, out float mixPerItem)
        {
            entry = null; mixPerItem = 0f;
            var b = MixBrine;
            if (b == null || !state.Stored.TryGetValue(b.Key, out var held) || held <= 1e-6f) return 0f;
            // whichever route's mother liquor the store holds (the one that gives more, if it holds both)
            float best = 0f;
            foreach (var p in Precipitates.All)
            {
                if (p.Id != b.Mix && p.Id != b.OtherMix) continue;
                float perItem = p.ProductMolPerItem;
                foreach (var e in p.Entrained) if (e.Liquid == b.Key) perItem += e.Mol;
                float items = held / perItem;
                foreach (var e in p.Entrained)
                {
                    if (e.Liquid == b.Key) continue;
                    state.Stored.TryGetValue(e.Liquid, out var other);
                    items = Mathf.Min(items, other / e.Mol);
                }
                if (entry == null || items > best) { entry = p; mixPerItem = perItem; best = items; }
            }
            return best;
        }

        /// <summary>
        /// Boils the mix brine with its mother liquor, as far as the energy goes: the product's share of the brine loses its water as steam, the liquors a wet item carries move into the item
        /// unchanged, and the wet items wait to leave. Returns the energy left. Mass balances: the wet item is the same one the Precipitation Tank makes.
        /// </summary>
        public static float CrystalliseMix(State state, Atmosphere output, float energy)
        {
            float possible = MixPossible(state, out var entry, out var mixPerItem);
            if (possible <= 1e-7f || energy <= 1f) return energy;
            var b = MixBrine;
            float joulesPerItem = entry.ProductMolPerItem * b.JoulesPerBrine(state.Kelvin);
            float items = Mathf.Min(possible, energy / joulesPerItem);
            state.Stored[b.Key] = Mathf.Max(0f, state.Stored[b.Key] - items * mixPerItem);
            foreach (var e in entry.Entrained)
                if (e.Liquid != b.Key) state.Stored[e.Liquid] = Mathf.Max(0f, state.Stored[e.Liquid] - items * e.Mol);
            Gases.Add(output, "Steam", items * entry.ProductMolPerItem * b.WaterPerBrine, BoilKelvin);
            int hash = Animator.StringToHash(entry.WetItem);
            state.Pending.TryGetValue(hash, out var waiting);
            state.Pending[hash] = waiting + items;
            if (items > 1e-7f) state.Boiling = true;
            return energy - items * joulesPerItem;
        }

        public class State
        {
            [JsonProperty("stored")] public Dictionary<string, float> Stored = new Dictionary<string, float>();  // brine key -> moles held
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>();     // salt item hash -> items ready to drop
            [JsonIgnore] public float LogClock;
            [JsonIgnore] public float BrineKelvin; // temperature of the stored brine, mixed as it is drawn in (0: unknown, as after a load; not saved); sets the heating cost and the tablet readout

            [JsonIgnore] public float Kelvin => BrineKelvin > 1f ? BrineKelvin : AssumedBrineKelvin;

            [JsonIgnore] public float StoredHeatCapacity { get { lock (this) { float c = 0f; foreach (var b in Brines) if (Stored.TryGetValue(b.Key, out var m)) c += m * GasCoreGas.SpecificHeat(b.Key); return c; } } }
            [JsonIgnore] public bool Boiling;     // true on a tick that boiled brine (drives the heater power draw)

            [JsonIgnore]
            public float StoredLitres
            {
                get
                {
                    lock (this)
                    {
                        float litres = 0f;
                        foreach (var b in Brines) if (Stored.TryGetValue(b.Key, out var m)) litres += m * b.LitresPerBrine;
                        return litres;
                    }
                }
            }
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _nextDrop;

        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                Instances[t.ReferenceId] = t;
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot()
        {
            lock (States) return new Dictionary<long, State>(States);
        }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                Instances.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        /// <summary>
        /// Where salt leaves the machine. A model can place a child object called "SaltOutlet" (the chute mouth); until then it is a
        /// point behind the machine, clear of the solid body.
        /// </summary>
        public static Vector3 OutletPoint(Thing machine)
        {
            var t = machine.ThingTransform;
            var marker = t.Find("SaltOutlet");
            if (marker == null)
            {
                foreach (var child in t.GetComponentsInChildren<Transform>(true))
                    if (child.name == "SaltOutlet") { marker = child; break; }
            }
            if (marker != null) return marker.position;
            return machine.Position - t.forward * 1.1f + Vector3.up * 0.1f; // the back: the front carries the control panel
        }

        public static Chute FindChute(Vector3 point)
        {
            foreach (var hit in Physics.OverlapSphere(point, 0.3f, ~0, QueryTriggerInteraction.Collide))
            {
                var chute = hit.GetComponentInParent<Chute>();
                if (chute != null) return chute;
            }
            return null;
        }

        /// <summary>Main thread: send the crystallised salt out of each machine's outlet, a stack at a time.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextDrop) return;
            _nextDrop = Time.unscaledTime + 1f;

            List<KeyValuePair<long, Thing>> machines;
            lock (States) machines = Instances.ToList();
            foreach (var kv in machines)
            {
                var machine = kv.Value;
                if (machine == null || machine.ThingTransform == null) continue;
                State state;
                lock (States) States.TryGetValue(kv.Key, out state);
                if (state == null) continue;

                int salt = 0;
                float items = 0f;
                lock (state)
                {
                    bool empty = state.Stored.Values.Sum() <= 1e-3f;
                    // Whole items only. A part item waits for the next batch: rounding it up would make matter out of nothing.
                    foreach (var p in state.Pending.ToList())
                    {
                        float v = p.Value;
                        if (empty && v >= 0.999f && v < 1f) state.Pending[p.Key] = v = 1f;
                        if (!FullStacks.Waits(machine, p.Key, v) && v >= 1f && v > items) { items = v; salt = p.Key; }
                    }
                }
                if (salt == 0) continue;

                var prefab = Prefab.Find<Ore>(salt);
                if (prefab == null) { lock (state) state.Pending.Remove(salt); continue; }
                // The salt leaves through the machine's export port (slot, doors, chute connection: RegolithExport); 0 means the output is
                // busy and the salt stays pending (back-pressure). Until the Crystalliser has a model with a port, it still appears at the outlet point.
                int qty = RegolithExport.Send(machine, prefab, items);
                if (qty <= 0) continue;
                FullStacks.Sent(machine, salt);
                lock (state) { state.Pending.TryGetValue(salt, out var now); state.Pending[salt] = Mathf.Max(0f, now - qty); }   // off what waits now: the chemistry may have added since
                Plugin.Debug($"Crystalliser {kv.Key}: sent out {qty} {prefab.PrefabName}.");
            }
        }
    }

    /// <summary>The chemistry, on the atmosphere thread, in place of the vanilla chamber's own processing.</summary>
    [HarmonyPatch(typeof(EvaporationChamber), "AtmosphericsProcessing")]
    internal static class CrystalliserProcessingPatch
    {
        private static bool Prefix(EvaporationChamber __instance)
        {
            if (!Crystalliser.Is(__instance)) return true;
            var state = Crystalliser.For(__instance);
            if (__instance.IsOpen || !__instance.OnOff || !__instance.Powered) { state.Boiling = false; return false; }

            var input = __instance.InputNetwork?.Atmosphere;
            var output = __instance.OutputNetwork?.Atmosphere;
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;

            lock (state)
            {
                // 1. Draw brine from the liquid input into the store, as much as fits and no faster than a modest flow.
                if (input != null)
                {
                    float room = CrystalliserTuning.StoreLitres - state.StoredLitres;
                    float flow = Mathf.Min(CrystalliserTuning.IntakeLitresPerTick, room);
                    lock (input)
                    {
                        foreach (var b in Crystalliser.Brines)
                        {
                            if (flow <= 0.001f) break;
                            float share = flow;
                            if (b.Mix != null) // leave room for the sodium brines it waits for, or a store full of it could never take them in
                            {
                                state.Stored.TryGetValue(b.Key, out var mixHeld);
                                share = Mathf.Min(flow, CrystalliserTuning.StoreLitres - CrystalliserTuning.MixHeadroomLitres - mixHeld * b.LitresPerBrine);
                            }
                            float take = Mathf.Min(GasCoreGas.Moles(input, b.Key), share / b.LitresPerBrine);
                            if (take <= 1e-4f) continue;
                            float inKelvin = input.Temperature.ToFloat(), heldHeat = state.StoredHeatCapacity;
                            float got = GasCoreGas.Remove(input, b.Key, take);
                            float addHeat = got * GasCoreGas.SpecificHeat(b.Key);
                            if (heldHeat + addHeat > 1e-4f) state.BrineKelvin = (heldHeat * state.Kelvin + addHeat * inKelvin) / (heldHeat + addHeat);
                            state.Stored.TryGetValue(b.Key, out var have);
                            state.Stored[b.Key] = have + got;
                            flow -= got * b.LitresPerBrine;
                        }
                    }
                }

                // 2. Boil it: the heater's energy turns brine into steam on the output and salt into items.
                state.Boiling = false;
                if (output != null && output.PressureGassesAndLiquids.ToFloat() < Crystalliser.SteamLimitKPa(__instance))
                {
                    float energy = Mathf.Max(0f, CrystalliserTuning.HeaterWatts - ((Device)(Thing)__instance).UsedPower); // HeaterWatts is the whole draw while boiling; joules this tick, not watts x seconds: the vanilla Pipe Heater adds its 1000 J each atmosphere tick for its 1000 W, as the Precipitation Tank does
                    lock (output)
                    {
                        energy = Crystalliser.CrystalliseMix(state, output, energy); // first: it needs some of the sodium brines the loop below would boil dry
                        foreach (var b in Crystalliser.Brines)
                        {
                            if (energy <= 1f) break;
                            if (b.Mix != null) continue;
                            if (!state.Stored.TryGetValue(b.Key, out var stored) || stored <= 1e-5f) continue;
                            float joules = b.JoulesPerBrine(state.Kelvin);
                            float boil = Mathf.Min(stored, energy / joules);
                            energy -= boil * joules;
                            if (boil > 1e-6f) state.Boiling = true;
                            state.Stored[b.Key] = stored - boil;
                            Gases.Add(output, "Steam", boil * b.WaterPerBrine, Crystalliser.BoilKelvin);
                            if (b.Gas != null) Gases.Add(output, b.Gas, boil * b.GasPerBrine, Crystalliser.BoilKelvin);
                            int hash = Animator.StringToHash(b.Salt);
                            state.Pending.TryGetValue(hash, out var waiting);
                            state.Pending[hash] = waiting + boil * b.SaltPerBrine;
                        }
                    }
                }

                state.LogClock += dt;
                if (state.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
                {
                    state.LogClock = 0f;
                    Plugin.Debug($"Crystalliser {__instance.ReferenceId}: store {state.StoredLitres:0.##} L ({string.Join(", ", state.Stored.Select(kv => $"{kv.Key.Split(':')[1]} {kv.Value:0.##} mol"))}), salt waiting {state.Pending.Values.Sum():0.##} items.");
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class CrystalliserTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!Crystalliser.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = Crystalliser.For(__instance);
            string status;
            lock (s)
            {
                // Name the brines and the salts: a total alone does not say what the machine is making.
                var brines = Crystalliser.Brines.Where(b => s.Stored.TryGetValue(b.Key, out var m) && m * b.LitresPerBrine >= 0.05f)
                    .Select(b => Loc.T("RegolithCrystalliserBrineOf", "{0} brine {1:0.#} L", RegolithText.NameOf(b.NamedAfter ?? b.Salt), s.Stored[b.Key] * b.LitresPerBrine)).ToList();
                string salts = RegolithText.List(s.Pending, 0.01f);
                status = (brines.Count > 0 ? Loc.T("RegolithCrystalliserBrineStoredWith", "Brine stored {0:0.#} / {1:0} L ({2})", s.StoredLitres, CrystalliserTuning.StoreLitres, string.Join(", ", brines))
                                           : Loc.T("RegolithCrystalliserBrineStored", "Brine stored {0:0.#} / {1:0} L", s.StoredLitres, CrystalliserTuning.StoreLitres)) +
                         (salts.Length > 0 ? Loc.T("RegolithCrystalliserSaltForming", "\nSalt forming: {0}", salts) : "");
                var mix = Crystalliser.MixBrine;
                if (mix != null && s.Stored.TryGetValue(mix.Key, out var mixMol) && mixMol * mix.LitresPerBrine >= 0.05f && Crystalliser.MixPossible(s, out _, out _) <= 1e-4f)
                    status += Loc.T("RegolithCrystalliserMixWaits", "\nLithium carbonate brine waiting for soda and sodium sulphate or salt brine");
            }
            if (__instance is EvaporationChamber chamber)
            {
                // The chamber it is cloned from needs both pipes before it does anything at all: say which is missing.
                if (chamber.InputNetwork == null) status += Loc.T("RegolithCrystalliserNoBrinePipe", "\nNo pipe on the liquid input");
                if (chamber.OutputNetwork == null) status += Loc.T("RegolithCrystalliserNoSteamOut", "\nNo pipe on the gas output");
                status += Loc.T("RegolithCrystalliserSteamLimit", "\nSteam limit {0:0} kPa (wheel)", Crystalliser.SteamLimitKPa(chamber));
                if (chamber.IsOpen) status += Loc.T("RegolithCrystalliserLeverOpenLong", "\nLever open: boiling paused");
            }
            if (!string.IsNullOrEmpty(__result.State) && __result.State.Contains(status)) return;
            __result.State = string.IsNullOrEmpty(__result.State) ? status : __result.State + "\n" + status;
        }
    }

    /// <summary>
    /// The atmosphere tablet reads a machine's own internal atmosphere, but the brine is in the machine's own store, so it read empty (as the Precipitation Tank did). It is given a picture of
    /// the store instead: the brines held, in the store's volume, at the boiling point while boiling and otherwise at the temperature the brine arrived at. The picture is display only.
    /// </summary>
    [HarmonyPatch(typeof(AtmosAnalyser), "GetScannedAtmosphere")]
    internal static class CrystalliserTabletPatch
    {
        private static void Postfix(ref Atmosphere __result)
        {
            var thing = CursorManager.CursorThing;
            if (thing == null || !Crystalliser.Is(thing) || __result == null || __result != thing.InternalAtmosphere) return;
            try { __result = Picture(thing); }
            catch (System.Exception e) { Plugin.Debug("Crystalliser tablet readout failed: " + e.Message); }
        }

        private static Atmosphere Picture(Thing machine)
        {
            var s = Crystalliser.For(machine);
            var view = new Atmosphere { Volume = new VolumeLitres(CrystalliserTuning.StoreLitres), GasMixture = GasMixtureHelper.Create(), Mode = AtmosphereHelper.AtmosphereMode.Thing, Thing = machine };
            lock (s)
            {
                float kelvin = s.Boiling ? Crystalliser.BoilKelvin : s.Kelvin;
                foreach (var held in s.Stored)
                    if (held.Value > 1e-4f) Gases.Add(view, held.Key, held.Value, kelvin);
            }
            return view;
        }
    }

    /// <summary>The chamber's gauge shows its internal temperature, which the Crystalliser never changes. Here the needle shows how full the
    /// brine store is instead: bottom empty, top full.</summary>
    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.UpdateEachFrame))]
    internal static class CrystalliserGaugePatch
    {
        private static readonly Dictionary<long, float> Shown = new Dictionary<long, float>();

        private static void Postfix(StateChangeDevice __instance)
        {
            if (!Crystalliser.Is(__instance) || !__instance.IsStructureCompleted || __instance.temperatureGaugeTransform == null) return;
            if (Murk.Regolith.Multiplayer.IsClient) return; // brine level is host-only state
            var s = Crystalliser.For(__instance);
            float level;
            lock (s) level = Mathf.Clamp01(s.StoredLitres / CrystalliserTuning.StoreLitres);
            Shown.TryGetValue(__instance.ReferenceId, out var shown);
            shown = Mathf.MoveTowards(shown, level, Time.deltaTime * 0.5f);
            Shown[__instance.ReferenceId] = shown;
            var range = __instance.temperatureGaugeRange;
            __instance.temperatureGaugeTransform.localPosition = Vector3.Lerp(-range, range, shown);
        }
    }

    /// <summary>Looking at the gauge, the chamber lists its internal atmosphere (pressure None, 0 K, 400 L ...), which means nothing on the
    /// Crystalliser. Say what the needle shows instead: the brine store.</summary>
    [HarmonyPatch(typeof(EvaporationChamber), nameof(EvaporationChamber.GetPassiveTooltip))]
    internal static class CrystalliserGaugeTooltipPatch
    {
        private static void Postfix(EvaporationChamber __instance, Collider hitCollider, ref PassiveTooltip __result)
        {
            if (!Crystalliser.Is(__instance) || hitCollider == null || hitCollider != __instance.temperatureGaugeCollider) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = Crystalliser.For(__instance);
            float litres; string salt;
            lock (s) { litres = s.StoredLitres; salt = RegolithText.List(s.Pending, 0.01f); if (salt.Length == 0) salt = Loc.T("RegolithCrystalliserNoneYet", "none yet"); }
            float full = CrystalliserTuning.StoreLitres;
            __result.Title = Loc.T("RegolithCrystalliserGaugeTitle", "Brine level");
            __result.Extended = Loc.T("RegolithCrystalliserGaugeText", "Brine in the chamber <color=yellow>{0:0.#} L</color> of {1:0} L ({2:0}%)\nSalt forming: <color=yellow>{3}</color>\n{4}",
                litres, full, Mathf.Clamp01(litres / full) * 100f, salt,
                __instance.IsOpen ? Loc.T("RegolithCrystalliserLeverOpen", "Lever open: boiling paused") : (__instance.OnOff && __instance.Powered ? Loc.T("RegolithCrystalliserBoiling", "Boiling") : Loc.T("RegolithCrystalliserOff", "Off")));
        }
    }

    /// <summary>
    /// Brine chain balance, from the "brine" section of yields.json. "leachItemsPerSecond" is the Leach Tank's rate for reactions (acid leaches, setting plasters). Plain dissolving and water
    /// leaches go by liquor flow instead (LeachTankTuning.DissolveLitresPerTick, 250 ml a tick): far more than a 5 kW Crystalliser boils off, so the brine pipe fills and the tank waits for room.
    /// </summary>
    internal static class BrineTuning
    {
        public static void Apply(System.Collections.Generic.Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "leachItemsPerSecond": LeachTankTuning.ItemsPerSecond = Mathf.Max(0.01f, kv.Value); break;
                    case "crystalliserHeaterWatts": CrystalliserTuning.HeaterWatts = Mathf.Max(1000f, kv.Value); break;
                    case "crystalliserStoreLitres": CrystalliserTuning.StoreLitres = Mathf.Max(1f, kv.Value); break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown brine setting '{kv.Key}' ignored."); break;
                }
            }
        }
    }

    /// <summary>The Crystalliser's heater is real: while it is boiling brine it draws its power from the cable (5 kW, a normal cable), like the Electric Kiln.</summary>
    [HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower))]
    internal static class CrystalliserPowerPatch
    {
        private static void Postfix(Device __instance, ref float __result)
        {
            if (!(__instance is EvaporationChamber) || !Crystalliser.Is(__instance)) return;
            var s = Crystalliser.For(__instance);
            if (s.Boiling && __result > 0f) __result = Mathf.Max(__result, CrystalliserTuning.HeaterWatts);
        }
    }

    /// <summary>The wheel's tooltip is the chamber's: "Target Pressure 600 kPa", which does not say what the wheel does on a Crystalliser.
    /// Say it: the wheel sets the steam pipe pressure above which boiling stops, and
    /// show the pipe's pressure now beside it.</summary>
    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.InteractWith))]
    internal static class CrystalliserWheelTooltipPatch
    {
        private static void Postfix(StateChangeDevice __instance, Interactable interactable, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (doAction || __result == null || interactable == null || !Crystalliser.Is(__instance)) return;
            if (interactable.Action != InteractableType.Button1 && interactable.Action != InteractableType.Button2) return;
            if (!(__instance is EvaporationChamber chamber)) return;
            float limit = Crystalliser.SteamLimitKPa(chamber);
            bool isDefault = chamber.OutputSetting <= 0.5;
            var pipe = chamber.OutputNetwork?.Atmosphere;
            __result.ClearStateMessage();
            __result.AppendStateMessage(isDefault ? Loc.T("RegolithCrystalliserLimitDefault", "Steam pressure limit <color=yellow>{0:0} kPa</color> (default)", limit)
                                                  : Loc.T("RegolithCrystalliserLimit", "Steam pressure limit <color=yellow>{0:0} kPa</color>", limit));
            if (pipe == null) __result.AppendStateMessage(Loc.T("RegolithCrystalliserNoSteamPipe", "No steam pipe"));
            else
            {
                float now = pipe.PressureGassesAndLiquids.ToFloat();
                __result.AppendStateMessage(now >= limit ? Loc.T("RegolithCrystalliserPipeNowOver", "Steam pipe now <color=yellow>{0:0} kPa</color>: over the limit, boiling paused", now)
                                                         : Loc.T("RegolithCrystalliserPipeNow", "Steam pipe now <color=yellow>{0:0} kPa</color>", now));
            }
            __result.AppendStateMessage(Assets.Scripts.Localization2.GameStrings.HoldForSmallIncrements, Localization.QuantityModifierKey); // the game's own two hints, as before
            __result.AppendStateMessage(Assets.Scripts.Localization2.GameStrings.UseLabelerToSet);
        }
    }

    internal static class CrystalliserTuning
    {
        public static float StoreLitres = 20f;          // brine held inside the machine
        public static float IntakeLitresPerTick = 0.25f; // same flow as the vanilla chamber
        public static float HeaterWatts = 5000f;        // the whole draw while boiling, the limit of a normal cable (was 20 kW). The heater gets this less the standby draw; a litre of NaCl brine needs about 0.67 MJ from 20 C
        public static float MixHeadroomLitres = 2f;     // store kept free of lithium carbonate brine for the sodium brines it waits for (a wet item needs about 0.04 L of them)
        public static float MaxOutputKPa = 1500f;       // stop boiling while the steam line is above this pressure
    }
}
