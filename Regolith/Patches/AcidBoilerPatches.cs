using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Cooled reactors: the Acid Plant's boiler and the Kroll Retort's argon jacket take heat only above the temperature set on the machine's dial,
    /// and never pull the bed below it. Without this they cooled from their own working temperature (450 K and 800 K), which balanced the heater
    /// below the temperature the reaction starts at, so a cold machine never got going. The setting is kept within the Acid Plant catalyst's window
    /// (700 to 780 K) and, for the retort, within 1,050 to 1,300 K: its reaction stops at 1,400 K and needs room under that for the heat it gives off in a tick.
    /// </summary>
    internal static class CoolingHold
    {
        public const float AcidLowestKelvin = 700f, AcidHighestKelvin = 780f, KrollLowestKelvin = 1050f, KrollHighestKelvin = 1300f;
        /// <summary>Over the setting: the heater tops up to a hundredth of a kelvin past it, and that must not start the cooling.</summary>
        private const float MarginKelvin = 0.05f;

        /// <summary>The dial's setting clamped to lowest..highest.</summary>
        public static float Setting(FurnaceBase machine, float lowest, float highest)
        {
            var state = Kiln.For(machine);
            float set; lock (state) set = state.TargetKelvin;
            if (set <= 0f) set = KilnTuning.DefaultTarget(Kiln.Group(machine));
            return Mathf.Clamp(set, lowest, highest);
        }

        /// <summary>Joules the cooling may take now: what brings the chamber down to the setting, none at or under it. The caller holds the chamber's lock.</summary>
        public static float Room(Atmosphere chamber, float setting) => Mathf.Max(0f, chamber.Temperature.ToFloat() - setting - MarginKelvin) * (float)chamber.GasMixture.HeatCapacity.ToDouble();
    }

    /// <summary>
    /// Acid Plant cooling: water in (liquid pipe, InputNetwork2), steam out (gas pipe, OutputNetwork2), through an internal heat exchanger.
    /// The contact process gives off about 230 kJ per mole, far more than the 3 kW heater, so without this the bed runs away above its
    /// 700 to 780 K window and the conversion falls. The pipes never meet the bed: water is drawn from the inlet, the heat is taken from the
    /// chamber gas, and steam is put on the outlet at a fixed temperature. Heat is taken only above the dial's setting (CoolingHold).
    /// The donor's own tick also pushes chamber liquid into OutputNetwork2; that is stopped here (HandleGasInput below).
    /// The donor's operable test and AssessError look at the first input and output networks only, so a missing boiler line never blocks the chemistry.
    /// </summary>
    internal static class AcidBoiler
    {
        public enum Status { Idle, Boiling, NoWater, SteamBlocked, NoLines }

        public struct Result { public Status Status; public float Watts; public float MolPerSecond; }

        public static readonly Dictionary<long, Result> Last = new Dictionary<long, Result>();

        public static Result Get(long id) { lock (Last) { return Last.TryGetValue(id, out var r) ? r : default; } }

        /// <summary>Called after the chemistry each atmosphere tick. Each pipe and the chamber are locked one at a time, never nested.</summary>
        public static void Tick(AdvancedFurnace furnace, float dt)
        {
            var chamber = furnace.InternalAtmosphere;
            var waterNet = furnace.InputNetwork2?.Atmosphere;
            var steamNet = furnace.OutputNetwork2?.Atmosphere;
            var result = new Result();
            if (chamber == null) return;

            if (waterNet == null || steamNet == null) result.Status = Status.NoLines;
            else if (!furnace.OnOff || !furnace.Powered) result.Status = Status.Idle;
            else
            {
                float bed; lock (chamber) bed = chamber.Temperature.ToFloat();
                float drive = bed - KilnTuning.BoilerSteamKelvin;           // exchanger works on the difference to the steam it makes
                float perMole = KilnTuning.BoilerJoulesPerMole;
                if (drive <= 0f) result.Status = Status.Idle;
                else
                {
                    float wanted = Mathf.Min(KilnTuning.BoilerWattsPerKelvin * drive / perMole, KilnTuning.BoilerMaxMolPerSecond) * dt;
                    float room; lock (steamNet) room = (float)steamNet.PressureGassesAndLiquids.ToDouble() < KilnTuning.BoilerSteamLineKPa ? 1f : 0f;
                    float water; lock (waterNet) water = waterNet.GasMixture.Water.Quantity.ToFloat();
                    if (room <= 0f) result.Status = Status.SteamBlocked;
                    else if (water < 0.05f) result.Status = Status.NoWater;
                    else
                    {
                        float hold = CoolingHold.Setting(furnace, CoolingHold.AcidLowestKelvin, CoolingHold.AcidHighestKelvin);
                        float most; lock (chamber) most = CoolingHold.Room(chamber, hold) / perMole;
                        float n = Mathf.Min(wanted, water * 0.95f, most);
                        if (n > 1e-5f)
                        {
                            lock (waterNet) waterNet.GasMixture.Water.Remove(new MoleQuantity(n));
                            lock (steamNet) Gases.Add(steamNet, "Steam", n, KilnTuning.BoilerSteamKelvin);
                            lock (chamber) chamber.GasMixture.RemoveEnergy(new MoleEnergy(n * perMole));
                            result.Status = Status.Boiling; result.Watts = n * perMole / dt; result.MolPerSecond = n / dt;
                        }
                    }
                }
            }
            lock (Last) Last[furnace.ReferenceId] = result;
        }

        public static string Describe(AdvancedFurnace furnace)
        {
            var r = Get(furnace.ReferenceId);
            switch (r.Status)
            {
                case Status.Boiling: return Loc.T("RegolithAcidCoolBoiling", "Cooling: boiling {0:0.#} g/s of water, taking {1:0.#} kW off the bed.", r.MolPerSecond * 18f, r.Watts / 1000f);
                case Status.NoWater: return Loc.T("RegolithAcidCoolNoWater", "No cooling: no water on the liquid inlet");
                case Status.SteamBlocked: return Loc.T("RegolithAcidCoolSteamBlocked", "No cooling: steam line full");
                case Status.NoLines: return Loc.T("RegolithAcidCoolNoLines", "No cooling: water or steam pipe missing");
                default: return Loc.T("RegolithAcidCoolIdle", "Cooling idle: works above {0:0} K when on", CoolingHold.Setting(furnace, CoolingHold.AcidLowestKelvin, CoolingHold.AcidHighestKelvin));
            }
        }
    }

    /// <summary>
    /// Kroll Retort. Four pipe networks: gas inlet = argon or helium (blanket and jacket coolant), liquid inlet (the donor's stub) =
    /// liquid titanium tetrachloride, gas outlet = vent / vacuum pump, added gas port = the jacket's hot gas return.
    ///  - Feed: liquid tetrachloride is drawn from the liquid inlet and flashed to vapour in the chamber (the heat of vaporisation comes from the bed),
    ///    only while the chamber holds less than FeedChamberMol, so the feed follows the reaction.
    ///  - Jacket: argon or helium from the gas inlet takes heat off the bed and leaves hot on the added port. No flow, no cooling. Heat is taken only above the dial's setting (CoolingHold).
    ///    Argon is used first; helium (several worlds have no argon) does the same job: inert to titanium, and 20.8 J/(mol K) like argon, the game's figure too.
    ///  - Vacuum bake: titanium sponge is held back until the chamber has been hot and under BakeKPa for BakeSeconds.
    /// </summary>
    internal static class KrollRetort
    {
        public enum Feed { None, NoLiquid, Fed }
        public struct Result { public Feed Feed; public float FeedMol; public float JacketWatts; public bool JacketLines; public float CoolantMol; public string Coolant; public bool Fault; }
        private static readonly Dictionary<long, Result> Last = new Dictionary<long, Result>();
        private static readonly Dictionary<long, float> BakeClock = new Dictionary<long, float>();
        private const string Liquid = "regolith:liquid_titanium_tetrachloride", Vapour = "regolith:titanium_tetrachloride", Argon = "noble-gases:argon", Helium = "Helium";

        /// <summary>The gas the jacket takes from this pipe: argon while there is any, else helium, else none. The caller holds the pipe's lock.</summary>
        private static string CoolantIn(Atmosphere a) => Gases.Moles(a, Argon) > 0.05f ? Argon : Gases.Moles(a, Helium) > 0.05f ? Helium : null;

        public static Result Get(long id) { lock (Last) { return Last.TryGetValue(id, out var r) ? r : default; } }

        public static void Tick(AdvancedFurnace f, float dt)
        {
            var chamber = f.InternalAtmosphere; if (chamber == null) return;
            var r = new Result();
            float bed, pressure, chamberVapour;
            lock (chamber) { bed = chamber.Temperature.ToFloat(); pressure = (float)chamber.PressureGassesAndLiquids.ToDouble(); chamberVapour = Gases.Moles(chamber, Vapour); }
            bool running = f.OnOff && f.Powered;

            var liquidNet = f.InputNetwork2?.Atmosphere;
            if (running && liquidNet != null)
            {
                float avail; lock (liquidNet) avail = Gases.Moles(liquidNet, Liquid);
                float n = Mathf.Min(avail, Mathf.Max(0f, KilnTuning.FeedChamberMol - chamberVapour), KilnTuning.FeedMaxMolPerSecond * dt);
                if (n > 1e-4f)
                {
                    float taken; lock (liquidNet) taken = GasCoreGas.Remove(liquidNet, Liquid, n);
                    if (taken > 0f)
                    {
                        lock (chamber) { Gases.Add(chamber, Vapour, taken, bed); chamber.GasMixture.RemoveEnergy(new MoleEnergy(taken * (36200f + 145f * (409f - 300f)))); }
                        r.Feed = Feed.Fed; r.FeedMol = taken / dt;
                    }
                }
                else if (avail < 0.05f && chamberVapour < 0.05f) r.Feed = Feed.NoLiquid;
            }
            else r.Feed = Feed.NoLiquid;

            var argonIn = f.InputNetwork?.Atmosphere; var argonOut = f.OutputNetwork2?.Atmosphere;
            r.JacketLines = argonIn != null && argonOut != null;
            if (running && r.JacketLines)
            {
                float tin; float have; string gas; lock (argonIn) { tin = argonIn.Temperature.ToFloat(); gas = CoolantIn(argonIn); have = gas != null ? Gases.Moles(argonIn, gas) : 0f; }
                float tout = KilnTuning.JacketOutKelvin;
                if (bed > tout + 20f && have > 0.05f)
                {
                    float perMole = 20.8f * (tout - tin);
                    float n = Mathf.Min(KilnTuning.JacketWattsPerKelvin * (bed - tout) / perMole, KilnTuning.JacketMaxMolPerSecond) * dt;
                    float hold = CoolingHold.Setting(f, CoolingHold.KrollLowestKelvin, CoolingHold.KrollHighestKelvin);
                    float most; lock (chamber) most = CoolingHold.Room(chamber, hold) / perMole;
                    n = Mathf.Min(n, have * 0.95f, most);
                    if (n > 1e-4f)
                    {
                        float taken;
                        lock (argonIn)
                        {
                            float before = Gases.Moles(argonIn, gas);
                            Gases.Remove(argonIn, gas, Mathf.Min(n, before));
                            taken = before - Gases.Moles(argonIn, gas);
                        }
                        if (taken > 0f)
                        {
                            lock (argonOut) Gases.Add(argonOut, gas, taken, tout);
                            lock (chamber) chamber.GasMixture.RemoveEnergy(new MoleEnergy(taken * perMole));
                            r.JacketWatts = taken * perMole / dt; r.CoolantMol = taken / dt; r.Coolant = gas;
                        }
                    }
                }
            }
            // cooling fault: a pipe missing, or the bed above the jacket's outlet temperature with no argon or helium to take its heat
            bool noGas = true; if (argonIn != null) lock (argonIn) noGas = CoolantIn(argonIn) == null;
            r.Fault = running && (!r.JacketLines || (bed > KilnTuning.JacketOutKelvin + 20f && noGas));
            lock (Last) Last[f.ReferenceId] = r;
            MeltAndCast(f, dt, pressure, running);
        }

        /// <summary>The vacuum bake clock, run from the kiln tick right after the heater.</summary>
        public static void BakeTick(AdvancedFurnace f, float dt)
        {
            var chamber = f.InternalAtmosphere; if (chamber == null) return;
            float bed = chamber.Temperature.ToFloat(), pressure = (float)chamber.PressureGassesAndLiquids.ToDouble();
            lock (BakeClock)
            {
                BakeClock.TryGetValue(f.ReferenceId, out var held);
                held = f.OnOff && f.Powered && bed >= KilnTuning.BakeKelvin && pressure <= KilnTuning.BakeKPa ? held + dt : 0f;
                BakeClock[f.ReferenceId] = held;
            }
        }

        /// <summary>True once the bake has run long enough; the sponge may leave.</summary>
        public static bool BakeDone(long id) { lock (BakeClock) return BakeClock.TryGetValue(id, out var h) && h >= KilnTuning.BakeSeconds; }

        public enum Stage { Reducing, Baking, Melting, VacuumLost, Casting, Idle }
        private static readonly Dictionary<long, bool> BakeLatched = new Dictionary<long, bool>();
        private static readonly Dictionary<long, Stage> Stages = new Dictionary<long, Stage>();
        public static Stage StageOf(long id) { lock (Stages) return Stages.TryGetValue(id, out var s) ? s : Stage.Idle; }

        /// <summary>
        /// After the vacuum bake the sponge is melted by the retort's own electrodes (titanium melts at 1,941 K, far above the 1,400 K the
        /// reduction can stand, so this is a separate step that draws power, not bed heat) and cast: ingots leave one per CastSeconds.
        /// The bake latches once done; the melt then needs only the vacuum to hold.
        /// </summary>
        private static void MeltAndCast(AdvancedFurnace f, float dt, float pressure, bool running)
        {
            var state = Kiln.For(f);
            int sponge = Animator.StringToHash(ContentRegistry.TitaniumSpongeName), ingot = Animator.StringToHash(ContentRegistry.TitaniumIngotName);
            Stage stage = Stage.Idle;
            lock (state)
            {
                state.Pending.TryGetValue(sponge, out var sp); state.Pending.TryGetValue(ingot, out var ig);
                bool latched; lock (BakeLatched) { BakeLatched.TryGetValue(f.ReferenceId, out latched); if (state.Baked || BakeDone(f.ReferenceId)) latched = true; if (sp < 0.01f && ig < 0.01f) latched = false; BakeLatched[f.ReferenceId] = latched; state.Baked = latched; }
                state.MeltWatts = 0f;
                if (sp >= 0.01f)
                {
                    if (!latched) stage = Stage.Baking;
                    else if (!f.OnOff) stage = Stage.Idle;
                    else if (pressure > KilnTuning.BakeKPa * 1.5f) stage = Stage.VacuumLost;
                    else
                    {
                        state.MeltWatts = KilnTuning.MeltWatts; // requested even while unpowered, so the load does not vanish and flicker
                        if (!f.Powered) stage = Stage.Idle;
                        else
                        {
                            float units = Mathf.Min(sp, KilnTuning.MeltItemsPerSecond * dt);
                            state.Pending[sponge] = sp - units; state.Pending[ingot] = ig + units * LightMetalRescale.TitaniumFactor; // 100 g of sponge casts two 50 g ingots
                            stage = Stage.Melting;
                        }
                    }
                }
                else if (ig >= 1f) stage = Stage.Casting;
                else stage = Stage.Reducing;
                if (ig >= 1f && running) state.CastClock += dt; else if (ig < 1f) state.CastClock = 0f;
            }
            lock (Stages) Stages[f.ReferenceId] = stage;
        }
        public static float BakeHeld(long id) { lock (BakeClock) return BakeClock.TryGetValue(id, out var h) ? h : 0f; }

        public static string Describe(AdvancedFurnace f)
        {
            var r = Get(f.ReferenceId);
            var sb = new System.Text.StringBuilder();
            sb.Append(r.Feed == Feed.Fed ? Loc.T("RegolithKrollFeed", "Feed: {0:0.#} g/s of liquid tetrachloride.", r.FeedMol * 189.68f) : Loc.T("RegolithKrollNoFeed", "Feed: no liquid tetrachloride on the liquid inlet."));
            sb.Append(!r.JacketLines ? Loc.T("RegolithKrollNoJacketLines", "\nNo cooling: gas inlet or hot gas port not piped")
                : r.JacketWatts > 0f ? Loc.T("RegolithKrollJacket", "\nJacket: {2} {0:0.#} mol/s taking {1:0.#} kW off the bed.", r.CoolantMol, r.JacketWatts / 1000f, Gases.Label(r.Coolant))
                : Loc.T("RegolithKrollJacketIdle", "\nJacket idle: works above {0:0} K with argon or helium flowing", CoolingHold.Setting(f, CoolingHold.KrollLowestKelvin, CoolingHold.KrollHighestKelvin)));
            float held = BakeHeld(f.ReferenceId);
            switch (StageOf(f.ReferenceId))
            {
                case Stage.Baking: sb.Append(Loc.T("RegolithKrollStageBaking", "\nStage: vacuum bake {0:0} / {1:0} s (above {2:0} K, under {3:0.#} kPa)", held, KilnTuning.BakeSeconds, KilnTuning.BakeKelvin, KilnTuning.BakeKPa)); break;
                case Stage.Melting: sb.Append(Loc.T("RegolithKrollStageMelting", "\nStage: melting ({0:0} kW, {1:0} g/s)", KilnTuning.MeltWatts / 1000f, KilnTuning.MeltItemsPerSecond * 100f)); break;
                case Stage.VacuumLost: sb.Append(Loc.T("RegolithKrollStageVacuumLost", "\nStage: melt paused, above {0:0.#} kPa", KilnTuning.BakeKPa * 1.5f)); break;
                case Stage.Casting: sb.Append(Loc.T("RegolithKrollStageCasting", "\nStage: casting an ingot.")); break;
                case Stage.Reducing: sb.Append(Loc.T("RegolithKrollStageReducing", "\nStage: reducing (no sponge waiting).")); break;
                default: sb.Append(Loc.T("RegolithKrollStageIdle", "\nStage: idle.")); break;
            }
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(FurnaceBase), nameof(FurnaceBase.OnAtmosphericTick))]
    internal static class AcidBoilerTickPatch
    {
        private static void Postfix(FurnaceBase __instance)
        {
            if (!__instance.IsStructureCompleted) return;
            if (__instance.PrefabHash == Kiln.KrollHash && __instance is AdvancedFurnace k) { KrollRetort.Tick(k, AtmosphericsManager.Instance.TickSpeedSeconds); return; }
            if (__instance.PrefabHash != Kiln.AcidHash) return;
            if (!(__instance is AdvancedFurnace f)) return;
            AcidBoiler.Tick(f, AtmosphericsManager.Instance.TickSpeedSeconds);
        }
    }

    /// <summary>The donor moves chamber liquid into OutputNetwork2 (its liquid output). On the Acid Plant that port is the steam outlet, so gas passes and the liquid drain is dropped.</summary>
    [HarmonyPatch(typeof(AdvancedFurnace), nameof(AdvancedFurnace.HandleGasInput))]
    internal static class AcidNoLiquidDrainPatch
    {
        private static bool Prefix(AdvancedFurnace __instance)
        {
            if (__instance.PrefabHash != Kiln.AcidHash && __instance.PrefabHash != Kiln.KrollHash) return true;
            if (__instance.OnOff && __instance.Powered && __instance.Error <= 0)
            {
                if (__instance.InputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InputNetwork.Atmosphere, __instance.InternalAtmosphere, new VolumeLitres(__instance.OutputSetting2), AtmosphereHelper.MatterState.All, MoleQuantity.Zero);
                if (__instance.OutputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InternalAtmosphere, __instance.OutputNetwork.Atmosphere, new VolumeLitres(__instance.OutputSetting), AtmosphereHelper.MatterState.Gas, MoleQuantity.Zero);
            }
            return false;
        }
    }
}
