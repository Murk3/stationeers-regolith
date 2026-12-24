using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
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
    /// Belt Filter (DESIGN-NOTES-BELT-FILTER.md): a copy of the Water Purifier body (chute in, liquid in, liquid out, power, data) that
    /// washes wet precipitate. A "Wet X" item goes in on the chute or in the bin; hot wash water arrives on the liquid input; the machine
    /// takes Precipitate.Wash.WaterMol of it per item, puts out one "X Filter Cake" on the cake chute and the mother liquor the item carried
    /// plus the spent wash water, less the water the cake keeps, on the liquid output. What a precipitate needs is data
    /// (Regolith/Chemistry/precipitates.json, Mining/Precipitates.cs). The vanilla purifier logic (charcoal, polluted water) is switched
    /// off for this prefab. Settings: 0.5 items a second, a flat 100 W while switched on, wash water at least Wash.MinKelvin.
    /// </summary>
    internal static class BeltFilter
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.BeltFilterName);
        public static readonly int MirroredHash = Animator.StringToHash(ContentRegistry.BeltFilterMirroredName);

        /// <summary>Either hand of the machine: the mirrored one is the same filter.</summary>
        public static bool Is(Thing t) => t != null && (t.PrefabHash == Hash || t.PrefabHash == MirroredHash);

        /// <summary>Per machine: wet items waiting to be washed (by item hash), and filter cake ready to leave (by item hash).</summary>
        public class State
        {
            [JsonProperty("charges")] public Dictionary<int, float> Charges = new Dictionary<int, float>();
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>();
            [JsonProperty("owed")] public Dictionary<int, float> Owed = new Dictionary<int, float>();   // by cake hash: product dissolved into the wash liquor so far, in cakes; a whole one is taken from a finished cake
            [JsonIgnore] public float LogClock;
            [JsonIgnore] public float Total { get { lock (this) return Charges.Values.Sum(); } }
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _nextOut;

        /// <summary>Main thread: send the finished cake out of each filter's cake chute, a stack at a time (whole items only; the rest waits).</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextOut) return;
            _nextOut = Time.unscaledTime + 1f;
            List<KeyValuePair<long, Thing>> machines;
            lock (States) machines = Instances.ToList();
            foreach (var kv in machines)
            {
                var machine = kv.Value;
                if (machine == null || machine.ThingTransform == null) continue;
                State state;
                lock (States) States.TryGetValue(kv.Key, out state);
                if (state == null) continue;

                int product = 0;
                float items = 0f;
                lock (state)
                    foreach (var p in state.Pending)
                        if (!FullStacks.Waits(machine, p.Key, p.Value) && p.Value >= 1f && p.Value > items) { items = p.Value; product = p.Key; }
                if (product == 0) continue;

                var prefab = Prefab.Find<Ore>(product);
                if (prefab == null) { lock (state) state.Pending.Remove(product); continue; }
                int qty = RegolithExport.Send(machine, prefab, items);   // 0 means the output is busy, so it waits
                if (qty <= 0) continue;
                FullStacks.Sent(machine, product);
                lock (state) { state.Pending.TryGetValue(product, out var now); state.Pending[product] = Mathf.Max(0f, now - qty); }   // off what waits now: the chemistry may have added since
                Plugin.Debug($"Belt Filter {kv.Key}: sent out {qty} {prefab.PrefabName}.");
            }
        }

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
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }
    }

    internal static class BeltFilterTuning
    {
        public static float ItemsPerSecond = 0.5f;     // wet items washed per second at most
        public static float OnWatts = 100f;            // drive and vacuum pump, a flat draw while switched on, set as the device's own UsedPower (as the game's Centrifuge and Recycler)
        /// <summary>
        /// Wet items held before the bin door stops taking more. Not a rate setting: a one-item store would make the bin door refuse and
        /// retry on a timer (the Leach Tank's bin locks otherwise), so the machine keeps a few items in hand; the washing rate above sets the throughput.
        /// </summary>
        public static float ChargeCap = 5f;
        public static float FlowLitresPerTick = 0.5f;  // liquor made per tick at most (the Leach Tank's figure)
        public static float MaxOutputKPa = 2000f;      // stop while the outlet pipe is above this pressure
        public static float MaxWashKelvin = 363f;      // wash water hotter than this is refused: the filter cloth (polypropylene belt cloth is sold as good to about 90 C)
    }

    /// <summary>Never a purifier: it would need charcoal to run and would pass water through.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "IsOperable", MethodType.Getter)]
    internal static class BeltFilterNotAPurifierPatch
    {
        private static bool Prefix(WaterPurifier __instance, ref bool __result)
        {
            if (!BeltFilter.Is(__instance)) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>Items, on the server tick: wet precipitate is taken into the store; anything else waits in the open bin.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "OnServerImportTick")]
    internal static class BeltFilterImportPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!BeltFilter.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) return false;

            if (__instance.IsNextImportReady) __instance.TryChuteImport();
            bool waiting = FeedBinHold.Waiting(__instance, __instance.ImportSlot); // a refused item sits in the open bin: do not shut the door on it
            if (!waiting && __instance.CanBeginImport) OnServer.Interact(__instance.InteractImport, 1);

            if (__instance.IsImportClosed)
            {
                var thing = __instance.ImportingThing;
                if (waiting) OnServer.Interact(__instance.InteractImport, 0);
                else if (thing != null) Handle(__instance, thing);
                else OnServer.Interact(__instance.InteractImport, 0);
            }
            if (!__instance.OnOff) OnServer.Interact(__instance.InteractImport, 0);
            return false;
        }

        internal static void Handle(WaterPurifier filter, DynamicThing thing)
        {
            var state = BeltFilter.For(filter);
            bool wet = Precipitates.TryGetWet(thing.PrefabHash, out var precipitate);
            if (wet && precipitate.DryOnly)
            {
                Plugin.Debug($"Belt Filter {filter.ReferenceId}: {thing.PrefabName} has nothing to wash out; left in the open bin.");
                FeedBinHold.Refuse(filter, filter.InteractImport, thing, Loc.T("RegolithBeltRefuseDryOnly", "it needs no washing"), 0);
            }
            else if (wet)
            {
                float qty = thing is Stackable stack ? stack.Quantity : 1f;
                float room;
                lock (state) room = BeltFilterTuning.ChargeCap - state.Total;
                if (room < 1f) { FeedBinHold.Refuse(filter, filter.InteractImport, thing, Loc.T("RegolithBeltRefuseFull", "the filter is full"), 20); return; } // it waits in the OPEN bin and is tried again
                int take = Mathf.FloorToInt(Mathf.Min(qty, room));
                lock (state)
                {
                    state.Charges.TryGetValue(thing.PrefabHash, out var have);
                    state.Charges[thing.PrefabHash] = have + take;
                }
                if (take >= qty || !(thing is Stackable s)) OnServer.Destroy(thing);
                else s.SetQuantity((int)(qty - take));
                Plugin.Debug($"Belt Filter {filter.ReferenceId}: took {take} {thing.PrefabName} (store {state.Total:0.#} / {BeltFilterTuning.ChargeCap:0}).");
            }
            else
            {
                Plugin.Debug($"Belt Filter {filter.ReferenceId}: {thing.PrefabName} is not a wet precipitate; left in the open bin.");
                FeedBinHold.Refuse(filter, filter.InteractImport, thing, Loc.T("RegolithBeltRefuseNotWet", "it is not a wet precipitate"), 0);
            }
        }
    }

    /// <summary>The purifier re-opens its door the moment it closes on anything but charcoal; take the item right after that happens.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnImportClosingComplete))]
    internal static class BeltFilterClosedPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (!BeltFilter.Is(__instance) || !GameManager.RunSimulation) return;
            var thing = __instance.ImportingThing;
            if (thing != null) BeltFilterImportPatch.Handle(__instance, thing);
        }
    }

    /// <summary>The purifier's Error light means "no charcoal". Here it only means the connections or build are not ready.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.AssessError))]
    internal static class BeltFilterErrorPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!BeltFilter.Is(__instance)) return true;
            bool ready = __instance.InputNetwork != null && __instance.OutputNetwork != null && __instance.IsStructureCompleted; // not IsInputValid: it flickers while the network processes events
            if (GameManager.RunSimulation && __instance.HasErrorState && __instance.Error == 0 && !ready)
                OnServer.Interact(__instance.InteractError, 1);
            else if ((GameManager.RunSimulation && __instance.HasErrorState && __instance.Error == 1 && ready) || !__instance.OnOff || !__instance.Powered)
                OnServer.Interact(__instance.InteractError, 0);
            return false;
        }
    }

    /// <summary>The info panel says it needs charcoal; replace that with what the filter is doing.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "GetInfoPanelOperationText")]
    internal static class BeltFilterPanelPatch
    {
        private static void Postfix(WaterPurifier __instance, ref StringBuilder __result)
        {
            if (!BeltFilter.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.IsClient) { __result = new StringBuilder(Murk.Regolith.Multiplayer.ClientNote); return; }
            __result = new StringBuilder(BeltFilterText.Summary(__instance));
        }
    }

    /// <summary>The same summary anywhere on the machine, not only over its screen (and when it is unpowered).</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class BeltFilterTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!BeltFilter.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            RegolithText.Append(ref __result, BeltFilterText.Summary(__instance));
        }
    }

    internal static class BeltFilterText
    {
        /// <summary>What is in the store, what is waiting to leave, and why nothing is happening when nothing is.</summary>
        public static string Summary(Thing filter)
        {
            var state = BeltFilter.For(filter);
            var sb = new StringBuilder();
            float total;
            lock (state)
            {
                total = state.Total;
                sb.Append(Loc.T("RegolithBeltStore", "Store {0:0.#} / {1:0} items", total, BeltFilterTuning.ChargeCap));
                string washing = RegolithText.List(state.Charges);
                if (washing.Length > 0) sb.Append(Loc.T("RegolithBeltWashing", "\nWashing: {0}", washing));
                else sb.Append(Loc.T("RegolithBeltEmpty", "\nEmpty"));
                string leaving = RegolithText.List(state.Pending);
                if (leaving.Length > 0) sb.Append(Loc.T("RegolithBeltWaitingToLeave", "\nWaiting to leave: {0}", leaving));
            }
            string why = Stalled(filter as WaterPurifier, state);
            if (why != null) sb.Append("\n" + why);
            string inBin = FeedBinHold.Describe(filter);
            if (inBin != null) sb.Append("\n" + inBin);
            return sb.ToString();
        }

        private static string Stalled(WaterPurifier filter, BeltFilter.State state)
        {
            if (filter == null) return null;
            try
            {
                if (!filter.IsStructureCompleted) return null;
                if (filter.InputNetwork == null) return Loc.T("RegolithBeltNoWashPipe", "No wash water pipe on the inlet.");
                if (filter.OutputNetwork == null) return Loc.T("RegolithBeltNoLiquorPipe", "No liquor pipe on the outlet.");
                float total; lock (state) total = state.Total;
                if (total < 0.05f) return null;
                if (!filter.OnOff) return Loc.T("RegolithCommonSwitchedOff", "Switched off.");
                if (!filter.Powered) return Loc.T("RegolithCommonNoPower", "No power.");
                var input = filter.InputNetwork.Atmosphere; var output = filter.OutputNetwork.Atmosphere;
                if (input == null || input.GasMixture.Water.Quantity.ToFloat() < 0.5f) return Loc.T("RegolithBeltWaitingForWater", "Waiting for wash water on the inlet.");
                float need = 0f;
                lock (state) foreach (var h in state.Charges.Keys) if (Precipitates.TryGetWet(h, out var p)) need = Mathf.Max(need, p.Wash.MinKelvin);
                float have = input.Temperature.ToFloat();
                if (have > BeltFilterTuning.MaxWashKelvin) return Loc.T("RegolithBeltWaterTooHot", "Wash water too hot: {1:0} K (max {0:0})", BeltFilterTuning.MaxWashKelvin, have);
                if (have < need) return Loc.T("RegolithBeltNeedsHotWater", "Wash water too cold: {1:0} K (min {0:0})", need, have);
                if (output != null && (output.PressureGassesAndLiquids.ToFloat() > BeltFilterTuning.MaxOutputKPa || 0.9f * output.Volume.ToFloat() - output.TotalVolumeLiquids.ToFloat() <= 0.001f))
                    return Loc.T("RegolithBeltLiquorPipeFull", "Liquor pipe full");
            }
            catch { /* a network changing under us: say nothing this frame */ }
            return null;
        }
    }

    /// <summary>
    /// Washing, on the atmosphere tick. Per wet item: Wash.WaterMol of water is taken from the inlet; one filter cake is made; the mother liquor the item carried
    /// and the wash water that the cake does not keep (Wash.WaterMol less CakeWaterMol) leave on the liquid outlet; and when the precipitate has a dissolved loss
    /// and a liquid for it, the dissolved part leaves there too (the shortfall builds up until a whole cake is missing).
    /// </summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnAtmosphericTick))]
    internal static class BeltFilterWashPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (!BeltFilter.Is(__instance) || !__instance.IsStructureCompleted) return;
            var state = BeltFilter.For(__instance);
            if (state.Charges.Count == 0) return;
            if (!__instance.OnOff || !__instance.Powered) return;

            var input = __instance.InputNetwork?.Atmosphere;
            var output = __instance.OutputNetwork?.Atmosphere;
            if (input == null || output == null) return;

            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
            lock (input)
            lock (output)
            lock (state)
            {
                float budget = BeltFilterTuning.ItemsPerSecond * dt; // items washed this tick at most
                // The liquor is a liquid: it takes up volume, and a liquid pipe that is overfilled goes to enormous pressure. Leave 10% free
                // and move at most a modest volume per tick, as the Leach Tank does.
                float freeLitres = 0.9f * output.Volume.ToFloat() - output.TotalVolumeLiquids.ToFloat();
                float flowLitres = Mathf.Min(BeltFilterTuning.FlowLitresPerTick, freeLitres);
                if (flowLitres <= 0.001f || output.PressureGassesAndLiquids.ToFloat() > BeltFilterTuning.MaxOutputKPa) return;

                float kelvin = input.Temperature.ToFloat();
                if (!(kelvin > 1f)) kelvin = 293.15f; // an empty network reads 0 K
                if (kelvin > BeltFilterTuning.MaxWashKelvin) return; // too hot for the cloth: nothing is washed (the tooltip says so)
                foreach (var hash in state.Charges.Keys.ToList())
                {
                    if (budget <= 1e-6f) break;
                    float items = state.Charges[hash];
                    if (items <= 0f || !Precipitates.TryGetWet(hash, out var p)) continue;
                    if (kelvin < p.Wash.MinKelvin) continue; // the wash water is too cold: it waits

                    float lossMol = 0f;   // dissolved product leaving with the liquor, per item
                    if (p.DissolvedGramsPer100gWater > 0f && !string.IsNullOrEmpty(p.DissolvedLiquid) && GasCoreGas.Has(p.DissolvedLiquid)) lossMol = p.DissolvedMolPerItem;

                    // The dissolved loss is a liquid that carries its own water, so that water is part of what leaves, not extra: take it out of the free water.
                    float waterOut = Mathf.Max(0f, p.Wash.WaterMol - p.CakeWaterMol - lossMol * p.DissolvedWaterMol);
                    float litresPerItem = waterOut * 0.018015f + lossMol * Mathf.Max(0f, GasCoreGas.LitresPerMole(p.DissolvedLiquid ?? ""));
                    foreach (var e in p.Entrained) litresPerItem += e.Mol * e.LitresPerMol;
                    litresPerItem = Mathf.Max(0.001f, litresPerItem);

                    float water = input.GasMixture.Water.Quantity.ToFloat();
                    float n = Mathf.Min(items, budget, water * 0.95f / p.Wash.WaterMol, flowLitres / litresPerItem);
                    if (n <= 1e-5f) continue; // no wash water, or no room for the liquor: it waits

                    input.GasMixture.Water.Remove(new MoleQuantity(n * p.Wash.WaterMol));
                    Gases.Add(output, "Water", n * waterOut, kelvin);
                    foreach (var e in p.Entrained) Gases.Add(output, e.Liquid, n * e.Mol, kelvin); // a GasCore liquid or the game's water
                    if (lossMol > 0f) GasCoreGas.Add(output, p.DissolvedLiquid, n * lossMol, kelvin);

                    state.Charges[hash] = items - n;
                    int cakeHash = Animator.StringToHash(p.CakeItem);
                    state.Pending.TryGetValue(cakeHash, out var made);
                    // Each washed item adds its cake in full; what dissolved is kept as a running debt, and when that reaches a whole cake one finished cake is held back
                    // (about one in 59 for lithium carbonate). Taking the loss from each cake instead held back the very first one.
                    made += n;
                    if (Mathf.Abs(made - Mathf.Round(made)) < 0.001f) made = Mathf.Round(made);   // sums of part items must not stick at 0.9999
                    state.Owed.TryGetValue(cakeHash, out var owed);
                    owed += n * lossMol / p.ProductMolPerItem;
                    if (owed >= 1f && made >= 1f) { made -= 1f; owed -= 1f; }
                    state.Owed[cakeHash] = owed;
                    state.Pending[cakeHash] = made;
                    budget -= n;
                    flowLitres -= n * litresPerItem;
                }
                foreach (var key in state.Charges.Where(kv => kv.Value <= 1e-4f).Select(kv => kv.Key).ToList()) state.Charges.Remove(key);

                state.LogClock += dt;
                if (state.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
                {
                    state.LogClock = 0f;
                    Plugin.Debug($"Belt Filter {__instance.ReferenceId}: store {state.Total:0.##} items, inlet water {input.GasMixture.Water.Quantity.ToFloat():0.#} mol at {kelvin:0} K.");
                }
            }
        }
    }
}
