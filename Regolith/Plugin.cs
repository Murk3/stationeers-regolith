using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Murk.Regolith.Profiles;

namespace Murk.Regolith
{
    [BepInPlugin(Guid, "Regolith", "0.1.33")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.murk.regolith";

        internal static BepInEx.Logging.ManualLogSource Log;

        // Set by the first copy of the mod to load. A second copy (for example the Workshop copy and a local copy both enabled)
        // would apply every patch and register all content twice, which breaks the game, so it stands down.
        // The marker lives in the AppDomain, not in a static field, because two copies are separate assemblies with separate statics.
        private const string LoadedKey = "Murk.Regolith.LoadedFrom";
        private bool _duplicate;

        private void Awake()
        {
            if (AppDomain.CurrentDomain.GetData(LoadedKey) is string loadedFrom)
            {
                _duplicate = true;
                Logger.LogWarning($"[Regolith] A second copy of Regolith was found at '{Info.Location}'. '{loadedFrom}' is already loaded, so this copy is switched off. Disable or unsubscribe one of the two.");
                return;
            }
            AppDomain.CurrentDomain.SetData(LoadedKey, Info.Location);
            Log = Logger;
            Settings.Bind(Config);
            Murk.Regolith.Patches.VanillaChemistry.Bind(Config); // before the patches: they read these switches

            var modRoot = Path.GetDirectoryName(Info.Location);
            Murk.Regolith.Mining.Yields.LoadFrom(modRoot);
            ProfileStore.SetOwnRoot(modRoot); // profiles load on first use, once the enabled-mod list exists

            var harmony = new Harmony(Guid);
            HarmonyInstance = harmony;
            PatchEach(harmony);
            // Each start-up step is isolated: after a game update that removes or renames something, the step that needs it is skipped and logged and the rest still run.
            Step("vanilla chemistry", () => Murk.Regolith.Patches.VanillaChemistry.Install(harmony)); // GasCore builds its reaction list after every mod has started
            Step("gas icon art", () => Murk.Regolith.Content.GasIconArt.TryInstall()); // again later if GasCore loads after us
            Step("solution heat", () => Murk.Regolith.Patches.SolutionHeat.TryInstall(harmony)); // the same
            Step("logic values", () => Murk.Regolith.Patches.RegolithLogic.Install(harmony));
            Step("gas logic", () => Murk.Regolith.Patches.GasLogic.Install(harmony));
            Step("empty lever", () => Murk.Regolith.Patches.EmptyLever.InstallPatches(harmony));
            Step("dryer element button", () => Murk.Regolith.Patches.DryerElementButton.InstallPatches(harmony));
            Step("join check", () => Murk.Regolith.JoinCheck.Register(Info.Metadata.Version.ToString())); // multiplayer: refuse a join whose version or start-up settings differ
            Step("preload", () => Murk.Regolith.Content.Preload.Arm());
#if REGOLITH_DEV
            Step("self-check", () => Murk.Regolith.Content.SelfCheck.Arm());
#endif
            Step("content registry", () => Murk.Regolith.Content.ContentRegistry.Arm());
            Step("traders", () => Murk.Regolith.Content.Traders.Arm(modRoot));
            Step("announce", () => WorldManager.OnGameDataLoaded += Murk.Regolith.Multiplayer.Announce);
            Log.LogInfo($"[Regolith] loaded (game {UnityEngine.Application.version}).");
        }

        /// <summary>
        /// Applies the patch classes one at a time. PatchAll stops at the first class whose target is missing, which after a game update
        /// would leave the whole mod half-installed; here a failing class is logged by name and skipped.
        /// </summary>
        private static void PatchEach(Harmony harmony)
        {
            int applied = 0;
            var skipped = new System.Collections.Generic.List<string>();
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try
                {
                    var processor = harmony.CreateClassProcessor(type);
                    processor.Patch();
                    applied++;
                }
                catch (Exception e)
                {
                    var reason = e.InnerException?.Message ?? e.Message;
                    skipped.Add(type.Name);
                    Log.LogWarning($"[Regolith] Patch class {type.Name} skipped (the game may have changed): {reason}");
                }
            }
            if (skipped.Count > 0) Log.LogWarning($"[Regolith] {skipped.Count} patch classes skipped: {string.Join(", ", skipped)}. The rest of the mod works.");
            else Log.LogInfo("[Regolith] All patch classes applied.");
        }

