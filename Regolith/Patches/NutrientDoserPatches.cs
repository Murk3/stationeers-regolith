using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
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
    /// The Nutrient Doser (DESIGN-NOTES-LIQUID-FEED.md): a bypass fertiliser tank on a liquid pipe, unpowered, with one
    /// slot for a stack of one salt. It dissolves the salt into the pipe's water, at most 5 g of salt a second, until the water holds that
    /// salt's feed strength, then waits. Mass is conserved: each mole of solution made takes its water from the pipe (epsomite brings seven
    /// of its nineteen itself). An item taken from the stack is held in the pot until it has all dissolved; that part is lost if the doser
    /// is taken down.
    /// </summary>
    internal static class NutrientDoser
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.NutrientDoserName);
        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        public const double GramsPerSecond = 5.0;
        public const float PipeLitres = 20f;   // what a plain liquid pipe holds; the donor tank's 100 L was too much to add to a line
        public const string SlotKey = "RegolithDoserSalt";

        public class Salt
        {
            public string Item, Solution;
            public double GramsPerItem;   // of the salt itself in one 100 g item
            public double MolarMass;      // of the salt
            public double Water;          // moles of water one mole of the solution carries
            public double CrystalWater;   // of those, what the item brings with it
            public double Target;         // grams of salt per litre of water
        }

        public static readonly Salt[] Salts =
        {
            new Salt { Item = ContentRegistry.NiterName, Solution = "regolith:potassium_nitrate_solution", GramsPerItem = 100, MolarMass = 101.15, Water = 17.76, Target = 0.71 },
            // Ca(NO3)2.4H2O: 69.48 g of the dry salt an item, and 4 of the solution's 7.52 waters. Target: N 98 mg/L, as niter's.
            new Salt { Item = ContentRegistry.CalciumNitrateName, Solution = "regolith:calcium_nitrate_solution", GramsPerItem = 69.48, MolarMass = 164.09, Water = 7.52, CrystalWater = 4, Target = 0.575 },
            new Salt { Item = ContentRegistry.CalciumNitrateAnhydrousName, Solution = "regolith:calcium_nitrate_solution", GramsPerItem = 100, MolarMass = 164.09, Water = 7.52, Target = 0.575 }, // the same salt, dry
            // A small top-up, as real recipes use it (half its nitrogen is ammonium). Target 0.09 g/L: the most before the plant rules harm growth.
            new Salt { Item = ContentRegistry.AmmoniumNitrateName, Solution = "regolith:ammonium_nitrate_solution", GramsPerItem = 100, MolarMass = 80.04, Water = 2.314, Target = 0.09 },
            // A small top-up too: the same ammonium as the ammonium nitrate top-up (1.124 mmol/L, 15.7 mg N/L), which brings 40 mg/L of chloride, under every chloride limit found (106 mg/L strictest).
            new Salt { Item = ContentRegistry.AmmoniumChlorideName, Solution = "regolith:ammonium_chloride_solution", GramsPerItem = 100, MolarMass = 53.49, Water = 7.98, Target = 0.06 },
            new Salt { Item = ContentRegistry.MonoammoniumPhosphateName, Solution = "regolith:monoammonium_phosphate_solution", GramsPerItem = 100, MolarMass = 115.04, Water = 17.3, Target = 0.058 },
            new Salt { Item = ContentRegistry.DiammoniumPhosphateName, Solution = "regolith:diammonium_phosphate_solution", GramsPerItem = 100, MolarMass = 132.09, Water = 12.64, Target = 0.066 },
            new Salt { Item = ContentRegistry.PotassiumSulphateName, Solution = "regolith:potassium_sulphate_solution", GramsPerItem = 100, MolarMass = 173.87, Water = 87.1, Target = 0.26 },
            new Salt { Item = ContentRegistry.SylviteName, Solution = "regolith:potassium_chloride_solution", GramsPerItem = 100, MolarMass = 74.55, Water = 12.17, Target = 0.22 },
            new Salt { Item = ContentRegistry.MagnesiumSulphateName, Solution = "regolith:magnesium_sulphate_solution", GramsPerItem = 100, MolarMass = 120.41, Water = 19, Target = 0.12 },
            // kieserite is MgSO4.H2O (138.4 g/mol), what the Crystalliser makes: 87.01 g of the salt an item, and 1 of the solution's 19 waters
            new Salt { Item = ContentRegistry.KieseriteName, Solution = "regolith:magnesium_sulphate_solution", GramsPerItem = 87.01, MolarMass = 120.41, Water = 19, CrystalWater = 1, Target = 0.12 },
            // epsomite is MgSO4.7H2O (246.5 g/mol): 48.85 g of the salt an item, and 7 of the solution's 19 waters
            new Salt { Item = ContentRegistry.EpsomiteName, Solution = "regolith:magnesium_sulphate_solution", GramsPerItem = 48.85, MolarMass = 120.41, Water = 19, CrystalWater = 7, Target = 0.12 },
        };

        public static Salt ByItem(int hash) => Salts.FirstOrDefault(s => Animator.StringToHash(s.Item) == hash);

        public class State
        {
            [JsonProperty("item")] public int Item;          // the salt being dissolved, by item hash
            [JsonProperty("grams")] public double Grams;     // of it still in the pot, as salt
            [JsonIgnore] public bool NoWater;
            [JsonIgnore] public float LogClock;
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _next;

        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                Instances[t.ReferenceId] = t;
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot() { lock (States) return States.Where(kv => kv.Value.Grams > 0).ToDictionary(kv => kv.Key, kv => kv.Value); }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear(); Instances.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        public static Slot SaltSlot(Thing t) => t?.Slots?.FirstOrDefault(s => s != null && s.StringKey == SlotKey);

        /// <summary>Grams of this salt the network lacks to reach its strength.</summary>
        private static double Lacking(Atmosphere a, Salt salt, out double water)
        {
            water = WaterChemistry.WaterMoles(a);
            double have = GasCoreGas.Moles(a, salt.Solution) * salt.MolarMass;
            return salt.Target * water * WaterChemistry.KgPerMolWater - have;
        }

        /// <summary>Atmosphere thread, once a tick for each doser: dissolve from what is in the pot.</summary>
        public static void Dose(Pipe pipe, float dt)
        {
            var state = For(pipe);
            var a = pipe.PipeNetwork?.Atmosphere;
            if (a == null) return;
            lock (a)
            lock (state)
            {
                state.NoWater = a.GasMixture.Water.Quantity.ToDouble() < 0.5;
                if (state.Grams <= 0) return;
                var salt = ByItem(state.Item);
                if (salt == null) { state.Grams = 0; return; }
                if (state.NoWater || a.TotalVolumeLiquids.ToFloat() > 0.99f * a.Volume.ToFloat()) return;
                double lacking = Lacking(a, salt, out _);
                if (lacking <= 0) return;
                double fromPipe = salt.Water - salt.CrystalWater;
                double free = a.GasMixture.Water.Quantity.ToDouble();
                double grams = Math.Min(Math.Min(lacking, GramsPerSecond * dt), Math.Min(state.Grams, 0.95 * free / fromPipe * salt.MolarMass));
                if (grams <= 1e-6) return;
                double moles = grams / salt.MolarMass;
                float kelvin = a.Temperature.ToFloat();
                if (!(kelvin > 1f)) kelvin = 293.15f;
                a.GasMixture.Water.Remove(new MoleQuantity(moles * fromPipe));
                GasCoreGas.Add(a, salt.Solution, (float)moles, kelvin);
                state.Grams -= grams;
                if (state.Grams < 1e-4) state.Grams = 0;
                state.LogClock += dt;
                if (state.LogClock >= 10f) { state.LogClock = 0f; Plugin.Debug($"Nutrient Doser {pipe.ReferenceId}: {salt.Item}, {state.Grams:0.#} g in the pot, water {free:0.#} mol."); }
            }
        }

        /// <summary>Main thread: when the pot is empty and the water lacks the slot's salt, take one item from the stack into the pot.</summary>
        public static void Tick()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            if (!GameManager.RunSimulation || GameManager.GameState != GameState.Running) return;
            List<Thing> all;
            lock (States) all = Instances.Values.ToList();
            foreach (var t in all)
            {
                if (t == null) continue;
                if (!(t is Pipe pipe) || pipe.PipeNetwork?.Atmosphere == null) continue;
                var state = For(pipe);
                var item = SaltSlot(pipe)?.Get<DynamicThing>();
                if (item == null) continue;
                var salt = ByItem(item.PrefabHash);
                if (salt == null) continue;
                lock (state) if (state.Grams > 0) continue;
                var a = pipe.PipeNetwork.Atmosphere;
                if (a.GasMixture.Water.Quantity.ToDouble() < 0.5 || Lacking(a, salt, out _) <= 0) continue; // nothing to do: the stack stays whole
                float quantity = item is Stackable stack ? stack.Quantity : 1f;
                lock (state) { state.Item = item.PrefabHash; state.Grams = salt.GramsPerItem; }
                if (quantity <= 1f || !(item is Stackable s)) OnServer.Destroy(item);
                else s.SetQuantity((int)(quantity - 1f));
                Plugin.Debug($"Nutrient Doser {pipe.ReferenceId}: took one {item.PrefabName} into the pot.");
            }
        }

        /// <summary>Prefab side: the salt slot under the lid. The in-line tank has no click zones of its own, so the settings come from the Water Purifier's switch.</summary>
        public static void InstallSlot(Structure st, List<Thing> sources, Vector3 at, Vector3 size)
        {
            try
            {
                if (st == null || SaltSlot(st) != null) return;
                var template = (sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureWaterPurifier") as Thing)?.Interactables
                    .FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (template == null) { Plugin.Log.LogWarning("[Regolith] Nutrient Doser: no click zone to copy settings from; no salt slot."); return; }
                var go = new GameObject("RegolithDoserSlot");
                go.transform.SetParent(st.transform, false);
                go.transform.localPosition = at;
                go.layer = template.Collider.gameObject.layer; go.tag = template.Collider.gameObject.tag;
                var box = go.AddComponent<BoxCollider>(); box.size = size; box.isTrigger = template.Collider.isTrigger;
                var slot = new Slot
                {
                    Type = Slot.Class.None, SpecificTypePrefabHashes = Salts.Select(s => Animator.StringToHash(s.Item)).ToArray(), Location = go.transform, Collider = box, Size = size,
                    IsInteractable = true, IsSwappable = true, StringKey = SlotKey, StringHash = Animator.StringToHash(SlotKey), HidesOccupant = true,
                };
                st.Slots.Add(slot);
                slot.Parent = st;
                var action = (InteractableType)Enum.Parse(typeof(InteractableType), "Slot" + st.Slots.Count);
                slot.Action = action;
                var zone = new Interactable { Parent = st, Collider = box, Action = action, Bounds = new Bounds(Vector3.zero, size), StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "" };
                st.Interactables.Add(zone);
                foreach (var bs in st.BuildStates) if (bs?.Interactables != null && !bs.Interactables.Contains(zone)) bs.Interactables.Add(zone);
                Plugin.Log.LogInfo($"[Regolith] Nutrient Doser: salt slot added ({action}) at {at:0.00}, click zone {size:0.00}, takes {slot.SpecificTypePrefabHashes.Length} salts.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Nutrient Doser salt slot not added: {e.GetType().Name}: {e.Message}"); }
        }

        public static string Describe(Pipe pipe)
        {
            var state = For(pipe);
            var item = SaltSlot(pipe)?.Get<DynamicThing>();
            double grams; int held;
            lock (state) { grams = state.Grams; held = state.Item; }
            var salt = grams > 0 ? ByItem(held) : item != null ? ByItem(item.PrefabHash) : null;
            if (salt == null) return Loc.T("RegolithDoserEmpty", "Empty: feed salt required");
            var sb = new StringBuilder();
            float stack = item is Stackable s ? s.Quantity : item != null ? 1f : 0f;
            sb.Append(Loc.T("RegolithDoserLeft", "Salt: {0} in the slot, {1:0} g in the pot", stack.ToString("0"), grams));
            // the pot's part item is finished before the slot is looked at again, so it can differ from what is loaded
            if (grams > 0) sb.Append(Loc.T("RegolithDoserDissolving", "\nDissolving: {0}", RegolithText.NameOf(held)));
            var a = pipe.PipeNetwork?.Atmosphere;
            if (a != null)
            {
                double water = WaterChemistry.WaterMoles(a);
                double strength = water > 0.5 ? GasCoreGas.Moles(a, salt.Solution) * salt.MolarMass / (water * WaterChemistry.KgPerMolWater) : 0;
                sb.Append(Loc.T("RegolithDoserStrength", "\nStrength {0:0.###} g/L, target {1:0.###} g/L", strength, salt.Target));
                if (a.GasMixture.Water.Quantity.ToDouble() < 0.5) sb.Append(Loc.T("RegolithDoserNoWater", "\nWaiting for water in the pipe."));
                else if (grams <= 0 && item == null) sb.Append(Loc.T("RegolithDoserRunDry", "\nOut of salt"));
            }
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(Pipe), nameof(Pipe.OnAtmosphericTick))]
    internal static class NutrientDoserTickPatch
    {
        private static void Postfix(Pipe __instance)
        {
            if (!NutrientDoser.Is(__instance) || !GameManager.RunSimulation || !__instance.IsStructureCompleted) return;
            NutrientDoser.Dose(__instance, AtmosphericsManager.Instance.TickSpeedSeconds);
        }
    }

    [HarmonyPatch(typeof(Pipe), nameof(Pipe.GetPassiveTooltip))]
    internal static class NutrientDoserTooltipPatch
    {
        private static void Postfix(Pipe __instance, ref PassiveTooltip __result)
        {
            if (!NutrientDoser.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            if (string.IsNullOrEmpty(__result.Title)) __result.Title = __instance.DisplayName;
            RegolithText.Append(ref __result, NutrientDoser.Describe(__instance));
        }
    }
}
