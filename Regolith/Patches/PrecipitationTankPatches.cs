using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Precipitation Tank: a stirred, heated precipitation reactor (DESIGN-NOTES-PRECIPITATION-TANK.md). Real flowsheet: liquors are fed in, heated to the
    /// recipe's temperature, the solid precipitates, the mother liquor is pumped on and the solid goes to a filter (the Belt Filter, a later machine).
    /// Built on the Evaporation Chamber like the Crystalliser, and like it the liquids are held in the machine's own store, where GasCore would
    /// otherwise boil them. Recipes are data: the "precipitation" group of Data/Recipes/kiln.json (gasIn: liquids taken from the two liquid inlets,
    /// gasOut: liquids that leave by the mother-liquor outlet and gases that leave by the vent, solidOut: items per mole of reaction that leave by
    /// the solids chute; enthalpy in joules per mole of reaction; minKelvin and maxKelvin the window; rate in moles of reaction per second).
    /// The wheel sets the temperature the heater holds, in kelvin (logic Setting). The lever drains the tank.
    /// </summary>
    internal static class PrecipitationTank
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.PrecipitationTankName);
        public const string Group = "precipitation";
        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>The temperature the heater holds when the wheel has never been set.</summary>
        public const float DefaultSetKelvin = 356f;   // inside both tank windows: aluminate 275 to 360, lithium carbonate 353 to 373

        public class State
        {
            [JsonProperty("stored")] public Dictionary<string, float> Stored = new Dictionary<string, float>();  // liquid key -> moles held
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>();     // item hash -> items waiting to leave by the solids chute
            // Reagent a recipe gives back unused (the excess soda ash): part of the mother liquor on its way to the outlet. Kept apart from Stored, so the stock waiting to react is never pumped out with it.
            [JsonProperty("leaving")] public Dictionary<string, float> Leaving = new Dictionary<string, float>();
            [JsonProperty("kelvin")] public float Kelvin;                                                       // temperature of the contents (0 = empty, unset)
            [JsonIgnore] public bool Heating, Stirring;   // drive the power draw
            [JsonIgnore] public float HeatingWatts;       // what the heater gave this tick, and so what it draws
            [JsonIgnore] public volatile bool NeedsVent;  // a recipe is waiting because it gives off gas and the vent has no pipe
            [JsonIgnore] public volatile string NeedsGas; // the gas a recipe is waiting for: its liquids are held but the gas inlet (optional) has no pipe or none of that gas in it
            [JsonIgnore] public volatile KilnRecipe TooCold; // a recipe whose liquids are held but whose temperature window the contents are below
            [JsonIgnore] public volatile KilnRecipe TooHot; // a recipe whose liquids are held but whose temperature window the contents are above
            [JsonIgnore] public float LogClock;
            [JsonIgnore] public string Running;           // the recipe that ran on the last tick, for the tooltip and logic
            [JsonIgnore] public float Reacted;            // moles of reaction per second on the last tick
            [JsonIgnore] public volatile Atmosphere ReagentNet, OutNet, GasNet; // the pipe networks on the reagent inlet, the mother-liquor outlet and the gas inlet, looked up on the main thread (see Tick)

            [JsonIgnore] public float Litres { get { lock (this) { float l = 0f; foreach (var kv in Stored.Concat(Leaving)) l += kv.Value * LitresPerMole(kv.Key); return l; } } }
            [JsonIgnore] public float Moles { get { lock (this) return Stored.Values.Sum() + Leaving.Values.Sum(); } }
            [JsonIgnore] public float HeatCapacity { get { lock (this) { float c = 0f; foreach (var kv in Stored.Concat(Leaving)) c += kv.Value * HeatPerMole(kv.Key); return c; } } }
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

        // ---- the liquids ----

        /// <summary>Litres one mole of a liquid takes: GasCore's molar volume for a GasCore liquid, the water figure for a vanilla one.</summary>
        public static float LitresPerMole(string key)
        {
            if (key.Contains(":")) { float l = GasCoreGas.LitresPerMole(key); return l > 0f ? l : 0.05f; }
            if (System.Enum.TryParse(key, out Chemistry.GasType type)) { float v = Mole.MolarVolume(type).ToFloat(); if (v > 0f) return v; }
            return 0.018f;
        }

        /// <summary>Joules per mole per kelvin: the definition's specific heat for a GasCore liquid (a solution's is that of the water it carries, Content/SolutionLiquids.cs, so tank and pipe agree), the game's own figure for a vanilla one (water 72).</summary>
        public static float HeatPerMole(string key)
        {
            if (key.Contains(":")) { float c = GasCoreGas.SpecificHeat(key); return c > 0f ? c : SolutionLiquids.GameWaterSpecificHeat; }
            if (!key.Contains(":") && System.Enum.TryParse(key, out Chemistry.GasType type)) { float c = (float)Mole.SpecificHeat(type).ToDouble(); if (c > 0f) return c; }
            return SolutionLiquids.GameWaterSpecificHeat;
        }

        /// <summary>The wheel's temperature in kelvin, or the default while the wheel has never been turned.</summary>
        public static float SetKelvin(EvaporationChamber m)
        {
            float set = (float)m.OutputSetting;
            return set >= TankTuning.MinSetKelvin ? Mathf.Min(set, TankTuning.MaxSetKelvin) : DefaultSetKelvin;
        }

        /// <summary>Liquids the recipes take in, and liquids and gases they give out.</summary>
        public static void Species(out List<string> inputs, out List<string> liquidProducts)
        {
            inputs = new List<string>(); liquidProducts = new List<string>();
            foreach (var r in KilnRecipes.GasRecipes(Group))
            {
                foreach (var k in r.GasIn.Keys) if (GasAbsorber.IsLiquid(k) && !inputs.Contains(k)) inputs.Add(k);
                foreach (var k in r.GasOut.Keys) if (GasAbsorber.IsLiquid(k) && !liquidProducts.Contains(k)) liquidProducts.Add(k);
            }
        }

        private static void Take(Atmosphere a, string key, float moles) { if (key.Contains(":")) GasCoreGas.Remove(a, key, moles); else Gases.Remove(a, key, moles); }

        // ---- the ports: see Art/review/precipitation_tank_wiring.md for how the model's connections map onto the donor's fields ----

        /// <summary>The atmospheres the five pipes lead to: liquor in (A), reagent in (B), mother liquor out, gas vent, gas in.</summary>
        public static void Ports(EvaporationChamber m, out Atmosphere liquorIn, out Atmosphere reagentIn, out Atmosphere liquorOut, out Atmosphere vent, out Atmosphere gasIn)
        {
            // A (liquor in) and the vent are the donor's own connections, so the game resolves their networks. B (reagent in), OUT (mother liquor out)
            // and the gas inlet are added ports that no device field holds (the chute conversion cleared InputConnection2), so their networks are found by
            // the connection's collider name on the main thread (Tick) and cached here.
            var s = For(m);
            liquorIn = m.InputNetwork?.Atmosphere;
            reagentIn = s.ReagentNet;
            liquorOut = s.OutNet;
            vent = m.OutputNetwork?.Atmosphere;
            gasIn = s.GasNet;
        }

        /// <summary>Main thread: the atmosphere of the pipe network on one of the model's added liquid ports, or null (no such port, no pipe, no network).</summary>
        private static Atmosphere PortNetwork(Thing t, string colliderName) => PortPipes.Network(t, colliderName);

        // ---- the solids: out of the chute, as the Crystalliser does ----

        /// <summary>Main thread: send the precipitate out of each machine's solids chute, a stack at a time.</summary>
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
                state.ReagentNet = PortNetwork(machine, PrecipitationTankArt.ReagentInletName);
                state.OutNet = PortNetwork(machine, PrecipitationTankArt.LiquorOutletName);
                state.GasNet = PortNetwork(machine, PrecipitationTankArt.GasInletName);

                int item = 0; float items = 0f;
                lock (state)
                {
                    bool empty = state.Moles <= 1e-3f;
                    foreach (var p in state.Pending.ToList())
                    {
                        float v = p.Value;
                        if (empty && v >= 0.999f && v < 1f) state.Pending[p.Key] = v = 1f;   // a part item waits for the next batch: rounding it up would make matter out of nothing
                        if (!FullStacks.Waits(machine, p.Key, v) && v >= 1f && v > items) { items = v; item = p.Key; }
                    }
                }
                if (item == 0) continue;
                var prefab = Prefab.Find<DynamicThing>(item);
                if (prefab == null) { lock (state) state.Pending.Remove(item); continue; }
                int qty = RegolithExport.Send(machine, prefab, items);
                if (qty <= 0) continue;
                FullStacks.Sent(machine, item);
                lock (state) { state.Pending.TryGetValue(item, out var now); state.Pending[item] = Mathf.Max(0f, now - qty); }   // off what waits now: the chemistry may have added since
                Plugin.Debug($"Precipitation Tank {kv.Key}: sent out {qty} {prefab.PrefabName}.");
            }
        }

        public static string Describe(State s, EvaporationChamber m)
        {
            string liquids; string solids;
            lock (s)
            {
                liquids = string.Join(", ", s.Stored.Concat(s.Leaving).GroupBy(kv => kv.Key).Select(g => new KeyValuePair<string, float>(g.Key, g.Sum(kv => kv.Value))).Where(kv => kv.Value * LitresPerMole(kv.Key) >= 0.05f)
                    .Select(kv => Loc.T("RegolithPrecipLiquid", "{0} {1:0.#} L", Gases.Label(kv.Key), kv.Value * LitresPerMole(kv.Key))));
                solids = RegolithText.List(s.Pending, 0.01f);
                float litres = s.Litres;
                string head = Loc.T("RegolithPrecipHeld", "Held {0:0.#} / {1:0} L", litres, TankTuning.StoreLitres) + (liquids.Length > 0 ? " (" + liquids + ")" : "");
                string heat = s.Kelvin > 1f ? Loc.T("RegolithPrecipTemp", "\nContents {0:0} K, set {1:0} K", s.Kelvin, SetKelvin(m)) : Loc.T("RegolithPrecipEmpty", "\nEmpty; set {0:0} K", SetKelvin(m));
                string run = s.Running != null ? Loc.T("RegolithPrecipRunning", "\nPrecipitating: {0}", s.Running) : "";
                string waiting = solids.Length > 0 ? Loc.T("RegolithPrecipSolids", "\nSolids waiting: {0}", solids) : "";
                string lever = m.IsOpen ? Loc.T("RegolithPrecipDraining", "\nLever open: draining") : "";
                string pipes = "";   // which pipe is missing (only the liquor inlet is required)
                if (m.InputNetwork == null) pipes += Loc.T("RegolithPrecipNoLiquorInlet", "\nNo pipe on the liquor inlet ('Liquid input')");
                if (s.ReagentNet == null) pipes += Loc.T("RegolithPrecipNoReagentInlet", "\nNo pipe on the reagent inlet.");
                if (s.OutNet == null) pipes += Loc.T("RegolithPrecipNoLiquorOutlet", "\nNo pipe on the mother-liquor outlet");
                if (s.NeedsVent) pipes += Loc.T("RegolithPrecipNeedsVent", "\nGas vent not piped");
                var cold = s.TooCold;
                if (cold != null) pipes += Loc.T("RegolithPrecipTooCold", "\nToo cold for {0}: needs {1:0} K or above", KilnRecipes.NameOf(cold), cold.MinKelvin);
                var hot = s.TooHot;
                if (hot != null) pipes += Loc.T("RegolithPrecipTooHot", "\nToo hot for {0}: needs {1:0} K or below", KilnRecipes.NameOf(hot), hot.MaxKelvin);
                var gas = s.NeedsGas;   // shown only while a recipe waits for it: most recipes need no gas
                if (gas != null) pipes += Loc.T("RegolithPrecipNeedsGas", "\nNo {0} on the gas inlet", Gases.Label(gas));
                return head + heat + run + waiting + lever + pipes;
            }
        }
    }

    internal static class TankTuning
    {
        public static float StoreLitres = 25f;           // liquid held inside the machine (the 1 m x 1 m x 2 m body is 2000 L; the rest is heater, stirrer and head space). Halved from 50 L
        public static float IntakeLitresPerTick = 0.625f; // from each inlet; scaled with the store (0.25 L at 20 L)
        public static float OutletLitresPerTick = 0.625f; // mother liquor pumped out
        public static float HeaterWatts = 5000f;         // the most drawn from the cable while the contents are below the set temperature; each watt adds a joule every atmosphere tick, the vanilla Pipe Heater's heat per watt
        public static float StirWatts = 100f;            // the agitator, drawn while it has liquid to stir
        public static float CableWatts = 5000f;          // the tank never draws more than a normal cable carries: the heater gets what is left after the machine's own standby draw and the stirrer
        public static float HeaterShare(Device tank) => Mathf.Max(0f, Mathf.Min(HeaterWatts, CableWatts - (tank != null ? tank.UsedPower : 0f) - StirWatts));
        /// <summary>Heat exchange with the air in the machine's cell, as a fraction of the game's convection formula (100 W per m2 per K x surface area x the Thing's factor):
        /// the game's pipe uses 0.1 and its tank 0.5; the heater and vessel are partly inside the machine, so this is lower than both but not zero. Estimated, not confirmed.</summary>
        public static float HeatExchangeFactor = 0.02f;
        public static float MaxSetKelvin = 373f;         // the wheel's top: the liquor is at atmospheric pressure, so no hotter than boiling
        public static float MinSetKelvin = 268f;         // the wheel's bottom
        public static float MaxVentKPa = 1500f;          // reactions that give off gas pause while the vent pipe is above this
    }

    /// <summary>
    /// The tank needs only the liquor inlet (the gas inlet is optional too: a recipe that takes gas waits for it, nothing else does). The chamber it is cloned from counts itself operable only with a pipe on the liquid input AND on the gas output, and while it is not, the game
    /// raises its error and never calls its processing: a tank with nothing on the vent took in no liquid at all. The vent is only needed by a reaction that gives off gas (the processing waits then).
    /// </summary>
    internal static class PrecipitationTankReady
    {
        public static bool Is(DeviceInputOutput d) => d.IsStructureCompleted && d.InputNetwork != null; // not IsInputValid: it flickers while the network processes events

        public static void Show(DeviceInputOutput d)
        {
            if (!GameManager.RunSimulation || !d.HasErrorState) return;
            bool ready = Is(d);
            if (d.Error == 0 && !ready && d.OnOff && d.Powered) OnServer.Interact(d.InteractError, 1);
            else if (d.Error == 1 && (ready || !d.OnOff || !d.Powered)) OnServer.Interact(d.InteractError, 0);
        }
    }

    [HarmonyPatch(typeof(DeviceInputOutput), "IsOperable", MethodType.Getter)]
    internal static class PrecipitationTankOperablePatch
    {
        private static bool Prefix(DeviceInputOutput __instance, ref bool __result)
        {
            if (!PrecipitationTank.Is(__instance)) return true;
            PrecipitationTankReady.Show(__instance);
            __result = PrecipitationTankReady.Is(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(DeviceInputOutput), nameof(DeviceInputOutput.AssessError))]
    internal static class PrecipitationTankErrorPatch
    {
        private static bool Prefix(DeviceInputOutput __instance)
        {
            if (!PrecipitationTank.Is(__instance)) return true;
            PrecipitationTankReady.Show(__instance);
            return false;
        }
    }

    /// <summary>
    /// The atmosphere tablet reads a machine's own internal atmosphere, but the tank keeps its liquids in its own store, so it read empty. When the tablet would read the tank's (empty)
    /// internal atmosphere it is given a picture of the store instead: the liquids held, at the contents' temperature, in the store's volume. The picture is not registered with the
    /// simulation: nothing in it boils, flows or presses on anything.
    /// </summary>
    [HarmonyPatch(typeof(Assets.Scripts.Objects.Items.AtmosAnalyser), "GetScannedAtmosphere")]
    internal static class PrecipitationTankTabletPatch
    {
        private static void Postfix(ref Atmosphere __result)
        {
            var thing = Assets.Scripts.CursorManager.CursorThing;
            if (thing == null || !PrecipitationTank.Is(thing) || __result == null || __result != thing.InternalAtmosphere) return;
            try { __result = Picture(thing); }
            catch (System.Exception e) { Plugin.Debug("Precipitation Tank tablet readout failed: " + e.Message); }
        }

        private static Atmosphere Picture(Thing tank)
        {
            var s = PrecipitationTank.For(tank);
            var view = new Atmosphere { Volume = new VolumeLitres(TankTuning.StoreLitres), GasMixture = GasMixtureHelper.Create(), Mode = AtmosphereHelper.AtmosphereMode.Thing, Thing = tank };
            lock (s)
            {
                float kelvin = s.Kelvin > 1f ? s.Kelvin : 293.15f;
                foreach (var held in s.Stored.Concat(s.Leaving).GroupBy(kv => kv.Key))
                {
                    float moles = held.Sum(kv => kv.Value);
                    if (moles <= 1e-4f) continue;
                    Gases.Add(view, held.Key, moles, kelvin);
                }
            }
            return view;
        }
    }

    /// <summary>
    /// The build got a fourth step (2 cable) after tanks had been built with three build states. A save stores a structure's step as an index, so a finished tank from an older save
    /// (index 2) would load one step short of finished: it is moved to finished instead, at no cost. Which saves are older is in the sidecar
    /// (Mining/Persistence.cs); tanks part-built in an older save (index 0 or 1) load as they were.
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.DeserializeSave))]
    internal static class PrecipitationTankOldStagePatch
    {
        public const int Stages = 4;
        public static volatile bool OldSave;   // the save being loaded (or loaded last, until the next save) is from before the cable step

        /// <summary>How many build states the tank has in this session (fewer than four if the extra state could not be added).</summary>
        public static int StagesNow() => Prefab.Find<Structure>(PrecipitationTank.Hash)?.BuildStates?.Count ?? 0;

        private static void Prefix(Structure __instance, ThingSaveData savedData)
        {
            if (!OldSave || !PrecipitationTank.Is(__instance) || __instance.BuildStates == null || __instance.BuildStates.Count != Stages) return;
            if (!(savedData is StructureSaveData data) || data.CurrentBuildState != Stages - 2) return;
            data.CurrentBuildState = Stages - 1;
            Plugin.Log.LogInfo($"[Regolith] Precipitation Tank from a save made before the cable step: kept finished.");
        }
    }

    /// <summary>The chemistry, on the atmosphere thread, in place of the vanilla chamber's own processing.</summary>
    [HarmonyPatch(typeof(EvaporationChamber), "AtmosphericsProcessing")]
    internal static class PrecipitationTankProcessingPatch
    {
        private static bool Prefix(EvaporationChamber __instance)
        {
            if (!PrecipitationTank.Is(__instance)) return true;
            var s = PrecipitationTank.For(__instance);
            s.Heating = false; s.HeatingWatts = 0f; s.Stirring = false; s.Running = null; s.Reacted = 0f; s.NeedsVent = false; s.NeedsGas = null; s.TooHot = null; s.TooCold = null;
            if (!__instance.OnOff || !__instance.Powered) return false;

            PrecipitationTank.Ports(__instance, out var liquorIn, out var reagentIn, out var liquorOut, out var vent, out var gasInlet);
            PrecipitationTank.Species(out var inputs, out var products);
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;

            lock (s)
            {
                // The lever drains: every liquid goes out of the mother-liquor outlet (the solids leave by the chute, see RegolithPurge).
                if (__instance.IsOpen)
                {
                    PumpOut(s, liquorOut, s.Stored.Keys.ToList(), dt);
                    if (s.Moles <= 1e-4f) s.Kelvin = 0f;
                    return false;
                }

                // 1. Intake: whatever liquid is in each inlet's pipe, in the pipe's own proportions (a single tank, no compartments). The player sets the recipe with pumps and
                //    valves; a bad mix can fill the tank so that nothing reacts, and the lever drains it. When there is less room than both inlets want, they share it, so neither shuts the other out.
                var liquids = GasCoreGas.LiquidNames() ?? inputs;
                var feeds = new[] { liquorIn, reagentIn }.Where(n => n != null).ToList();
                float wanted = feeds.Sum(n => { lock (n) return Mathf.Min(TankTuning.IntakeLitresPerTick, LiquidLitres(n, liquids)); });
                float room = TankTuning.StoreLitres - s.Litres;
                float scale = wanted > room && wanted > 0f ? Mathf.Max(0f, room) / wanted : 1f;
                foreach (var net in feeds)
                {
                    lock (net)
                    {
                        float inPipe = LiquidLitres(net, liquids);
                        float take = Mathf.Min(TankTuning.IntakeLitresPerTick, inPipe) * scale;
                        if (take <= 0.001f) continue;
                        float part = Mathf.Clamp01(take / inPipe), kelvin = net.Temperature.ToFloat();
                        foreach (var key in liquids)
                        {
                            float moles = Gases.Moles(net, key) * part;
                            if (moles <= 1e-6f) continue;
                            Take(net, key, moles);
                            // mix the heat: the new liquid arrives at the pipe's temperature
                            float oldC = s.HeatCapacity, addC = moles * PrecipitationTank.HeatPerMole(key);
                            s.Kelvin = oldC + addC > 0f ? ((s.Kelvin > 1f ? s.Kelvin : kelvin) * oldC + kelvin * addC) / (oldC + addC) : kelvin;
                            s.Stored.TryGetValue(key, out var have);
                            s.Stored[key] = have + moles;
                        }
                    }
                }

                if (s.Moles <= 1e-5f) { s.Kelvin = 0f; return false; }
                s.Stirring = true;

                // 2. Heat exchange with the air in the machine's cell (loss when the contents are hotter, gain when colder), by the game's own convection
                //    formula against that air's temperature. None in a vacuum. The heat is not added to the room's air (not modelled).
                float capacity = s.HeatCapacity;
                if (capacity > 0f && s.Kelvin > 1f)
                {
                    var thing = (Thing)__instance;
                    var grid = thing.WorldGrid;
                    if (thing.GridController != null && thing.GridController.CanContainAtmos(grid))
                    {
                        var air = AtmosphericsController.World.SampleAir(grid);
                        if (air != null)
                        {
                            float tAir, ratio;
                            lock (air) { tAir = air.Temperature.ToFloat(); ratio = air.HeatExchangeRatio(); }
                            float diff = s.Kelvin - tAir;
                            float watts = 100f * thing.SurfaceArea * ratio * TankTuning.HeatExchangeFactor * diff;
                            float change = Mathf.Clamp(watts * dt / capacity, -Mathf.Abs(diff), Mathf.Abs(diff)); // never past the air's temperature
                            s.Kelvin -= change;
                        }
                    }
                }

                // 3. Heat the contents towards the wheel's temperature.
                float set = PrecipitationTank.SetKelvin(__instance);
                // Whenever the contents are under the setting: a gap left the contents a hair under a recipe that starts at the very setting
                // (lithium carbonate at 353 K). The heater draws only what it gives, so holding a temperature costs what is lost and no more.
                if (s.Kelvin < set && capacity > 0f)
                {
                    float share = TankTuning.HeaterShare((Device)(Thing)__instance);   // joules this tick, not watts x seconds: the vanilla Pipe Heater adds its 1000 J each atmosphere tick for its 1000 W
                    float needed = (set - s.Kelvin) * capacity;
                    float given = Mathf.Min(needed, share);
                    if (given > 0f)
                    {
                        s.Kelvin = given >= needed ? set : s.Kelvin + given / capacity;   // exactly the setting, not a rounding under it
                        s.Heating = true; s.HeatingWatts = given;
                    }
                }

                // 4. React: any recipe of the precipitation group whose window the contents are in.
                foreach (var r in KilnRecipes.GasRecipes(PrecipitationTank.Group))
                {
                    float extent = r.Rate * dt;
                    foreach (var gi in r.GasIn)
                    {
                        if (!GasAbsorber.IsLiquid(gi.Key)) continue;
                        s.Stored.TryGetValue(gi.Key, out var have);
                        extent = Mathf.Min(extent, have / gi.Value);
                    }
                    if (extent <= 1e-6f) continue;
                    if (s.Kelvin > r.MaxKelvin) { s.TooHot = r; continue; }   // the tooltip says so: the default wheel setting is above some windows
                    if (s.Kelvin < r.MinKelvin) { s.TooCold = r; continue; }
                    // gas reagents are not stored: the reaction takes them straight from the pipe on the gas inlet, which is optional until a recipe takes a gas
                    var gasNeeds = r.GasIn.Where(i => !GasAbsorber.IsLiquid(i.Key)).ToList();
                    foreach (var gi in gasNeeds)
                    {
                        float inPipe = 0f;
                        if (gasInlet != null) lock (gasInlet) inPipe = Gases.Moles(gasInlet, gi.Key);
                        extent = Mathf.Min(extent, inPipe / gi.Value);
                        if (inPipe / gi.Value <= 1e-6f) s.NeedsGas = gi.Key;
                    }
                    if (extent <= 1e-6f) continue;
                    var gasOut = r.GasOut.Where(o => !GasAbsorber.IsLiquid(o.Key)).ToList();
                    if (gasOut.Count > 0 && vent == null) { s.NeedsVent = true; continue; }                   // the vent is optional until a reaction gives off gas
                    if (gasOut.Count > 0 && vent.PressureGassesAndLiquids.ToFloat() > TankTuning.MaxVentKPa) continue; // the vent pipe is too full

                    foreach (var gi in gasNeeds)
                    {
                        float moles = gi.Value * extent, kelvin;
                        lock (gasInlet) { kelvin = gasInlet.Temperature.ToFloat(); Take(gasInlet, gi.Key, moles); }
                        // the gas arrives at its pipe's temperature and its heat joins the contents, as a liquid's does at the intake
                        float oldC = s.HeatCapacity, addC = moles * PrecipitationTank.HeatPerMole(gi.Key);
                        if (oldC + addC > 0f) s.Kelvin = (s.Kelvin * oldC + kelvin * addC) / (oldC + addC);
                    }
                    foreach (var gi in r.GasIn) if (GasAbsorber.IsLiquid(gi.Key)) s.Stored[gi.Key] = s.Stored[gi.Key] - gi.Value * extent;
                    float c0 = Mathf.Max(s.HeatCapacity, 1f);
                    foreach (var go in r.GasOut)
                    {
                        if (GasAbsorber.IsLiquid(go.Key)) { var pool = inputs.Contains(go.Key) ? s.Leaving : s.Stored; pool.TryGetValue(go.Key, out var h); pool[go.Key] = h + go.Value * extent; }
                        else lock (vent) Gases.Add(vent, go.Key, go.Value * extent, Mathf.Max(s.Kelvin, 293f));
                    }
                    foreach (var so in r.SolidOut)
                    {
                        int hash = Animator.StringToHash(so.Key);
                        s.Pending.TryGetValue(hash, out var waiting);
                        s.Pending[hash] = waiting + so.Value * extent;
                    }
                    // enthalpy is joules per mole of reaction, negative when heat is released: it warms the contents
                    s.Kelvin = Mathf.Max(200f, s.Kelvin - r.Enthalpy * extent / Mathf.Max(s.HeatCapacity, c0));
                    s.Running = KilnRecipes.NameOf(r); s.Reacted += extent / Mathf.Max(dt, 1e-3f);
                }

                // 5. Pump the product liquors out of the mother-liquor outlet.
                PumpOut(s, liquorOut, products.Where(k => !inputs.Contains(k)).ToList(), dt);   // a reagent that is also given back leaves from Leaving only

                s.LogClock += dt;
                if (s.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
                {
                    s.LogClock = 0f;
                    Plugin.Debug($"Precipitation Tank {__instance.ReferenceId}: {s.Litres:0.##} L at {s.Kelvin:0} K (set {set:0}) ({string.Join(", ", s.Stored.Select(kv => $"{kv.Key} {kv.Value:0.##} mol"))}), solids waiting {s.Pending.Values.Sum():0.##} items.");
                }
            }
            return false;
        }

        private static void Take(Atmosphere a, string key, float moles) { if (key.Contains(":")) GasCoreGas.Remove(a, key, moles); else Gases.Remove(a, key, moles); }

        private static float LiquidLitres(Atmosphere a, List<string> liquids)
        {
            float litres = 0f;
            foreach (var key in liquids) litres += Gases.Moles(a, key) * PrecipitationTank.LitresPerMole(key);
            return litres;
        }

        private static void PumpOut(PrecipitationTank.State s, Atmosphere liquorOut, List<string> keys, float dt)
        {
            if (liquorOut == null) return;
            float flow = TankTuning.OutletLitresPerTick;
            lock (liquorOut)
            {
                float free = 0.9f * liquorOut.Volume.ToFloat() - liquorOut.TotalVolumeLiquids.ToFloat();   // an overfilled liquid pipe goes to enormous pressure
                flow = Mathf.Min(flow, free);
                if (flow <= 0.001f) return;
                // first what a recipe gave back unused, then the named liquids of the store
                foreach (var (pool, key) in s.Leaving.Keys.Select(x => (s.Leaving, x)).Concat(keys.Select(x => (s.Stored, x))).ToList())
                {
                    if (flow <= 0.001f) break;
                    if (!pool.TryGetValue(key, out var have) || have <= 1e-5f) continue;
                    float perMole = PrecipitationTank.LitresPerMole(key);
                    float n = Mathf.Min(have, flow / perMole);
                    if (n <= 1e-6f) continue;
                    pool[key] = have - n;
                    Gases.Add(liquorOut, key, n, Mathf.Max(s.Kelvin, 273f));
                    flow -= n * perMole;
                }
            }
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class PrecipitationTankTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!PrecipitationTank.Is(__instance) || !(__instance is EvaporationChamber chamber)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            string status = PrecipitationTank.Describe(PrecipitationTank.For(__instance), chamber);
            if (!string.IsNullOrEmpty(__result.State) && __result.State.Contains(status)) return;
            __result.State = string.IsNullOrEmpty(__result.State) ? status : __result.State + "\n" + status;
        }
    }

    /// <summary>The chamber's gauge normally shows its internal temperature; here the needle shows the litres held: bottom empty, top full.</summary>
    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.UpdateEachFrame))]
    internal static class PrecipitationTankGaugePatch
    {
        private static readonly Dictionary<long, float> Shown = new Dictionary<long, float>();

        private static void Postfix(StateChangeDevice __instance)
        {
            if (!PrecipitationTank.Is(__instance) || !__instance.IsStructureCompleted || __instance.temperatureGaugeTransform == null) return;
            if (Murk.Regolith.Multiplayer.IsClient) return;   // the level is host-only state
            var s = PrecipitationTank.For(__instance);
            float level;
            lock (s) level = Mathf.Clamp01(s.Litres / TankTuning.StoreLitres);
            Shown.TryGetValue(__instance.ReferenceId, out var shown);
            shown = Mathf.MoveTowards(shown, level, Time.deltaTime * 0.5f);
            Shown[__instance.ReferenceId] = shown;
            var range = __instance.temperatureGaugeRange;
            __instance.temperatureGaugeTransform.localPosition = Vector3.Lerp(-range, range, shown);
        }
    }

    [HarmonyPatch(typeof(EvaporationChamber), nameof(EvaporationChamber.GetPassiveTooltip))]
    internal static class PrecipitationTankGaugeTooltipPatch
    {
        private static void Postfix(EvaporationChamber __instance, Collider hitCollider, ref PassiveTooltip __result)
        {
            if (!PrecipitationTank.Is(__instance) || hitCollider == null || hitCollider != __instance.temperatureGaugeCollider) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var s = PrecipitationTank.For(__instance);
            float litres; lock (s) litres = s.Litres;
            float full = TankTuning.StoreLitres;
            __result.Title = Loc.T("RegolithPrecipGaugeTitle", "Liquid level");
            __result.Extended = Loc.T("RegolithPrecipGaugeText", "Liquid in the tank <color=yellow>{0:0.#} L</color> of {1:0} L ({2:0}%)",
                litres, full, Mathf.Clamp01(litres / full) * 100f);
        }
    }

    /// <summary>The heater and the stirrer are real: they draw from the cable while they work.</summary>
    [HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower))]
    internal static class PrecipitationTankPowerPatch
    {
        private static void Postfix(Device __instance, ref float __result)
        {
            if (!(__instance is EvaporationChamber) || !PrecipitationTank.Is(__instance)) return;
            var s = PrecipitationTank.For(__instance);
            if (s.Heating) __result += s.HeatingWatts;
            if (s.Stirring) __result += TankTuning.StirWatts;
        }
    }

    /// <summary>The wheel sets a temperature in kelvin on this machine, not the chamber's pressure: set its range when the machine wakes.</summary>
    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.Awake))]
    internal static class PrecipitationTankAwakePatch
    {
        private static void Postfix(StateChangeDevice __instance)
        {
            if (!PrecipitationTank.Is(__instance)) return;
            __instance.MinSetting = TankTuning.MinSetKelvin;
            __instance.MaxSetting = TankTuning.MaxSetKelvin;
        }
    }

    /// <summary>The chamber's wheel moves in steps of 100 (kPa); a temperature in kelvin needs a finer step.</summary>
    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.WheelSettingIncrement), MethodType.Getter)]
    internal static class PrecipitationTankWheelStepPatch
    {
        private static void Postfix(StateChangeDevice __instance, ref float __result)
        {
            if (PrecipitationTank.Is(__instance)) __result = 5f;
        }
    }

    [HarmonyPatch(typeof(StateChangeDevice), nameof(StateChangeDevice.InteractWith))]
    internal static class PrecipitationTankWheelTooltipPatch
    {
        private static void Postfix(StateChangeDevice __instance, Interactable interactable, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (doAction || __result == null || interactable == null || !PrecipitationTank.Is(__instance)) return;
            if (interactable.Action != InteractableType.Button1 && interactable.Action != InteractableType.Button2) return;
            if (!(__instance is EvaporationChamber chamber)) return;
            var s = PrecipitationTank.For(__instance);
            float contents; lock (s) contents = s.Kelvin;
            bool isDefault = chamber.OutputSetting < 273.0;
            __result.ClearStateMessage();
            __result.AppendStateMessage(isDefault ? Loc.T("RegolithPrecipSetDefault", "Temperature held <color=yellow>{0:0} K</color> (default)", PrecipitationTank.SetKelvin(chamber))
                                                  : Loc.T("RegolithPrecipSet", "Temperature held <color=yellow>{0:0} K</color>", PrecipitationTank.SetKelvin(chamber)));
            __result.AppendStateMessage(contents > 1f ? Loc.T("RegolithPrecipContents", "Contents now <color=yellow>{0:0} K</color>", contents) : Loc.T("RegolithPrecipContentsNone", "The tank is empty."));
            __result.AppendStateMessage(Assets.Scripts.Localization2.GameStrings.HoldForSmallIncrements, Localization.QuantityModifierKey);
            __result.AppendStateMessage(Assets.Scripts.Localization2.GameStrings.UseLabelerToSet);
        }
    }
}
