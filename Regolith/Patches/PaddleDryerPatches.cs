using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    /// Paddle Dryer (DESIGN-NOTES-PADDLE-DRYER.md): an indirect dryer on the Water Purifier body. Wet items and filter
    /// cakes go in on the chute or in the bin; it gives what the kiln's drying gives (a cake gives the product; a wet item gives Crude X, or the product where its
    /// liquor leaves nothing else). Heat comes through the jacket from a gas pipe port and a liquid pipe port (neither lets anything into the machine) and from its
    /// own element, switched by a second button. The water leaves as steam on the vapour port, or into the surroundings where no pipe is joined.
    ///
    /// Energy is conserved: the water in an item is taken to be
    /// liquid at <see cref="DryerTuning.FeedKelvin"/>; each heat source warms the water it dries from there to the temperature the steam leaves at, and pays the
    /// latent heat; the steam leaves at water's boiling point, or at the source's own temperature when that is lower. What leaves a source is what the steam carries.
    /// </summary>
    internal static class PaddleDryer
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.PaddleDryerName);
        public static readonly int MirroredHash = Animator.StringToHash(ContentRegistry.PaddleDryerMirroredName);

        /// <summary>Either hand of the machine.</summary>
        public static bool Is(Thing t) => t != null && (t.PrefabHash == Hash || t.PrefabHash == MirroredHash);

        public class State
        {
            [JsonProperty("charges")] public Dictionary<int, float> Charges = new Dictionary<int, float>();   // wet items and cakes waiting to be dried, by item hash
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>();   // dried items waiting to leave, by item hash
            [JsonProperty("element")] public bool ElementOn;
            [JsonIgnore] public Atmosphere GasHeat, Vapour;       // the two added ports' pipe networks, found on the main thread
            [JsonIgnore] public bool Drying;                      // it is drying, or would be if powered: sets the motor's draw
            [JsonIgnore] public float ElementWatts;               // what the element gives, or would give if powered: its draw
            [JsonIgnore] public float GasWatts, LiquidWatts;      // heat taken from each pipe on the last tick
            [JsonIgnore] public bool Starved, VapourFull;
            [JsonIgnore] public float LogClock;
            [JsonIgnore] public float Total => Charges.Values.Sum();
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _nextLook;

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
                States.Clear(); Instances.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        /// <summary>The drive coupling turns while the machine dries (a look only).</summary>
        public static bool Turning(Thing t) => For(t).Drying;

        /// <summary>Main thread, once a second: find the added ports' pipe networks, and send finished product out of the chute.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1f;
            List<KeyValuePair<long, Thing>> machines;
            lock (States) machines = Instances.ToList();
            foreach (var kv in machines)
            {
                var machine = kv.Value;
                if (machine == null || machine.ThingTransform == null) { lock (States) Instances.Remove(kv.Key); continue; }
                var state = For(machine);
                var gas = PortNetwork(machine, PaddleDryerArt.HeatGasName);
                var vapour = PortNetwork(machine, PaddleDryerArt.VapourName);
                int product = 0; float items = 0f;
                lock (state)
                {
                    state.GasHeat = gas; state.Vapour = vapour;
                    bool empty = state.Total <= 1e-3f;
                    foreach (var p in state.Pending.ToList())
                    {
                        float v = p.Value;
                        if (empty && v >= 0.999f && v < 1f) state.Pending[p.Key] = v = 1f; // parts of an item that add up to one must not stick just short of it
                        if (!FullStacks.Waits(machine, p.Key, v) && v >= 1f && v > items) { items = v; product = p.Key; }
                    }
                }
                if (product == 0) continue;
                var prefab = Prefab.Find<Ore>(product);
                if (prefab == null) { lock (state) state.Pending.Remove(product); continue; }
                int qty = RegolithExport.Send(machine, prefab, items);   // 0 means the output is busy, so it waits
                if (qty <= 0) continue;
                FullStacks.Sent(machine, product);
                lock (state) state.Pending[product] = items - qty;
                Plugin.Debug($"Paddle Dryer {kv.Key}: sent out {qty} {prefab.PrefabName}.");
            }
        }

        private static Atmosphere PortNetwork(Thing t, string colliderName)
        {
            var port = (t as SmallGrid)?.OpenEnds?.FirstOrDefault(c => c != null && c.Collider != null && c.Collider.name == colliderName);
            return port?.GetPipe()?.PipeNetwork?.Atmosphere;
        }

        /// <summary>What drying one of this item takes and gives: moles of water, and the item and count that come out. False for anything that does not dry.</summary>
        public static bool TryDrying(int hash, out float waterMol, out int outHash, out float outPerItem)
        {
            if (Precipitates.TryGetWet(hash, out var p))
            {
                waterMol = p.WetWaterMol; outPerItem = p.CrudePerWet;
                outHash = p.HasCrude ? Animator.StringToHash(p.CrudeItem) : p.ProductHash;
                return true;
            }
            if (Precipitates.TryGetCake(hash, out p))
            {
                waterMol = p.CakeWaterMol; outPerItem = 1f; outHash = p.ProductHash;
                return true;
            }
            waterMol = outPerItem = 0f; outHash = 0;
            return false;
        }

        private class Source { public Atmosphere Net; public bool Element, Liquid; public float Joules, SteamKelvin, Used; }

        /// <summary>The atmosphere tick. Plans the drying whether or not the machine is powered (so the draw it asks for does not drop to nothing and flicker), and does it only when powered.</summary>
        public static void Dry(WaterPurifier machine, float dt)
        {
            var state = For(machine);
            Atmosphere gasNet, vapourNet; List<KeyValuePair<int, float>> charges; bool elementOn;
            lock (state) { gasNet = state.GasHeat; vapourNet = state.Vapour; charges = state.Charges.Where(c => c.Value > 1e-4f).ToList(); elementOn = state.ElementOn; }
            if (!machine.IsStructureCompleted || !machine.OnOff || charges.Count == 0)
            {
                lock (state) { state.Drying = state.Starved = state.VapourFull = false; state.ElementWatts = state.GasWatts = state.LiquidWatts = 0f; }
                return;
            }

            bool full = false;
            if (vapourNet != null) lock (vapourNet) full = vapourNet.PressureGassesAndLiquids.ToFloat() > DryerTuning.VapourMaxKPa;

            // The heat on offer this tick: each pipe port first (100 W per kelvin above 323 K, never cooling its pipe below that), then the element.
            var sources = new List<Source>();
            void Pipe(Atmosphere net, bool liquid)
            {
                if (net == null) return;
                float kelvin, capacity; lock (net) { kelvin = net.Temperature.ToFloat(); capacity = (float)net.GasMixture.HeatCapacity.ToDouble(); }
                float over = kelvin - DryerTuning.JacketBaseKelvin;
                if (!(over > 0f) || !(capacity > 0f)) return;
                sources.Add(new Source { Net = net, Liquid = liquid, Joules = Mathf.Min(DryerTuning.PortWattsPerKelvin * over * dt, capacity * over), SteamKelvin = Mathf.Min(DryerTuning.BoilKelvin, kelvin) });
            }
            Pipe(gasNet, false);
            Pipe(machine.InputNetwork?.Atmosphere, true);
            if (elementOn) sources.Add(new Source { Element = true, Joules = DryerTuning.ElementWatts * dt, SteamKelvin = DryerTuning.BoilKelvin });

            float budget = DryerTuning.ItemsPerSecond * dt, dried = 0f;
            var taken = new List<(int Hash, float Items, int Out, float Yield)>();
            var steam = new List<(float Mol, float Kelvin)>();
            if (!full)
                foreach (var charge in charges)
                {
                    if (budget <= 1e-6f) break;
                    if (!TryDrying(charge.Key, out var water, out var outHash, out var yield)) continue;
                    float want = Mathf.Min(charge.Value, budget), done = 0f;
                    foreach (var s in sources)
                    {
                        float left = want - done;
                        if (left <= 1e-7f) break;
                        float perItem = water * (DryerTuning.LatentJPerMol + DryerTuning.WaterHeatJPerMolK * Mathf.Max(0f, s.SteamKelvin - DryerTuning.FeedKelvin));
                        float n = perItem > 0f ? Mathf.Min(left, (s.Joules - s.Used) / perItem) : left;
                        if (n <= 1e-7f) continue;
                        s.Used += n * perItem; done += n;
                        if (water > 0f) steam.Add((n * water, s.SteamKelvin));
                    }
                    if (done <= 1e-7f) continue;
                    taken.Add((charge.Key, done, outHash, yield));
                    budget -= done; dried += done;
                }

            float element = sources.Where(s => s.Element).Sum(s => s.Used) / dt;
            lock (state)
            {
                state.VapourFull = full;
                state.Drying = dried > 0f;
                state.Starved = !full && dried <= 0f;
                state.ElementWatts = element;
                if (!machine.Powered) { state.GasWatts = state.LiquidWatts = 0f; return; }
                state.GasWatts = sources.Where(s => !s.Element && !s.Liquid).Sum(s => s.Used) / dt;
                state.LiquidWatts = sources.Where(s => s.Liquid).Sum(s => s.Used) / dt;
                foreach (var t in taken)
                {
                    state.Charges.TryGetValue(t.Hash, out var have);
                    float used = Mathf.Min(t.Items, have); // the store may have been emptied since the plan was made
                    float rest = have - used;
                    if (rest <= 1e-4f) state.Charges.Remove(t.Hash); else state.Charges[t.Hash] = rest;
                    state.Pending.TryGetValue(t.Out, out var made);
                    made += used * t.Yield;
                    if (Mathf.Abs(made - Mathf.Round(made)) < 0.001f) made = Mathf.Round(made);
                    state.Pending[t.Out] = made;
                }
            }
            if (!machine.Powered) return;

            foreach (var s in sources)
                if (!s.Element && s.Used > 0f) lock (s.Net) s.Net.GasMixture.RemoveEnergy(new MoleEnergy(s.Used));
            if (steam.Count > 0)
            {
                if (vapourNet != null) lock (vapourNet) foreach (var v in steam) Gases.Add(vapourNet, "Steam", v.Mol, v.Kelvin);
                else
                {
                    var air = AtmosphericsController.World?.SampleGlobalAtmosphere(machine.WorldGrid);
                    if (air != null) foreach (var v in steam) Gases.QueueAddSteam(air, v.Mol, v.Kelvin, machine.WorldGrid);
                }
            }

            state.LogClock += dt;
            if (state.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
            {
                state.LogClock = 0f;
                Plugin.Debug($"Paddle Dryer {machine.ReferenceId}: store {state.Total:0.##} items; dried {dried:0.###} this tick; heat gas {state.GasWatts:0} W, liquid {state.LiquidWatts:0} W, element {state.ElementWatts:0} W; vapour {(vapourNet != null ? "piped" : "vented")}.");
            }
        }
    }

    internal static class DryerTuning
    {
        // Design figures (DESIGN-NOTES-PADDLE-DRYER.md).
        public static float ItemsPerSecond = 0.5f, ChargeCap = 5f;
        public static float PortWattsPerKelvin = 100f;                  // each heat port, above JacketBaseKelvin (the kiln jacket's figure)
        public static float JacketBaseKelvin => PrecipitateDrying.DryingKelvin; // 323 K, the open-air drying threshold
        public static float ElementWatts = 1000f, DryWatts = 100f, IdleWatts = 10f;
        public static float LatentJPerMol => (float)SolutionLiquids.GameWaterLatent;   // the game's own water, 8,000
        // For the energy balance of the steam.
        public static float WaterHeatJPerMolK => SolutionLiquids.GameWaterSpecificHeat; // 72, water and steam alike in the game
        public static float FeedKelvin = 293.15f;                       // the water in an item is taken to be at room temperature: items carry no temperature
        public static float BoilKelvin = 373.15f;                       // steam leaves at water's boiling point, or at a cooler heat source's temperature
        public static float VapourMaxKPa = 3000f;                       // it stops while the vapour pipe is above this (the Acid Plant's steam line figure)
    }

    /// <summary>Never a purifier.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "IsOperable", MethodType.Getter)]
    internal static class DryerNotAPurifierPatch
    {
        private static bool Prefix(WaterPurifier __instance, ref bool __result)
        {
            if (!PaddleDryer.Is(__instance)) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>Items, on the server tick: wet items and filter cakes are taken into the store; anything else waits in the open bin.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "OnServerImportTick")]
    internal static class DryerImportPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!PaddleDryer.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) return false;

            if (__instance.IsNextImportReady) __instance.TryChuteImport();
            bool waiting = FeedBinHold.Waiting(__instance, __instance.ImportSlot);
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

        internal static void Handle(WaterPurifier dryer, DynamicThing thing)
        {
            var state = PaddleDryer.For(dryer);
            if (!PaddleDryer.TryDrying(thing.PrefabHash, out _, out _, out _))
            {
                FeedBinHold.Refuse(dryer, dryer.InteractImport, thing, Loc.T("RegolithDryerRefuseNotWet", "it is not a wet precipitate or a filter cake"), 0);
                return;
            }
            float qty = thing is Stackable stack ? stack.Quantity : 1f;
            float room;
            lock (state) room = DryerTuning.ChargeCap - state.Total;
            if (room < 1f) { FeedBinHold.Refuse(dryer, dryer.InteractImport, thing, Loc.T("RegolithDryerRefuseFull", "the dryer is full"), 20); return; }
            int take = Mathf.FloorToInt(Mathf.Min(qty, room));
            lock (state)
            {
                state.Charges.TryGetValue(thing.PrefabHash, out var have);
                state.Charges[thing.PrefabHash] = have + take;
            }
            if (take >= qty || !(thing is Stackable s)) OnServer.Destroy(thing);
            else s.SetQuantity((int)(qty - take));
            Plugin.Debug($"Paddle Dryer {dryer.ReferenceId}: took {take} {thing.PrefabName}.");
        }
    }

    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnImportClosingComplete))]
    internal static class DryerClosedPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (!PaddleDryer.Is(__instance) || !GameManager.RunSimulation) return;
            var thing = __instance.ImportingThing;
            if (thing != null) DryerImportPatch.Handle(__instance, thing);
        }
    }

    /// <summary>Every pipe is optional and there is no charcoal: the error light only means the machine is not finished.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.AssessError))]
    internal static class DryerErrorPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!PaddleDryer.Is(__instance)) return true;
            if (GameManager.RunSimulation && __instance.HasErrorState && __instance.Error == 1) OnServer.Interact(__instance.InteractError, 0);
            return false;
        }
    }

    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnAtmosphericTick))]
    internal static class DryerTickPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (PaddleDryer.Is(__instance)) PaddleDryer.Dry(__instance, AtmosphericsManager.Instance.TickSpeedSeconds);
        }
    }

    /// <summary>Idle 10 W (the prefab's own figure), 100 W while drying, plus what the element gives.</summary>
    [HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower))]
    internal static class DryerPowerPatch
    {
        private static void Postfix(Device __instance, ref float __result)
        {
            if (!(__instance is WaterPurifier) || !PaddleDryer.Is(__instance) || __result <= 0f) return;
            var s = PaddleDryer.For(__instance);
            if (s.Drying) __result += DryerTuning.DryWatts - DryerTuning.IdleWatts;
            __result += s.ElementWatts;
        }
    }

    [HarmonyPatch(typeof(WaterPurifier), "GetInfoPanelOperationText")]
    internal static class DryerPanelPatch
    {
        private static void Postfix(WaterPurifier __instance, ref StringBuilder __result)
        {
            if (!PaddleDryer.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.IsClient) { __result = new StringBuilder(Murk.Regolith.Multiplayer.ClientNote); return; }
            __result = new StringBuilder(DryerText.Summary(__instance));
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class DryerTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!PaddleDryer.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            RegolithText.Append(ref __result, DryerText.Summary(__instance));
        }
    }

    internal static class DryerText
    {
        public static string Summary(Thing dryer)
        {
            var state = PaddleDryer.For(dryer);
            var sb = new StringBuilder();
            float total, gas, liquid, element; bool elementOn, starved, vapourFull, vented;
            lock (state)
            {
                total = state.Total; gas = state.GasWatts; liquid = state.LiquidWatts; element = state.ElementWatts;
                elementOn = state.ElementOn; starved = state.Starved; vapourFull = state.VapourFull; vented = state.Vapour == null;
                sb.Append(Loc.T("RegolithDryerStore", "Store {0:0.#} / {1:0} items", total, DryerTuning.ChargeCap));
                string drying = RegolithText.List(state.Charges);
                if (drying.Length > 0) sb.Append(Loc.T("RegolithDryerDrying", "\nTo dry: {0}", drying));
                else sb.Append(Loc.T("RegolithDryerEmpty", "\nEmpty"));
                string leaving = RegolithText.List(state.Pending);
                if (leaving.Length > 0) sb.Append(Loc.T("RegolithDryerWaitingToLeave", "\nWaiting to leave: {0}", leaving));
            }
            sb.Append(elementOn ? Loc.T("RegolithDryerElementOn", "\nElement on ({0:0.#} kW at most)", DryerTuning.ElementWatts / 1000f)
                                : Loc.T("RegolithDryerElementOff", "\nElement off"));
            sb.Append(Loc.T("RegolithDryerHeat", "\nHeat: gas pipe {0:0.#} kW, liquid pipe {1:0.#} kW, element {2:0.#} kW", gas / 1000f, liquid / 1000f, element / 1000f));
            if (vented) sb.Append(Loc.T("RegolithDryerVented", "\nNo vapour pipe: venting steam"));
            if (dryer is WaterPurifier p && p.IsStructureCompleted && total > 0.05f)
            {
                if (!p.OnOff) sb.Append("\n" + Loc.T("RegolithCommonSwitchedOff", "Switched off."));
                else if (!p.Powered) sb.Append("\n" + Loc.T("RegolithCommonNoPower", "No power."));
                else if (vapourFull) sb.Append(Loc.T("RegolithDryerVapourFull", "\nVapour pipe over {0:0} kPa: drying paused", DryerTuning.VapourMaxKPa));
                else if (starved) sb.Append(Loc.T("RegolithDryerNoHeat", "\nNo heat: needs above {0:0} K or the element", DryerTuning.JacketBaseKelvin));
            }
            string inBin = FeedBinHold.Describe(dryer);
            if (inBin != null) sb.Append("\n" + inBin);
            return sb.ToString();
        }
    }

    /// <summary>
    /// The element's button: the orange cap beside the switch (drawn by the art; Art/blender/make_paddledryer.py ELEMENT_X). The click zone is a Button1, free
    /// on this body, recognised by its collider's name. The setting is the host's and is saved; a multiplayer client's click does nothing.
    /// </summary>
    internal static class DryerElementButton
    {
        public const string ZoneName = "RegolithDryerElement";
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();

        public static void Install(Structure st, bool leftToRight)
        {
            try
            {
                if (st == null) return;
                var template = st.Interactables.FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (template == null || st.Interactables.Any(i => i != null && i.Action == InteractableType.Button1))
                {
                    Plugin.Log.LogWarning($"[Regolith] Element button not added to {st.PrefabName} (an on/off click zone to copy settings from {template != null}, Button1 already used {st.Interactables.Any(i => i != null && i.Action == InteractableType.Button1)}).");
                    return;
                }
                var at = new Vector3(leftToRight ? -0.57f : 0.41f, 0.8095f, 0.245f);
                var size = new Vector3(0.10f, 0.07f, 0.07f);
                var zone = new GameObject(ZoneName);
                zone.transform.SetParent(st.transform, false);
                zone.transform.localPosition = at;
                zone.layer = template.Collider.gameObject.layer; zone.tag = template.Collider.gameObject.tag;
                var box = zone.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = Vector3.zero; box.size = size;
                st.Interactables.Add(new Interactable
                {
                    Parent = st, Collider = box, Action = InteractableType.Button1, Bounds = new Bounds(Vector3.zero, size),
                    StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                });
                Plugin.Log.LogInfo($"[Regolith] Element button added to {st.PrefabName} at {at:0.000} size {size:0.00}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Element button not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        public static bool IsZone(Interactable i) => i != null && i.Action == InteractableType.Button1 && i.Collider != null && i.Collider.name == ZoneName;

        public static void InstallPatches(Harmony harmony)
        {
            for (var t = typeof(WaterPurifier); t != null; t = t.BaseType)
            {
                var method = t.GetMethod("InteractWith", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (method == null) continue;
                if (Patched.Add(method)) harmony.Patch(method, prefix: new HarmonyMethod(typeof(DryerElementButton).GetMethod(nameof(InteractPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                break;
            }
            Plugin.Log.LogInfo($"[Regolith] Element button clicks installed on {string.Join(", ", Patched.Select(m => m.DeclaringType.Name))}.");
        }

        private static bool InteractPrefix(Thing __instance, Interactable interactable, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!IsZone(interactable) || !PaddleDryer.Is(__instance)) return true;
            var state = PaddleDryer.For(__instance);
            bool on; lock (state) on = state.ElementOn;
            var action = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = on ? Loc.T("RegolithDryerElementSwitchOff", "Element off") : Loc.T("RegolithDryerElementSwitchOn", "Element on") };
            action.AppendStateMessage(on ? Loc.T("RegolithDryerElementIsOn", "Element on ({0:0.#} kW at most)", DryerTuning.ElementWatts / 1000f)
                                         : Loc.T("RegolithDryerElementIsOff", "Element off"));
            if (doAction && GameManager.RunSimulation) lock (state) state.ElementOn = !state.ElementOn;
            __result = action.Succeed();
            return false;
        }
    }

    /// <summary>The zone would otherwise be named "Button1" in the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetContextualName))]
    internal static class DryerElementNamePatch
    {
        private static void Postfix(Interactable interactable, ref string __result)
        {
            if (DryerElementButton.IsZone(interactable)) __result = Loc.T("RegolithDryerElementName", "Element button");
        }
    }
}
