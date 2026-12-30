using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using TerrainSystem;
using UnityEngine;

namespace Murk.Regolith.Profiles
{
    /// <summary>Loads world profiles and answers "what region tag is this position?".</summary>
    internal static class ProfileStore
    {
        public const string DefaultRegion = "default";

        private static readonly Dictionary<string, WorldProfile> Profiles =
            new Dictionary<string, WorldProfile>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Used for any world with no profile file, so modded maps work before they ship one.</summary>
        public static readonly WorldProfile Generic = new WorldProfile
        {
            World = "generic",
            Status = "draft",
            Default = new Layer
            {
                Soil = new Dictionary<string, float> { { "silicate", 0.80f }, { "ironOxide", 0.15f }, { "pyrite", 0.01f }, { "gypsum", 0.02f }, { "calcite", 0.02f } },
                Rock = new Dictionary<string, float> { { "silicate", 0.80f }, { "ironOxide", 0.15f }, { "pyrite", 0.01f }, { "gypsum", 0.02f }, { "calcite", 0.02f } },
            }
        };

        private static string _loggedWorld;

        private static string _ownRoot;
        private static bool _loaded;

        public static void SetOwnRoot(string modRoot) => _ownRoot = modRoot;
        public static string OwnRoot => _ownRoot;

        /// <summary>Make sure the mod folders have been scanned (profiles and kiln recipes load together).</summary>
        public static void Touch() => EnsureLoaded();

        // A hash of each loaded profile file's text (the last one loaded for a world id wins, as with the profiles themselves).
        private static readonly Dictionary<string, string> FileHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static string _fingerprint;

