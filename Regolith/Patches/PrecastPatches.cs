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
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Precast Plant, placeholder body: a copy of the Water Purifier (liquid pipe in for water, power, data, chute in). Ingredients
    /// and moulds arrive on the chute. A mould selects the product; when the ingredients for one of its variants are on hand and
    /// there is water on the liquid input (concrete) the plant takes them, cures the batch (marscrete draws extra power for its
    /// heater) and sends the kits out of the rear outlet, into a chute if one is there or onto the ground.
    /// </summary>
    internal static class PrecastPlant
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.PrecastPlantName);

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        public const float PendingLimit = 50f;     // products waiting to leave; production pauses above this

        public class State
        {
            [JsonProperty("selected")] public int Selected;                                                            // product chosen by logic (1..n), 0 = use the fitted mould
            [JsonProperty("jobSeconds")] public float JobSeconds;                                                      // length of the batch being cured
            [JsonProperty("mould")] public string Mould;                                                              // prefab name of the mould fitted
            [JsonProperty("ingredients")] public Dictionary<string, float> Ingredients = new Dictionary<string, float>();
            [JsonProperty("pending")] public Dictionary<string, float> Pending = new Dictionary<string, float>();      // item prefab name -> items waiting to leave
            [JsonProperty("jobKit")] public string JobKit;                                                              // kit being cured
            [JsonProperty("jobYield")] public int JobYield;
            [JsonProperty("jobLeft")] public float JobLeft;                                                             // seconds of curing left
            [JsonProperty("jobHeated")] public bool JobHeated;                                                          // the batch is being heated (marscrete)

            // What the batch being cured gives off into the room (spread over its curing time). Not saved: a batch cured across a reload just stops emitting.
            [JsonIgnore] public float JobSulphurDioxide, JobHydrogenSulphide, JobSteam, JobHeatJoules;

            [JsonIgnore] public float WaterKelvin, SulphurKelvin; // temperature each liquid was last piped in at, for the tablet readout only (the stores keep none)
            [JsonIgnore] public float NextReport;
            [JsonIgnore] public bool JobAccelerated;     // the batch being cured used its accelerator
            // An item the plant could not take (its store is full): it is left in the OPEN feed bin, and not tried again until the time is up
            // or the bin holds something else. It used to be held behind the shut door, which locked the bin: no mould could be put in.
            [JsonIgnore] public long RefusedId, RefusedUntilTicks;
            [JsonIgnore] public float AirKPa = -1f, AirNeedKPa; public bool AirHot; // the room's pressure when a hot-mixed batch was last held back for too little air; -1 when not held
            [JsonIgnore] public string RefusedName, RefusedWhy;
            [JsonIgnore] public float PendingTotal { get { lock (this) return Pending.Values.Sum(); } }
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _nextOut;

        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                Instances[t.ReferenceId] = t;
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot() { lock (States) return new Dictionary<long, State>(States); }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                Instances.Clear();
                if (saved == null) return;
                foreach (var kv in saved)
                {
                    if (kv.Value == null) continue;
                    // Older saves counted sulphur ice as items under "@sulphur_ice"; it is now moles under "@sulphur".
                    if (kv.Value.Ingredients.TryGetValue("@sulphur_ice", out var oldIce))
                    {
                        kv.Value.Ingredients.Remove("@sulphur_ice");
                        kv.Value.Ingredients.TryGetValue(PrecastRecipes.Sulphur, out var moles);
                        kv.Value.Ingredients[PrecastRecipes.Sulphur] = moles + oldIce * PrecastTuning.SulphurIceMoles;
                    }
                    States[kv.Key] = kv.Value;
                }
            }
        }

        /// <summary>The recipe being made: the one picked by logic, else the one for the fitted mould.</summary>
        public static bool CurrentRecipe(State s, out PrecastRecipe recipe)
        {
            recipe = null;
            if (s.Selected > 0 && s.Selected <= PrecastRecipes.Ordered.Count) { recipe = PrecastRecipes.Ordered[s.Selected - 1]; return true; }
            return s.Mould != null && PrecastRecipes.TryForMould(s.Mould, out recipe);
        }

        public static void AddPending(State s, string item, float qty)
        {
            s.Pending.TryGetValue(item, out var have);
            s.Pending[item] = have + qty;
        }

        /// <summary>Main thread: send the finished kits (and swapped-out moulds) out of each plant's outlet.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextOut) return;
            _nextOut = Time.unscaledTime + 1f;

            List<KeyValuePair<long, Thing>> plants;
            lock (States) plants = Instances.ToList();
            foreach (var kv in plants)
            {
                var machine = kv.Value;
                if (machine == null || machine.ThingTransform == null) continue;
                State state;
                lock (States) States.TryGetValue(kv.Key, out state);
                if (state == null) continue;

                string best = null;
                float most = 0f;
                lock (state)
                {
                    bool full = state.PendingTotal >= PendingLimit; // production has paused for room: nothing waits
                    foreach (var p in state.Pending)
                        if ((!FullStacks.Waits(machine, Animator.StringToHash(p.Key), p.Value) || full) && p.Value >= 1f - 1e-4f && p.Value > most) { most = p.Value; best = p.Key; }
                }
                if (best == null) continue;

                var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(best));
                if (prefab == null)
                {
                    Plugin.Log.LogError($"[Regolith] Precast Plant cannot find the product prefab {best}.");
                    lock (state) state.Pending.Remove(best);
                    continue;
                }

                // Out through the machine's export port (slot, doors, chute connection: RegolithExport); 0 means the output is busy, so it waits.
                int qty = RegolithExport.Send(machine, prefab, most);
                if (qty <= 0) continue;
                FullStacks.Sent(machine, Animator.StringToHash(best));
                lock (state) { state.Pending.TryGetValue(best, out var now); state.Pending[best] = Mathf.Max(0f, now - qty); }   // off what waits now: the chemistry may have added since
                Plugin.Debug($"Precast Plant {kv.Key}: sent out {qty} {best}.");
            }
        }
    }

    /// <summary>Items, on the server tick: the same door and chute sequence as the Leach Tank.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "OnServerImportTick")]
    internal static class PrecastImportPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!PrecastPlant.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) return false;

            if (__instance.IsNextImportReady) __instance.TryChuteImport();
            // A refused item sits in the open bin: do not shut the door on it again until its wait is over. Take it out, or put something
            // else in, and the bin works at once.
            var st = PrecastPlant.For(__instance);
            var inBin = __instance.ImportSlot != null ? __instance.ImportSlot.Get() : null;
            bool waitingOpen;
            lock (st)
            {
                if (st.RefusedId != 0L && (inBin == null || inBin.ReferenceId != st.RefusedId)) { st.RefusedId = 0L; st.RefusedName = null; }
                waitingOpen = st.RefusedId != 0L && System.DateTime.UtcNow.Ticks < st.RefusedUntilTicks;
            }
            if (!waitingOpen && __instance.CanBeginImport) OnServer.Interact(__instance.InteractImport, 1);

            if (__instance.IsImportClosed)
            {
                var thing = __instance.ImportingThing;
                if (waitingOpen) OnServer.Interact(__instance.InteractImport, 0);
                else if (thing != null) Handle(__instance, thing);
                else OnServer.Interact(__instance.InteractImport, 0);
            }
            if (!__instance.OnOff) OnServer.Interact(__instance.InteractImport, 0);
            return false;
        }

        private static readonly System.Func<Structure, AtmosphericsController> AirController =
            AccessTools.MethodDelegate<System.Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        /// <summary>The room's gas pressure is under what hot sulphur needs (vapour pressure of molten sulphur at the curing heat, about 0.5 kPa in GasCore's figures; Mars's air is about 0.6 kPa).</summary>
        internal static bool AirTooThin(WaterPurifier plant, float needKPa, out float kPa)
        {
            kPa = 0f;
            try
            {
                var room = AirController(plant)?.SampleAir(plant.WorldGrid);
                if (room == null) return false;
                lock (room) kPa = room.PressureGassesAndLiquids.ToFloat();
                return kPa < needKPa;
            }
            catch (System.Exception) { return false; }
        }

        internal static void Handle(WaterPurifier plant, DynamicThing thing)
        {
            var state = PrecastPlant.For(plant);
            float qty = thing is Stackable stack ? stack.Quantity : 1f;
            int take = 0;

            lock (state)
            {
                if (PrecastRecipes.IsMould(thing.PrefabName))
                {
                    if (state.Mould == thing.PrefabName)
                    {
                        // This mould is already fitted: give the extra one back instead of swapping it with itself.
                        // It stays in the open bin, as a refused item does on the game's own machines; it used to be thrown out of the side.
                        Plugin.Debug($"Precast Plant {plant.ReferenceId}: {thing.PrefabName} is already fitted; the extra is left in the open bin.");
                        Refuse(plant, state, thing, Loc.T("RegolithPrecastRefuseMouldFitted", "this mould is already fitted"), 0);
                        return;
                    }
                    if (state.JobLeft > 0f) return; // a batch is curing in the old mould: the new one waits in the door
                    if (state.Mould != null) PrecastPlant.AddPending(state, state.Mould, 1f); // the old mould comes back out
                    state.Mould = thing.PrefabName;
                    take = 1;
                    Plugin.Debug($"Precast Plant {plant.ReferenceId}: fitted mould {thing.PrefabName}.");
                }
                else
                {
                    var key = PrecastRecipes.KeyFor(thing);
                    if (key != null)
                    {
                        state.Ingredients.TryGetValue(key, out var have);
                        float per = PrecastRecipes.UnitsFor(thing, key);
                        float room = PrecastRecipes.CapFor(key) - have;
                        if (room < per || state.PendingTotal >= PrecastPlant.PendingLimit)
                        {
                            // Full. The item waits in the bin with the door OPEN and is tried again in 20 s (with 366 of 400 mol
                            // sulphur held, a stack of sulphur ice sat behind the shut door and the chute would not open to let a
                            // new mould in). A chute feeding the bin still backs up behind it, as before.
                            Plugin.Debug($"Precast Plant {plant.ReferenceId}: {thing.PrefabName} not taken, its store is full ({have:0.#} of {PrecastRecipes.CapFor(key):0.#}); left in the open bin.");
                            Refuse(plant, state, thing, Loc.T("RegolithPrecastRefuseStoreFull", "its store is full"), 20);
                            return;
                        }
                        take = Mathf.FloorToInt(Mathf.Min(qty, room / per));
                        state.Ingredients[key] = have + take * per;
                        Plugin.Debug($"Precast Plant {plant.ReferenceId}: took {take} {thing.PrefabName} (stored {have + take * per:0.#}).");
                    }
                }
            }

            if (take > 0)
            {
                if (take >= qty || !(thing is Stackable s)) OnServer.Destroy(thing);
                else s.SetQuantity((int)(qty - take));
            }
            else
            {
                // Anything no recipe uses stays where it was put, in the bin, with the bin open (rejected inputs to the precast used to get
                // flung out of the side; they now sit in the input chute (which stays open) like other machines).
                Plugin.Debug($"Precast Plant {plant.ReferenceId}: {thing.PrefabName} is not used by any recipe; left in the open bin.");
                lock (state) Refuse(plant, state, thing, Loc.T("RegolithPrecastRefuseNoRecipe", "no recipe uses it"), 0);
            }
        }

        /// <summary>Leaves an item in the feed bin and opens the bin on it. <paramref name="retrySeconds"/> above 0: it is tried again after
        /// that long (a store that was full may have room by then); 0: it is never tried again, it waits to be taken out. Call with the state locked.</summary>
        private static void Refuse(WaterPurifier plant, PrecastPlant.State state, DynamicThing thing, string why, double retrySeconds)
        {
            state.RefusedId = thing.ReferenceId; state.RefusedName = thing.DisplayName; state.RefusedWhy = why;
            state.RefusedUntilTicks = retrySeconds > 0 ? System.DateTime.UtcNow.Ticks + System.TimeSpan.FromSeconds(retrySeconds).Ticks : long.MaxValue;
            OnServer.Interact(plant.InteractImport, 0);
        }
    }

    /// <summary>The purifier re-opens its door the moment it closes on anything but charcoal; take the item right after that happens.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnImportClosingComplete))]
    internal static class PrecastClosedPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (!PrecastPlant.Is(__instance) || !GameManager.RunSimulation) return;
            var thing = __instance.ImportingThing;
            if (thing != null) PrecastImportPatch.Handle(__instance, thing);
        }
    }

    /// <summary>Curing and production, on the atmosphere tick: water is drawn from the liquid input when a concrete batch starts.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnAtmosphericTick))]
    internal static class PrecastProductionPatch
    {
        /// <summary>The connected network with more of something (or the only one), or null if neither has any.</summary>
        private static Atmosphere Richer(Atmosphere a, Atmosphere b, System.Func<Atmosphere, float> amount)
        {
            float x = a != null ? amount(a) : 0f, y = b != null ? amount(b) : 0f;
            if (x <= 0f && y <= 0f) return null;
            return x >= y ? a : b;
        }

        private static void Postfix(WaterPurifier __instance)
        {
            if (!PrecastPlant.Is(__instance) || !__instance.IsStructureCompleted) return;
            if (!__instance.OnOff || !__instance.Powered) return;

            var state = PrecastPlant.For(__instance);
            var input = __instance.InputNetwork?.Atmosphere;
            var output = __instance.OutputNetwork?.Atmosphere;
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;

            lock ((object)input ?? state)
            lock ((object)output ?? state)
            lock (state)
            {
                if (state.JobLeft > 0f)
                {
                    CureOffgas.Emit(__instance, state, dt);
                    state.JobLeft -= dt;
                    if (state.JobLeft <= 0f)
                    {
                        PrecastPlant.AddPending(state, state.JobKit, state.JobYield);
                        Plugin.Debug($"Precast Plant {__instance.ReferenceId}: cured {state.JobYield} {state.JobKit}.");
                        state.JobKit = null;
                        state.JobLeft = 0f;
                        state.JobHeated = false;
                        state.JobSulphurDioxide = state.JobHydrogenSulphide = state.JobSteam = state.JobHeatJoules = 0f;
                    }
                    return;
                }
                if (state.PendingTotal >= PrecastPlant.PendingLimit) return;
                if (!PrecastPlant.CurrentRecipe(state, out var recipe)) return;

                // Liquid sulphur on the liquid input tops up the sulphur store, so a marscrete mould can run on either that or ice.
                if (recipe.Variants.Any(v => v.Ingredients.ContainsKey(PrecastRecipes.Sulphur)))
                {
                    var from = Richer(input, output, a => GasCoreGas.Moles(a, "regolith:liquid_sulphur"));
                    if (from != null)
                    {
                        state.Ingredients.TryGetValue(PrecastRecipes.Sulphur, out var haveS);
                        float wanted = recipe.Variants.Where(v => v.Ingredients.ContainsKey(PrecastRecipes.Sulphur)).Max(v => v.Ingredients[PrecastRecipes.Sulphur]) - haveS;
                        float draw = Mathf.Min(wanted, GasCoreGas.Moles(from, "regolith:liquid_sulphur"), PrecastTuning.LiquidSulphurPerTick);
                        if (draw > 1e-3f) { state.SulphurKelvin = from.Temperature.ToFloat(); state.Ingredients[PrecastRecipes.Sulphur] = haveS + GasCoreGas.Remove(from, "regolith:liquid_sulphur", draw); }
                    }
                }

                // A magnesium salt can come as its solution on the liquid input, as it is mixed in real cement: the brine's salt and its water both go into the store, as much brine as the salt
                // still wanted. Any water above what the batch uses leaves as steam while it cures (below). Mass is kept: a mole of the brine is a mole of the salt (its molar mass in items) and its waters.
                foreach (var brine in PrecastBrines.All)
                {
                    if (!recipe.Variants.Any(v => v.Ingredients.ContainsKey(brine.Ingredient))) continue;
                    var fromBrine = Richer(input, output, x => GasCoreGas.Moles(x, brine.Liquid));
                    if (fromBrine == null) continue;
                    state.Ingredients.TryGetValue(brine.Ingredient, out var saltHeld);
                    state.Ingredients.TryGetValue(PrecastRecipes.WaterKey, out var waterHeld);
                    float saltWanted = recipe.Variants.Where(v => v.Ingredients.ContainsKey(brine.Ingredient)).Max(v => v.Ingredients[brine.Ingredient]) - saltHeld;
                    float waterRoom = PrecastRecipes.CapFor(PrecastRecipes.WaterKey) - waterHeld;
                    float molesWanted = Mathf.Min(saltWanted / brine.ItemsPerMol, waterRoom / brine.WaterPerMol, GasCoreGas.Moles(fromBrine, brine.Liquid), PrecastTuning.WaterPerTick / brine.WaterPerMol);
                    if (molesWanted <= 1e-4f) continue;
                    float took = GasCoreGas.Remove(fromBrine, brine.Liquid, molesWanted);
                    state.WaterKelvin = fromBrine.Temperature.ToFloat();
                    state.Ingredients[brine.Ingredient] = saltHeld + took * brine.ItemsPerMol;
                    state.Ingredients[PrecastRecipes.WaterKey] = waterHeld + took * brine.WaterPerMol;
                }

                // Water is drawn from the liquid input into the plant's store a few moles a tick, so a thin supply still fills it.
                state.Ingredients.TryGetValue(PrecastRecipes.WaterKey, out var haveW);
                float neededW = recipe.Variants.Max(v => v.Water);
                // Either liquid port will do: whichever pipe has the water is used (the plant has nothing to put on the other one).
                float onInput = input != null ? input.GasMixture.Water.Quantity.ToFloat() : 0f;
                float onOutput = output != null ? output.GasMixture.Water.Quantity.ToFloat() : 0f;
                var water = Richer(input, output, a => a.GasMixture.Water.Quantity.ToFloat());
                if (water != null && neededW > haveW)
                {
                    float draw = Mathf.Min(neededW - haveW, water.GasMixture.Water.Quantity.ToFloat() * 0.98f, PrecastTuning.WaterPerTick);
                    if (draw > 1e-3f) { state.WaterKelvin = water.Temperature.ToFloat(); water.GasMixture.Water.Remove(new MoleQuantity(draw)); haveW += draw; state.Ingredients[PrecastRecipes.WaterKey] = haveW; }
                }
                state.AirKPa = -1f;
                foreach (var variant in recipe.Variants)
                {
                    if (variant.Ingredients.Any(i => !state.Ingredients.TryGetValue(i.Key, out var have) || have + 1e-4f < i.Value)) continue;
                    if (variant.Water > 0f && haveW + 1e-4f < variant.Water) continue;
                    float needKPa = variant.Heated ? PrecastTuning.MarscreteMinKPa : PrecastTuning.ConcreteMinKPa;   // molten sulphur sublimes, and a concrete mix's water boils off, in a vacuum: both need an atmosphere
                    if (needKPa > 0f && PrecastImportPatch.AirTooThin(__instance, needKPa, out var airKPa)) { state.AirKPa = airKPa; state.AirNeedKPa = needKPa; state.AirHot = variant.Heated; continue; }

                    float surplusSteam = 0f;
                    if (variant.Water > 0f)
                    {
                        float leftover = haveW - variant.Water;
                        if (leftover > neededW + 1e-4f) { surplusSteam = leftover - neededW; leftover = neededW; }   // the water a brine brought beyond the store's usual fill goes out as steam
                        state.Ingredients[PrecastRecipes.WaterKey] = leftover;
                    }
                    foreach (var i in variant.Ingredients) state.Ingredients[i.Key] -= i.Value;
                    state.JobKit = variant.Kit;
                    state.JobYield = recipe.Yield;
                    float seconds = recipe.Seconds;
                    state.JobAccelerated = false;
                    variant.Normalise();
                    foreach (var accel in variant.Accelerators)   // in the order listed; the first the plant holds enough of is used up (an accelerator that makes a different piece, such as sodium aluminate's fast set, comes after the ones that do not)
                    {
                        if (accel.Items.Count == 0 || !accel.Items.All(a => state.Ingredients.TryGetValue(a.Key, out var heldAcc) && heldAcc + 1e-4f >= a.Value)) continue;
                        foreach (var a in accel.Items) state.Ingredients[a.Key] -= a.Value;
                        seconds *= Mathf.Clamp(accel.Acceleration, 0.05f, 1f);
                        state.JobAccelerated = true;
                        if (!string.IsNullOrEmpty(accel.Kit)) state.JobKit = accel.Kit;
                        break;
                    }
                    state.JobLeft = seconds;
                    state.JobSeconds = seconds;
                    state.JobHeated = variant.Heated;
                    CureOffgas.Plan(state, variant);
                    state.JobSteam += surplusSteam;
                    Plugin.Debug($"Precast Plant {__instance.ReferenceId}: started {recipe.Id} ({variant.Name}), {recipe.Seconds:0} s{(variant.Water > 0f ? $", {variant.Water:0} mol water" : "")}.");
                    return;
                }

                // Nothing could start: say once a minute what it is waiting for, so a plumbing problem shows in the log.
                if (Settings.VerboseMachineLogging.Value && Time.unscaledTime >= state.NextReport)
                {
                    state.NextReport = Time.unscaledTime + 60f;
                    var parts = recipe.Variants.Select(v => $"{v.Name}: " + string.Join(", ", v.Ingredients.Where(i => !state.Ingredients.TryGetValue(i.Key, out var h) || h + 1e-4f < i.Value).Select(i => $"{i.Key} {(state.Ingredients.TryGetValue(i.Key, out var hh) ? hh : 0f):0.#}/{i.Value:0.#}").Concat(v.Water > 0f && haveW + 1e-4f < v.Water ? new[] { $"water {haveW:0.#}/{v.Water:0.#}" } : new string[0])));
                    Plugin.Debug($"Precast Plant {__instance.ReferenceId}: waiting to start {recipe.Id}; water inlet {(input != null ? "connected" : "NOT connected")} with {onInput:0.#} mol water.{string.Join(" | ", parts)}");
                }
            }
        }
    }

    /// <summary>The magnesium salts the plant takes as a solution on its liquid input (a mole of each solution is a mole of the salt and the waters its definition gives it).</summary>
    internal static class PrecastBrines
    {
        internal struct Brine { public string Ingredient, Liquid; public float ItemsPerMol, WaterPerMol; }

        public static readonly Brine[] All =
        {
            // MgSO4 120.37 g/mol, so 1.2037 items of 100 g to a mole; the solution is 462.7 g/mol: the salt and 19 waters
            new Brine { Ingredient = ContentRegistry.MagnesiumSulphateName, Liquid = "regolith:magnesium_sulphate_solution", ItemsPerMol = 1.2037f, WaterPerMol = 19f },
            // MgCl2 95.21 g/mol, so 0.9521 items to a mole; the solution is 270.5 g/mol: the salt and 9.73 waters
            new Brine { Ingredient = ContentRegistry.MagnesiumChlorideName, Liquid = "regolith:magnesium_chloride_solution", ItemsPerMol = 0.9521f, WaterPerMol = 9.73f },
        };
    }

    /// <summary>A marscrete batch is hot-mixed above 120 C: the plant models it as an electric heater, drawing extra power while it cures.</summary>
    [HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower))]
    internal static class PrecastHeaterPatch
    {
        private static void Postfix(Device __instance, ref float __result)
        {
            if (__result <= 0f || !PrecastPlant.Is(__instance)) return;
            var s = PrecastPlant.For(__instance);
            if (s.JobHeated && s.JobLeft > 0f) __result += PrecastTuning.HeaterWatts;
        }
    }

    /// <summary>The purifier's info panel talks about charcoal; say what the plant is doing instead.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "GetInfoPanelOperationText")]
    internal static class PrecastPanelPatch
    {
        private static void Postfix(WaterPurifier __instance, ref StringBuilder __result)
        {
            if (!PrecastPlant.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.IsClient) { __result = new StringBuilder(Murk.Regolith.Multiplayer.ClientNote); return; }
            __result = new StringBuilder(PrecastTooltip.Summary(__instance));
        }
    }

    /// <summary>
    /// What curing gives off into the room around the plant, as it happens (spread over the curing time): concrete is exothermic and loses a little water as vapour;
    /// hot-mixed marscrete gives off a little sulphur dioxide and hydrogen sulphide from the molten sulphur. All of it is tunable ("precast" section of yields.json).
    /// </summary>
    internal static class CureOffgas
    {
        private static readonly System.Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<System.Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        private static readonly string[] Binders = { ContentRegistry.PortlandCementName, ContentRegistry.QuicklimeName };

        public static void Plan(PrecastPlant.State state, PrecastRecipe.Variant variant)
        {
            state.JobSulphurDioxide = state.JobHydrogenSulphide = state.JobSteam = state.JobHeatJoules = 0f;
            if (variant.Ingredients.TryGetValue(PrecastRecipes.Sulphur, out var sulphur))
            {
                float gas = sulphur * PrecastTuning.OffgasFraction;
                state.JobSulphurDioxide = gas * PrecastTuning.SulphurDioxideShare;
                state.JobHydrogenSulphide = gas * (1f - PrecastTuning.SulphurDioxideShare);
            }
            state.JobSteam = variant.Water * PrecastTuning.WaterVapourFraction;
            float binder = 0f;
            foreach (var b in Binders) if (variant.Ingredients.TryGetValue(b, out var n)) binder += n;
            state.JobHeatJoules = binder * PrecastTuning.HydrationHeatPerItem;
        }

        public static void Emit(WaterPurifier plant, PrecastPlant.State state, float dt)
        {
            if (state.JobSeconds <= 0f) return;
            float part = Mathf.Min(dt, state.JobLeft) / state.JobSeconds;
            if (part <= 0f) return;
            var room = Controller(plant)?.SampleAir(plant.WorldGrid);
            if (room == null) return;
            lock (room)
            {
                if (state.JobSulphurDioxide > 0f) GasCoreGas.Add(room, "regolith:sulphur_dioxide", state.JobSulphurDioxide * part, 400f);
                if (state.JobHydrogenSulphide > 0f) GasCoreGas.Add(room, "regolith:hydrogen_sulphide", state.JobHydrogenSulphide * part, 400f);
                if (state.JobSteam > 0f) Gases.Add(room, "Steam", state.JobSteam * part, 330f);
                if (state.JobHeatJoules > 0f) room.GasMixture.AddEnergy(new MoleEnergy(state.JobHeatJoules * part));
            }
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class PrecastTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!PrecastPlant.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var text = PrecastTooltip.Summary(__instance);
            if (!string.IsNullOrEmpty(__result.State) && __result.State.Contains(text)) return; // over the screen the panel text is already this summary
            __result.State =string.IsNullOrEmpty(__result.State) ? text : __result.State + "\n" + text;
        }
    }

    internal static class PrecastTooltip
    {
        public static string Summary(Thing plant)
        {
            var s = PrecastPlant.For(plant);
            var sb = new StringBuilder();
            lock (s)
            {
                if (s.Selected == 0 && s.Mould == null) sb.Append(Loc.T("RegolithPrecastNoMould", "No mould fitted"));
                else
                {
                    string source = s.Selected > 0 && s.Selected <= PrecastRecipes.Ordered.Count
                        ? Loc.T("RegolithPrecastProductByLogic", "Product chosen by logic (Setting {0})", s.Selected)
                        : Loc.T("RegolithPrecastMould", "Mould: {0}", Prefab.Find<Thing>(Animator.StringToHash(s.Mould ?? ""))?.DisplayName ?? s.Mould);
                    if (PrecastPlant.CurrentRecipe(s, out var current)) sb.Append(Loc.T("RegolithPrecastMaking", "Making: {0}   ({1})", ProductName(current), source));
                    else sb.Append(source);
                    if (s.JobLeft > 0f) sb.Append(s.JobHeated && s.JobAccelerated ? Loc.T("RegolithPrecastCuringHeatedAccelerated", "\nCuring {0:0} s (heated) (accelerated)", s.JobLeft)
                        : s.JobHeated ? Loc.T("RegolithPrecastCuringHeated", "\nCuring {0:0} s (heated)", s.JobLeft)
                        : s.JobAccelerated ? Loc.T("RegolithPrecastCuringAccelerated", "\nCuring {0:0} s (accelerated)", s.JobLeft)
                        : Loc.T("RegolithPrecastCuring", "\nCuring {0:0} s", s.JobLeft));
                    if (s.JobLeft > 0f && (s.JobSulphurDioxide > 0f || s.JobSteam > 0f || s.JobHeatJoules > 0f))
                        sb.Append(Loc.T("RegolithPrecastGivingOff", "\nGiving off into the room: {0}", string.Join(", ", new[] { s.JobSulphurDioxide > 0f ? Loc.T("RegolithPrecastGasSulphurDioxide", "sulphur dioxide") : null, s.JobHydrogenSulphide > 0f ? Loc.T("RegolithPrecastGasHydrogenSulphide", "hydrogen sulphide") : null, s.JobSteam > 0f ? Loc.T("RegolithPrecastGasWaterVapour", "water vapour") : null, s.JobHeatJoules > 0f ? Loc.T("RegolithPrecastGasHeat", "heat") : null }.Where(x => x != null))));
                    else if (PrecastPlant.CurrentRecipe(s, out var recipe))
                    {
                        // like a manufacturing machine's recipe list: every way to make the product, what each needs and what the plant holds of it
                        sb.Append(Loc.T("RegolithPrecastIngredientsHeader", "\nIngredients (held / needed):"));
                        foreach (var variant in recipe.Variants)
                        {
                            var parts = new List<string>();
                            bool complete = true;
                            foreach (var i in variant.Ingredients)
                            {
                                float have = s.Ingredients.TryGetValue(i.Key, out var h) ? h : 0f;
                                if (have + 1e-4f < i.Value) complete = false;
                                parts.Add(Loc.T("RegolithPrecastIngredientLine", "{0} {1:0.#}/{2:0.#}", Name(i.Key), have, i.Value));
                            }
                            if (variant.Water > 0f)
                            {
                                float haveWater = s.Ingredients.TryGetValue(PrecastRecipes.WaterKey, out var hw) ? hw : 0f;
                                if (haveWater + 1e-4f < variant.Water) complete = false;
                                parts.Add(Loc.T("RegolithPrecastWaterLine", "Water {0:0.#}/{1:0} mol", haveWater, variant.Water));
                            }
                            variant.Normalise();
                            for (int ai = 0; ai < variant.Accelerators.Count; ai++)
                            {
                                var accel = variant.Accelerators[ai];
                                var line = string.Join(", ", accel.Items.Select(a => Loc.T("RegolithPrecastAcceleratorLine", "{0} {1:0.##}/{2:0.##} (cure {3} % as long)", Name(a.Key), s.Ingredients.TryGetValue(a.Key, out var ha) ? ha : 0f, a.Value, (int)(accel.Acceleration * 100f))));
                                parts.Add(ai == 0 ? Loc.T("RegolithPrecastOptional", "optional {0}", line) : Loc.T("RegolithPrecastAlternative", "or else {0}", line));
                            }
                            sb.Append(Loc.T("RegolithPrecastVariantLine", "\n  {0}{1}: {2}{3}", complete ? Loc.T("RegolithPrecastReadyTag", "[ready] ") : "", variant.Name, string.Join(", ", parts), variant.Heated ? Loc.T("RegolithPrecastHeatedCureTag", " (heated cure)") : ""));
                        }
                    }
                }
                if (s.Ingredients.Any(i => i.Value >= 0.05f)) sb.Append(Loc.T("RegolithPrecastStored", "\nStored: {0}", string.Join(", ", s.Ingredients.Where(i => i.Value >= 0.05f).Select(i => Loc.T("RegolithPrecastIngredientStored", "{0} {1:0.#}", Name(i.Key), i.Value)))));
                if (s.PendingTotal > 0.05f) sb.Append(Loc.T("RegolithPrecastWaitingToLeave", "\nWaiting to leave: {0}", RegolithText.List(s.Pending)));
                if (s.AirKPa >= 0f) sb.Append(s.AirHot ? Loc.T("RegolithPrecastAirWaitsHot", "\nWaiting: air {0:0.##} kPa too low for molten sulphur (min {1:0.##})", s.AirKPa, s.AirNeedKPa)
                    : Loc.T("RegolithPrecastAirWaitsWet", "\nWaiting: air {0:0.##} kPa too low, water would boil (min {1:0.##})", s.AirKPa, s.AirNeedKPa));
                if (s.RefusedId != 0L && s.RefusedName != null) sb.Append(Loc.T("RegolithPrecastFeedBinRefused", "\nIn the feed bin: {0}, not taken ({1})", s.RefusedName, s.RefusedWhy ?? Loc.T("RegolithPrecastRefuseCannotUse", "it cannot be used")));
            }
            return sb.ToString();
        }

        public static string ProductName(PrecastRecipe r)
        {
            string id = r.Id ?? r.Mould;
            if (id == "slab") return Loc.T("RegolithPrecastProductSlab", "Slab (wall panel)");
            if (id == "ramp") return Loc.T("RegolithPrecastProductRamp", "Ramp");
            if (id == "block") return Loc.T("RegolithPrecastProductBlock", "Block (1x1 foundation)");
            if (id != null && id.StartsWith("block_")) return Loc.T("RegolithPrecastProductFoundation", "Foundation {0}", id.Substring(6));
            return id;
        }

        private static string Name(string key)
        {
            if (key == PrecastRecipes.Sulphur) return Loc.T("RegolithPrecastSulphurMol", "Sulphur (mol)");
            if (key == PrecastRecipes.WaterKey) return Loc.T("RegolithPrecastWaterMol", "Water (mol)");
            return Prefab.Find<Thing>(Animator.StringToHash(key))?.DisplayName ?? key;
        }
    }
}