        private static void Step(string what, Action step)
        {
            try { step(); }
            catch (Exception e) { Log.LogWarning($"[Regolith] Start-up step '{what}' skipped (the game may have changed): {e.InnerException?.Message ?? e.Message}"); }
        }

        // Test aid: the marker key (F8) logs the last mined position and its terrain flags.
#if REGOLITH_DEV
        private bool _markerBroken;
#endif

        // Everything of ours that runs each frame. Each has its own handler, so one that throws does not stop the others.
        private static readonly (string Name, Action Do)[] Ticks =
        {
            ("Precipitation Tank", Murk.Regolith.Patches.PrecipitationTank.Tick),
            ("Crystalliser", Murk.Regolith.Patches.Crystalliser.Tick),
            ("Leach Tank", Murk.Regolith.Patches.LeachTank.Tick),
            ("Belt Filter", Murk.Regolith.Patches.BeltFilter.Tick),
            ("Paddle Dryer", Murk.Regolith.Patches.PaddleDryer.Tick),
            ("Nutrient Doser", Murk.Regolith.Patches.NutrientDoser.Tick),
            ("melting salts", () => { foreach (var salt in Murk.Regolith.Patches.SaltMelt.All) salt.Tick(); }),
            ("molten salt breakdown", Murk.Regolith.Patches.MoltenBreakdown.Tick),
            ("sodium and water", Murk.Regolith.Patches.SodiumWater.Tick),
            ("item heat", Murk.Regolith.Patches.ItemHeat.Tick),
            ("pipe scale", Murk.Regolith.Patches.PipeScale.Tick),
            ("Precast Plant", Murk.Regolith.Patches.PrecastPlant.Tick),
            ("Gas Absorber", Murk.Regolith.Patches.GasAbsorber.Tick),
            ("Membrane Cell", Murk.Regolith.Patches.MembraneCell.Tick),
            ("emptying levers", Murk.Regolith.Patches.RegolithPurge.Tick),
            ("light metal rescale", Murk.Regolith.Patches.LightMetalRescale.Tick),
            ("machine outputs", Murk.Regolith.Patches.RegolithExport.Tick),
            ("settling", Murk.Regolith.Mining.Settling.Tick),
        };
        private static readonly System.Collections.Generic.HashSet<string> Failed = new System.Collections.Generic.HashSet<string>();

        private static void Run(string name, Action tick)
        {
            try { tick(); }
            catch (Exception e)
            {
                // once per name: a fault that repeats every frame would otherwise fill the log
                if (Failed.Add(name)) Log.LogError($"[Regolith] Update of {name} failed (logged once): {e}");
            }
        }

        private void Update()
        {
            if (_duplicate) return;
            foreach (var tick in Ticks) Run(tick.Name, tick.Do);

#if REGOLITH_DEV
            if (_markerBroken || !Settings.VerboseMachineLogging.Value) return;
            try
            {
                if (UnityEngine.Input.GetKeyDown(Settings.MarkerKey.Value))
                {
                    var p = Murk.Regolith.Mining.MiningContext.LastPosition;
                    Log.LogInfo($"[Regolith] MARK colour change: last mined at {p} y={p.y:0.0} bySize[{Murk.Regolith.Mining.Drops.FlagsBySize(p)}]");
                }
            }
            catch (System.Exception e)
            {
                _markerBroken = true; // legacy input unavailable; stop trying
                Log.LogWarning("[Regolith] F8 marker unavailable: " + e.Message);
            }
#endif
        }

        internal static Harmony HarmonyInstance;

