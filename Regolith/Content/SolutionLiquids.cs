using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The rule for every solution liquid in our gas pack (DESIGN-NOTES-CHEMISTRY.md, "Solution liquids that hold heat and boil like their water"). A mole of solution is treated as the
    /// W moles of water it carries, at the game's own water figures: specific heat = W x 72, latent heat = W x 8,000, evaporation ratio 1 / W. GasCore boils a liquid one mole to one mole of vapour and uses
    /// the ratio only on the vapour's ENERGY, so a small patch (Patches/SolutionHeatPatches.cs) turns each boiled mole of solution into W moles of steam and gives that steam its full heat.
    /// The ratio is 1 / W so that without the patch (a GasCore update could stop it applying) one mole of steam gets one mole of water's heat: the water is lost and the pipe cools. With a ratio of 1
    /// it would get all of the solution's heat and the pipe would run away to thousands of kelvin.
    /// A save stores a pipe's heat as energy, so changing a released liquid's specific heat moves its temperature: 0.1.4 changed all of these once and converts older saves (the same file).
    /// </summary>
    internal static class SolutionLiquids
    {
        public const double GameWaterLatent = 8000.0;   // J per mole: the game's own water
        public const float GameWaterSpecificHeat = 72f; // J per mole per kelvin: the game's own water (Stationpedia)

        /// <summary>Startup data check: every liquid in the pack that boils to steam follows the rule, and GasCore carries our two patches.</summary>
        public static void SelfTest(Action<bool, string> check)
        {
            var folder = Path.Combine(Profiles.ProfileStore.OwnRoot ?? "", "GasCore", "definitions");
            if (!Directory.Exists(folder)) { check(false, "solution liquids: gas pack folder found"); return; }
            int seen = 0;
            foreach (var file in Directory.GetFiles(folder, "*.json"))
            {
                var token = JToken.Parse(File.ReadAllText(file));
                foreach (var x in token is JArray list ? (System.Collections.Generic.IEnumerable<JToken>)list : new[] { token })
                {
                    if ((string)x.SelectToken("identity.matterState") != "Liquid" || (string)x.SelectToken("phaseChange.evaporatesTo") != "stationeers:steam") continue;
                    seen++;
                    double ratio = (double)x.SelectToken("phaseChange.evaporationRatio");
                    double cp = (double)x.SelectToken("thermo.specificHeatJPerMolK");
                    double latent = (double)x.SelectToken("thermo.latentHeatVaporizationJPerMol");
                    double want = latent * GameWaterSpecificHeat / GameWaterLatent;
                    if (Math.Abs(ratio * want / GameWaterSpecificHeat - 1.0) > 1e-6 || Math.Abs(cp - want) > 0.001 * want)
                        check(false, $"{(string)x.SelectToken("key")}: breaks the solution rule (ratio {ratio}, want 72 / specific heat; specific heat {cp:0.##}, want latent x 72 / 8000 = {want:0.##})");
                }
            }
            check(seen > 0, $"solution liquids: {seen} checked");
            check(Patches.SolutionHeat.BoilingPatched, "GasCore patch: a boiling solution gives off all its water as steam");
            check(Patches.SolutionHeat.SaveHookPatched, "GasCore patch: solutions in saves from before 0.1.4 keep their temperature");
        }
    }
}
