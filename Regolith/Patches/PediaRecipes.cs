using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.UI;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;
using Newtonsoft.Json;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// "How to get it", "What you can do with it" and "Route from the ground" on item, gas and liquid pages, so the Stationpedia answers both what a thing is for and how to get it. The processes and the per-world routes are worked out by Tools/make_recipes.py from the mod's
    /// own recipe tables into Regolith/Recipes/pedia.json; this only words them. Added while a page is shown and taken off again, so the world you are
    /// in decides the route and nothing else sees the longer text (an item's tooltip keeps its short description).
    /// </summary>
    internal static class PediaRecipes
    {
        private const int MostGets = 15, MostUses = 20;

        private class Process
        {
            [JsonProperty("m")] public string Machine;
            [JsonProperty("i")] public List<string> In = new List<string>();
            [JsonProperty("o")] public List<string> Out = new List<string>();
            [JsonProperty("c")] public List<string> Catalyst;
            [JsonProperty("x")] public List<string> Extra;       // a flux: not needed, the recipe runs slower without it
            [JsonProperty("fr")] public float? ExtraSpeed;       // per cent of full speed without it
            [JsonProperty("w")] public List<string> Worlds;      // null: every world
            [JsonProperty("t0")] public float? MinKelvin;
            [JsonProperty("t1")] public float? MaxKelvin;
            [JsonProperty("p0")] public float? MinKPa;
            [JsonProperty("p1")] public float? MaxKPa;
        }

        private class WorldRoutes
        {
            [JsonProperty("raws")] public HashSet<string> Raws = new HashSet<string>();
            [JsonProperty("routes")] public Dictionary<string, int[]> Routes = new Dictionary<string, int[]>();
            [JsonProperty("none")] public HashSet<string> None = new HashSet<string>();
        }

        private class Book
        {
            [JsonProperty("processes")] public List<Process> Processes = new List<Process>();
            [JsonProperty("worlds")] public Dictionary<string, WorldRoutes> Worlds = new Dictionary<string, WorldRoutes>();
            [JsonProperty("ends")] public List<string> Ends = new List<string>();   // what people set out to make
        }

        private static Book _book;
        private static bool _tried, _warned;
        private static readonly Dictionary<string, (string Key, string Page)> FluidPages = new Dictionary<string, (string, string)>();
        private static readonly Dictionary<string, string> Ids = new Dictionary<string, string>();   // page key -> the substance it shows

        /// <summary>One id for a substance whatever its state, as Tools/make_recipes.py names them.</summary>
        private static string Canon(string key)
        {
            if (key == "Steam" || key == "Water") return "Water";
            if (key == "LiquidHydrazine") return "Hydrazine";
            if (key.StartsWith("Liquid", StringComparison.Ordinal)) key = key.Substring(6);
            int colon = key.IndexOf(':');
            if (colon < 0) return key;
            string pack = key.Substring(0, colon), name = key.Substring(colon + 1);
            if (name.StartsWith("liquid_", StringComparison.Ordinal)) name = name.Substring(7);
            if (name == "sulphur_vapour") name = "sulphur";
            return pack + ":" + name;
        }

        /// <summary>Called for every page as the game registers it (GasPediaHash): remembers which page shows which gas or liquid.</summary>
        public static void Noticed(StationpediaPage page, string gasCorePrefix)
        {
            string key = null;
            if (page.Key.StartsWith(gasCorePrefix, StringComparison.Ordinal))
            {
                if (uint.TryParse(page.Key.Substring(gasCorePrefix.Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint stable))
                    key = GasCoreGas.KeyForStableHash(stable);
            }
            else if (page.Key.StartsWith("Gas", StringComparison.Ordinal) && page.GasType != Chemistry.GasType.Undefined) key = page.GasType.ToString();
            if (key == null) return;
            string id = Canon(key);
            Ids[page.Key] = id;
            // links go to the gas's page where there is one, else the liquid's
            bool liquid = key.Contains(":liquid_") || key.StartsWith("Liquid", StringComparison.Ordinal);
            if (!liquid || !FluidPages.ContainsKey(id)) FluidPages[id] = (key, page.Key);
        }

        private static Book Load()
        {
            if (_tried) return _book;
            _tried = true;
            try
            {
                var path = Path.Combine(ProfileStore.OwnRoot ?? "", "Regolith", "Recipes", "pedia.json");
                _book = JsonConvert.DeserializeObject<Book>(File.ReadAllText(path));
                Plugin.Log.LogInfo($"[Regolith] Stationpedia recipes: {_book.Processes.Count} processes, routes for {_book.Worlds.Count} worlds.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Stationpedia recipes not read: " + e.Message); }
            return _book;
        }

        private static string Name(string id)
        {
            if (id.StartsWith("Item", StringComparison.Ordinal) || id.StartsWith("Structure", StringComparison.Ordinal)) return "{THING:" + id + "}";
            if (id == "kiln") return "{LINK:ThingStructureRegolithElectricKiln;" + Loc.T("RegolithRecipesKiln", "Kiln") + "}";
            if (id == "melt") return Loc.T("RegolithRecipesWarmed", "Warmed");
            if (id == "mix") return Loc.T("RegolithRecipesMixed", "Mixed in a pipe, tank or room");
            if (id == "wet") return Loc.T("RegolithRecipesWetted", "Touching water");
            if (id.IndexOf(':') < 0) return "{GAS:" + (id == "Hydrazine" ? "LiquidHydrazine" : id) + "}";
            if (FluidPages.TryGetValue(id, out var page)) return "{LINK:" + page.Page + ";" + GasCoreGas.DisplayName(page.Key) + "}";
            return GasCoreGas.DisplayName(id);
        }

        private static string Names(IEnumerable<string> ids, string between) => string.Join(between, ids.Select(Name));

        private static string Line(Process p)
        {
            var when = new List<string>();
            if (p.MinKelvin.HasValue && p.MaxKelvin.HasValue && p.MinKelvin.Value != p.MaxKelvin.Value) when.Add(Loc.T("RegolithRecipesKelvinRange", "{0:0}-{1:0} K", p.MinKelvin.Value, p.MaxKelvin.Value));
            else if (p.MaxKelvin.HasValue) when.Add(Loc.T("RegolithRecipesKelvinBelow", "below {0:0} K", p.MaxKelvin.Value));
            else if (p.MinKelvin.HasValue) when.Add(Loc.T("RegolithRecipesKelvinFrom", "{0:0} K or more", p.MinKelvin.Value));
            if (p.MinKPa.HasValue) when.Add(Loc.T("RegolithRecipesKPaRange", "{0:0}-{1:0} kPa", p.MinKPa.Value, p.MaxKPa ?? 0f));
            else if (p.MaxKPa.HasValue) when.Add(Loc.T("RegolithRecipesKPaUnder", "under {0:0} kPa", p.MaxKPa.Value));
            if (p.Catalyst != null && p.Catalyst.Count > 0) when.Add(Loc.T("RegolithRecipesCatalyst", "catalyst {0}", Names(p.Catalyst, ", ")));
            if (p.Extra != null && p.Extra.Count > 0) when.Add(Loc.T("RegolithRecipesNoFlux", "without {0}: {1:0} % speed", Names(p.Extra, ", "), p.ExtraSpeed ?? 0f));
            string conditions = when.Count > 0 ? " (" + string.Join("; ", when) + ")" : "";
            return Name(p.Machine) + conditions + ": " + Names(p.In, " + ") + " -> " + Names(p.Out, " + ");
        }

        /// <summary>
        /// Heat storage (uses that need no new mechanic): the two salts that melt in a room's air with real latent heat (Patches/CalciumNitratePatches.cs, SaltMelt) and their melts.
        /// The figures are that class's: per 100 g item, 0.4565 mol at 40.5 kJ a mole (calcium chloride hexahydrate, 302.2 K) and 0.4235 mol at 36.6 kJ a mole (calcium nitrate tetrahydrate, 315.9 K).
        /// </summary>
        private static string HeatStore(string id)
        {
            switch (id)
            {
                case ContentRegistry.CalciumChlorideName:
                    return Loc.T("RegolithRecipesHeatCaCl2", "Heat store: left in a room's air above 29 C it melts, taking 18.5 kJ an item from the air, and gives that back when it sets again (not in packs, lockers or machine slots)");
                case ContentRegistry.CalciumNitrateName:
                    return Loc.T("RegolithRecipesHeatCaNO3", "Heat store: left in a room's air above 42.7 C it melts, taking 15.5 kJ an item from the air, and gives that back when it sets again (not in packs, lockers or machine slots)");
                case "regolith:liquid_calcium_chloride_hydrate":
                    return Loc.T("RegolithRecipesHeatCaCl2Melt", "Heat store: it sets again below 29 C, giving back 18.5 kJ for each item it makes");
                case "regolith:liquid_calcium_nitrate":
                    return Loc.T("RegolithRecipesHeatCaNO3Melt", "Heat store: it sets again below 42.7 C, giving back 15.5 kJ for each item it makes");
            }
            return null;
        }

        /// <summary>The sections for one substance, or null when the mod has nothing to say about it.</summary>
        private static string Text(string id)
        {
            var book = Load();
            if (book == null) return null;
            string world = ProfileStore.Current?.World;
            book.Worlds.TryGetValue(world ?? "", out var here);
            bool Here(Process p) => here == null || p.Worlds == null || p.Worlds.Contains(world);
            var gets = here != null && here.Raws.Contains(id) ? new List<string>() : book.Processes.Where(p => Here(p) && p.Out.Contains(id)).Select(Line).Distinct().ToList();
            var uses = book.Processes.Where(p => Here(p) && (p.In.Contains(id) || p.Catalyst != null && p.Catalyst.Contains(id) || p.Extra != null && p.Extra.Contains(id))).Select(Line).Distinct().ToList();
            var heat = HeatStore(id);
            if (heat != null) uses.Insert(0, heat);
            var text = new StringBuilder();
            Section(text, Loc.T("RegolithRecipesGet", "How to get it"), gets, MostGets);
            Section(text, Loc.T("RegolithRecipesUse", "What you can do with it"), uses, MostUses);
            if (here != null && here.Routes.TryGetValue(id, out var route))
            {
                var steps = route.Select(i => book.Processes[i]).ToList();
                var start = steps.SelectMany(p => p.In.Concat(p.Catalyst ?? new List<string>())).Where(here.Raws.Contains).Distinct().ToList();
                text.Append("\n\n{HEADER:").Append(Loc.T("RegolithRecipesRoute", "Suggested route from this world's ground")).Append("}\n");
                text.Append(Loc.T("RegolithRecipesStart", "Start with: {0}.", Names(start, ", ")));
                for (int i = 0; i < steps.Count; i++) text.Append('\n').Append(i + 1).Append(". ").Append(Line(steps[i]));
            }
            else if (here != null && here.None.Contains(id) && !here.Raws.Contains(id))
                text.Append("\n\n").Append(Loc.T("RegolithRecipesNoRoute", "There is no way to make this from this world's ground."));
            return text.Length == 0 ? null : text.ToString();
        }

        /// <summary>Added to the "minerals by world" guide: what each thing this world's ground gives is for. As make_recipes.py's minerals().</summary>
        private static string Minerals()
        {
            var book = Load();
            string world = ProfileStore.Current?.World;
            if (book == null || !book.Worlds.TryGetValue(world ?? "", out var here)) return null;
            var live = book.Processes.Where(p => p.Worlds == null || p.Worlds.Contains(world)).ToList();
            var dug = live.Where(p => p.In.All(i => i == "ItemRegolithStone" || i == "ItemDirtCanister")).SelectMany(p => p.Out).Distinct().ToList();
            bool Uses(Process p, string id) => p.In.Contains(id) || p.Catalyst != null && p.Catalyst.Contains(id) || p.Extra != null && p.Extra.Contains(id);
            var text = new StringBuilder();
            text.Append("\n\n{HEADER:").Append(Loc.T("RegolithRecipesMinerals", "What this world's minerals are for")).Append('}');
            foreach (var m in dug)
            {
                var leads = book.Ends.Where(end => end != m && !here.None.Contains(end)
                    && (here.Routes.TryGetValue(end, out var route) ? route.Select(i => book.Processes[i]) : live.Where(p => p.Out.Contains(end))).Any(p => Uses(p, m))).Take(8).ToList();
                var turns = live.Where(p => Uses(p, m)).SelectMany(p => p.Out).Where(o => o != m).Distinct().Take(5).ToList();
                text.Append("\n- ");
                if (leads.Count > 0) text.Append(Loc.T("RegolithRecipesLeads", "{0}: on the way to {1}", Name(m), Names(leads, ", ")));
                else if (turns.Count > 0) text.Append(Loc.T("RegolithRecipesTurns", "{0}: turns into {1}", Name(m), Names(turns, ", ")));
                else text.Append(Loc.T("RegolithRecipesNoUse", "{0}: no use for it yet", Name(m)));
            }
            return text.ToString();
        }

        private static void Section(StringBuilder text, string title, List<string> lines, int most)
        {
            if (lines.Count == 0) return;
            text.Append("\n\n{HEADER:").Append(title).Append('}');
            foreach (var line in lines.Take(most)) text.Append("\n- ").Append(line);
            if (lines.Count > most) text.Append('\n').Append(Loc.T("RegolithRecipesMore", "and {0} more ways", lines.Count - most));
        }

        [HarmonyPatch(typeof(UniversalPage), nameof(UniversalPage.ChangeDisplay))]
        private static class Shown
        {
            [HarmonyPrefix]
            private static void Prefix(StationpediaPage page, out string __state)
            {
                __state = null;
                try
                {
                    if (page == null || string.IsNullOrEmpty(page.Key)) return;
                    if (!Ids.TryGetValue(page.Key, out var id)) id = page.PrefabName;
                    if (string.IsNullOrEmpty(id) && page.Key != "RegolithMineralsPage") return;
                    var more = page.Key == "RegolithMineralsPage" ? Minerals() : Text(id);
                    if (more == null) return;
                    __state = page.Description ?? "";
                    page.Description = __state + Localization.ParseHelpText(more);
                }
                catch (Exception e)
                {
                    if (!_warned) { _warned = true; Plugin.Log.LogWarning($"[Regolith] Stationpedia recipes for {page?.Key}: {e}"); }
                }
            }

            [HarmonyFinalizer]
            private static void Finalizer(StationpediaPage page, string __state)
            {
                if (__state != null && page != null) page.Description = __state;
            }
        }
    }
}
