using System.Collections.Generic;
using Newtonsoft.Json;

namespace Murk.Regolith.Profiles
{
    /// <summary>Soil and rock composition as mass fractions keyed by manifest name. Treated as relative weights.</summary>
    public class Layer
    {
        [JsonProperty("soil")] public Dictionary<string, float> Soil;
        [JsonProperty("rock")] public Dictionary<string, float> Rock;
        /// <summary>For a region: its ore mix by vanilla ore name (Iron, Copper, Hydrocarbon, ...), as weights. Omitted: worked out from the ore names in the region's id, an equal share each.</summary>
        [JsonProperty("mix")] public Dictionary<string, float> Mix;
    }

    /// <summary>A vein type a world carries: how many (the vanilla minables density, 0.6 for the default surface ores) and, optionally, only in these regions (by region id).</summary>
    public class VeinConfig
    {
        [JsonProperty("density")] public float Density;
        [JsonProperty("regions")] public List<string> Regions = new List<string>();
    }

    /// <summary>A world's own Stone item, sold by the Aggregates trader (Mining/WorldStones.cs). Only the name is required.</summary>
    public class StoneConfig
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("description")] public string Description;
        /// <summary>Picture files, relative to the profile's folder. Omitted: plain Stone's, tinted with the profile's stoneColor.</summary>
        [JsonProperty("texture")] public string Texture;
        [JsonProperty("icon")] public string Icon;
        /// <summary>What a trader charges for one. Omitted: worked out from what it crushes into.</summary>
        [JsonProperty("price")] public float? Price;
    }

    /// <summary>One file per world: Regolith/Profiles/WorldId.json.</summary>
    public class WorldProfile
    {
        [JsonProperty("world")] public string World;
        [JsonProperty("status")] public string Status;
        /// <summary>Other world ids that use this profile (a renamed world, or maps set on the same planet, such as the tutorials on Mars).</summary>
        [JsonProperty("aliases")] public List<string> Aliases = new List<string>();
        [JsonProperty("regionSet")] public string RegionSet;
        /// <summary>Mid-tone colour of Stone on this world as [r,g,b] in 0..1. Omitted: warm brown.</summary>
        [JsonProperty("stoneColor")] public float[] StoneColor;
        /// <summary>Trace gases of this world's outside air as PARTIAL PRESSURES in kPa, by GasCore key (the game's world files list only the main gases). The Trace Gas Capture unit draws from this.</summary>
        [JsonProperty("traceGases")] public Dictionary<string, double> TraceGases = new Dictionary<string, double>();
        /// <summary>Environment flags that gate which ore-to-mineral associations apply here (water, redox, hydrothermal, organics, climate, nitrogen, sulphur). See DESIGN-NOTES-REGION-CHEMISTRY.md. Omitted: no association is gated out.</summary>
        [JsonProperty("environment")] public Dictionary<string, string> Environment = new Dictionary<string, string>();
        /// <summary>Per-world replacements of the shared table: ore name, then mineral, then multiplier.</summary>
        [JsonProperty("deflections")] public Dictionary<string, Dictionary<string, float>> Deflections = new Dictionary<string, Dictionary<string, float>>();
        /// <summary>Tiny fractions given to a mineral the baseline lacks, where its gate passes (soil and rock alike).</summary>
        [JsonProperty("seeds")] public Dictionary<string, float> Seeds = new Dictionary<string, float>();
        /// <summary>Native sulphur veins in the terrain of this world (NativeSulphurVeins.cs). Omitted: none.</summary>
        [JsonProperty("nativeSulphurVeins")] public VeinConfig NativeSulphurVeins;
        /// <summary>Methane clathrate veins in the terrain of this world (NativeSulphurVeins.cs; used by Titan). Omitted: none.</summary>
        [JsonProperty("methaneClathrateVeins")] public VeinConfig MethaneClathrateVeins;
        /// <summary>This world's Stone as something traders sell. Omitted: none.</summary>
        [JsonProperty("stone")] public StoneConfig Stone;
        /// <summary>The folder the profile was read from.</summary>
        [JsonIgnore] public string Folder;
        [JsonProperty("default")] public Layer Default;
        [JsonProperty("regions")] public Dictionary<string, Layer> Regions = new Dictionary<string, Layer>();
    }
}
