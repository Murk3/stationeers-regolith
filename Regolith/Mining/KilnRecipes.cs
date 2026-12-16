using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// One solid-state kiln process, read from Regolith/Recipes/kiln.json so map makers and other mods can add their own.
    /// An input item is heated; above minKelvin it reacts at up to <c>rate</c> items per second, absorbing <c>enthalpy</c>
    /// joules per item, releasing <c>gasOut</c> moles of each gas per item, and making <c>solidOut</c> items of each output
    /// per item (the real mass ratio, so mass never grows). If <c>equilibrium</c> is given, the rate falls to zero as the
    /// partial pressure of that gas reaches a * exp(-b / T) kPa, so an unpumped kiln stalls.
    /// </summary>
    internal class KilnRecipe
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("input")] public string Input;
        [JsonProperty("minKelvin")] public float MinKelvin = 600f;
        [JsonProperty("maxKelvin")] public float MaxKelvin = float.PositiveInfinity;  // the reaction reverses above this (calcium sulphate breaks down)
        [JsonProperty("rate")] public float Rate = 0.3f;
        [JsonProperty("enthalpy")] public float Enthalpy;
        [JsonProperty("fuel")] public float FuelPerItem;                                                   // carbon fuel items consumed per input item (silicon smelting uses carbon as the reductant)
        [JsonProperty("with")] public Dictionary<string, float> With = new Dictionary<string, float>();     // other solid items consumed per input item (clinker needs pozzolan)
        [JsonProperty("gasMax")] public Dictionary<string, float> GasMax = new Dictionary<string, float>(); // the recipe only runs while each of these gases is at or below this many moles (pyrolysis needs no air)
        [JsonProperty("gasMin")] public Dictionary<string, float> GasMin = new Dictionary<string, float>(); // the recipe only runs while each of these gases is at or above this many moles (a protective atmosphere: drying magnesium chloride needs hydrogen chloride present)
        [JsonProperty("atmosphere")] public AtmosphereRule Atmosphere;                                      // a protective atmosphere by proportion: see AtmosphereRule
        [JsonProperty("gasIn")] public Dictionary<string, float> GasIn = new Dictionary<string, float>();   // moles consumed per item (roasting needs oxygen)
        [JsonProperty("gasOut")] public Dictionary<string, float> GasOut = new Dictionary<string, float>();
        [JsonProperty("solidOut")] public Dictionary<string, float> SolidOut = new Dictionary<string, float>();
        [JsonProperty("equilibrium")] public Equilibrium Eq;
        /// <summary>While everything this recipe needs is in the charge, no other recipe takes its ingredients (glass: left to themselves the limestone calcines and the soda makes silicate long before the melt is hot enough).</summary>
        [JsonProperty("first")] public bool First;
        /// <summary>Gas-only: runs only while there are at least <c>ratio</c> moles of <c>gas</c> to each mole of <c>over</c> (diammonium against monoammonium phosphate).</summary>
        [JsonProperty("excess")] public ExcessRule Excess;
        public class ExcessRule
        {
            [JsonProperty("gas")] public string Gas;
            [JsonProperty("over")] public string Over;
            [JsonProperty("ratio")] public float Ratio = 1f;
        }
        /// <summary>Which machine family runs it: "kiln" (both kilns, the default), "electrolyser", "kroll" or "acid".</summary>
        [JsonProperty("group")] public string Group = "kiln";
        /// <summary>No solid input: runs on the gases in the chamber alone (the Acid Plant). <c>rate</c> is then moles of reaction per second and gasIn/gasOut (and solidOut, items per mole: carbon from cracking) are per mole of reaction.</summary>
        [JsonProperty("gasOnly")] public bool GasOnly;
        /// <summary>Gas-only: conversion is full between these temperatures and falls off linearly over <c>rampKelvin</c> either side (a catalyst bed's window).</summary>
        [JsonProperty("rampKelvin")] public float RampKelvin = 0f;

        /// <summary>
        /// Catalyst items for a gas-only recipe (the Claus Converter's alumina bed): held in the machine like a reagent, not used up by the reaction itself but worn away slowly.
        /// <c>activity</c> scales the reaction speed (1 = the best bed); <c>life</c> is moles of reaction one item lasts. With none in the machine the recipe does not run.
        /// </summary>
        [JsonProperty("catalyst")] public Dictionary<string, CatalystSpec> Catalyst = new Dictionary<string, CatalystSpec>();
        [JsonIgnore] public Dictionary<int, CatalystSpec> CatalystHashes = new Dictionary<int, CatalystSpec>();

        /// <summary>
        /// Equilibrium limit on a gas-only recipe: it stops once <c>gas</c> (a product) is <c>max</c> of the sum of itself and the <c>of</c> gases, counted in moles (for sulphur, one mole is one
        /// sulphur atom, so this is the share of the sulphur that has become elemental). The Claus furnace converts only about 65 % before the gas must go on to the catalytic stages.
        /// </summary>
        [JsonProperty("conversionCap")] public ConversionLimit Cap;
        /// <summary>The machine's pressure rating (kPa) must be at least this for the recipe to run: high-pressure reactions need the high-pressure converter.</summary>
        [JsonProperty("minRating")] public float MinRating = 0f;
        /// <summary>The chamber pressure window (kPa, absolute) in which the recipe runs, like the vanilla furnace's: outside it the reaction simply does not happen. Most recipes only have an upper limit.</summary>
        [JsonProperty("minKPa")] public float MinKPa = 0f;
        [JsonProperty("maxKPa")] public float MaxKPa = float.PositiveInfinity;

        /// <summary>
        /// A protective atmosphere judged by proportion. It <i>holds</i> when the chamber has at least <c>moles</c> of <c>gas</c> and at least <c>ratio</c> times as much of it as of
        /// <c>over</c>. A recipe with <c>holds</c> true runs only then (drying magnesium chloride: hydrogen chloride must outweigh the steam or the chloride hydrolyses), and never so far
        /// in a tick that it would break the proportion; with <c>holds</c> false it runs only otherwise (the hydrolysis that happens instead).
        /// </summary>
        public class AtmosphereRule
        {
            [JsonProperty("gas")] public string Gas;
            [JsonProperty("over")] public string Over;
            [JsonProperty("ratio")] public float Ratio = 1f;
            [JsonProperty("moles")] public float Moles = 1f;
            [JsonProperty("holds")] public bool Holds = true;
        }

        public class ConversionLimit
        {
            [JsonProperty("gas")] public string Gas;
            [JsonProperty("of")] public List<string> Of = new List<string>();
            [JsonProperty("max")] public float Max = 1f;
        }

        public class CatalystSpec
        {
            [JsonProperty("activity")] public float Activity = 1f;
            [JsonProperty("life")] public float Life = 200f;
        }

        public class Equilibrium
        {
            [JsonProperty("gas")] public string Gas;
            [JsonProperty("a")] public float A;   // kPa
            [JsonProperty("b")] public float B;   // kelvin
            // a second curve below this temperature, where the product left behind changes (ice, not water, under a hydrate); unused when 0. It has no 200 K floor.
            [JsonProperty("coldBelow")] public float ColdBelow;
            [JsonProperty("coldA")] public float ColdA;
            [JsonProperty("coldB")] public float ColdB;
        }

        [JsonIgnore] public int InputHash;
        [JsonProperty("flux")] public Dictionary<string, float> Flux = new Dictionary<string, float>();     // optional solid items per input item: used when on hand, and without them the recipe runs at fluxRate of its speed (cryolite in the aluminium cell)
        [JsonProperty("fluxRate")] public float FluxRate = 0.4f;
        [JsonIgnore] public Dictionary<int, float> FluxHashes = new Dictionary<int, float>();
        [JsonIgnore] public Dictionary<int, float> WithHashes = new Dictionary<int, float>();

        /// <summary>Equilibrium pressure of the limiting gas at this temperature, kPa.</summary>
        public float EquilibriumKPa(float kelvin) => Eq == null ? float.PositiveInfinity
            : kelvin < Eq.ColdBelow ? Eq.ColdA * Mathf.Exp(-Eq.ColdB / Mathf.Max(kelvin, 1f))
            : Eq.A * Mathf.Exp(-Eq.B / Mathf.Max(kelvin, 200f));
    }

    internal static class KilnRecipes
    {
        /// <summary>A recipe's name in the player's language (RegolithRecipe_{id} in the language files); the id tidied up when there is none.</summary>
        internal static string NameOf(KilnRecipe r) => Murk.Regolith.Patches.Loc.T("RegolithRecipe_" + r.Id, r.Id.Replace('-', ' '));

        // Per input item, hottest recipe first: a hot kiln gives the demanding recipe (clinker) first call on the charge.
        private static readonly Dictionary<string, Dictionary<int, List<KilnRecipe>>> Groups = new Dictionary<string, Dictionary<int, List<KilnRecipe>>>();
        private static readonly Dictionary<string, List<KilnRecipe>> GasRecipesByGroup = new Dictionary<string, List<KilnRecipe>>();
        public const string KilnGroup = "kiln";
        private static Dictionary<int, List<KilnRecipe>> ByInput => GroupOf(KilnGroup);
        private static Dictionary<int, List<KilnRecipe>> GroupOf(string g) { if (!Groups.TryGetValue(g, out var d)) Groups[g] = d = new Dictionary<int, List<KilnRecipe>>(); return d; }
        public static IReadOnlyList<KilnRecipe> GasRecipes(string group) { Ask(); return GasRecipesByGroup.TryGetValue(group, out var l) ? l : (IReadOnlyList<KilnRecipe>)new KilnRecipe[0]; }
        public static IReadOnlyList<KilnRecipe> ForInput(string group, int inputHash) { Ask(); return GroupOf(group).TryGetValue(inputHash, out var l) ? l : (IReadOnlyList<KilnRecipe>)new KilnRecipe[0]; }
        public static bool TryGet(string group, int inputHash, out KilnRecipe recipe) { Ask(); recipe = null; if (!GroupOf(group).TryGetValue(inputHash, out var l) || l.Count == 0) return false; recipe = l[0]; return true; }
        public static bool IsReagent(string group, int hash) { Ask(); return ReagentsByGroup.TryGetValue(group, out var h) && h.Contains(hash); }
        public static IEnumerable<KilnRecipe> AllIn(string group) { Ask(); return GroupOf(group).Values.SelectMany(l => l); }
        private static readonly Dictionary<string, HashSet<int>> ReagentsByGroup = new Dictionary<string, HashSet<int>>();
        private static readonly Dictionary<string, HashSet<int>> CatalystsByGroup = new Dictionary<string, HashSet<int>>();
        /// <summary>True for an item that is a catalyst bed for some gas recipe of this group: it is kept, never sent back out as stuck.</summary>
        public static bool IsCatalyst(string group, int hash) { Ask(); return CatalystsByGroup.TryGetValue(group, out var h) && h.Contains(hash); }

        private static bool _asked;

        private static readonly HashSet<int> Reagents = new HashSet<int>();

        /// <summary>True for an item no recipe takes as its main input but some recipe consumes alongside one (pozzolan for clinker).</summary>
        public static bool IsReagent(int hash) { Ask(); return Reagents.Contains(hash); }

        /// <summary>Profiles load lazily; the first recipe lookup triggers the scan of the mod folders that reads the recipes too.</summary>
        private static void Ask()
        {
            if (_asked) return;
            _asked = true;
            Murk.Regolith.Profiles.ProfileStore.Touch();
        }

        public static IEnumerable<KilnRecipe> All { get { Ask(); return ByInput.Values.SelectMany(l => l); } }

        public static IReadOnlyList<KilnRecipe> ForInput(int inputHash)
        {
            Ask();
            return ByInput.TryGetValue(inputHash, out var list) ? (IReadOnlyList<KilnRecipe>)list : new KilnRecipe[0];
        }

        public static bool TryGet(int inputHash, out KilnRecipe recipe)
        {
            Ask();
            recipe = null;
            if (!ByInput.TryGetValue(inputHash, out var list) || list.Count == 0) return false;
            recipe = list[0];
            return true;
        }

        /// <summary>Add a recipe made in code (the drying of generated wet items: Mining/Precipitates.cs) as if it had been read from kiln.json.</summary>
        internal static void AddGenerated(KilnRecipe r)
        {
            if (string.IsNullOrEmpty(r.Group)) r.Group = KilnGroup;
            r.InputHash = Animator.StringToHash(r.Input);
            if (!ReagentsByGroup.TryGetValue(r.Group, out var groupReagents)) ReagentsByGroup[r.Group] = groupReagents = new HashSet<int>();
            var groupMap = GroupOf(r.Group);
            if (!groupMap.TryGetValue(r.InputHash, out var forInput)) groupMap[r.InputHash] = forInput = new List<KilnRecipe>();
            forInput.RemoveAll(x => x.Id != null && x.Id == r.Id);
            forInput.Add(r);
            forInput.Sort((x, y) => y.MinKelvin.CompareTo(x.MinKelvin));
        }

        /// <summary>Load Regolith/Recipes/kiln.json from this mod and every enabled mod; later mods override the same input item.</summary>
        /// <summary>Why a recipe from a data file cannot be used (null tables, no id, numbers that are not finite, negative amounts), or null if it is fine. Other mods' files are not trusted.</summary>
        private static string Problem(KilnRecipe r)
        {
            if (string.IsNullOrEmpty(r.Id)) return "it has no id";
            if (r.With == null || r.GasMax == null || r.GasMin == null || r.GasIn == null || r.GasOut == null || r.SolidOut == null || r.Flux == null || r.Catalyst == null) return "a table is null";
            foreach (var v in new[] { r.MinKelvin, r.MaxKelvin, r.Rate, r.Enthalpy, r.FuelPerItem, r.RampKelvin, r.MinRating, r.MinKPa, r.MaxKPa })
                if (float.IsNaN(v)) return "a number is not a number";
            if (float.IsInfinity(r.Rate) || r.Rate < 0f || float.IsInfinity(r.Enthalpy) || float.IsInfinity(r.FuelPerItem) || r.FuelPerItem < 0f) return "rate, enthalpy or fuel is not usable";
            foreach (var table in new[] { r.With, r.GasMax, r.GasMin, r.GasIn, r.GasOut, r.SolidOut, r.Flux })
                foreach (var kv in table)
                    if (string.IsNullOrEmpty(kv.Key) || float.IsNaN(kv.Value) || float.IsInfinity(kv.Value) || kv.Value < 0f) return $"an amount for '{kv.Key}' is not usable";
            foreach (var kv in r.Catalyst) if (kv.Value == null) return $"catalyst '{kv.Key}' is empty";
            return null;
        }

        public static void LoadFrom(IEnumerable<string> modRoots)
        {
            Groups.Clear(); GasRecipesByGroup.Clear(); ReagentsByGroup.Clear(); CatalystsByGroup.Clear();
            Reagents.Clear();
            foreach (var root in modRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(root, "Regolith", "Recipes", "kiln.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var list = JsonConvert.DeserializeObject<List<KilnRecipe>>(File.ReadAllText(path));
                    foreach (var r in list ?? new List<KilnRecipe>())
                    {
                        var problem = r == null ? "an empty entry" : Problem(r);
                        if (problem != null) { Plugin.Log.LogWarning($"[Regolith] {path}: a recipe ({r?.Id ?? r?.Input ?? "unnamed"}) is skipped: {problem}."); continue; }
                        if (string.IsNullOrEmpty(r.Group)) r.Group = KilnGroup;
                        if (r.GasOnly)
                        {
                            // "group" may name several machine families, comma separated: the thermal Claus step runs in a kiln or in a converter
                            foreach (var g in r.Group.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
                            {
                                if (!GasRecipesByGroup.TryGetValue(g, out var gl)) GasRecipesByGroup[g] = gl = new List<KilnRecipe>();
                                gl.RemoveAll(x => x.Id != null && x.Id == r.Id);
                                gl.Add(r);
                                if (r.Catalyst.Count > 0)
                                {
                                    if (!ReagentsByGroup.TryGetValue(g, out var catalystReagents)) ReagentsByGroup[g] = catalystReagents = new HashSet<int>();
                                    if (!CatalystsByGroup.TryGetValue(g, out var catalysts)) CatalystsByGroup[g] = catalysts = new HashSet<int>();
                                    foreach (var c in r.Catalyst) { int ch = Animator.StringToHash(c.Key); r.CatalystHashes[ch] = c.Value; Reagents.Add(ch); catalystReagents.Add(ch); catalysts.Add(ch); }
                                }
                            }
                            continue;
                        }
                        if (string.IsNullOrEmpty(r.Input)) { Plugin.Log.LogWarning($"[Regolith] {path}: a recipe has no input item; skipped."); continue; }
                        r.InputHash = Animator.StringToHash(r.Input);
                        if (!ReagentsByGroup.TryGetValue(r.Group, out var groupReagents)) ReagentsByGroup[r.Group] = groupReagents = new HashSet<int>();
                        foreach (var w in r.With) { int wh = Animator.StringToHash(w.Key); r.WithHashes[wh] = w.Value; Reagents.Add(wh); groupReagents.Add(wh); }
                        foreach (var w in r.Flux) { int fh = Animator.StringToHash(w.Key); r.FluxHashes[fh] = w.Value; Reagents.Add(fh); groupReagents.Add(fh); }
                        var groupMap = GroupOf(r.Group);
                        if (!groupMap.TryGetValue(r.InputHash, out var forInput)) groupMap[r.InputHash] = forInput = new List<KilnRecipe>();
                        forInput.RemoveAll(x => x.Id != null && x.Id == r.Id); // a later mod's recipe with the same id replaces it
                        forInput.Add(r);
                        forInput.Sort((a, b) => b.MinKelvin.CompareTo(a.MinKelvin));
                    }
                    Plugin.Log.LogInfo($"[Regolith] Kiln recipes read from {path}.");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[Regolith] Kiln recipes {path} unreadable: {e.Message}");
                }
            }
            var all = Groups.Values.SelectMany(g => g.Values).SelectMany(l => l).Concat(GasRecipesByGroup.Values.SelectMany(l => l)).ToList();
            Plugin.Log.LogInfo($"[Regolith] {all.Count} kiln recipes: {string.Join(", ", all.Select(r => r.Id ?? r.Input))}.");
        }
    }
}