        /// <summary>
        /// A short fingerprint of the world profiles in use. Both sides of a multiplayer game must have the same one, because a client draws the native
        /// veins from them. It uses the files' text, not the loaded profiles (which are adjusted after loading), and ignores line endings.
        /// </summary>
        public static string Fingerprint
        {
            get
            {
                EnsureLoaded();
                if (_fingerprint != null) return _fingerprint;
                var lines = FileHashes.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key.ToLowerInvariant() + "=" + kv.Value);
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines)));
                    _fingerprint = BitConverter.ToString(bytes, 0, 8).Replace("-", "").ToLowerInvariant();
                }
                return _fingerprint;
            }
        }

        private static string HashText(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>
        /// Load profiles from this mod and from every enabled mod's Regolith/Profiles folder, so a map maker can
        /// ship a profile with no code. Later mods override earlier ones for the same world id.
        /// </summary>
        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            var roots = new List<string>();
            if (_ownRoot != null) roots.Add(_ownRoot);
            try
            {
                foreach (var mod in WorkshopMenu.ModsConfig.GetEnabledMods())
                {
                    string root = mod.DirectoryPath;
                    if (!string.IsNullOrEmpty(root)) roots.Add(root);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not list enabled mods; only this mod's profiles are used: " + e.Message);
            }

            Murk.Regolith.Mining.PoppyChain.Detect(roots);   // read before the recipe files below
            foreach (var root in roots.Select(r => Path.GetFullPath(r)).Distinct(StringComparer.OrdinalIgnoreCase))
                LoadFolder(root);
            Plugin.Log.LogInfo($"[Regolith] {Profiles.Count} world profiles loaded from {roots.Count} mod folders.");
            // each step on its own: a bad file in another mod must not leave the later ones unloaded for the whole session
            Step("region chemistry", () => RegionChemistry.LoadFrom(roots));
            Step("baselines", () => RegionChemistry.SeedBaselines(Profiles.Values));
            Step("kiln recipes", () => Murk.Regolith.Mining.KilnRecipes.LoadFrom(roots));
            Step("precast recipes", () => Murk.Regolith.Mining.PrecastRecipes.LoadFrom(roots));
            Step("precipitates", () => Murk.Regolith.Mining.Precipitates.LoadFrom(roots));
            if (Murk.Regolith.Mining.PoppyChain.Active) Step("poppy leach", Murk.Regolith.Patches.LeachTank.AddPoppy);
        }

        private static void Step(string what, Action load)
        {
            try { load(); }
            catch (Exception e) { Plugin.Log.LogError($"[Regolith] Loading {what} failed: {e.Message}"); }
        }

        private static void LoadFolder(string modRoot)
        {
            var dir = Path.Combine(modRoot, "Regolith", "Profiles");
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    string text = File.ReadAllText(file);
                    var p = JsonConvert.DeserializeObject<WorldProfile>(text);
                    if (p == null || string.IsNullOrEmpty(p.World) || p.Default == null)
                        throw new InvalidDataException("needs at least a world id and a default layer");
                    if (p.Aliases == null) p.Aliases = new List<string>();   // an explicit null in the file replaces the defaults
                    if (p.TraceGases == null) p.TraceGases = new Dictionary<string, double>();
                    if (p.Environment == null) p.Environment = new Dictionary<string, string>();
                    if (p.Deflections == null) p.Deflections = new Dictionary<string, Dictionary<string, float>>();
                    if (p.Seeds == null) p.Seeds = new Dictionary<string, float>();
                    if (p.Regions == null) p.Regions = new Dictionary<string, Layer>();
                    Check(p, Path.GetFileName(file));
                    p.Folder = dir;
                    Profiles[p.World] = p;
                    FileHashes[p.World] = HashText(text);
                    foreach (var alias in p.Aliases) if (!string.IsNullOrEmpty(alias) && !Profiles.ContainsKey(alias)) Profiles[alias] = p;
                    Plugin.Log.LogInfo($"[Regolith] Profile '{p.World}' loaded ({p.Regions.Count} regions, status {p.Status ?? "unset"}).");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[Regolith] Profile {Path.GetFileName(file)} skipped: {e.Message}");
                }
            }
        }

        private static void Check(WorldProfile p, string file)
        {
            void Sum(string what, Dictionary<string, float> d)
            {
                if (d == null || d.Count == 0) { Plugin.Log.LogWarning($"[Regolith] {file}: {what} is empty."); return; }
                var s = d.Values.Sum();
                if (Math.Abs(s - 1f) > 0.02f)
                    Plugin.Log.LogWarning($"[Regolith] {file}: {what} fractions sum to {s:0.###} (treated as relative weights).");
            }
            if (p.StoneColor != null && p.StoneColor.Length != 3)
            {
                Plugin.Log.LogWarning($"[Regolith] {file}: stoneColor needs exactly 3 numbers [r,g,b]; ignored.");
                p.StoneColor = null;
            }
            Sum("default soil", p.Default.Soil);
            Sum("default rock", p.Default.Rock);
            foreach (var r in p.Regions)
            {
                if (r.Value?.Soil != null) Sum($"region {r.Key} soil", r.Value.Soil);
                if (r.Value?.Rock != null) Sum($"region {r.Key} rock", r.Value.Rock);
            }
        }

        /// <summary>Every profile in use, once each (not again for its aliases).</summary>
        public static List<WorldProfile> All()
        {
            EnsureLoaded();
            return Profiles.Values.Distinct().Where(p => Profiles.TryGetValue(p.World, out var won) && won == p).ToList();
        }

        /// <summary>A loaded profile by world id, or null.</summary>
        public static WorldProfile Get(string world)
        {
            EnsureLoaded();
            return Profiles.TryGetValue(world, out var p) ? p : null;
        }

        public static WorldProfile Current
        {
            get
            {
                EnsureLoaded();
                var id = WorldManager.CurrentWorldId;
                var p = Profiles.TryGetValue(id, out var found) ? found : Generic;
                if (_loggedWorld != id)
                {
                    _loggedWorld = id;
                    Plugin.Log.LogInfo($"[Regolith] World '{id}' uses profile '{p.World}'.");
                }
                return p;
            }
        }

        /// <summary>Region name from the profile's region set at this world position, else "default".</summary>
        public static string RegionAt(WorldProfile profile, Vector3 position)
        {
            if (string.IsNullOrEmpty(profile.RegionSet)) return DefaultRegion;
            try
            {
                var found = new List<(RegionSet set, Region region)>();
                if (!RegionManager.TryGetRegionsAtWorldPosition(position, found)) return DefaultRegion;
                foreach (var pair in found)
                    if (pair.set.Id == profile.RegionSet && RegionChemistry.Knows(profile, pair.region.Id))
                        return pair.region.Id;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Region lookup failed: " + e.Message);
            }
            return DefaultRegion;
        }

        /// <summary>The soil and rock of a tag made by <see cref="TagAt"/> ("World:region"). A tag from another world, or a region the profile does not know, is the current world's default.</summary>
        public static Layer LayerForTag(string tag)
        {
            var p = Current;
            if (string.IsNullOrEmpty(tag)) return p.Default;
            if (Murk.Regolith.Mining.WorldStones.TryWorldOfTag(tag, out var home)) return Get(home)?.Default ?? p.Default;
            int colon = tag.IndexOf(':');
            if (colon < 0) return p.Default;
            string world = tag.Substring(0, colon), region = tag.Substring(colon + 1);
            if (!string.Equals(world, p.World, StringComparison.OrdinalIgnoreCase)) return p.Default;
            return RegionChemistry.LayerFor(p, region);
        }

        /// <summary>Stacking tag: only Soil from the same world and region may share a canister.</summary>
        public static string TagAt(Vector3 position)
        {
            var p = Current;
            return p.World + ":" + RegionAt(p, position);
        }
    }
}