        internal static void Debug(string message)
        {
            if (Settings.VerboseMachineLogging.Value) Log.LogInfo("[Regolith] " + message);
        }
    }

    /// <summary>Player settings (BepInEx config). Names and defaults follow the design spec.</summary>
    internal static class Settings
    {
        public static ConfigEntry<bool> StoneFromMining;
        public static ConfigEntry<bool> StrictMining;
        public static ConfigEntry<bool> VerboseMachineLogging;
        public static ConfigEntry<bool> ShowMessages;
        public static ConfigEntry<int> SurfaceNodeSize;
        public static ConfigEntry<int> SurfaceStonePercent;
        public static ConfigEntry<int> LavaWorldStoneDepth;
#if REGOLITH_DEV
        public static ConfigEntry<bool> EmptySpawnedCanisters;
#endif
        public static ConfigEntry<bool> SettleTailings;
        public static ConfigEntry<bool> SettleOnStructures;
        public static ConfigEntry<bool> DeepMinerStoneSoil;
#if REGOLITH_DEV
        public static ConfigEntry<UnityEngine.KeyCode> MarkerKey;
#endif
        public static ConfigEntry<bool> PlantWaterHarm;
        public static ConfigEntry<bool> PipeScale;

        public static void Bind(ConfigFile c)
        {
            PlantWaterHarm = c.Bind("Plants", "PlantWaterHarm", true,
                "What is dissolved in a planter's water can slow plants, cut the harvest and damage them (too much salt, acids, alkalis, bleach and others). Off: nothing dissolved does harm; feed from nutrient salts still works.");
            PipeScale = c.Bind("Pipes", "PipeScale", true,
                "A solution that boils outside the Crystalliser leaves its salt behind: as scale in pipes, tanks and canisters, as items from rooms and machines. Water flushes scale back; too much damages the pipe. Off: the dissolved salt simply vanishes, as it did before.");
#if REGOLITH_DEV
            MarkerKey = c.Bind("Debug", "MarkerKey", UnityEngine.KeyCode.F8,
                "Testing aid (needs VerboseMachineLogging): logs the last mined position and its terrain flags, to mark where soil turns to rock.");
#endif
            // Off by default: loose-item settling kept misbehaving and bulk materials come in big sacks. The key name is new so an old saved "true" does not carry over.
            // The Spoil Tip's own heap building is not affected.
            SettleTailings = c.Bind("Mining", "SettleLooseItems", false,
                "Loose bulk items (Tailings and the like) lying still on terrain sink into it after a while (100 items per voxel). Off by default. The Spoil Tip builds its heap regardless of this setting.");
            SettleOnStructures = c.Bind("Mining", "SettleOnStructures", true,
                "Tailings left on a floor, frame or machine still settle: the heap builds up from the ground beneath until it reaches them. Off: only tailings on bare terrain settle.");
#if REGOLITH_DEV
            EmptySpawnedCanisters = c.Bind("Debug", "EmptySpawnedCanisters", false,
                "Testing aid: canisters spawned from the creative menu start empty instead of full (vanilla sets them to 8000).");
#endif
            DeepMinerStoneSoil = c.Bind("Mining", "DeepMinerStoneSoil", true,
                "The Deep Miner also delivers Stone and filled Soil Cans, mixed in with the Dirty Ore (shares and sizes in yields.json, section deepMiner). Off leaves the Deep Miner vanilla.");
            SurfaceNodeSize = c.Bind("Mining", "SurfaceNodeSize", 1,
                new ConfigDescription("Octree block size (voxels) used to decide surface soil versus deep rock. 1 is the finest; 32 reads a coarse block and reports soil far too deep.",
                    new AcceptableValueList<int>(1, 2, 4, 8, 16, 32)));
            SurfaceStonePercent = c.Bind("Mining", "StoneInSurfaceSoil", 0,
                new ConfigDescription("Percent of what the surface soil layer gives that comes out as Stone instead of Soil, by hand mining and mining charges. 0: the surface gives only Soil. Raise it on worlds where rock is hard to reach, such as Vulcan. The layers below the surface are not affected. In multiplayer the host's value counts.",
                    new AcceptableValueRange<int>(0, 100)));
            LavaWorldStoneDepth = c.Bind("Mining", "LavaWorldStoneDepth", 6,
                new ConfigDescription("On worlds with lava in their terrain, ground this many metres or more below the original surface gives Stone even where the world marks it as surface soil (on Vulcan the soil layer otherwise runs most of the way down to the lava). 0: off, the world's own layer decides. Worlds without lava are not affected. In multiplayer the host's value counts.",
                    new AcceptableValueRange<int>(0, 100)));
            ShowMessages = c.Bind("Mining", "ShowMessages", true,
                "Show a short on-screen banner when mining is blocked or soil is discarded.");
            StoneFromMining = c.Bind("Mining", "StoneFromMining", true,
                "Mining yields Stone to the belt (deep layers) and Soil to a canister (surface layer). Off restores vanilla mining output.");
            StrictMining = c.Bind("Mining", "StrictMining", false,
                "On: mining is blocked when there is no canister with room. Off: excess soil is discarded.");
            VerboseMachineLogging = c.Bind("Debug", "VerboseMachineLogging", false,
                "Log every mining decision (layer, drops, canister tags) at info level.");
        }
    }
}
