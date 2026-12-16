using System.Collections.Generic;
using System.Linq;
using Murk.Regolith.Profiles;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Splits the crusher's mineral fraction by the world's rock composition. Bulk species (silicate, iron oxide) are the
    /// gravel and sand themselves; the minor species are what the mineral fraction is made of. Only species that have an
    /// item are returned; the rest of the fraction becomes tailings.
    /// </summary>
    internal static class Minerals
    {
        /// <summary>Bulk species have no mineral item. The ices (water, carbon dioxide, methane, sulphur dioxide) are taken out first as ice items (IceSpecies.cs), so they are not part of the mineral fraction either.</summary>
        private static readonly HashSet<string> Bulk = new HashSet<string> { "silicate", "ironOxide", "waterIce", "carbonDioxideIce", "methaneIce", "sulphurDioxideIce", "nitrogenIce", "oxygenIce", "hydrogenPeroxideIce", "sulphuricAcidIce", Silica };

        /// <summary>
        /// Free silica (quartz) in the ground: the same stuff as Sand and Silicon Ore, so it is not part of the mineral fraction but taken off first, straight from the
        /// soil or rock it is in. Soil gives nearly all Sand with a little Silicon Ore; rock gives mostly Silicon Ore, the rest already ground to Sand.
        /// </summary>
        public const string Silica = "silica";
        public const float SilicaOreFromSoil = 0.05f, SilicaOreFromRock = 0.85f;

        /// <summary>Species name in a profile mapped to the item it makes.</summary>
        public static readonly Dictionary<string, string> Items = new Dictionary<string, string>
        {
            { "calcite", Murk.Regolith.Content.ContentRegistry.LimestoneName },
            { "gypsum", Murk.Regolith.Content.ContentRegistry.GypsumName },
            { "anhydrite", Murk.Regolith.Content.ContentRegistry.AnhydriteName },
            { "epsomite", Murk.Regolith.Content.ContentRegistry.EpsomiteName },
            { "halite", Murk.Regolith.Content.ContentRegistry.HaliteName },
            { "pyrite", Murk.Regolith.Content.ContentRegistry.PyriteName },
            { "troilite", Murk.Regolith.Content.ContentRegistry.TroiliteName },
            { "clay", Murk.Regolith.Content.ContentRegistry.ClayName },
            { "perchlorate", Murk.Regolith.Content.ContentRegistry.PerchlorateName },
            { "anorthite", Murk.Regolith.Content.ContentRegistry.AnorthiteName },
            { "ilmenite", Murk.Regolith.Content.ContentRegistry.IlmeniteName },
            { "fluorite", Murk.Regolith.Content.ContentRegistry.FluoriteName },
            { "alunite", Murk.Regolith.Content.ContentRegistry.AluniteName },
            { "chalcopyrite", Murk.Regolith.Content.ContentRegistry.ChalcopyriteName },
            { "bornite", Murk.Regolith.Content.ContentRegistry.BorniteName },
            { "malachite", Murk.Regolith.Content.ContentRegistry.MalachiteName },
            { "galena", Murk.Regolith.Content.ContentRegistry.GalenaName },
            { "pentlandite", Murk.Regolith.Content.ContentRegistry.PentlanditeName },
            { "nitrates", Murk.Regolith.Content.ContentRegistry.NiterName },
            { "ammoniumSulphate", Murk.Regolith.Content.ContentRegistry.AmmoniumSulphateName },
            { "ammoniumChloride", Murk.Regolith.Content.ContentRegistry.AmmoniumChlorideName },
            { "apatite", Murk.Regolith.Content.ContentRegistry.ApatiteName },
            { "kieserite", Murk.Regolith.Content.ContentRegistry.KieseriteName },
            { "jarosite", Murk.Regolith.Content.ContentRegistry.JarositeName },
            { "magnetite", Murk.Regolith.Content.ContentRegistry.MagnetiteName },
            { "sphalerite", Murk.Regolith.Content.ContentRegistry.SphaleriteName },   // the trace ore of zinc
            { "vanadiumMagnetite", Murk.Regolith.Content.ContentRegistry.VanadiferousMagnetiteName },   // the trace ore of vanadium
            { "olivine", Murk.Regolith.Content.ContentRegistry.OlivineName },
            { "augite", Murk.Regolith.Content.ContentRegistry.AugiteName },
            { "lithiumCarbonate", Murk.Regolith.Content.ContentRegistry.LithiumCarbonateName },
            { "spodumene", Murk.Regolith.Content.ContentRegistry.SpodumeneName },
            { "orthopyroxene", Murk.Regolith.Content.ContentRegistry.OrthopyroxeneName },
            { "serpentine", Murk.Regolith.Content.ContentRegistry.SerpentineName },
            { "magnesite", Murk.Regolith.Content.ContentRegistry.MagnesiteName },
            { "dolomite", Murk.Regolith.Content.ContentRegistry.DolomiteName },
            { "sylvite", Murk.Regolith.Content.ContentRegistry.SylviteName },
            { "pyrrhotite", Murk.Regolith.Content.ContentRegistry.PyrrhotiteName },
            { "greigite", Murk.Regolith.Content.ContentRegistry.GreigiteName },
            { "marcasite", Murk.Regolith.Content.ContentRegistry.MarcasiteName },
            { "siderite", Murk.Regolith.Content.ContentRegistry.SideriteName },
            { "albite", Murk.Regolith.Content.ContentRegistry.AlbiteName },
            { "orthoclase", Murk.Regolith.Content.ContentRegistry.OrthoclaseName },
            { "borax", Murk.Regolith.Content.ContentRegistry.BoraxName },
            { "niningerite", Murk.Regolith.Content.ContentRegistry.NiningeriteName },
            { "bassanite", Murk.Regolith.Content.ContentRegistry.BassaniteName },
            { "lautarite", Murk.Regolith.Content.ContentRegistry.LautariteName },
            { "sodiumBromide", Murk.Regolith.Content.ContentRegistry.SodiumBromideName },
            { "oldhamite", Murk.Regolith.Content.ContentRegistry.CalciumSulphideName },
            { "nativeSulphur", Murk.Regolith.Content.ContentRegistry.NativeSulphurName },
            { "methaneClathrate", Murk.Regolith.Content.ContentRegistry.MethaneClathrateName },
            { "ammoniaHydrate", Murk.Regolith.Content.ContentRegistry.AmmoniaHydrateName },
            { "carbon", "ItemCoalOre" },    // Mimas and the Mars coal region: carbonaceous rock, the vanilla coal ore
            // Trace ores of the vanilla metals, screened out of soil and crushed out of rock in tiny amounts (per world profile).
            { "copperOre", "ItemCopperOre" },
            { "leadOre", "ItemLeadOre" },
            { "nickelOre", "ItemNickelOre" },
            { "silverOre", "ItemSilverOre" },
            { "goldOre", "ItemGoldOre" },
            { "cobaltOre", "ItemCobaltOre" },
            // Europa's other salts.
            { "sodiumSulphate", Murk.Regolith.Content.ContentRegistry.SodiumSulphateName },
            { "mirabilite", Murk.Regolith.Content.ContentRegistry.GlaubersSaltName },
            { "bischofite", Murk.Regolith.Content.ContentRegistry.BischofiteName },
            // Iron-nickel metal: the game's Dirty Ore, split in the Centrifuge.
            { "ironNickel", DirtyOre },
        };

        public const string DirtyOre = "ItemDirtyOre";

        // The metal is 94 % iron, 6 % nickel by mass. A unit of ore stands for the metal in 100 g of its oxide (69.9 g of iron, 78.6 g of nickel), so 100 g of the metal is
        // 94/69.9 + 6/78.6 = 1.420 units of Dirty Ore, holding iron and nickel units as 94.6 : 5.4. No metal is made or lost.
        private const float DirtyOrePerItemOfMetal = 1.4203f;
        private const double DirtyIron = 0.9462, DirtyNickel = 0.0538;

        /// <summary>Items handed out for each 100 g item of the ground's share of that mineral.</summary>
        public static float ItemsPer(string item) => item == DirtyOre ? DirtyOrePerItemOfMetal : 1f;

        /// <summary>A Dirty Ore stack the mod makes carries its own mix, as the deep miner's does.</summary>
        public static void Fill(Assets.Scripts.Objects.Items.Ore ore)
        {
            if (ore == null || ore.PrefabName != DirtyOre) return;
            var mix = new global::Reagents.ReagentMixture();
            mix.Iron = new global::Reagents.Iron(DirtyIron);
            mix.Nickel = new global::Reagents.Nickel(DirtyNickel);
            ore.CreatedReagentMixture = mix;
        }

        /// <summary>Share (0..1) of the world's default soil that is the given species (soil is screened whole, so this is the soil fraction itself).</summary>
        public static float SoilShare(string species) => SoilShare(species, ProfileStore.Current?.Default);

        /// <summary>The same for the soil of a given region's layer.</summary>
        public static float SoilShare(string species, Layer layer)
        {
            var soil = layer?.Soil;
            if (soil == null) return 0f;
            soil.TryGetValue(species, out var share);
            return share;
        }

        /// <summary>Share (0..1) of the mineral fraction that is the given species (for species with no item of their own, such as native sulphur).</summary>
        public static float ShareOfSpecies(string species, Layer layer)
        {
            var rock = layer?.Rock;
            if (rock == null || !rock.TryGetValue(species, out var mine)) return 0f;
            float minors = rock.Where(kv => !Bulk.Contains(kv.Key)).Sum(kv => kv.Value);
            return minors > 0f ? mine / minors : 0f;
        }

        /// <summary>Share (0..1) of the mineral fraction that becomes the given item, for the current world's default rock.</summary>
        public static float ShareOf(string itemName) => ShareOf(itemName, ProfileStore.Current?.Default);

        /// <summary>The same for the rock of a given region's layer.</summary>
        public static float ShareOf(string itemName, Layer layer)
        {
            var rock = layer?.Rock;
            if (rock == null) return 0f;
            float minors = rock.Where(kv => !Bulk.Contains(kv.Key)).Sum(kv => kv.Value);
            if (minors <= 0f) return 0f;
            float mine = rock.Where(kv => Items.TryGetValue(kv.Key, out var item) && item == itemName).Sum(kv => kv.Value);
            return mine / minors;
        }
    }
}
