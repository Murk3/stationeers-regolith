using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Assets.Scripts.Objects;
using Assets.Scripts.Serialization;
using HarmonyLib;
using Newtonsoft.Json;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Sidecar save file: each game save X.save gets X.save.regolith.json beside it holding the mod's own state
    /// (machine buffers, heap voxels, canister and stack regions, and so on, mostly keyed by ReferenceId). Nothing is registered with the game's XML serialiser.
    /// </summary>
    internal static class Sidecar
    {
        private const string Suffix = ".regolith.json";

        private class SidecarFile
        {
            [JsonProperty("version")] public int Version = 2;

            /// <summary>Which figures the saved heat of our solution liquids is on (Patches/SolutionHeatPatches.cs); absent in saves from before 0.1.4.</summary>
            [JsonProperty("solutionHeat")] public int SolutionHeatMark;

            /// <summary>How many build states the Precipitation Tank had when this save was made (Patches/PrecipitationTankPatches.cs, PrecipitationTankOldStagePatch); absent in saves from before the cable step.</summary>
            [JsonProperty("tankStages")] public int TankStages;

            /// <summary>1 when the save's aluminium and titanium ingots are the lighter ones (Patches/LightMetalRescale.cs); absent in older saves.</summary>
            [JsonProperty("lightMetalScale")] public int LightMetalMark;

            /// <summary>Version 2: soil amount per (world:region) for each canister, by ReferenceId.</summary>
            [JsonProperty("canisterContents")] public Dictionary<long, Dictionary<string, float>> CanisterContents;

            /// <summary>Rock Crusher running totals (gravel, sand, tailings), by ReferenceId.</summary>
            [JsonProperty("crusherTotals", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> CrusherTotals;

            /// <summary>Trommel running totals (sand, gravel, tailings), by ReferenceId.</summary>
            [JsonProperty("trommelTotals", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> TrommelTotals;
            /// <summary>Ice (moles by kind, see IceSpecies) waiting to leave the Rock Crusher and the Trommel, by ReferenceId.</summary>
            [JsonProperty("crusherIce", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> CrusherIce;
            [JsonProperty("crusherPoppy", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> CrusherPoppy;
            [JsonProperty("trommelIce", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> TrommelIce;
            [JsonProperty("separatorTotals", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, float[]> SeparatorTotals;
            [JsonProperty("siloStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.Silo.State> SiloStates;
            [JsonProperty("autolatheExtras", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Dictionary<string, float>> AutolatheStores;

            /// <summary>Basic Kiln buffers (fuel, limestone charge, quicklime waiting), by ReferenceId.</summary>
            [JsonProperty("kilnStates2", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.Kiln.State> KilnStates;

            /// <summary>Terrain voxels built from tailings, as flat x,y,z,item-hash quadruples (mining a voxel returns that item).</summary>
            [JsonProperty("spoilVoxels2", NullValueHandling = NullValueHandling.Ignore)] public int[] SpoilVoxels;

            /// <summary>Spoil Tip state (tailings waiting, tripped), by ReferenceId.</summary>
            [JsonProperty("spoilTips2", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.SpoilTip.State> SpoilTips;

            /// <summary>Leach Tank charges, by ReferenceId.</summary>
            [JsonProperty("leachStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.LeachTank.State> LeachStates;
            [JsonProperty("beltFilterStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.BeltFilter.State> BeltFilterStates;

            /// <summary>Crystalliser brine store and salt waiting to drop, by ReferenceId.</summary>
            [JsonProperty("crystalliserStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.Crystalliser.State> CrystalliserStates;

            /// <summary>Paddle Dryer items waiting, products waiting and element switch, by ReferenceId.</summary>
            [JsonProperty("dryerStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.PaddleDryer.State> DryerStates;

            /// <summary>Salt part-dissolved in each Nutrient Doser, and each plant's feed and harm so far, by ReferenceId.</summary>
            [JsonProperty("doserStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.NutrientDoser.State> DoserStates;
            [JsonProperty("plantFeed", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.PlantFeed.State> PlantFeedStates;
            /// <summary>Heat part-way through melting or setting Calcium Nitrate.</summary>
            [JsonProperty("calciumNitrateHeat", NullValueHandling = NullValueHandling.Ignore)] public Murk.Regolith.Patches.SaltMelt.Heat CalciumNitrateHeat;
            [JsonProperty("calciumChlorideHeat", NullValueHandling = NullValueHandling.Ignore)] public Murk.Regolith.Patches.SaltMelt.Heat CalciumChlorideHeat;
            [JsonProperty("ammoniumNitrateHeat", NullValueHandling = NullValueHandling.Ignore)] public Murk.Regolith.Patches.SaltMelt.Heat AmmoniumNitrateHeat;
            /// <summary>Part of an item of breakdown product not yet made, by "atmosphere|item".</summary>
            [JsonProperty("moltenPending", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<string, double> MoltenPending;
            /// <summary>The same heat for each salt of the molten salts table, by name.</summary>
            [JsonProperty("moltenSaltHeat", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<string, Murk.Regolith.Patches.SaltMelt.Heat> MoltenSaltHeat;
            /// <summary>What heat is part-way through doing to loose items, and part items not yet made (Patches/ItemHeatPatches.cs).</summary>
            [JsonProperty("itemHeat", NullValueHandling = NullValueHandling.Ignore)] public Murk.Regolith.Patches.ItemHeat.Saved ItemHeat;

            /// <summary>Pipe scale: by pipe, tank, canister or machine, and by place for rooms.</summary>
            [JsonProperty("pipeScale", NullValueHandling = NullValueHandling.Ignore)] public Murk.Regolith.Patches.PipeScale.Saved PipeScale;

            /// <summary>Precipitation Tank liquids held, temperature and solids waiting, by ReferenceId.</summary>
            [JsonProperty("precipitationStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.PrecipitationTank.State> PrecipitationStates;

            /// <summary>Precast Plant mould, ingredients, curing batch and products waiting, by ReferenceId.</summary>
            [JsonProperty("precastStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.PrecastPlant.State> PrecastStates;

            /// <summary>Lead-acid bank acid held, by ReferenceId.</summary>
            [JsonProperty("leadAcidStates", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.LeadAcid.State> LeadAcidStates;

            /// <summary>Charge and part-made products of each CO2 Rack, by ReferenceId.</summary>
            [JsonProperty("co2Racks", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.Co2Racks.State> Co2Racks;

            /// <summary>Contents and burning state of each Oxygen Candle Burner, by ReferenceId.</summary>
            [JsonProperty("oxygenCandles", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Murk.Regolith.Patches.OxygenCandles.State> OxygenCandles;

            /// <summary>Region each Stone stack and Soil Bag came from (amounts by region tag), by ReferenceId.</summary>
            [JsonProperty("stackRegions", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, Dictionary<string, float>> StackRegions;

            /// <summary>Version 1 (read only): one tag per canister, no amounts.</summary>
            [JsonProperty("canisterTags", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<long, string> LegacyCanisterTags;
        }

        private static string PathFor(string savePath) => System.IO.Path.GetFullPath(savePath) + Suffix;

        public static void Write(string savePath)
        {
            try
            {
                var file = new SidecarFile { LightMetalMark = Murk.Regolith.Patches.LightMetalRescale.Pending ? 0 : Murk.Regolith.Patches.LightMetalRescale.SaveMark, Co2Racks = Murk.Regolith.Patches.Co2Racks.Snapshot(), OxygenCandles = Murk.Regolith.Patches.OxygenCandles.Snapshot(), TankStages = Murk.Regolith.Patches.PrecipitationTankOldStagePatch.StagesNow(), SolutionHeatMark = Murk.Regolith.Patches.SolutionHeat.SaveHookPatched ? Murk.Regolith.Patches.SolutionHeat.SaveMark : 0, LeadAcidStates = Murk.Regolith.Patches.LeadAcid.Snapshot(), CanisterContents = Mining.CanisterContents.Snapshot(), CrusherTotals = Murk.Regolith.Patches.RockCrusher.Snapshot(), TrommelTotals = Murk.Regolith.Patches.Trommel.Snapshot(), CrusherIce = IceSpecies.Crusher.Snapshot(), CrusherPoppy = PoppyChain.Crusher.Snapshot(), TrommelIce = IceSpecies.Trommel.Snapshot(), SeparatorTotals = Murk.Regolith.Patches.MagneticSeparator.Snapshot(), SiloStates = Murk.Regolith.Patches.Silo.Snapshot(), AutolatheStores = Murk.Regolith.Patches.AutolatheExtras.Snapshot(), KilnStates = Murk.Regolith.Patches.Kiln.Snapshot(), SpoilVoxels = Spoil.Snapshot(), SpoilTips = Murk.Regolith.Patches.SpoilTip.Snapshot(), LeachStates = Murk.Regolith.Patches.LeachTank.Snapshot(), BeltFilterStates = Murk.Regolith.Patches.BeltFilter.Snapshot(), DryerStates = Murk.Regolith.Patches.PaddleDryer.Snapshot(), DoserStates = Murk.Regolith.Patches.NutrientDoser.Snapshot(), PlantFeedStates = Murk.Regolith.Patches.PlantFeed.Snapshot(), CalciumNitrateHeat = Murk.Regolith.Patches.SaltMelt.CalciumNitrate.Snapshot(), CalciumChlorideHeat = Murk.Regolith.Patches.SaltMelt.CalciumChloride.Snapshot(), AmmoniumNitrateHeat = Murk.Regolith.Patches.SaltMelt.AmmoniumNitrate.Snapshot(), ItemHeat = Murk.Regolith.Patches.ItemHeat.Snapshot(), PipeScale = Murk.Regolith.Patches.PipeScale.Snapshot(), CrystalliserStates = Murk.Regolith.Patches.Crystalliser.Snapshot(), PrecipitationStates = Murk.Regolith.Patches.PrecipitationTank.Snapshot(), PrecastStates = Murk.Regolith.Patches.PrecastPlant.Snapshot(), StackRegions = Mining.StackRegions.Snapshot() };
                file.MoltenSaltHeat = Murk.Regolith.Patches.SaltMelt.SnapshotTable();
                file.MoltenPending = Murk.Regolith.Patches.MoltenBreakdown.Snapshot();
                var target = PathFor(savePath);
                var temp = target + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(file, Formatting.Indented));   // written whole, then swapped in, so a crash cannot leave half a file; the last good one is kept as .bak
                if (File.Exists(target)) File.Replace(temp, target, target + ".bak"); else File.Move(temp, target);
                if (Murk.Regolith.Patches.SolutionHeat.SaveHookPatched && Murk.Regolith.Patches.SolutionHeat.OldSave)
                {
                    Murk.Regolith.Patches.SolutionHeat.OldSave = false;
                    Plugin.Log.LogInfo($"[Regolith] Save from before 0.1.4: the heat of {Murk.Regolith.Patches.SolutionHeat.Converted} stored solution amounts was rescaled on loading ({Murk.Regolith.Patches.SolutionHeat.LeftAlone} left as saved); this save is on the new figures.");
                }
                if (file.TankStages >= Murk.Regolith.Patches.PrecipitationTankOldStagePatch.Stages) Murk.Regolith.Patches.PrecipitationTankOldStagePatch.OldSave = false; // this world is saved on the four steps now
                CleanOrphans(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(savePath)), PathFor(savePath));
                Plugin.Debug($"Sidecar written: {file.CanisterContents.Count} canisters with recorded contents.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Regolith] Could not write sidecar: " + e.Message);
            }
        }

        /// <summary>One part's restore failing (a null in the file, say) must not stop the parts after it.</summary>
        private static void R(Action restore)
        {
            try { restore(); }
            catch (Exception e) { Plugin.Log.LogError("[Regolith] A part of the sidecar could not be restored: " + e.Message); }
        }

        private static SidecarFile TryLoad(string path)
        {
            try { return File.Exists(path) ? JsonConvert.DeserializeObject<SidecarFile>(File.ReadAllText(path)) : null; }
            catch (Exception e) { Plugin.Log.LogError($"[Regolith] Could not read {System.IO.Path.GetFileName(path)}: " + e.Message); return null; }
        }

        /// <summary>Drops everything recorded about the machines and stacks of the world that was loaded.</summary>
        public static void Forget()
        {
            Mining.CanisterContents.Restore(null); // a save without a sidecar starts with nothing recorded
            Murk.Regolith.Patches.RockCrusher.Restore(null);
            Murk.Regolith.Patches.Trommel.Restore(null);
            IceSpecies.Crusher.Restore(null);
            PoppyChain.Crusher.Restore(null);
            IceSpecies.Trommel.Restore(null);
            Murk.Regolith.Patches.MagneticSeparator.Restore(null);
            Murk.Regolith.Patches.Silo.Restore(null);
            Murk.Regolith.Patches.Kiln.Restore(null);
            Spoil.Restore(null);
            Murk.Regolith.Patches.SpoilTip.Restore(null);
            Murk.Regolith.Patches.LeachTank.Restore(null);
            Murk.Regolith.Patches.BeltFilter.Restore(null);
            Murk.Regolith.Patches.PaddleDryer.Restore(null);
            Murk.Regolith.Patches.NutrientDoser.Restore(null);
            Murk.Regolith.Patches.PlantFeed.Restore(null);
            Murk.Regolith.Patches.SaltMelt.CalciumNitrate.Restore(null); Murk.Regolith.Patches.SaltMelt.CalciumChloride.Restore(null);
            Murk.Regolith.Patches.SaltMelt.AmmoniumNitrate.Restore(null); Murk.Regolith.Patches.SaltMelt.RestoreTable(null); Murk.Regolith.Patches.MoltenBreakdown.Restore(null); Murk.Regolith.Patches.ItemHeat.Restore(null);
            Murk.Regolith.Patches.SodiumWater.Clear();
            Murk.Regolith.Patches.PipeScale.Restore(null);
            Murk.Regolith.Patches.Crystalliser.Restore(null);
            Murk.Regolith.Patches.PrecipitationTank.Restore(null);
            Murk.Regolith.Patches.PrecastPlant.Restore(null);
            Murk.Regolith.Patches.LeadAcid.Restore(null);
            Mining.StackRegions.Restore(null);
            Murk.Regolith.Patches.Co2Racks.Restore(null);
            Murk.Regolith.Patches.OxygenCandles.Restore(null);
        }

        public static void Read(string savePath)
        {
            Forget(); // a save without a sidecar starts with nothing recorded
            Murk.Regolith.Patches.SolutionHeat.OldSave = true; // until its sidecar says otherwise; this runs before the world loads
            Murk.Regolith.Patches.SolutionHeat.Converted = Murk.Regolith.Patches.SolutionHeat.LeftAlone = 0;
            Murk.Regolith.Patches.PrecipitationTankOldStagePatch.OldSave = true;   // the same: until its sidecar says otherwise
            Murk.Regolith.Patches.LightMetalRescale.Pending = false;              // only a save whose sidecar lacks the mark is converted
            try
            {
                var path = PathFor(savePath);
                if (!File.Exists(path)) { Plugin.Debug("No sidecar for this save."); return; }
                var file = TryLoad(path) ?? TryLoad(path + ".bak");
                if (file == null)
                {
                    // Present but unreadable: not known to be from an old version, so nothing is converted; the broken file is kept as .corrupt.
                    Murk.Regolith.Patches.SolutionHeat.OldSave = false;
                    Murk.Regolith.Patches.PrecipitationTankOldStagePatch.OldSave = false;
                    try { File.Copy(path, path + ".corrupt", true); } catch { /* best effort */ }
                    return;
                }
                if (file != null && file.SolutionHeatMark >= Murk.Regolith.Patches.SolutionHeat.SaveMark) Murk.Regolith.Patches.SolutionHeat.OldSave = false;
                if (file != null && file.TankStages >= Murk.Regolith.Patches.PrecipitationTankOldStagePatch.Stages) Murk.Regolith.Patches.PrecipitationTankOldStagePatch.OldSave = false;
                Murk.Regolith.Patches.LightMetalRescale.Pending = file != null && file.LightMetalMark < Murk.Regolith.Patches.LightMetalRescale.SaveMark;
                R(() => Murk.Regolith.Patches.RockCrusher.Restore(file?.CrusherTotals));
                R(() => Murk.Regolith.Patches.Trommel.Restore(file?.TrommelTotals));
                R(() => IceSpecies.Crusher.Restore(file?.CrusherIce));
                R(() => PoppyChain.Crusher.Restore(file?.CrusherPoppy));
                R(() => IceSpecies.Trommel.Restore(file?.TrommelIce));
                R(() => Murk.Regolith.Patches.MagneticSeparator.Restore(file?.SeparatorTotals));
                R(() => Murk.Regolith.Patches.Silo.Restore(file?.SiloStates));
                R(() => Murk.Regolith.Patches.AutolatheExtras.Restore(file?.AutolatheStores));
                R(() => Murk.Regolith.Patches.Kiln.Restore(file?.KilnStates));
                R(() => Spoil.Restore(file?.SpoilVoxels));
                R(() => Murk.Regolith.Patches.SpoilTip.Restore(file?.SpoilTips));
                R(() => Murk.Regolith.Patches.LeachTank.Restore(file?.LeachStates));
                R(() => Murk.Regolith.Patches.BeltFilter.Restore(file?.BeltFilterStates));
                R(() => Murk.Regolith.Patches.PaddleDryer.Restore(file?.DryerStates));
                R(() => Murk.Regolith.Patches.NutrientDoser.Restore(file?.DoserStates));
                R(() => Murk.Regolith.Patches.PlantFeed.Restore(file?.PlantFeedStates));
                R(() => Murk.Regolith.Patches.SaltMelt.CalciumNitrate.Restore(file?.CalciumNitrateHeat)); R(() => Murk.Regolith.Patches.SaltMelt.CalciumChloride.Restore(file?.CalciumChlorideHeat));
                R(() => Murk.Regolith.Patches.SaltMelt.AmmoniumNitrate.Restore(file?.AmmoniumNitrateHeat)); R(() => Murk.Regolith.Patches.SaltMelt.RestoreTable(file?.MoltenSaltHeat)); R(() => Murk.Regolith.Patches.MoltenBreakdown.Restore(file?.MoltenPending)); R(() => Murk.Regolith.Patches.ItemHeat.Restore(file?.ItemHeat));
                R(() => Murk.Regolith.Patches.PipeScale.Restore(file?.PipeScale));
                R(() => Murk.Regolith.Patches.Crystalliser.Restore(file?.CrystalliserStates));
                R(() => Murk.Regolith.Patches.PrecipitationTank.Restore(file?.PrecipitationStates));
                R(() => Murk.Regolith.Patches.PrecastPlant.Restore(file?.PrecastStates));
                R(() => Murk.Regolith.Patches.LeadAcid.Restore(file?.LeadAcidStates));
                R(() => Mining.StackRegions.Restore(file?.StackRegions));
                Murk.Regolith.Patches.Co2Racks.Restore(file?.Co2Racks);
                R(() => Murk.Regolith.Patches.OxygenCandles.Restore(file?.OxygenCandles));
                if (file?.CanisterContents != null)
                {
                    R(() => Mining.CanisterContents.Restore(file.CanisterContents));
                    Plugin.Debug($"Sidecar read: {file.CanisterContents.Count} canisters with recorded contents.");
                }
                else if (file?.LegacyCanisterTags != null)
                {
                    R(() => Mining.CanisterContents.RestoreLegacyTags(file.LegacyCanisterTags));
                    Plugin.Debug($"Sidecar (version 1) read: {file.LegacyCanisterTags.Count} canister tags, converted.");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Regolith] Could not read sidecar: " + e.Message);
            }
        }

        /// <summary>The game rolls old autosaves away; drop sidecars whose save file is gone. The sidecar just written is kept: this runs in a prefix, before the game creates the new (timestamped) autosave or quicksave file, so its save does not exist yet.</summary>
        private static void CleanOrphans(string directory, string keep)
        {
            foreach (var sidecar in Directory.GetFiles(directory, "*" + Suffix))
            {
                if (string.Equals(System.IO.Path.GetFullPath(sidecar), System.IO.Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)) continue;
                var save = sidecar.Substring(0, sidecar.Length - Suffix.Length);
                if (!File.Exists(save) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(sidecar)).TotalMinutes > 10)   // a young one may belong to a save the game is still writing
                {
                    try { File.Delete(sidecar); } catch { /* best effort */ }
                }
            }
            foreach (var backup in Directory.GetFiles(directory, "*" + Suffix + ".bak"))   // the last-good copies of sidecars whose save is gone
            {
                var save = backup.Substring(0, backup.Length - Suffix.Length - 4);
                if (!File.Exists(save) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(backup)).TotalMinutes > 10)
                {
                    try { File.Delete(backup); } catch { /* best effort */ }
                }
            }
        }
    }

    [HarmonyPatch(typeof(LoadHelper), nameof(LoadHelper.LoadGame))]
    internal static class LoadGamePatch
    {
        private static void Prefix(string path) => Sidecar.Read(path);
    }

    // Leaving a world sets the game's reference ids back to 1: what is kept by id here would otherwise attach itself to the next world's machines.
    [HarmonyPatch(typeof(Referencable), nameof(Referencable.ClearReferences))]
    internal static class LeaveWorldPatch
    {
        private static void Postfix() => Sidecar.Forget();
    }

    // SaveHelper.Save is private and async; a prefix runs while the game tick is paused for saving.
    [HarmonyPatch(typeof(SaveHelper), "Save", new[] { typeof(DirectoryInfo), typeof(string), typeof(bool), typeof(CancellationToken) })]
    internal static class SaveGamePatch
    {
        private static void Prefix(DirectoryInfo saveDirectory, string saveFileName) =>
            Sidecar.Write(System.IO.Path.Combine(saveDirectory.FullName, saveFileName));
    }
}
