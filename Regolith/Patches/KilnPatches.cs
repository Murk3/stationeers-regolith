using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Basic Kiln, placeholder body: a copy of the vanilla Furnace (chute in and out, gas in and out, data).
    /// Items arrive on the chute and are handled on the server tick; the chemistry runs on the atmosphere tick:
    ///  - carbon fuel (coal ore, charcoal) is held in an internal buffer and burned with the chamber's oxygen
    ///    (C + O2 -> CO2), which is the kiln's only heat source;
    ///  - Limestone is held as charge and calcined (CaCO3 -> CaO + CO2) at a rate set by how far the CO2 pressure
    ///    is below the equilibrium pressure at the chamber temperature, so an unpumped kiln stalls;
    ///  - anything else passes through unchanged (the dwell penalty comes with step 3d).
    /// </summary>
    internal static class Kiln
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.KilnName);

        public static readonly int ElectricHash = Animator.StringToHash(ContentRegistry.ElectricKilnName);

        /// <summary>Either kiln: the Basic Kiln (coal-fired) or the Electric Kiln (electric heater, no fuel burning).</summary>
        public static readonly int ElectrolyserHash = Animator.StringToHash(ContentRegistry.ElectrolyserName);
        public static readonly int KrollHash = Animator.StringToHash(ContentRegistry.KrollName);
        public static readonly int AbsorberHash = Animator.StringToHash(ContentRegistry.GasAbsorberName);
        public static readonly int ChlorinatorHash = Animator.StringToHash(ContentRegistry.ChlorinatorName);
        public static readonly int AcidHash = Animator.StringToHash(ContentRegistry.AcidPlantName);
        public static readonly int ClausHash = Animator.StringToHash(ContentRegistry.ClausConverterName);
        public static readonly int HighPressureHash = Animator.StringToHash(ContentRegistry.HighPressureConverterName);
        public static readonly int MembraneHash = Animator.StringToHash(ContentRegistry.MembraneCellName), CoronaHash = Animator.StringToHash(ContentRegistry.CoronaGeneratorName);
        /// <summary>Groups whose machine reacts only while switched on and powered.</summary>
        public static bool PoweredOnly(string group) => group == "absorber" || group == "membrane" || group == "corona";

        public static bool Is(Thing t) => t != null && (t.PrefabHash == Hash || t.PrefabHash == ElectricHash || t.PrefabHash == ElectrolyserHash || t.PrefabHash == KrollHash || t.PrefabHash == ChlorinatorHash || t.PrefabHash == AcidHash || t.PrefabHash == ClausHash || t.PrefabHash == HighPressureHash || t.PrefabHash == AbsorberHash || t.PrefabHash == MembraneHash || t.PrefabHash == CoronaHash);

        /// <summary>Electric heater, no fuel: the Electric Kiln and the three Phase 6 reactors built on its body.</summary>
        public static bool IsElectric(Thing t) => Is(t) && t.PrefabHash != Hash;

        /// <summary>The recipe family a machine runs: kilns, "electrolyser", "kroll" or "acid".</summary>
        public static string Group(Thing t) => t == null ? KilnRecipes.KilnGroup : t.PrefabHash == ElectrolyserHash ? "electrolyser" : t.PrefabHash == KrollHash ? "kroll" : t.PrefabHash == ChlorinatorHash ? "chlorinator" : t.PrefabHash == AcidHash ? "acid" : t.PrefabHash == AbsorberHash ? "absorber" : t.PrefabHash == MembraneHash ? "membrane" : t.PrefabHash == CoronaHash ? "corona" : (t.PrefabHash == ClausHash || t.PrefabHash == HighPressureHash) ? "catalytic" : KilnRecipes.KilnGroup;

        /// <summary>Per kiln: the fuel buffer, items waiting to react (by input item), and products waiting to leave (by output item).</summary>
        public class State
        {
            [JsonProperty("fuel")] public float Fuel;                                                       // items of carbon fuel
            [JsonProperty("charges")] public Dictionary<int, float> Charges = new Dictionary<int, float>(); // input item hash -> items waiting to react
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>(); // output item hash -> items ready to leave
            [JsonProperty("fuelItem")] public int FuelItem;                                                 // prefab hash of the fuel last put in, so emptying the kiln can send it back as items
            [JsonProperty("target")] public float TargetKelvin;                                             // Electric Kiln: temperature the heater holds (0 = the default)
            [JsonIgnore] public bool BusInstalled, BusPresent; public float BusCondition, BusWearPending, BusLife = 7200f, BusPenalty = 0.35f; // Electrolyser bus bar (BusBarPatches.cs)
            [JsonIgnore] public float Reacted;                                                              // moles (or items) reacted per second on the last tick, for the logic Mode readout
            [JsonIgnore] public float MeltWatts;                                                            // Kroll Retort: melting electrodes power drawn on the last tick
            [JsonProperty("baked")] public bool Baked;                                                      // Kroll Retort: the sponge inside has had its vacuum bake
            [JsonIgnore] public float CastClock;                                                            // Kroll Retort: seconds the next ingot has been casting
            [JsonIgnore] public float HeaterWatts;                                                          // Electric Kiln: heater power drawn on the last tick
            [JsonIgnore] public float HeatShort;                                                            // joules this tick's reactions needed and the chamber did not hold: the heater pays them

            [JsonIgnore] public float LogClock;
            [JsonIgnore] public Dictionary<int, float> Stuck = new Dictionary<int, float>();                 // input hash -> seconds it has been unable to react
            [JsonIgnore] public bool Lit;                                                                   // set by the Activate button, cleared when the fire goes out

            // Locked: the chemistry changes these on the atmosphere thread while the tooltip and logic read the totals.
            [JsonIgnore] public float ChargeTotal { get { lock (this) return Charges.Values.Sum(); } }
            [JsonIgnore] public float PendingTotal { get { lock (this) return Pending.Values.Sum(); } }
            [JsonIgnore] public float PendingBest { get { lock (this) return Pending.Count == 0 ? 0f : Pending.Values.Max(); } }
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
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
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        public static bool IsFuel(DynamicThing t) => t is FuelOre;
    }

    /// <summary>Item handling, on the server tick: the same door and chute sequence as a Furnace, minus the melting.</summary>
    [HarmonyPatch(typeof(FurnaceBase), "OnServerImportTick")]
    internal static class KilnImportPatch
    {
        private static bool Prefix(FurnaceBase __instance)
        {
            if (!Kiln.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) return false;

            if (__instance.ExportingThing == null && __instance.IsNextImportReady) __instance.TryChuteImport();
            bool waiting = FeedBinHold.Waiting(__instance, __instance.ImportSlot); // a refused item sits in the open bin: do not shut the door on it
            if (!waiting && __instance.CanBeginImport) OnServer.Interact(__instance.InteractImport, 1);

            var state = Kiln.For(__instance);
            // The chemistry changes what is in the kiln on the atmosphere thread, holding the chamber and then the state; items go in and out here on
            // the main thread, so the same two are taken, in the same order (the other order could freeze the game).
            object chamber = (object)__instance.InternalAtmosphere ?? state;
            if (Kiln.Group(__instance) == "electrolyser") lock (state) BusBar.Tick(__instance, state);
            if (__instance.IsNextExportReady) lock (chamber) lock (state) EmitPending(__instance, state);

            if (__instance.IsImportClosed)
            {
                var thing = __instance.ImportingThing;
                if (waiting) OnServer.Interact(__instance.InteractImport, 0);
                else if (thing != null)
                {
                    lock (chamber) lock (state) TakeItem(__instance, state, thing);
                }
                else
                {
                    OnServer.Interact(__instance.InteractImport, 0);
                }
            }
            return false;
        }

        private const int IceUnitsPerTick = 5;
        private static readonly Reagents.ReagentMixture IceScratch = new Reagents.ReagentMixture(); // what a melting ice would smelt into: discarded

        /// <summary>True if the bed already holds some other catalyst than <paramref name="hash"/>; <paramref name="name"/> is its name.</summary>
        private static bool HeldOtherCatalyst(Kiln.State state, int hash, out string name)
        {
            name = null;
            foreach (var c in state.Charges)
                if (c.Key != hash && c.Value > 1e-3f && KilnRecipes.IsCatalyst("catalytic", c.Key)) { name = Prefab.Find<Thing>(c.Key)?.DisplayName ?? Loc.T("RegolithKilnAnotherCatalyst", "another catalyst"); return true; }
            return false;
        }

        private static void TakeItem(FurnaceBase kiln, Kiln.State state, DynamicThing thing)
        {
            // The game's own ingots are not stacks: their amount is Consumable.Quantity. Read as "one item", a whole stack of them was destroyed and counted as one.
            float qty = thing is Stackable stack ? stack.Quantity : thing is Ingot held0 ? held0.Quantity : 1f;
            if (thing is Ingot && qty < 1f) { if (kiln.IsNextExportReady) OnServer.MoveToSlot(thing, kiln.ExportSlot); return; } // less than one unit left: handed back
            if (Kiln.IsFuel(thing) && Kiln.Group(kiln) != "catalytic")
            {
                float room = KilnTuning.FuelCap - state.Fuel;
                // Full: the item waits in the OPEN bin and is tried again. Behind the shut door (as it was) a full fuel store locked the
                // bin, so no charge could be fed past the waiting fuel: the same fault as the Precast Plant's bin (FeedBinHold).
                if (room < 1f) { FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseFuelFull", "the fuel store is full"), 0, () => KilnTuning.FuelCap - state.Fuel >= 1f); return; }
                int taken = Take(thing, qty, room);
                state.Fuel += taken;
                state.FuelItem = thing.PrefabHash;
                Plugin.Debug($"Kiln {kiln.ReferenceId}: fuel buffer {state.Fuel:0.#} / {KilnTuning.FuelCap:0}.");
            }
            else if (KilnRecipes.TryGet(Kiln.Group(kiln), thing.PrefabHash, out var recipe))
            {
                float room = KilnTuning.ChargeCap - state.ChargeTotal;
                if (room < 1f) { FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseChamberFull", "the chamber is full"), 0, () => KilnTuning.ChargeCap - state.ChargeTotal >= 1f); return; }
                int taken = Take(thing, qty, room);
                state.Charges.TryGetValue(recipe.InputHash, out var have);
                state.Charges[recipe.InputHash] = have + taken;
                Plugin.Debug($"Kiln {kiln.ReferenceId}: charge {state.ChargeTotal:0.#} / {KilnTuning.ChargeCap:0} ({thing.PrefabName} for {recipe.Id}).");
            }
            else if (Kiln.Group(kiln) == "kroll" && thing.PrefabHash == Animator.StringToHash(ContentRegistry.TitaniumSpongeName))
            {
                // Sponge made elsewhere goes the same way as the retort's own: held, vacuum baked, melted and cast (it used to pass straight through).
                float room = KilnTuning.ChargeCap - state.PendingTotal;
                if (room < 1f) { FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseSpongeEnough", "the retort holds enough sponge"), 20); return; }
                int taken = Take(thing, qty, room);
                int sponge = thing.PrefabHash;
                state.Pending.TryGetValue(sponge, out var waitingSponge);
                state.Pending[sponge] = waitingSponge + taken;
                Plugin.Debug($"Kiln {kiln.ReferenceId}: took {taken} titanium sponge to bake, melt and cast.");
            }
            else if (Kiln.Group(kiln) == "catalytic" && !KilnRecipes.IsCatalyst("catalytic", thing.PrefabHash))
            {
                FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseOnlyCatalyst", "only a catalyst goes in this reactor's bed"), 0);
            }
            else if (Kiln.Group(kiln) == "catalytic" && HeldOtherCatalyst(state, thing.PrefabHash, out var heldName))
            {
                // One kind of catalyst in the bed at a time, as one mould in the Precast Plant: empty the bed (the emptying lever) before changing reaction.
                FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseBedHolds", "the bed holds {0}", heldName), 0);
            }
            else if (KilnRecipes.IsReagent(Kiln.Group(kiln), thing.PrefabHash))
            {
                state.Charges.TryGetValue(thing.PrefabHash, out var held);
                float room = Mathf.Min(KilnTuning.ChargeCap - state.ChargeTotal, KilnTuning.ReagentCap - held);
                if (room < 1f) { { int reagentHash = thing.PrefabHash; FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseHoldsEnough", "the kiln holds enough of it"), 0, () => { state.Charges.TryGetValue(reagentHash, out var nowHeld); return Mathf.Min(KilnTuning.ChargeCap - state.ChargeTotal, KilnTuning.ReagentCap - nowHeld) >= 1f; }); } return; } // a reagent waiting for its partner may not fill the whole chamber
                int taken = Take(thing, qty, room);
                state.Charges.TryGetValue(thing.PrefabHash, out var have);
                state.Charges[thing.PrefabHash] = have + taken;
                Plugin.Debug($"Kiln {kiln.ReferenceId}: charge {state.ChargeTotal:0.#} / {KilnTuning.ChargeCap:0} ({thing.PrefabName} as a reagent).");
            }
            else if (thing is Ice ice && kiln.InternalAtmosphere != null)
            {
                // Ice thrown in melts (or boils) into the chamber, a few units a tick, and waits in the door while the chamber is near its pressure limit.
                if (KilnSafety.Delta(kiln) > KilnTuning.RatingFor(kiln) * 0.8f) { FeedBinHold.Refuse(kiln, kiln.InteractImport, thing, Loc.T("RegolithKilnRefuseNearPressureLimit", "the chamber is near its pressure limit"), 20); return; }
                int units = Mathf.Min((int)ice.Quantity, IceUnitsPerTick);
                for (int i = 0; i < units && ice.Quantity > 0; i++) ice.Smelt(kiln.InternalAtmosphere, IceScratch);
                if (ice.Quantity <= 0) OnServer.Destroy(thing);
                Plugin.Debug($"Kiln {kiln.ReferenceId}: melted {units} {thing.PrefabName} into the chamber.");
            }
            else if (kiln.IsNextExportReady)
            {
                Plugin.Debug($"Kiln {kiln.ReferenceId}: passing {thing.PrefabName} through (no recipe).");
                OnServer.MoveToSlot(thing, kiln.ExportSlot);
            }
        }

        /// <summary>Take up to <paramref name="room"/> items from the stack; the rest stays in the door until there is space. Returns how many were taken.</summary>
        private static int Take(DynamicThing thing, float qty, float room)
        {
            int take = Mathf.FloorToInt(Mathf.Min(qty, room));
            if (take >= qty) OnServer.Destroy(thing);
            else if (thing is Stackable stack) stack.SetQuantity((int)(qty - take));
            else if (thing is Ingot bar) bar.Quantity = qty - take;
            else OnServer.Destroy(thing);
            return take;
        }

        /// <summary>Send out the product with the most waiting, of those that have a full stack or have waited long enough (FullStacks.Waits).</summary>
        private static void EmitPending(FurnaceBase kiln, Kiln.State state)
        {
            int best = 0;
            float most = 0f;
            // The retort never lets sponge out: it is baked, melted and cast into an ingot inside (KrollRetort); ingots leave one per casting.
            int sponge = kiln.PrefabHash == Kiln.KrollHash ? Animator.StringToHash(ContentRegistry.TitaniumSpongeName) : 0;
            int ingot = sponge != 0 ? Animator.StringToHash(ContentRegistry.TitaniumIngotName) : 0;
            if (ingot != 0 && state.Pending.TryGetValue(ingot, out var cast) && cast >= 1f && state.CastClock >= KilnTuning.CastSeconds)
            {
                var ingotPrefab = Prefab.Find<Ore>(ingot);
                if (ingotPrefab != null && kiln.ExportSlot != null && kiln.ExportSlot.Occupant == null)
                {
                    var bar = Thing.Create<Ore>(ingotPrefab, kiln.ExportConnection.Transform);
                    bar.ParentSlot = null; bar.SetQuantity(1);
                    OnServer.MoveToSlot(bar, kiln.ExportSlot);
                    state.Pending[ingot] = cast - 1f; state.CastClock = 0f;
                    Plugin.Debug($"Kiln {kiln.ReferenceId}: cast 1 titanium ingot.");
                    return;
                }
            }
            bool crowded = state.PendingTotal >= KilnTuning.ChargeCap; // waiting products count against the retort's room for sponge
            foreach (var kv in state.Pending)
                if (kv.Key != sponge && kv.Key != ingot && (!FullStacks.Waits(kiln, kv.Key, kv.Value) || crowded) && kv.Value > most) { most = kv.Value; best = kv.Key; }
            if (best == 0 || most < 1f) return;

            var prefab = Prefab.Find<Stackable>(best);
            var metal = prefab == null ? Prefab.Find<Ingot>(best) : null; // a vanilla ingot (silicon from sand)
            if (metal != null)
            {
                int bars = Mathf.Min(Mathf.FloorToInt(most), (int)metal.MaxQuantity);
                var made = Thing.Create<Ingot>(metal, kiln.ExportConnection.Transform);
                made.ParentSlot = null;
                made.Quantity = bars;
                OnServer.MoveToSlot(made, kiln.ExportSlot);
                state.Pending[best] = most - bars;
                FullStacks.Sent(kiln, best);
                Plugin.Debug($"Kiln {kiln.ReferenceId}: output {bars} {metal.PrefabName}.");
                return;
            }
            if (prefab == null)
            {
                Plugin.Log.LogError($"[Regolith] Kiln cannot find the product prefab {best}.");
                state.Pending.Remove(best);
                return;
            }
            int qty = Mathf.Min(Mathf.FloorToInt(most), (int)prefab.MaxQuantity);
            var ore = Thing.Create<Stackable>(prefab, kiln.ExportConnection.Transform); // any stackable product (an ore, or a vanilla item such as glass sheets)
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            OnServer.MoveToSlot(ore, kiln.ExportSlot);
            state.Pending[best] = most - qty;
            FullStacks.Sent(kiln, best);
            Plugin.Debug($"Kiln {kiln.ReferenceId}: output {qty} {prefab.PrefabName}.");
        }
    }

    /// <summary>The chemistry, on the atmosphere tick (the same thread the Furnace's own gas handling uses).</summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.OnAtmosphericTick))]
    internal static class KilnAtmosphereTickPatch
    {
        private static void Postfix(FurnaceBase __instance)
        {
            if (!Kiln.Is(__instance) || !__instance.IsStructureCompleted) return;
            var atmosphere = __instance.InternalAtmosphere;
            if (atmosphere == null) return;
            var state = Kiln.For(__instance);
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;

            lock (atmosphere)
            lock (state)
            {
                // An electric heater works either side of the reactions: it brings the chamber up to its target first, then replaces what they took.
                bool electric = Kiln.IsElectric(__instance);
                var heater = electric ? Heater.Start(__instance, atmosphere, state, dt) : default(Heater);
                float burned = electric ? 0f : Burn(atmosphere, state, dt);
                state.HeatShort = 0f;
                float reacted = Kiln.PoweredOnly(Kiln.Group(__instance)) && !(__instance.OnOff && __instance.Powered) ? 0f : React(atmosphere, state, Kiln.Group(__instance), dt); // the absorber reacts only while switched on and powered
                if ((Kiln.Group(__instance) != "catalytic" && !Kiln.PoweredOnly(Kiln.Group(__instance))) || (__instance.OnOff && (!Kiln.PoweredOnly(Kiln.Group(__instance)) || __instance.Powered))) reacted += ReactGas(atmosphere, state, Kiln.Group(__instance), dt, __instance.ReferenceId, KilnTuning.RatingFor(__instance)); // the converter reacts only while switched on (its switch isolates the bed)
                state.Reacted = dt > 0f ? reacted / dt : 0f;
                if (electric)
                {
                    burned = heater.Finish(atmosphere, state, dt) / 1000f;
                    if (__instance.PrefabHash == Kiln.KrollHash && __instance is AdvancedFurnace retort) KrollRetort.BakeTick(retort, dt); // read straight after the heater, so a bed held at its target counts
                }
                EjectStuck(state, Kiln.Group(__instance), atmosphere.Temperature.ToFloat(), dt);

                state.LogClock += dt;
                if (state.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
                {
                    state.LogClock = 0f;
                    float t = atmosphere.Temperature.ToFloat();
                    Plugin.Debug($"Kiln {__instance.ReferenceId}: {t:0} K, fuel {state.Fuel:0.##}, charge {state.ChargeTotal:0.##}, products waiting {state.PendingTotal:0.##}, O2 {atmosphere.GasMixture.Oxygen.Quantity.ToFloat():0.#} mol, CO2 {atmosphere.GasMixture.CarbonDioxide.Quantity.ToFloat():0.#} mol, steam {atmosphere.GasMixture.Steam.Quantity.ToFloat():0.#} mol (burned {burned:0.###}, reacted {reacted:0.###} this tick). {GasInventory(atmosphere, Kiln.Group(__instance))}");
                }
            }
        }

        /// <summary>
        /// An electric machine's heater for one tick. It puts in no more than brings the chamber to its target, and draws what it gives: into the chamber, and into
        /// reactions that needed more heat than a thin chamber held. (It used to put in a whole tick of power whenever below target, which threw a thinly filled
        /// chamber thousands of kelvin past it.)
        /// </summary>
        private struct Heater
        {
            private bool on, powered;
            private float target, budget, given;

            public static Heater Start(FurnaceBase kiln, Atmosphere atmosphere, Kiln.State state, float dt)
            {
                var h = new Heater();
                if (!kiln.OnOff) return h;
                string group = Kiln.Group(kiln);
                float watts = KilnTuning.HeaterWatts(group);
                if (watts <= 0f) return h; // the Claus Converter has no heater: its gas has to arrive at temperature
                // Heat needs something to heat: an empty chamber has no heat capacity. Nothing is made for it (the mole of argon the heater used to add is gone):
                // pipe gas in, or feed ice, which melts into the chamber. A pumped-down trace counts. Nothing is drawn while there is nothing to heat.
                if (ChamberEmpty(atmosphere)) return h;
                h.on = true;
                h.powered = kiln.Powered;
                h.target = state.TargetKelvin > 0f ? state.TargetKelvin : KilnTuning.DefaultTarget(group);
                h.budget = watts * dt;
                if (h.powered) h.given = TopUp(atmosphere, h.target, h.budget);
                return h;
            }

            /// <summary>After the reactions: pay what they were short of, bring the chamber back to its target, and set the load. Returns the joules given this tick.</summary>
            public float Finish(Atmosphere atmosphere, Kiln.State state, float dt)
            {
                float load = 0f;
                if (on && powered)
                {
                    given += Mathf.Min(budget - given, state.HeatShort);
                    given += TopUp(atmosphere, target, budget - given);
                    load = given;
                }
                // The load is asked for whether or not the machine is powered. If it dropped to zero while the network could not supply it, the network would power
                // the machine up again, the load would come back, and the machine would flicker on and off (seen as several machines cycling).
                else if (on) load = Mathf.Min(budget, Needed(atmosphere, target));
                state.HeaterWatts = dt > 0f ? load / dt : 0f;
                return given;
            }
        }

        /// <summary>Joules that bring the chamber to the target: nothing at or above it. A hundredth of a kelvin is added so that rounding cannot leave it just short.</summary>
        private static float Needed(Atmosphere atmosphere, float target)
        {
            float t = atmosphere.Temperature.ToFloat();
            return t >= target ? 0f : (float)atmosphere.GasMixture.HeatCapacity.ToDouble() * (target + 0.01f - t);
        }

        private static float TopUp(Atmosphere atmosphere, float target, float left)
        {
            float joules = Mathf.Min(left, Needed(atmosphere, target));
            if (joules <= 0f) return 0f;
            atmosphere.GasMixture.AddEnergy(new MoleEnergy(joules));
            return joules;
        }

        /// <summary>
        /// A reaction's heat. One that takes heat (a positive figure) takes it from the chamber, noting what the chamber did not hold; one that gives heat off (a negative
        /// figure) puts it into the chamber (it used to go to RemoveEnergy, which ignores it, so the heat was lost).
        /// </summary>
        private static void TakeHeat(Atmosphere atmosphere, Kiln.State state, float joules)
        {
            if (joules < 0f) { atmosphere.GasMixture.AddEnergy(new MoleEnergy(-joules)); return; }
            float got = (float)atmosphere.GasMixture.RemoveEnergy(new MoleEnergy(joules)).ToDouble();
            if (joules > got) state.HeatShort += joules - got;
        }

        /// <summary>
        /// The most units of a heat-giving reaction that may run now: what brings the chamber to the recipe's top temperature and no further.
        /// The chamber's heat capacity after the reaction is the one that counts, so the gases it uses up and makes are allowed for. A recipe that takes heat, or has
        /// no top temperature (ammonium nitrate's breakdown runs away, as it does in reality), is not limited.
        /// </summary>
        private static float HeatRoom(Atmosphere atmosphere, KilnRecipe r, float top, float kelvin)
        {
            if (r.Enthalpy >= 0f || float.IsPositiveInfinity(top)) return float.MaxValue;
            float rise = top - TopMarginKelvin - kelvin;
            if (rise <= 0f) return 0f;
            float change = 0f; // heat capacity the chamber gains with each unit, J/K
            foreach (var gas in r.GasOut) change += gas.Value * Gases.HeatPerMole(gas.Key);
            foreach (var need in r.GasIn) change -= need.Value * Gases.HeatPerMole(need.Key);
            float perUnit = -r.Enthalpy - change * rise; // the part of a unit's heat that the capacity it brings does not soak up
            return perUnit <= 0f ? float.MaxValue : (float)atmosphere.GasMixture.HeatCapacity.ToDouble() * rise / perUnit;
        }

        /// <summary>Held back under the top temperature, so that rounding cannot put the chamber past it (a recipe above its top does not run, and its charge is in time sent back out).</summary>
        private const float TopMarginKelvin = 0.05f;

        /// <summary>The least gas and liquid, in moles, the heater counts as something to heat: a pumped-down trace counts.</summary>
        private const float HeatableMoles = 0.01f;

        /// <summary>True when the chamber holds nothing worth heating. Liquids count: melted ice is something to heat.</summary>
        internal static bool ChamberEmpty(Atmosphere atmosphere) => atmosphere.GasMixture.GetTotalMolesGassesAndLiquids.ToFloat() < HeatableMoles;

        /// <summary>C + O2 -> CO2, limited by the fuel buffer, the burn rate and the oxygen present. Needs a spark or ignition temperature.</summary>
        private static float Burn(Atmosphere atmosphere, Kiln.State state, float dt)
        {
            if (state.Fuel <= 0f) { state.Lit = false; return 0f; }
            float t = atmosphere.Temperature.ToFloat();
            if (!state.Lit && !atmosphere.Sparked && t < KilnTuning.IgnitionKelvin) return 0f;

            float oxygen = atmosphere.GasMixture.Oxygen.Quantity.ToFloat();
            if (oxygen < 0.05f) { state.Lit = false; return 0f; } // starved: the fire goes out and needs relighting

            // Plenty of oxygen: C + O2 -> CO2. Starved: 2 C + O2 -> 2 CO, which uses half the oxygen and releases less heat.
            float total = atmosphere.GasMixture.GetTotalMolesGasses.ToFloat();
            float fraction = total > 0f ? oxygen / total : 0f;
            float span = Mathf.Max(0.001f, KilnTuning.OxygenRichFraction - KilnTuning.OxygenStarvedFraction);
            float toCo2 = CoalGas.IsAvailable ? Mathf.Clamp01((fraction - KilnTuning.OxygenStarvedFraction) / span) : 1f;
            float oxygenPerCarbon = toCo2 + 0.5f * (1f - toCo2);

            float mol = Mathf.Min(KilnTuning.BurnMolesPerSecond * dt, state.Fuel * KilnTuning.FuelMolesPerUnit, oxygen * 0.9f / oxygenPerCarbon);
            if (mol <= 1e-4f) return 0f;

            atmosphere.GasMixture.Oxygen.Remove(new MoleQuantity(mol * oxygenPerCarbon));
            atmosphere.GasMixture.CarbonDioxide.Add(new MoleQuantity(mol * toCo2), MoleEnergy.Zero);
            if (toCo2 < 1f) CoalGas.Add(atmosphere, mol * (1f - toCo2), t);
            atmosphere.GasMixture.AddEnergy(new MoleEnergy(mol * (toCo2 * KilnTuning.CarbonEnergyPerMole + (1f - toCo2) * KilnTuning.CarbonEnergyPerMoleCO)));
            state.Fuel = Mathf.Max(0f, state.Fuel - mol / KilnTuning.FuelMolesPerUnit);
            return mol;
        }

        /// <summary>
        /// Charge that cannot react does not block the kiln for ever: a reagent with nothing to react with, or an input held back for
        /// want of its co-reactant while the kiln is hot enough, is sent out unchanged after a while (like clearing a furnace).
        /// </summary>
        private static void EjectStuck(Kiln.State state, string group, float kelvin, float dt)
        {
            const float Patience = 45f;
            foreach (var hash in new List<int>(state.Charges.Keys))
            {
                float items = state.Charges[hash];
                if (items <= 1e-3f) { state.Stuck.Remove(hash); continue; }

                if (KilnRecipes.IsCatalyst(group, hash)) { state.Stuck.Remove(hash); continue; } // a catalyst bed is kept, not sent back out
                bool stuck = false;
                if (!KilnRecipes.TryGet(group, hash, out _))
                {
                    // A pure reagent: stuck unless some recipe that uses it has main input waiting.
                    stuck = true;
                    foreach (var other in new List<int>(state.Charges.Keys))
                    {
                        if (state.Charges[other] <= 1e-3f) continue;
                        foreach (var r in KilnRecipes.ForInput(group, other)) if (r.WithHashes.ContainsKey(hash) || r.FluxHashes.ContainsKey(hash)) { stuck = false; break; }
                        if (!stuck) break;
                    }
                }
                else
                {
                    // A main input: stuck if it is hot enough for every recipe it has but they all lack their co-reactant.
                    bool anyCanRun = false;
                    foreach (var r in KilnRecipes.ForInput(group, hash))
                    {
                        if (kelvin > r.MaxKelvin) continue;                    // too hot for this one (the scrubber stops at 1,473 K)
                        if (kelvin < r.MinKelvin) { anyCanRun = true; break; } // still heating up: not stuck
                        bool supplied = true;
                        foreach (var w in r.WithHashes) { state.Charges.TryGetValue(w.Key, out var stock); if (stock <= 1e-3f) supplied = false; }
                        if (supplied) { anyCanRun = true; break; }
                    }
                    stuck = !anyCanRun;
                }

                if (!stuck) { state.Stuck.Remove(hash); continue; }
                state.Stuck.TryGetValue(hash, out var waited);
                waited += dt;
                if (waited < Patience) { state.Stuck[hash] = waited; continue; }

                state.Stuck.Remove(hash);
                state.Charges[hash] = 0f;
                state.Pending.TryGetValue(hash, out var waiting);
                state.Pending[hash] = waiting + items;
                Plugin.Debug($"Kiln: {items:0.#} of item {hash} could not react; sending it back out.");
            }
        }

        /// <summary>
        /// Gas-only recipes (the Acid Plant): consume the gases in the chamber and make others, in a temperature window like a catalyst bed's.
        /// The rate is moles of reaction per second; the conversion falls linearly over rampKelvin either side of the window.
        /// </summary>
        /// <summary>Why a converter that is in its window and has a catalyst is still not reacting: for each recipe its bed runs, the first thing that stops it (a temperature or pressure outside its own window, a vessel rating, or a feed gas short in the chamber, with the moles it holds).</summary>
        /// <summary>The chamber's moles of every gas the group's gas-only recipes take in (and the chamber's pressure), for the verbose log: "SO2 3.1, hydrogen 0 (5.2 kPa)".</summary>
        private static string GasInventory(Atmosphere atmosphere, string group)
        {
            var keys = new List<string>();
            foreach (var r in KilnRecipes.GasRecipes(group)) foreach (var k in r.GasIn.Keys) if (!keys.Contains(k)) keys.Add(k);
            if (keys.Count == 0) return "";
            var parts = new List<string>();
            foreach (var k in keys) parts.Add($"{GasLabel(k)} {Gases.Moles(atmosphere, k):0.##}");
            return $"[feeds: {string.Join(", ", parts)}; {atmosphere.PressureGassesAndLiquids.ToFloat():0} kPa]";
        }

        internal static string WhyIdle(FurnaceBase kiln, List<KilnRecipe> recipes, float kelvin, float kPa)
        {
            var atmosphere = kiln.InternalAtmosphere;
            float rating = KilnTuning.RatingFor(kiln);
            var lines = new List<string>();
            foreach (var r in recipes)
            {
                string why = null;
                float ramp = Mathf.Max(1f, r.RampKelvin);
                if (kelvin < r.MinKelvin - ramp || kelvin > r.MaxKelvin + ramp) why = Loc.T("RegolithKilnIdleKelvinOutside", "{0:0} K is outside its {1:0} to {2:0} K", kelvin, r.MinKelvin, r.MaxKelvin);
                else if (kPa > r.MaxKPa || kPa < r.MinKPa) why = Loc.T("RegolithKilnIdleKPaOutside", "{0:0} kPa is outside its {1:0} to {2:0} kPa", kPa, r.MinKPa, r.MaxKPa);
                else if (r.MinRating > rating) why = Loc.T("RegolithKilnIdleVesselRating", "the vessel is rated {0:0} kPa, it needs {1:0}", rating, r.MinRating);
                else if (atmosphere != null)
                {
                    var short_ = new List<string>();
                    lock (atmosphere)
                        foreach (var need in r.GasIn)
                        {
                            float have = Gases.Moles(atmosphere, need.Key);
                            if (have < 0.01f) short_.Add(Loc.T("RegolithKilnIdleGasHeld", "{0} ({1:0.###} mol)", GasLabel(need.Key), have));
                        }
                    if (short_.Count > 0) why = Loc.T("RegolithKilnIdleNoGas", "no {0} in the chamber", string.Join(Loc.T("RegolithKilnIdleOr", " or "), short_));
                }
                lines.Add(Loc.T("RegolithKilnIdleRecipeLine", "  {0}: {1}", KilnRecipes.NameOf(r), why ?? Loc.T("RegolithKilnIdleShouldRun", "feed too thin or slow")));
            }
            return Loc.T("RegolithKilnIdleHeader", "\nIdle: nothing its catalyst bed runs can go ahead:\n{0}", string.Join("\n", lines));
        }

        private static string GasLabel(string key) => Gases.Label(key);

        private static float ReactGas(Atmosphere atmosphere, Kiln.State state, string group, float dt, long id, float rating)
        {
            var list = KilnRecipes.GasRecipes(group);
            if (list.Count == 0) return 0f;
            float t = atmosphere.Temperature.ToFloat();
            float done = 0f, window = 0f;
            foreach (var r in list)
            {
                if (r.MinRating > rating) continue; // a recipe that needs a high-pressure vessel runs only in a machine rated for it (ammonia synthesis)
                if (r.Excess != null && Gases.Moles(atmosphere, r.Excess.Gas) < r.Excess.Ratio * Gases.Moles(atmosphere, r.Excess.Over)) continue;
                float kPa = atmosphere.PressureGassesAndLiquids.ToFloat();
                if (kPa < r.MinKPa || kPa > r.MaxKPa) continue; // outside the recipe's pressure window the reaction does not run
                float ramp = Mathf.Max(1f, r.RampKelvin);
                float w = 1f;
                if (t < r.MinKelvin) w = (t - (r.MinKelvin - ramp)) / ramp;
                else if (t > r.MaxKelvin) w = (r.MaxKelvin + ramp - t) / ramp;
                w = Mathf.Clamp01(w);
                if (w <= 0f) continue;
                float units = r.Rate * w * dt;
                if (r.Eq != null) units *= Mathf.Clamp01(1f - Gases.PartialKPa(atmosphere, r.Eq.Gas, t) / r.EquilibriumKPa(t)); // held back by a product's pressure, as an item recipe is (water boiling off a melt)
                // A catalyst bed: the most active catalyst held sets the speed, and the reaction wears it away; with none held the recipe does not run.
                int bed = 0; KilnRecipe.CatalystSpec spec = null;
                if (r.CatalystHashes.Count > 0)
                {
                    foreach (var c in r.CatalystHashes)
                        if (state.Charges.TryGetValue(c.Key, out var held) && held > 1e-4f && (spec == null || c.Value.Activity > spec.Activity)) { bed = c.Key; spec = c.Value; }
                    if (spec == null) continue;
                    units = Mathf.Min(units * spec.Activity, state.Charges[bed] * spec.Life);
                }
                foreach (var need in r.GasIn) if (need.Value > 0f) units = Mathf.Min(units, Gases.Moles(atmosphere, need.Key) * 0.9f / need.Value);
                if (r.Cap != null && r.Cap.Gas != null && r.GasOut.TryGetValue(r.Cap.Gas, out var capOut) && capOut > 0f)
                {
                    // the equilibrium limit: stop once the product has reached its share of the sulphur (or whatever the recipe counts) in the chamber
                    float have = Gases.Moles(atmosphere, r.Cap.Gas), all = have;
                    foreach (var other in r.Cap.Of) all += Gases.Moles(atmosphere, other);
                    units = Mathf.Min(units, Mathf.Max(0f, (r.Cap.Max * all - have) / capOut));
                }
                float now = atmosphere.Temperature.ToFloat(); // an earlier recipe this tick may have moved it
                units = Mathf.Min(units, HeatRoom(atmosphere, r, r.MaxKelvin + ramp, now)); // a gas recipe still runs, ever slower, up to its window's ramp above the top
                if (units <= 1e-5f) continue;
                if (spec != null) state.Charges[bed] = Mathf.Max(0f, state.Charges[bed] - units / Mathf.Max(1f, spec.Life));
                foreach (var need in r.GasIn) Gases.Remove(atmosphere, need.Key, units * need.Value);
                foreach (var gas in r.GasOut) Gases.Add(atmosphere, gas.Key, units * gas.Value, now);
                foreach (var product in r.SolidOut)
                {
                    // solid products of a gas reaction (carbon from methane or carbon monoxide) wait in the machine and leave by the output, like a kiln's
                    int h = Animator.StringToHash(product.Key);
                    state.Pending.TryGetValue(h, out var waiting);
                    state.Pending[h] = waiting + units * product.Value;
                }
                TakeHeat(atmosphere, state, units * r.Enthalpy);
                done += units; window = Mathf.Max(window, w);
            }
            lock (KilnGasReactions.Last) KilnGasReactions.Last[id] = (dt > 0f ? done / dt : 0f, window);
            return done;
        }

        internal static bool Protected(Atmosphere a, KilnRecipe.AtmosphereRule rule)
        {
            float gas = Gases.Moles(a, rule.Gas);
            return gas >= rule.Moles - 1e-4f && gas >= rule.Ratio * Gases.Moles(a, rule.Over) - 1e-3f;
        }

        /// <summary>Items this recipe can take before the gas falls under its share of the other: what it uses of the gas and gives of the other both count.</summary>
        private static float ProtectedRoom(Atmosphere a, KilnRecipe r)
        {
            var rule = r.Atmosphere;
            r.GasIn.TryGetValue(rule.Gas, out var gasUsed); r.GasOut.TryGetValue(rule.Gas, out var gasMade);
            r.GasOut.TryGetValue(rule.Over, out var overMade); r.GasIn.TryGetValue(rule.Over, out var overUsed);
            float perItem = gasUsed - gasMade + rule.Ratio * (overMade - overUsed);
            return perItem <= 0f ? float.PositiveInfinity : Mathf.Max(0f, Gases.Moles(a, rule.Gas) - rule.Ratio * Gases.Moles(a, rule.Over)) / perItem;
        }

        /// <summary>The ingredients held for recipes marked to go first, while each of those has all it needs in the charge; null when there are none.</summary>
        private static HashSet<int> Reserved(Kiln.State state, string group)
        {
            HashSet<int> held = null;
            foreach (var hash in state.Charges.Keys)
                foreach (var r in KilnRecipes.ForInput(group, hash))
                {
                    if (!r.First || !(state.Charges[hash] > 1e-3f)) continue;
                    bool all = true;
                    foreach (var w in r.WithHashes) if (!state.Charges.TryGetValue(w.Key, out var stock) || !(stock > 1e-3f)) { all = false; break; }
                    if (!all) continue;
                    if (held == null) held = new HashSet<int>();
                    held.Add(hash);
                    foreach (var w in r.WithHashes) held.Add(w.Key);
                }
            return held;
        }

        private static bool Takes(KilnRecipe r, HashSet<int> reserved)
        {
            if (reserved.Contains(r.InputHash)) return true;
            foreach (var w in r.WithHashes) if (reserved.Contains(w.Key)) return true;
            return false;
        }

        /// <summary>
        /// Run every recipe that has charge: taking or giving its heat, releasing its gases at the chamber temperature, with the rate falling
        /// to zero as the limiting gas reaches its equilibrium pressure.
        /// </summary>
        private static float React(Atmosphere atmosphere, Kiln.State state, string group, float dt)
        {
            if (state.Charges.Count == 0) return 0f;
            // The Electrolyser needs its bus bar (when the port exists): none or worn out stops the cell, and a worn bar costs energy.
            float busFactor = 1f; bool busWears = false;
            if (group == "electrolyser" && state.BusInstalled)
            {
                if (!state.BusPresent || state.BusCondition <= 0f) return 0f;
                busFactor = 1f + state.BusPenalty * (1f - state.BusCondition); busWears = true;
            }
            float t = atmosphere.Temperature.ToFloat();
            float chamberKPa = atmosphere.PressureGassesAndLiquids.ToFloat();
            float done = 0f;
            var reserved = Reserved(state, group);

            foreach (var hash in new List<int>(state.Charges.Keys))
            {
                foreach (var r in KilnRecipes.ForInput(group, hash))
                {
                if (reserved != null && !r.First && Takes(r, reserved)) continue;
                float items = state.Charges.TryGetValue(hash, out var cur) ? cur : 0f;
                if (items <= 0f || t < r.MinKelvin || t > r.MaxKelvin || chamberKPa < r.MinKPa || chamberKPa > r.MaxKPa) continue;
                bool airTight = true;
                foreach (var limit in r.GasMax) if (Gases.Moles(atmosphere, limit.Key) > limit.Value) { airTight = false; break; }
                if (!airTight) continue;
                foreach (var need in r.GasMin) if (Gases.Moles(atmosphere, need.Key) < need.Value) { airTight = false; break; }
                if (!airTight) continue;
                if (r.Atmosphere != null && Protected(atmosphere, r.Atmosphere) != r.Atmosphere.Holds) continue;

                float factor = 1f;
                if (r.Eq != null)
                    factor = Mathf.Clamp01(1f - Gases.PartialKPa(atmosphere, r.Eq.Gas, t) / r.EquilibriumKPa(t));
                float units = Mathf.Min(items, r.Rate * factor * dt);
                bool fluxed = true;                                                  // the optional flux (cryolite) is on hand for this tick, else the recipe runs slower
                foreach (var f in r.FluxHashes) { state.Charges.TryGetValue(f.Key, out var fs); if (fs < f.Value * units) fluxed = false; }
                if (!fluxed) units = Mathf.Min(items, r.Rate * factor * dt * r.FluxRate);
                foreach (var w in r.WithHashes)
                {
                    state.Charges.TryGetValue(w.Key, out var stock);
                    if (w.Value > 0f) units = Mathf.Min(units, stock / w.Value); // limited by the co-reactant on hand
                }
                foreach (var need in r.GasIn)
                    if (need.Value > 0f) units = Mathf.Min(units, Gases.Moles(atmosphere, need.Key) * 0.9f / need.Value); // limited by what is there
                if (r.FuelPerItem > 0f) units = Mathf.Min(units, state.Fuel / r.FuelPerItem);                         // and by the carbon on hand
                if (r.Atmosphere != null && r.Atmosphere.Holds) units = Mathf.Min(units, ProtectedRoom(atmosphere, r)); // and by what keeps its atmosphere in proportion
                float now = atmosphere.Temperature.ToFloat(); // an earlier recipe this tick may have moved it
                units = Mathf.Min(units, HeatRoom(atmosphere, r, r.MaxKelvin, now));                                  // and, giving heat off, by the room under its top temperature
                if (units <= 1e-5f) continue;

                foreach (var need in r.GasIn) Gases.Remove(atmosphere, need.Key, units * need.Value);
                foreach (var gas in r.GasOut) Gases.Add(atmosphere, gas.Key, units * gas.Value, now);
                TakeHeat(atmosphere, state, units * r.Enthalpy * busFactor);
                if (busWears) state.BusWearPending += dt * 100f / Mathf.Max(60f, state.BusLife) * Mathf.Clamp01(units / Mathf.Max(1e-6f, r.Rate * dt));

                state.Charges[hash] = items - units;
                if (r.FuelPerItem > 0f) state.Fuel = Mathf.Max(0f, state.Fuel - units * r.FuelPerItem);
                foreach (var w in r.WithHashes) state.Charges[w.Key] = Mathf.Max(0f, state.Charges[w.Key] - units * w.Value);
                if (fluxed) foreach (var f in r.FluxHashes) state.Charges[f.Key] = Mathf.Max(0f, state.Charges[f.Key] - units * f.Value);
                foreach (var product in r.SolidOut)
                {
                    int h = Animator.StringToHash(product.Key);
                    state.Pending.TryGetValue(h, out var waiting);
                    state.Pending[h] = waiting + units * product.Value;
                }
                done += units;
                }
            }
            return done;
        }
    }

    internal static class KilnGasReactions
    {
        /// <summary>What the last tick of each gas-only reactor (Acid Plant) did, for its tooltip: moles of reaction per second and the conversion.</summary>
        public static readonly Dictionary<long, (float Rate, float Conversion)> Last = new Dictionary<long, (float, float)>();
    }


    /// <summary>Show the kiln's buffers on the chamber tooltip.</summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.GetPassiveTooltip))]
    internal static class KilnTooltipPatch
    {
        private static void Postfix(FurnaceBase __instance, ref PassiveTooltip __result)
        {
            if (!Kiln.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = Kiln.For(__instance);
            if (__instance.InternalAtmosphere != null)
            {
                float p = KilnSafety.Delta(__instance);
                float working = KilnTuning.RatingFor(__instance), burst = KilnTuning.BurstFor(__instance);
                if (burst > working)
                {
                    string warn2 = p > burst ? Loc.T("RegolithKilnWarnOverpressure", "  OVERPRESSURE") : p > working ? Loc.T("RegolithKilnWarnOverWorking", "  OVER WORKING PRESSURE: reaction stopped") : p > working * 0.66f ? Loc.T("RegolithKilnWarnStressed", "  stressed") : "";
                    __result.State += Loc.T("RegolithKilnPressureBurst", "\nPressure {0:0} kPa: works up to {1:0}, fails at {2:0}{3}", p, working, burst, warn2);
                }
                else
                {
                    string warn = p > working ? Loc.T("RegolithKilnWarnOverpressure", "  OVERPRESSURE") : p > working * 0.66f ? Loc.T("RegolithKilnWarnStressed", "  stressed") : "";
                    __result.State += Loc.T("RegolithKilnPressureRated", "\nPressure {0:0} / {1:0} kPa rated{2}", p, working, warn);
                }
            }
            if (ReliefValve.Has(__instance)) __result.State += ReliefValve.IsOpen(__instance.ReferenceId)
                ? Loc.T("RegolithReliefOpen", "\nRELIEF VALVE OPEN: venting gas into the room above {0:0} kPa.", ReliefValve.SetKPa(__instance))
                : Loc.T("RegolithReliefSet", "\nRelief valve: vents into the room at {0:0} kPa", ReliefValve.SetKPa(__instance));
            if (Kiln.Group(__instance) == "electrolyser") { var bus = BusBar.Describe(s); if (bus != null) __result.State += "\n" + bus; }
            if (__instance is DeviceInputOutput pipeDevice && pipeDevice.OnOff && pipeDevice.Powered && pipeDevice.Error > 0)
            {
                // Only an unpiped gas inlet is an error on our machines (OutletOptionalAssessPatch); the outlet may be left open.
                __result.State += pipeDevice.InputNetwork == null ? Loc.T("RegolithKilnErrorNoInlet", "\nERROR: no pipe on the gas inlet") : Loc.T("RegolithKilnErrorInletNotReady", "\nERROR: gas inlet network still updating");
            }
            if (Kiln.IsElectric(__instance) && Kiln.Group(__instance) != "catalytic" && !Kiln.PoweredOnly(Kiln.Group(__instance)) && __instance.OnOff && !__instance.Powered)
                __result.State += Loc.T("RegolithKilnNotPowered", "\nNOT POWERED: needs {0:0.#} kW", (s.HeaterWatts + s.MeltWatts) / 1000f);
            if (Kiln.Group(__instance) == "catalytic") { }
            else if (Kiln.Group(__instance) == "membrane" || Kiln.Group(__instance) == "corona") __result.State += "\n" + GasReactorTip.Describe(__instance, Kiln.Group(__instance));
            else if (Kiln.Group(__instance) == "absorber") __result.State += "\n" + GasAbsorber.Describe(__instance);
            else if (Kiln.IsElectric(__instance))
            {
                __result.State += s.HeaterWatts > 0f
                    ? Loc.T("RegolithKilnElectricHeating", "\nElectric heater: target {0:0} K, heating   Reductant carbon {1:0.#} / {2:0}   Charge {3:0.#} / {4:0}   Products waiting {5:0.#}", s.TargetKelvin > 0f ? s.TargetKelvin : KilnTuning.DefaultTarget(Kiln.Group(__instance)), s.Fuel, KilnTuning.FuelCap, s.ChargeTotal, KilnTuning.ChargeCap, s.PendingTotal)
                    : Loc.T("RegolithKilnElectric", "\nElectric heater: target {0:0} K   Reductant carbon {1:0.#} / {2:0}   Charge {3:0.#} / {4:0}   Products waiting {5:0.#}", s.TargetKelvin > 0f ? s.TargetKelvin : KilnTuning.DefaultTarget(Kiln.Group(__instance)), s.Fuel, KilnTuning.FuelCap, s.ChargeTotal, KilnTuning.ChargeCap, s.PendingTotal);
                if (__instance.OnOff && KilnTuning.HeaterWatts(Kiln.Group(__instance)) > 0f && __instance.InternalAtmosphere != null && KilnAtmosphereTickPatch.ChamberEmpty(__instance.InternalAtmosphere))
                    __result.State += Loc.T("RegolithKilnChamberEmpty", "\nHeater idle: chamber empty");
            }
            else
            __result.State += s.Lit
                ? Loc.T("RegolithKilnFuelBurning", "\nFuel {0:0.#} / {1:0} (burning)   Charge {2:0.#} / {3:0}   Products waiting {4:0.#}", s.Fuel, KilnTuning.FuelCap, s.ChargeTotal, KilnTuning.ChargeCap, s.PendingTotal)
                : Loc.T("RegolithKilnFuel", "\nFuel {0:0.#} / {1:0}   Charge {2:0.#} / {3:0}   Products waiting {4:0.#}", s.Fuel, KilnTuning.FuelCap, s.ChargeTotal, KilnTuning.ChargeCap, s.PendingTotal);
            if (Kiln.Group(__instance) == "acid")
            {
                // the vanadium catalyst bed (a used-up item held in the machine, as in the catalytic reactor); without it the contact process does not run
                string acidBed = null; float acidBedItems = 0f;
                lock (s) foreach (var c in s.Charges) if (c.Value > 1e-3f && KilnRecipes.IsCatalyst("acid", c.Key)) { acidBedItems = c.Value; acidBed = Prefab.Find<Thing>(c.Key)?.DisplayName ?? Loc.T("RegolithKilnCatalystFallback", "catalyst"); }
                __result.State += acidBed == null ? Loc.T("RegolithKilnCatalystEmpty", "\nCatalyst bed empty") : Loc.T("RegolithKilnAcidBed", "\nCatalyst bed: {0:0.##} {1}", acidBedItems, acidBed);
                (float Rate, float Conversion) last;
                lock (KilnGasReactions.Last) KilnGasReactions.Last.TryGetValue(__instance.ReferenceId, out last);
                float bed = __instance.InternalAtmosphere != null ? __instance.InternalAtmosphere.Temperature.ToFloat() : 0f;
                __result.State += last.Rate > 0.001f ? Loc.T("RegolithKilnAcidMaking", "\nMaking sulphuric acid at {0:0.##} mol/s (conversion {1:0} %)", last.Rate, last.Conversion * 100f)
                    : bed < 700f ? Loc.T("RegolithKilnAcidWarming", "\nCatalyst bed warming: {0:0} / 700 K.", bed)
                    : bed > 780f ? Loc.T("RegolithKilnAcidTooHot", "\nBed too hot: {0:0} K (works at 700 to 780 K)", bed)
                    : Loc.T("RegolithKilnAcidWaiting", "\nWaiting for sulphur dioxide, oxygen and steam in the chamber.");
                if (__instance is AdvancedFurnace acidFurnace) __result.State += "\n" + AcidBoiler.Describe(acidFurnace);
            }
            if (Kiln.Group(__instance) == "catalytic")
            {
                (float Rate, float Conversion) catLast;
                lock (KilnGasReactions.Last) KilnGasReactions.Last.TryGetValue(__instance.ReferenceId, out catLast);
                float bedTemp = __instance.InternalAtmosphere != null ? __instance.InternalAtmosphere.Temperature.ToFloat() : 0f;
                float bedKPa = __instance.InternalAtmosphere != null ? __instance.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() : 0f;
                string bedName = null; float bedItems = 0f; int bedHash = 0;
                lock (s) foreach (var c in s.Charges) if (c.Value > 1e-3f && KilnRecipes.IsCatalyst("catalytic", c.Key)) { bedHash = c.Key; bedItems = c.Value; bedName = Prefab.Find<Thing>(c.Key)?.DisplayName ?? Loc.T("RegolithKilnCatalystFallback", "catalyst"); }
                if (bedName == null) __result.State += Loc.T("RegolithKilnCatalystEmpty", "\nCatalyst bed empty");
                else
                {
                    var ids = KilnRecipes.GasRecipes("catalytic").Where(r => r.CatalystHashes.ContainsKey(bedHash)).ToList();
                    __result.State += Loc.T("RegolithKilnCatalystBed", "\nCatalyst bed: {0:0.##} {1}. Runs: {2}", bedItems, bedName, string.Join(", ", ids.Select(r => KilnRecipes.NameOf(r))));
                    float ramp = ids.Count > 0 ? ids.Max(r => r.RampKelvin) : 0f;
                    __result.State += catLast.Rate > 0.001f ? Loc.T("RegolithKilnCatReacting", "\nReacting at {0:0.##} mol/s", catLast.Rate)
                        : ids.Count == 0 ? Loc.T("RegolithKilnCatNothing", "\nNothing here uses this catalyst.")
                        : bedTemp < ids.Min(r => r.MinKelvin) - ramp ? Loc.T("RegolithKilnCatTooCold", "\nBed too cold: {0:0} K", bedTemp)
                        : bedTemp > ids.Max(r => r.MaxKelvin) + ramp ? Loc.T("RegolithKilnCatTooHot", "\nBed too hot: {0:0} K", bedTemp)
                        : bedKPa > ids.Max(r => r.MaxKPa) ? Loc.T("RegolithKilnCatOverPressure", "\nBed over pressure: {0:0} kPa (max {1:0}, fails at {2:0})", bedKPa, ids.Max(r => r.MaxKPa), KilnTuning.RatingFor(__instance))
                        : bedKPa < ids.Min(r => r.MinKPa) ? Loc.T("RegolithKilnCatUnderPressure", "\nBed under pressure: {0:0} kPa (min {1:0})", bedKPa, ids.Min(r => r.MinKPa))
                        : KilnAtmosphereTickPatch.WhyIdle(__instance, ids, bedTemp, bedKPa);
                }
            }
            if (Kiln.Group(__instance) == KilnRecipes.KilnGroup)
            {
                (float Rate, float Conversion) gasLast;
                lock (KilnGasReactions.Last) KilnGasReactions.Last.TryGetValue(__instance.ReferenceId, out gasLast);
                if (gasLast.Rate > 0.001f) __result.State += Loc.T("RegolithKilnReducingSO2", "\nReducing sulphur dioxide to sulphur vapour at {0:0.##} mol/s", gasLast.Rate);
            }
            if (__instance.PrefabHash == Kiln.KrollHash && __instance is AdvancedFurnace krollFurnace) __result.State += "\n" + KrollRetort.Describe(krollFurnace);
            lock (s)
            {
                string charge = RegolithText.List(s.Charges), products = RegolithText.List(s.Pending);
                if (charge.Length > 0) __result.State += Loc.T("RegolithKilnInTheKiln", "\nIn the kiln: {0}", charge);
                if (products.Length > 0) __result.State += Loc.T("RegolithKilnWaitingToLeave", "\nWaiting to leave: {0}", products);
            }
            string inBin = FeedBinHold.Describe(__instance);
            if (inBin != null) __result.State += "\n" + inBin;
            // Say what each waiting charge is lacking, so a stalled kiln explains itself.
            float kelvin = __instance.InternalAtmosphere != null ? __instance.InternalAtmosphere.Temperature.ToFloat() : 0f;
            lock (s)
            {
                foreach (var c in s.Charges)
                {
                    if (c.Value < 0.05f || !KilnRecipes.TryGet(Kiln.Group(__instance), c.Key, out _)) continue;
                    string name = Prefab.Find<Thing>(c.Key)?.DisplayName ?? Loc.T("RegolithItemFallback", "item");
                    var reasons = new System.Collections.Generic.List<string>();
                    foreach (var r in KilnRecipes.ForInput(Kiln.Group(__instance), c.Key))
                    {
                        int before = reasons.Count;
                        if (kelvin > r.MaxKelvin) { reasons.Add(Loc.T("RegolithKilnNeedCooler", "{0:0} K or cooler for {1}", r.MaxKelvin, KilnRecipes.NameOf(r))); continue; }
                        if (kelvin < r.MinKelvin) { reasons.Add(Loc.T("RegolithKilnNeedWarmer", "{0:0} K for {1}", r.MinKelvin, KilnRecipes.NameOf(r))); continue; }
                        float chamberNow = __instance.InternalAtmosphere != null ? __instance.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() : 0f;
                        if (chamberNow > r.MaxKPa) { reasons.Add(Loc.T("RegolithKilnNeedLessKPa", "{0:0} kPa or less for {1}", r.MaxKPa, KilnRecipes.NameOf(r))); continue; }
                        if (chamberNow < r.MinKPa) { reasons.Add(Loc.T("RegolithKilnNeedMoreKPa", "{0:0} kPa or more for {1}", r.MinKPa, KilnRecipes.NameOf(r))); continue; }
                        if (r.Atmosphere != null && __instance.InternalAtmosphere != null && KilnAtmosphereTickPatch.Protected(__instance.InternalAtmosphere, r.Atmosphere) != r.Atmosphere.Holds)
                        {
                            // the other route for this salt is the one that goes ahead; say what this one would need only if it is the protected one
                            if (r.Atmosphere.Holds) reasons.Add(Loc.T("RegolithKilnNeedAtmosphere", "{0} at least {1:0.#} times the {2} (and {3:0.#} mol) for {4}", Gases.Label(r.Atmosphere.Gas), r.Atmosphere.Ratio, Gases.Label(r.Atmosphere.Over), r.Atmosphere.Moles, KilnRecipes.NameOf(r)));
                            continue;
                        }
                        foreach (var w in r.WithHashes)
                        {
                            s.Charges.TryGetValue(w.Key, out var stock);
                            if (stock <= 1e-3f) reasons.Add(Loc.T("RegolithKilnNeedReagent", "{0} for {1}", Prefab.Find<Thing>(w.Key)?.DisplayName ?? Loc.T("RegolithKilnReagentFallback", "a reagent"), KilnRecipes.NameOf(r)));
                        }
                        foreach (var f in r.FluxHashes)
                        {
                            s.Charges.TryGetValue(f.Key, out var fstock);
                            if (fstock < f.Value) __result.State += Kiln.Group(__instance) == "electrolyser"
                                ? Loc.T("RegolithKilnNoFluxBath", "\nNo {0} in the bath: running at {1:0} % speed.", Prefab.Find<Thing>(f.Key)?.DisplayName ?? Loc.T("RegolithKilnFluxFallback", "flux"), r.FluxRate * 100f)
                                : Loc.T("RegolithKilnNoFluxChamber", "\nNo {0} in the chamber: running at {1:0} % speed.", Prefab.Find<Thing>(f.Key)?.DisplayName ?? Loc.T("RegolithKilnFluxFallback", "flux"), r.FluxRate * 100f);
                        }
                        // only say a gas is missing when the chamber has less than one item's worth of it (it used to list every gas the recipe uses, even while reacting)
                        foreach (var g in r.GasIn) if (__instance.InternalAtmosphere == null || Gases.Moles(__instance.InternalAtmosphere, g.Key) < g.Value) reasons.Add(Loc.T("RegolithKilnNeedGas", "{0} gas for {1}", Gases.Label(g.Key), KilnRecipes.NameOf(r)));
                        if (r.FuelPerItem > 0f && s.Fuel < 1f) reasons.Add(Loc.T("RegolithKilnNeedFuel", "carbon fuel for {0}", KilnRecipes.NameOf(r)));
                        if (reasons.Count == before) reasons.Clear(); // it has all it needs: the charge is not waiting, whatever a hotter route would want
                        break; // the first recipe that is hot enough is the one that matters
                    }
                    if (reasons.Count > 0 && (s.Fuel > 0f || Kiln.IsElectric(__instance))) __result.State += Loc.T("RegolithKilnWaitingFor", "\n{0} waiting for: {1}", name, string.Join("; ", reasons));
                }
            }
        }
    }

    /// <summary>The Activate button calls Ignite. The spark flag it sets on the atmosphere is gone before the next atmosphere tick, so remember it.</summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.Ignite))]
    internal static class KilnIgnitePatch
    {
        private static void Postfix(FurnaceBase __instance)
        {
            if (!Kiln.Is(__instance) || !GameManager.RunSimulation) return;
            var s = Kiln.For(__instance);
            lock (s) s.Lit = s.Fuel > 0f;
            Plugin.Debug($"Kiln {__instance.ReferenceId}: lit by Activate (fuel {s.Fuel:0.#}).");
        }
    }

    /// <summary>
    /// Pressure rating. The Furnace hard-codes 60,795 kPa in several places (gauge, stress sound, failure check). The
    /// kiln is a lighter shaft kiln rated for KilnTuning.RatingKPa (the two kilns; the machines on the Advanced Furnace body keep its 60,795), so the same logic is repeated with that rating.
    /// </summary>
    internal static class KilnSafety
    {
        private static readonly System.Random Random = new System.Random();

        // Structure.AtmosphericsController is protected; read it through a delegate.
        private static readonly System.Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<System.Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        /// <summary>Absolute pressure difference between the chamber and the air outside, kPa.</summary>
        public static float Delta(FurnaceBase kiln)
        {
            var outside = Controller(kiln)?.SampleAir(kiln.WorldGrid);
            float outsideKPa = outside != null ? outside.PressureGassesAndLiquids.ToFloat() : 0f;
            return Mathf.Abs(outsideKPa - kiln.InternalAtmosphere.PressureGassesAndLiquids.ToFloat());
        }

        public static void Check(FurnaceBase kiln)
        {
            if (!kiln.HasOpenGrid) return;
            if (ReliefValve.Has(kiln)) ReliefValve.Vent(kiln);   // the High-Pressure Converter's relief valve opens before the failure pressure
            float delta = Delta(kiln);
            float rating = KilnTuning.BurstFor(kiln);
            if (!GameManager.IsBatchMode) kiln.IsStressedSound = delta > KilnTuning.RatingFor(kiln) * 0.66f;

            int num = (int)Mathf.Clamp(delta > 2e9f ? 2e9f : delta, 2f, float.PositiveInfinity);
            if (!kiln.Indestructable && !kiln.IsBroken && num > rating && Random.Next(1, num) > rating)
            {
                if (!kiln.HasBlown)
                {
                    UnityMainThreadDispatcher.Instance().Enqueue(kiln.Explode);
                    kiln.StopAllAudio(immediate: true);
                    kiln.HasBlown = true;
                    Plugin.Log.LogInfo($"[Regolith] Kiln {kiln.ReferenceId} failed at {delta:0} kPa (rated {rating:0}).");
                }
                kiln.DamageState.Damage(ChangeDamageType.Increment, KilnTuning.FailureDamage, DamageUpdateType.Brute);
            }
        }
    }

    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.HandlePressureCheck))]
    internal static class KilnPressureCheckPatch
    {
        private static bool Prefix(FurnaceBase __instance)
        {
            if (!Kiln.Is(__instance)) return true;
            KilnSafety.Check(__instance);
            return false;
        }
    }

    /// <summary>The needle position is computed against the Furnace's rating; recompute it against the kiln's.</summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.OnThreadUpdate))]
    internal static class KilnGaugePatch
    {
        private static readonly AccessTools.FieldRef<FurnaceBase, float> NeedleRotation =
            AccessTools.FieldRefAccess<FurnaceBase, float>("_needleRotation");

        private static void Postfix(FurnaceBase __instance)
        {
            if (!Kiln.Is(__instance) || __instance.InternalAtmosphere == null || __instance.PressureGaugeCurve == null) return;
            float ratio = Mathf.Clamp01(__instance.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() / KilnTuning.BurstFor(__instance));
            if (float.IsNaN(ratio)) ratio = 0f;
            NeedleRotation(__instance) = __instance.PressureGaugeCurve.Evaluate(ratio);
        }
    }

    /// <summary>On the client side the Furnace sets its stress sound from the chamber pressure against its own rating.</summary>
    [HarmonyPatch]
    internal static class KilnClientStressPatch
    {
        // Found by name, not compiled in: older builds set the sound in OnAtmosphereClient, newer ones inside OnThreadUpdate. Neither found: the patch is skipped.
        private static System.Reflection.MethodBase TargetMethod() =>
            AccessTools.DeclaredMethod(typeof(FurnaceBase), "OnAtmosphereClient") ?? AccessTools.DeclaredMethod(typeof(FurnaceBase), "OnThreadUpdate");

        private static void Postfix(FurnaceBase __instance)
        {
            if (!Murk.Regolith.Multiplayer.IsClient) return;   // the game sets this on clients only
            if (!Kiln.Is(__instance) || GameManager.IsBatchMode || __instance.InternalAtmosphere == null) return;
            __instance.IsStressedSound = __instance.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() > KilnTuning.RatingFor(__instance) * 0.66f;
        }
    }

    /// <summary>
    /// Extra logic readouts. The Furnace already exposes the chamber (temperature, pressure, gas ratios, import and export
    /// counts, recipe hash); these add the kiln's own state, using existing LogicType values so IC10 needs no changes.
    /// </summary>
    internal static class KilnLogic
    {
        public static bool TryRead(FurnaceBase kiln, Assets.Scripts.Objects.Motherboards.LogicType type, out double value)
        {
            var s = Kiln.For(kiln);
            switch (type)
            {
                case Assets.Scripts.Objects.Motherboards.LogicType.Fuel: value = s.Fuel; return true;                       // carbon items in the buffer
                case Assets.Scripts.Objects.Motherboards.LogicType.Combustion: value = s.Lit ? 1 : 0; return true;          // 1 while the fuel is burning
                case Assets.Scripts.Objects.Motherboards.LogicType.Reagents: value = s.ChargeTotal; return true;            // items waiting to react
                case Assets.Scripts.Objects.Motherboards.LogicType.CompletionRatio: value = NextOut(kiln, s); return true; // how near the kiln is to putting out its next stack
                case Assets.Scripts.Objects.Motherboards.LogicType.Stress:                                                   // pressure difference as a fraction of the rating
                    value = kiln.InternalAtmosphere != null ? KilnSafety.Delta(kiln) / KilnTuning.BurstFor(kiln) : 0; return true;
            }
            // Phase 6 reactors (electric kiln family): status and fault readouts, on vanilla logic types so IC10 needs nothing new.
            if (Kiln.IsElectric(kiln) && ReactorRead(kiln, s, type, out value)) return true;
            value = 0;
            return false;
        }

        private static float NextOut(FurnaceBase kiln, Kiln.State s)
        {
            int sponge = kiln.PrefabHash == Kiln.KrollHash ? Animator.StringToHash(ContentRegistry.TitaniumSpongeName) : 0;
            int ingot = sponge != 0 ? Animator.StringToHash(ContentRegistry.TitaniumIngotName) : 0;
            float best = 0f;
            lock (s)
            {
                bool crowded = s.PendingTotal >= KilnTuning.ChargeCap;
                foreach (var kv in s.Pending)
                {
                    if (kv.Value < 1f || kv.Key == sponge && sponge != 0) continue;
                    float p = kv.Key == ingot && ingot != 0 ? Mathf.Clamp01(s.CastClock / Mathf.Max(0.01f, KilnTuning.CastSeconds))
                            : crowded ? 1f : FullStacks.Progress(kiln, kv.Key, kv.Value);
                    if (p > best) best = p;
                }
            }
            return best;
        }

        /// <summary>
        /// Mode: 0 off, 1 on and idle, 2 heating, 3 reacting. The Kroll Retort's Mode is its stage instead: 0 off, 1 reducing, 2 vacuum bake, 3 melting,
        /// 4 melt paused (vacuum lost), 5 casting.
        /// Progress (retort): vacuum-bake progress 0 to 1. PressureEfficiency (retort): 1 while the chamber is under the bake pressure, else 0.
        /// TemperatureDifferentialEfficiency (Acid Plant, retort): cooling OK, 1, or 0 for a cooling fault (no water or argon, a pipe missing, steam line full).
        /// WorkingGasEfficiency: Acid Plant conversion 0 to 1 (the catalyst window); retort feed OK, 1 while liquid tetrachloride is being fed.
        /// </summary>
        private static bool ReactorRead(FurnaceBase kiln, Kiln.State s, Assets.Scripts.Objects.Motherboards.LogicType type, out double value)
        {
            value = 0;
            string group = Kiln.Group(kiln);
            bool retort = group == "kroll", acid = group == "acid";
            switch (type)
            {
                case Assets.Scripts.Objects.Motherboards.LogicType.Mode:
                    if (!kiln.OnOff || !kiln.Powered) { value = 0; return true; }
                    if (retort && kiln is AdvancedFurnace rf)
                    {
                        switch (KrollRetort.StageOf(rf.ReferenceId))
                        {
                            case KrollRetort.Stage.Reducing: value = 1; break;
                            case KrollRetort.Stage.Baking: value = 2; break;
                            case KrollRetort.Stage.Melting: value = 3; break;
                            case KrollRetort.Stage.VacuumLost: value = 4; break;
                            case KrollRetort.Stage.Casting: value = 5; break;
                            default: value = 0; break;
                        }
                        return true;
                    }
                    value = s.Reacted > 1e-4f ? 3 : s.HeaterWatts > 0f ? 2 : 1;
                    return true;
                case Assets.Scripts.Objects.Motherboards.LogicType.Charge when group == "electrolyser" && s.BusInstalled: // bus bar condition 0 to 1
                    value = s.BusPresent ? s.BusCondition : 0; return true;
                case Assets.Scripts.Objects.Motherboards.LogicType.Progress when retort:
                    value = Mathf.Clamp01(KrollRetort.BakeHeld(kiln.ReferenceId) / Mathf.Max(1f, KilnTuning.BakeSeconds)); return true;
                case Assets.Scripts.Objects.Motherboards.LogicType.PressureEfficiency when retort:
                    value = kiln.InternalAtmosphere != null && kiln.InternalAtmosphere.PressureGassesAndLiquids.ToDouble() <= KilnTuning.BakeKPa ? 1 : 0; return true;
                case Assets.Scripts.Objects.Motherboards.LogicType.TemperatureDifferentialEfficiency when retort || acid:
                    if (retort) { var r = KrollRetort.Get(kiln.ReferenceId); value = r.Fault ? 0 : 1; }
                    else { var st = AcidBoiler.Get(kiln.ReferenceId).Status; value = st == AcidBoiler.Status.NoWater || st == AcidBoiler.Status.SteamBlocked || st == AcidBoiler.Status.NoLines ? 0 : 1; }
                    return true;
                case Assets.Scripts.Objects.Motherboards.LogicType.WorkingGasEfficiency when retort || acid:
                    if (retort) value = KrollRetort.Get(kiln.ReferenceId).Feed == KrollRetort.Feed.Fed ? 1 : 0;
                    else { (float Rate, float Conversion) last; lock (KilnGasReactions.Last) KilnGasReactions.Last.TryGetValue(kiln.ReferenceId, out last); value = last.Conversion; }
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.CanLogicRead))]
    internal static class KilnCanReadPatch
    {
        private static void Postfix(FurnaceBase __instance, Assets.Scripts.Objects.Motherboards.LogicType logicType, ref bool __result)
        {
            if (__result || !Kiln.Is(__instance)) return;
            try { __result = KilnLogic.TryRead(__instance, logicType, out _); }
            catch (System.Exception e) { RegolithLogic.ReadFailed(__instance, logicType, e); }
        }
    }

    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.GetLogicValue))]
    internal static class KilnGetValuePatch
    {
        private static void Postfix(FurnaceBase __instance, Assets.Scripts.Objects.Motherboards.LogicType logicType, ref double __result)
        {
            if (!Kiln.Is(__instance)) return;
            if (KilnLogic.TryRead(__instance, logicType, out var value)) __result = value;
        }
    }

    /// <summary>
    /// The Furnace's explosion scales with chamber pressure over its own 60,795 kPa rating, so a kiln failing at 2,000 kPa
    /// makes a blast of about 0.2 m radius: no visible effect and no damage (a radius under 2 m damages nothing). The
    /// vanilla blast still runs; this adds a real one scaled by the kiln's own rating. The chamber is emptied by the
    /// vanilla code, so the pressure is captured first.
    /// </summary>
    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.Explode))]
    internal static class KilnExplodePatch
    {
        private static void Prefix(FurnaceBase __instance, out float __state)
        {
            __state = Kiln.Is(__instance) && __instance.InternalAtmosphere != null
                ? __instance.InternalAtmosphere.PressureGassesAndLiquids.ToFloat()
                : 0f;
        }

        private static void Postfix(FurnaceBase __instance, float __state)
        {
            if (!Kiln.Is(__instance) || !GameManager.RunSimulation || __state <= 0f) return;
            float ratio = __state / KilnTuning.BurstFor(__instance);
            float force = __instance.ExplosionForce * ratio * KilnTuning.ExplosionForceScale;
            float radius = Mathf.Clamp(__instance.ExplosionRadius * ratio * KilnTuning.ExplosionRadiusScale, 3f, __instance.MaxExplosionRadius);
            Plugin.Log.LogInfo($"[Regolith] Kiln {__instance.ReferenceId} blast: {__state:0} kPa, force {force:0}, radius {radius:0.0} m.");
            Explosion.Explode(force, __instance.Position, radius, float.MaxValue, true);
        }
    }
}

namespace Murk.Regolith.Patches
{
    /// <summary>The Electric Kiln's heater is paid for from the power network, on top of the Advanced Furnace's own pump draw.</summary>
    [HarmonyLib.HarmonyPatch(typeof(Assets.Scripts.Objects.Pipes.AdvancedFurnace), nameof(Assets.Scripts.Objects.Pipes.AdvancedFurnace.GetUsedPower))]
    internal static class ElectricKilnPowerPatch
    {
        private static void Postfix(Assets.Scripts.Objects.Pipes.AdvancedFurnace __instance, ref float __result)
        {
            if (__result <= 0f || !Kiln.IsElectric(__instance)) return;
            var ks = Kiln.For(__instance); __result += ks.HeaterWatts + ks.MeltWatts;
        }
    }
}
