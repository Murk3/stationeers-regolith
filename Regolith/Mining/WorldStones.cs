using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Stone from a named world, sold by the Aggregates trader. It is Stone in every respect except its origin, which is fixed by the item:
    /// the Rock Crusher sorts it with that world's ordinary (default) rock, whichever world the game is on.
    /// Eight are Regolith's own; a world mod adds one with a "stone" block in its profile (WORLD-MODDING.txt).
    /// </summary>
    internal static class WorldStones
    {
        /// <summary>Item name and the id of the world profile whose default rock it is.</summary>
        public static readonly (string Item, string World)[] All =
        {
            ("ItemRegolithStoneMars", "Mars2"),
            ("ItemRegolithStoneLunar", "Lunar"),
            ("ItemRegolithStoneVenus", "Venus"),
            ("ItemRegolithStoneVulcan", "Vulcan"),
            ("ItemRegolithStoneEuropa", "Europa"),
            ("ItemRegolithStoneMimas", "Mimas"),
            ("ItemRegolithStoneTitan", "Titan"),
            ("ItemRegolithStoneAntarctica", "Antarctica"),
        };

        private const string TagPrefix = "bought:";
        private static readonly Dictionary<int, string> Tags = All.ToDictionary(s => Animator.StringToHash(s.Item), s => TagPrefix + s.World);

        public static bool Is(int prefabHash) => Tags.ContainsKey(prefabHash);

        /// <summary>Plain Stone or any world's Stone.</summary>
        public static bool IsStone(int prefabHash) => prefabHash != 0 && (prefabHash == ContentRegistry.StoneHash || Is(prefabHash));

        public static bool TryTag(int prefabHash, out string tag) => Tags.TryGetValue(prefabHash, out tag);

        public static bool TryWorldOfTag(string tag, out string world)
        {
            world = tag != null && tag.StartsWith(TagPrefix, StringComparison.Ordinal) ? tag.Substring(TagPrefix.Length) : null;
            return world != null;
        }

        // ---- stones that world mods add through their profiles ----

        public sealed class Modded
        {
            public string Item;
            public WorldProfile Profile;
        }

        private static List<Modded> _modded;

        /// <summary>The stones the loaded profiles ask for, in a fixed order (both sides of a multiplayer game must list them alike).</summary>
        public static List<Modded> FromProfiles()
        {
            if (_modded != null) return _modded;
            _modded = new List<Modded>();
            foreach (var p in ProfileStore.All().OrderBy(p => p.World, StringComparer.OrdinalIgnoreCase))
            {
                if (p.Stone == null) continue;
                if (string.IsNullOrWhiteSpace(p.Stone.Name)) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': \"stone\" needs a \"name\"; no stone item made."); continue; }
                if (All.Any(s => string.Equals(s.World, p.World, StringComparison.OrdinalIgnoreCase))) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': Regolith already has a stone for this world; the \"stone\" block is ignored."); continue; }
                // the item's name in saves comes from the world id, so renaming the stone later loses nobody their stacks
                string id = new string(p.World.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
                string item = "ItemRegolithStone_" + id;
                if (_modded.Any(x => x.Item == item)) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': its stone would have the same item name as another world's; no stone item made."); continue; }
                _modded.Add(new Modded { Item = item, Profile = p });
                Tags[Animator.StringToHash(item)] = TagPrefix + p.World;
            }
            return _modded;
        }

        /// <summary>A file named in a profile, or null. It must be inside the mod that ships the profile.</summary>
        public static string FileOf(WorldProfile p, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(p.Folder)) return null;
            try
            {
                string root = Path.GetFullPath(Path.Combine(p.Folder, "..", "..")) + Path.DirectorySeparatorChar;
                string path = Path.GetFullPath(Path.Combine(p.Folder, name));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': '{name}' is outside the mod's folder; not used."); return null; }
                if (!File.Exists(path)) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': no file '{name}'; the tinted Stone picture is used."); return null; }
                return path;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Profile '{p.World}': '{name}' not used: {e.Message}"); return null; }
        }

        /// <summary>Gives the added stones their names and descriptions. They have no entry in any language file, so they go in the game's fallback table.</summary>
        public static void RegisterNames()
        {
            if (_modded == null || _modded.Count == 0) return;
            try
            {
                var table = AccessTools.Field(typeof(Assets.Scripts.Localization), "FallbackThingsLocalized")?.GetValue(null) as IDictionary;
                if (table == null) { Plugin.Log.LogWarning("[Regolith] The game's item name table was not found; stones added by world mods will show without names."); return; }
                foreach (var s in _modded)
                    table[Animator.StringToHash(s.Item)] = new Assets.Scripts.Localization.LocalizationThingDat
                    {
                        PrefabName = s.Profile.Stone.Name,
                        Description = string.IsNullOrWhiteSpace(s.Profile.Stone.Description)
                            ? "Ordinary rock from another world, sold by traders, 200 g to the unit. The Rock Crusher sorts it as that rock on any world."
                            : s.Profile.Stone.Description,
                    };
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Names for stones added by world mods not set: " + e.Message); }
        }

        // What the game's traders pay for the vanilla ores a crusher can turn out, and what its ships pay for water per mole.
        private static readonly Dictionary<string, float> VanillaPays = new Dictionary<string, float>
        {
            { "ItemSiliconOre", 1.4f }, { "ItemCoalOre", 1.2f }, { "ItemCopperOre", 1.2f }, { "ItemLeadOre", 2.5f }, { "ItemNickelOre", 1.3f },
            { "ItemSilverOre", 1.5f }, { "ItemGoldOre", 1.8f }, { "ItemCobaltOre", 3f }, { "ItemDirtyOre", 0.8f },
        };
        private const float WaterPaysPerMole = 0.3f, CrushingMargin = 0.15f;

        /// <summary>What a trader should charge for one of these Stones, so that crushing it and selling what comes out earns the simple-step margin.</summary>
        public static float WorkedOutPrice(Layer layer, Func<string, float?> pays)
        {
            var rock = layer?.Rock;
            if (rock == null) return 0.2f;
            float Buy(string item) => pays(item) ?? (VanillaPays.TryGetValue(item, out var v) ? v : 0f);
            float units = Yields.StoneItems;
            rock.TryGetValue(Minerals.Silica, out float silica);
            float rest = Mathf.Max(0f, 1f - IceSpecies.Fraction(rock) - silica);
            float value = units * silica * Minerals.SilicaOreFromRock * Buy("ItemSiliconOre")
                        + units * (silica * (1f - Minerals.SilicaOreFromRock) + Yields.CoarseSand * rest) * Buy(ContentRegistry.SandName)
                        + units * Yields.CoarseGravel * rest * Buy(ContentRegistry.GravelName);
            float minerals = units * Yields.CoarseMinerals * rest, used = 0f;
            foreach (var item in Minerals.Items.Values.Distinct())
            {
                float n = minerals * Minerals.ShareOf(item, layer);
                used += n;
                value += n * Minerals.ItemsPer(item) * Buy(item);
            }
            value += Mathf.Max(0f, minerals - used) * Buy(ContentRegistry.TailingsName);
            if (rock.TryGetValue("waterIce", out float water)) value += units * IceSpecies.GramsPerItem * water / 18.015f * WaterPaysPerMole;
            return Mathf.Max(0.05f, Mathf.Floor(value / (1f + CrushingMargin) * 100f) / 100f);
        }
    }
}
