#if REGOLITH_DEV
using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Writes a short PASS/FAIL report to the BepInEx log once prefabs and game data have loaded, so a test run
    /// answers the open verification questions (clone registration, belt slot type, patches applied, names).
    /// </summary>
    internal static class SelfCheck
    {
        private static int _pass, _fail;

        public static void Arm()
        {
            Prefab.OnPrefabsLoaded += RunPrefabChecks;
            WorldManager.OnGameDataLoaded += RunDataChecks;
        }

        private static void Check(bool ok, string what)
        {
            if (ok) _pass++; else _fail++;
            Plugin.Log.LogInfo($"[Regolith][self-check] {(ok ? "PASS" : "FAIL")}  {what}");
        }

        private static void Info(string what) => Plugin.Log.LogInfo("[Regolith][self-check] info  " + what);

        private static void RunPrefabChecks()
        {
            _pass = _fail = 0;
            try
            {
                var all = Prefab.AllPrefabs;
                Thing Find(string name) => all.FirstOrDefault(p => p != null && p.PrefabName == name);

                Plugin.Log.LogInfo("[Regolith][self-check] ---- prefab checks ----");

                // How much gas one item of each kind of ice holds (a report of one ozone ice item warming a small room to 3,000 C; the game's own rule is 50 mol an item, which is not read from the prefab).
                foreach (var ice in all.OfType<PureIce>().OrderBy(i => i.PrefabName))
                {
                    double moles = 0; if (ice.SpawnContents != null) foreach (var sc in ice.SpawnContents) moles += sc.GetQuantity().ToFloat();
                    Info($"ice {ice.PrefabName}: {moles:0.##} mol of gas in one item (stack up to {ice.MaxQuantity})");
                }

                // Stone
                var stone = Find(ContentRegistry.StoneName) as Ore;
                Check(stone != null, "Stone prefab registered as an Ore");
                var iron = Find("ItemIronOre") as Ore;
                if (stone != null)
                {
                    Check(stone.PrefabHash == Animator.StringToHash(ContentRegistry.StoneName), "Stone hash matches its name");
                    Check(stone.SpawnContents == null || stone.SpawnContents.Count == 0, "Stone releases no gas (SpawnContents empty)");
                    if (iron != null)
                        Check(stone.SlotType == iron.SlotType, $"Stone slot type {stone.SlotType} matches iron ore {iron.SlotType}");
                    Check(ContentRegistry.StoneHash == stone.PrefabHash, "Stone hash recorded for drops");
                }

                foreach (var p in ContentRegistry.ProcessedItems)
                {
                    var item = Find(p.Name) as Ore;
                    Check(item != null && item.PrefabHash == Animator.StringToHash(p.Name), $"{p.Name} registered as an Ore with matching hash");
                    if (item != null) Check(item.SpawnContents == null || item.SpawnContents.Count == 0, $"{p.Name} releases no gas");
                }

                foreach (var prec in Murk.Regolith.Mining.Precipitates.All)
                {
                    var wetDriesTo = prec.HasCrude ? prec.CrudeItem : prec.Product;
                    foreach (var (generated, driesTo) in new[] { (prec.WetItem, wetDriesTo), (prec.DryOnly || prec.SharedCake ? null : prec.CakeItem, prec.Product), (prec.HasCrude ? prec.CrudeItem : null, (string)null) })
                    {
                        if (generated == null) continue;
                        var item = Find(generated) as Ore;
                        Check(item != null && item.PrefabHash == Animator.StringToHash(generated), $"{generated} (generated, {prec.Id}) registered as an Ore with matching hash");
                        if (item != null) Check(item.SpawnContents == null || item.SpawnContents.Count == 0, $"{generated} releases no gas");
                        bool dries = Murk.Regolith.Mining.KilnRecipes.TryGet(Murk.Regolith.Mining.KilnRecipes.KilnGroup, Animator.StringToHash(generated), out var dryRecipe);
                        if (driesTo == null) Check(!dries, $"{generated} is dry already: no drying recipe");
                        else Check(dries && dryRecipe.SolidOut.Count == 1 && dryRecipe.SolidOut.ContainsKey(driesTo), $"{generated} has a generated kiln drying recipe to {driesTo} alone");
                    }
                    if (prec.HasCrude)
                        Check(Murk.Regolith.Patches.LeachTank.Hydrations.TryGetValue(Animator.StringToHash(prec.CrudeItem), out var rewet) && rewet.Product == prec.WetItem
                              && Mathf.Abs(rewet.ProductPerItem * prec.CrudePerWet - 1f) < 1e-4f && Mathf.Abs(rewet.WaterPerItem * prec.CrudePerWet - prec.WetWaterMol) < 1e-3f,
                              $"{prec.CrudeItem} re-wets in the Leach Tank to {prec.WetItem}, the reverse of drying it");
                }

                Check(Murk.Regolith.Mining.KilnRecipes.TryGet(Murk.Regolith.Mining.KilnRecipes.KilnGroup, Animator.StringToHash(ContentRegistry.SpodumeneName), out var spodumeneRecipe) && spodumeneRecipe.SolidOut.ContainsKey(ContentRegistry.BetaSpodumeneName), "Spodumene has its calcine recipe to Beta-Spodumene");

                Check(Murk.Regolith.Mining.KilnRecipes.TryGet(Murk.Regolith.Mining.KilnRecipes.KilnGroup, Animator.StringToHash(ContentRegistry.BetaSpodumeneName), out var roastRecipe) && roastRecipe.SolidOut.ContainsKey(ContentRegistry.RoastedSpodumeneName), "Beta-Spodumene has its acid roast recipe to Roasted Spodumene");

                Check(Murk.Regolith.Patches.LeachTank.Leaches.TryGetValue(Animator.StringToHash(ContentRegistry.RoastedSpodumeneName), out var waterLeach) && waterLeach.Brines.Any(b => b.Brine == "regolith:lithium_sulphate_solution"), "Roasted Spodumene leaches with water to lithium sulphate solution");
                foreach (var brine in Murk.Regolith.Patches.Crystalliser.Brines)
                    foreach (var (item, _) in Murk.Regolith.Patches.PipeScale.ItemsOf(brine.Key) ?? System.Array.Empty<(string, double)>())
                        Check(Murk.Regolith.Patches.LeachTank.Salts.ContainsKey(Animator.StringToHash(item)) || Murk.Regolith.Patches.LeachTank.Hydrations.ContainsKey(Animator.StringToHash(item)), $"pipe scale: the Leach Tank takes back {item}");

                var crusher = Find(ContentRegistry.RockCrusherName) as Recycler;
                var crusherKit = Find(ContentRegistry.RockCrusherKitName) as MultiConstructor;
                Check(crusher != null, "Rock Crusher registered (a Recycler body)");
                Check(crusherKit != null && crusher != null && crusherKit.Constructables.Any(c => c != null && c.PrefabHash == crusher.PrefabHash), "Rock Crusher kit builds the Rock Crusher");
                if (crusher != null && crusherKit != null && crusher.BuildStates.Count > 0)
                    Check(crusher.BuildStates[0].Tool.ToolEntry != null && crusher.BuildStates[0].Tool.ToolEntry.PrefabHash == crusherKit.PrefabHash, "Rock Crusher build state hands out its own kit");

                var trommel = Find(ContentRegistry.TrommelName) as Sorter;
                var trommelKit = Find(ContentRegistry.TrommelKitName) as MultiConstructor;
                Check(trommel != null, "Trommel registered (a Sorter body)");
                Check(trommelKit != null && trommel != null && trommelKit.Constructables.Any(c => c != null && c.PrefabHash == trommel.PrefabHash), "Trommel kit builds the Trommel");
                if (trommel != null && trommelKit != null && trommel.BuildStates.Count > 0)
                    Check(trommel.BuildStates[0].Tool.ToolEntry != null && trommel.BuildStates[0].Tool.ToolEntry.PrefabHash == trommelKit.PrefabHash, "Trommel build state hands out its own kit");

                var kiln = Find(ContentRegistry.KilnName) as Assets.Scripts.Objects.Pipes.Furnace;
                var kilnKit = Find(ContentRegistry.KilnKitName) as MultiConstructor;
                Check(kiln != null, "Basic Kiln registered (a Furnace body)");
                Check(kilnKit != null && kiln != null && kilnKit.Constructables.Any(c => c != null && c.PrefabHash == kiln.PrefabHash), "Basic Kiln kit builds the Basic Kiln");
                if (kiln != null && kilnKit != null && kiln.BuildStates.Count > 0)
                    Check(kiln.BuildStates[0].Tool.ToolEntry != null && kiln.BuildStates[0].Tool.ToolEntry.PrefabHash == kilnKit.PrefabHash, "Basic Kiln build state hands out its own kit");

                var spoilTip = Find(ContentRegistry.SpoilTipName) as Assets.Scripts.Objects.Pipes.ChuteOutlet;
                var spoilKit = Find(ContentRegistry.SpoilTipKitName) as MultiConstructor;
                Check(spoilTip != null, "Spoil Tip registered (a Chute Outlet body)");
                Check(spoilKit != null && spoilTip != null && spoilKit.Constructables.Any(c => c != null && c.PrefabHash == spoilTip.PrefabHash), "Spoil Tip kit builds the Spoil Tip");
                if (spoilTip != null && spoilKit != null && spoilTip.BuildStates.Count > 0)
                    Check(spoilTip.BuildStates[0].Tool.ToolEntry != null && spoilTip.BuildStates[0].Tool.ToolEntry.PrefabHash == spoilKit.PrefabHash, "Spoil Tip build state hands out its own kit");

                var leachTank = Find(ContentRegistry.LeachTankName) as Assets.Scripts.Objects.Pipes.WaterPurifier;
                var leachKit = Find(ContentRegistry.LeachTankKitName) as MultiConstructor;
                Check(leachTank != null, "Leach Tank registered (a Water Purifier body)");
                Check(leachKit != null && leachTank != null && leachKit.Constructables.Any(c => c != null && c.PrefabHash == leachTank.PrefabHash), "Leach Tank kit builds the Leach Tank");
                if (leachTank != null && leachKit != null && leachTank.BuildStates.Count > 0)
                    Check(leachTank.BuildStates[0].Tool.ToolEntry != null && leachTank.BuildStates[0].Tool.ToolEntry.PrefabHash == leachKit.PrefabHash, "Leach Tank build state hands out its own kit");

                var crystalliser = Find(ContentRegistry.CrystalliserName) as Assets.Scripts.Objects.Pipes.EvaporationChamber;
                var crystKit = Find(ContentRegistry.CrystalliserKitName) as MultiConstructor;
                Check(crystalliser != null, "Crystalliser registered (an Evaporation Chamber body)");
                Check(crystKit != null && crystalliser != null && crystKit.Constructables.Any(c => c != null && c.PrefabHash == crystalliser.PrefabHash), "Crystalliser kit builds the Crystalliser");
                if (crystalliser != null && crystKit != null && crystalliser.BuildStates.Count > 0)
                    Check(crystalliser.BuildStates[0].Tool.ToolEntry != null && crystalliser.BuildStates[0].Tool.ToolEntry.PrefabHash == crystKit.PrefabHash, "Crystalliser build state hands out its own kit");

                var precipTank = Find(ContentRegistry.PrecipitationTankName) as Assets.Scripts.Objects.Pipes.EvaporationChamber;
                var precipKit = Find(ContentRegistry.PrecipitationTankKitName) as MultiConstructor;
                Check(precipTank != null, "Precipitation Tank registered (an Evaporation Chamber body)");
                Check(precipKit != null && precipTank != null && precipKit.Constructables.Any(c => c != null && c.PrefabHash == precipTank.PrefabHash), "Precipitation Tank kit builds the Precipitation Tank");
                if (precipTank != null && precipKit != null && precipTank.BuildStates.Count > 0)
                    Check(precipTank.BuildStates[0].Tool.ToolEntry != null && precipTank.BuildStates[0].Tool.ToolEntry.PrefabHash == precipKit.PrefabHash, "Precipitation Tank build state hands out its own kit");

                var beltFilter = Find(ContentRegistry.BeltFilterName) as Assets.Scripts.Objects.Pipes.WaterPurifier;
                var beltKit = Find(ContentRegistry.BeltFilterKitName) as MultiConstructor;
                Check(beltFilter != null, "Belt Filter registered (a Water Purifier body)");
                Check(beltKit != null && beltFilter != null && beltKit.Constructables.Any(c => c != null && c.PrefabHash == beltFilter.PrefabHash), "Belt Filter kit builds the Belt Filter");
                if (beltFilter != null && beltKit != null && beltFilter.BuildStates.Count > 0)
                    Check(beltFilter.BuildStates[0].Tool.ToolEntry != null && beltFilter.BuildStates[0].Tool.ToolEntry.PrefabHash == beltKit.PrefabHash, "Belt Filter build state hands out its own kit");
                var beltMirrored = Find(ContentRegistry.BeltFilterMirroredName) as Assets.Scripts.Objects.Pipes.WaterPurifier;
                Check(beltMirrored != null && beltKit != null && beltKit.Constructables.Any(c => c != null && c.PrefabHash == beltMirrored.PrefabHash), "Belt Filter kit also builds the mirrored Belt Filter");
                if (beltMirrored != null && beltKit != null && beltMirrored.BuildStates.Count > 0)
                    Check(beltMirrored.BuildStates[0].Tool.ToolEntry != null && beltMirrored.BuildStates[0].Tool.ToolEntry.PrefabHash == beltKit.PrefabHash, "Mirrored Belt Filter build state hands out its own kit");

                var paddleKit = Find(ContentRegistry.PaddleDryerKitName) as MultiConstructor;
                foreach (var name in new[] { ContentRegistry.PaddleDryerName, ContentRegistry.PaddleDryerMirroredName })
                {
                    var paddle = Find(name) as Assets.Scripts.Objects.Pipes.WaterPurifier;
                    Check(paddle != null, $"{name} registered (a Water Purifier body)");
                    if (paddle == null) continue;
                    Check(paddleKit != null && paddleKit.Constructables.Any(c => c != null && c.PrefabHash == paddle.PrefabHash), $"Paddle Dryer kit builds {name}");
                    if (paddleKit != null && paddle.BuildStates.Count > 0)
                        Check(paddle.BuildStates[0].Tool.ToolEntry != null && paddle.BuildStates[0].Tool.ToolEntry.PrefabHash == paddleKit.PrefabHash, $"{name} build state hands out its own kit");
                    Check(paddle.OpenEnds.Any(c => c != null && c.Collider != null && c.Collider.name == PaddleDryerArt.HeatGasName) && paddle.OpenEnds.Any(c => c != null && c.Collider != null && c.Collider.name == PaddleDryerArt.VapourName), $"{name} has its gas heat and vapour ports");
                    Check(paddle.Interactables.Any(Murk.Regolith.Patches.DryerElementButton.IsZone), $"{name} has its element button");
                }

                // Soil Can
                var can = Find(ContentRegistry.SoilCanName) as global::Objects.DirtCanister;
                var dirt = Find("ItemDirtCanister") as global::Objects.DirtCanister;
                Check(can != null, "Soil Can prefab registered as a DirtCanister");
                if (can != null)
                {
                    Check(Math.Abs(can.MaxCollectedDirt - 100f) < 0.01f, $"Soil Can holds {can.MaxCollectedDirt} (expected 100)");
                    if (dirt != null)
                    {
                        Check(can.SlotType == dirt.SlotType, $"Soil Can slot type {can.SlotType} matches Dirt Canister {dirt.SlotType}");
                        Info($"Dirt Canister holds {dirt.MaxCollectedDirt}; gauge renderers: can {can.DisplayAmount?.Length ?? 0}, canister {dirt.DisplayAmount?.Length ?? 0}");
                    }
                }

                // Mining belts must have a slot that takes the Soil Can
                var belts = all.OfType<MiningBelt>().ToList();
                Check(belts.Count > 0, $"{belts.Count} Mining Belt prefab(s) found");
                if (can != null)
                {
                    foreach (var belt in belts)
                    {
                        var types = belt.Slots.Select(s => s.Type.ToString()).ToList();
                        bool takesCan = belt.Slots.Any(s => s.Type == can.SlotType);
                        Check(takesCan, $"{belt.PrefabName} has a slot for the Soil Can (belt slot types: {string.Join(",", types.Distinct())}; belt SlotType {belt.SlotType})");
                    }
                }

                CheckMachinePorts(all);
                CheckPatches();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Regolith][self-check] prefab checks crashed: " + e);
            }
            Summary("prefab");
        }

        private static void RunDataChecks()
        {
            int pass0 = _pass, fail0 = _fail;
            try
            {
                Plugin.Log.LogInfo("[Regolith][self-check] ---- data checks ----");
                foreach (var name in new[] { ContentRegistry.StoneName, ContentRegistry.SoilCanName, ContentRegistry.GravelName, ContentRegistry.SandName, ContentRegistry.TailingsName, ContentRegistry.RockCrusherName, ContentRegistry.RockCrusherKitName, ContentRegistry.TrommelName, ContentRegistry.TrommelKitName, ContentRegistry.KilnName, ContentRegistry.KilnKitName, ContentRegistry.SpoilTipName, ContentRegistry.SpoilTipKitName, ContentRegistry.LeachTankName, ContentRegistry.LeachTankKitName, ContentRegistry.CrystalliserName, ContentRegistry.CrystalliserKitName, ContentRegistry.PrecipitationTankName, ContentRegistry.PrecipitationTankKitName, ContentRegistry.BeltFilterName, ContentRegistry.BeltFilterMirroredName, ContentRegistry.BeltFilterKitName, ContentRegistry.PaddleDryerName, ContentRegistry.PaddleDryerMirroredName, ContentRegistry.PaddleDryerKitName })
                {
                    var shown = Assets.Scripts.Localization.GetThingName(name);
                    Check(!string.IsNullOrEmpty(shown) && shown != name, $"{name} has a display name (\"{shown}\")");
                }
                Profiles.ProfileStore.Touch();
                Profiles.RegionChemistry.SelfTest(Check);
                SolutionLiquids.SelfTest(Check);
                Murk.Regolith.Patches.Neutralisation.SelfTest(Check);
                Murk.Regolith.Patches.MoltenBreakdown.SelfTest(Check);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Regolith][self-check] data checks crashed: " + e);
            }
            Plugin.Log.LogInfo($"[Regolith][self-check] data checks: {_pass - pass0} passed, {_fail - fail0} failed.");
        }

        /// <summary>
        /// A machine reads its pipe networks from connection fields of its own class; each must sit where one of the machine's connections of the same type and role is,
        /// or a pipe laid on the port shown is never picked up (the Belt Filter's water inlet, 0.1.4).
        /// </summary>
        private static void CheckMachinePorts(IEnumerable<Thing> all)
        {
            int checkedFields = 0;
            var wrong = new List<string>();
            foreach (var machine in all.OfType<Assets.Scripts.Objects.SmallGrid>().Where(p => p.PrefabName.StartsWith("StructureRegolith", StringComparison.Ordinal)))
                foreach (var field in MachineArt.ConnectionFields(machine))
                {
                    var f = field.Value;
                    var same = machine.OpenEnds.Where(o => o != null && o.ConnectionType == f.ConnectionType && o.ConnectionRole == f.ConnectionRole && o.Transform != null).ToList();
                    if (f.Transform == null || same.Count == 0) continue; // an unused field of the donor's class
                    checkedFields++;
                    if (!same.Any(o => (o.Transform.position - f.Transform.position).sqrMagnitude < 1e-4f))
                        wrong.Add($"{machine.PrefabName}.{field.Key} at {machine.transform.InverseTransformPoint(f.Transform.position):0.00}, port at {machine.transform.InverseTransformPoint(same[0].Transform.position):0.00}");
                }
            Check(wrong.Count == 0, $"machine pipe and cable fields sit at their ports ({checkedFields} checked){(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}");

            // A port taken off a machine must leave an owned stand-in with a cursor target, or the game's tooltip can throw on it every frame (EmptyField).
            var bare = MachineArt.EmptiedFields
                .Where(e => !(MachineArt.ConnectionFields(e.Key).FirstOrDefault(f => f.Key == e.Value).Value is Assets.Scripts.Objects.Connection c && c.Collider != null && c.Parent != null && c.Transform == null))
                .Select(e => $"{e.Key.PrefabName}.{e.Value}").ToList();
            Check(bare.Count == 0, $"ports taken off machines leave a safe stand-in ({MachineArt.EmptiedFields.Count} checked){(bare.Count > 0 ? ": " + string.Join(", ", bare) : "")}");
        }

        /// <summary>Every Harmony patch this mod declares should actually be applied to a game method.</summary>
        private static void CheckPatches()
        {
            var patched = Harmony.GetAllPatchedMethods()
                .Where(m => { var info = Harmony.GetPatchInfo(m); return info != null && info.Owners.Contains(Plugin.Guid); })
                .Select(m => $"{m.DeclaringType?.Name}.{m.Name}")
                .ToList();
            foreach (var wanted in new[] { "OnServer.MineAsteroid", "Tool.OnMinedVoxel", "LoadHelper.LoadGame", "SaveHelper.Save", "Prefab.LoadAll", "DirtCanister.RemoveDirt", "DirtCanister.set_CurrentCollectedDirt", "OnServer.SpawnDynamicThingMaxStack", "Thing.OnChildExitInventory", "DynamicThing.OnThreadUpdate", "Recycler.Recycle", "Recycler.OnServerExportTick", "Sorter.OnServerExportTick", "FurnaceBase.OnServerImportTick", "FurnaceBase.OnAtmosphericTick", "FurnaceBase.GetPassiveTooltip", "FurnaceBase.Ignite", "FurnaceBase.HandlePressureCheck", "FurnaceBase.OnThreadUpdate", "FurnaceBase.OnAtmosphereClient", "FurnaceBase.CanLogicRead", "FurnaceBase.GetLogicValue", "FurnaceBase.Explode", "ChuteOutlet.OnServerExportTick", "Thing.GetPassiveTooltip", "MarchingCubes.Generate", "WaterPurifier.OnServerImportTick", "WaterPurifier.OnAtmosphericTick", "WaterPurifier.get_IsOperable", "WaterPurifier.OnImportClosingComplete", "WaterPurifier.AssessError", "WaterPurifier.GetInfoPanelOperationText", "EvaporationChamber.AtmosphericsProcessing", "DeviceInputOutput.get_IsOperable", "DeviceInputOutput.AssessError", "AtmosAnalyser.GetScannedAtmosphere", "AtmosAnalyser.PrepareText" })
                Check(patched.Contains(wanted), $"Harmony patch applied to {wanted}");
        }

        private static void Summary(string stage) =>
            Plugin.Log.LogInfo($"[Regolith][self-check] {stage} checks: {_pass} passed, {_fail} failed." +
                               (_fail > 0 ? "  Failures above need attention." : ""));
    }
}
#endif
