using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Draws the badge for this mod's gases in the game's own style, a little larger and clearer than GasCore's default drawing:
    /// a rounded diamond in the gas colour with a rim and liquid markers (droplet at the top, wave at the bottom) in the contrasting
    /// colour (white on dark bodies, near-black on light ones, as the game's gas icons do), and the symbol in the game's own
    /// font (GasCore's symbol mask, so it is the same RBNoBold glyphs as every other gas) with digits as lowered subscripts.
    /// Acids, solutions and bleach are two-coloured, as the game splits Hydrochloric Acid and Polluted Water (see <see cref="Splits"/>).
    /// It reaches GasCore through reflection, so GasCore stays a soft dependency; if its icon code is not found, nothing changes.
    /// It takes over GasCore's GetSprite for these gases, so GasCore's own badge is not drawn first only to be replaced (that cost
    /// seconds at every start). If ours cannot be drawn, GasCore's runs as usual.
    /// </summary>
    internal static class GasIconArt
    {
        private static bool _installed;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private static MethodInfo _getMask, _iconSymbol;
        private static PropertyInfo _maskHasPixels, _maskAspect;
        private static MethodInfo _maskSample;

        public static void TryInstall()
        {
            if (_installed) return;
            try
            {
                Type factory = null, filter = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = asm.GetName().Name;
                    if (name == null || !name.StartsWith("GasCore", StringComparison.Ordinal)) continue;
                    foreach (var t in asm.GetTypes())
                    {
                        if (t.Name == "RuntimeGasIconFactory") factory = t;
                        else if (t.Name == "RuntimeGasFilterTextureFactory") filter = t;
                    }
                }
                if (factory == null || filter == null) return; // GasCore not loaded yet (tried again later) or not present

                const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                var getSprite = factory.GetMethod("GetSprite", any);
                _iconSymbol = factory.GetMethod("IconSymbol", any);
                _getMask = filter.GetMethod("GetSymbolMask", any);
                _installed = true;
                if (getSprite == null || _iconSymbol == null || _getMask == null)
                {
                    Plugin.Log.LogWarning("[Regolith] GasCore's icon code was not found; our gas icons keep GasCore's default drawing.");
                    return;
                }
                var maskType = _getMask.ReturnType;
                const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                _maskHasPixels = maskType.GetProperty("HasPixels", inst);
                _maskAspect = maskType.GetProperty("ActiveAspectRatio", inst);
                _maskSample = maskType.GetMethod("SampleFitted", inst);
                if (_maskHasPixels == null || _maskAspect == null || _maskSample == null)
                {
                    Plugin.Log.LogWarning("[Regolith] GasCore's symbol mask has changed; our gas icons keep GasCore's default drawing.");
                    return;
                }

                Plugin.HarmonyInstance.Patch(getSprite, prefix: new HarmonyMethod(typeof(GasIconArt).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic)));
                Plugin.Log.LogInfo("[Regolith] Our gas icons are drawn by Regolith in the game's badge style (larger symbols).");
            }
            catch (Exception e)
            {
                _installed = true;
                Plugin.Log.LogWarning("[Regolith] Could not install gas icon drawing: " + e.Message);
            }
        }

        private static object Dig(object obj, params string[] path)
        {
            foreach (var name in path)
            {
                if (obj == null) return null;
                var p = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                obj = p?.GetValue(obj);
            }
            return obj;
        }

        /// <summary>False (GasCore's method is skipped) only when we have our own badge to give.</summary>
        private static bool Prefix(object entry, object registry, ref Sprite __result)
        {
            try
            {
                var key = Dig(entry, "Definition", "Identity", "Key") as string ?? Dig(entry, "Definition", "Key") as string;
                if (key == null || !(key.StartsWith("regolith:", StringComparison.Ordinal) || Splits.ContainsKey(key))) return true;
                if (!Cache.TryGetValue(key, out var sprite))
                {
                    string colourText = Dig(entry, "Definition", "Display", "Color") as string ?? "#808080";
                    if (!ColorUtility.TryParseHtmlString(colourText, out var body)) body = Color.gray;
                    bool liquid = string.Equals(Dig(entry, "Definition", "Identity", "MatterState")?.ToString(), "Liquid", StringComparison.Ordinal);
                    string symbol = Splits.ContainsKey(key) ? null : _iconSymbol.Invoke(null, new[] { entry, registry }) as string ?? "?";
                    sprite = Draw(body, liquid, symbol, key);
                    Cache[key] = sprite;
                }
                if (sprite == null) return true;
                __result = sprite;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Debug("Gas icon art skipped: " + e.Message);
                return true;
            }
        }

        // ---- the badge, 128 px: geometry as the game's own gas icons (outer rim 43.5, body 39.5) ----

        private const int N = 128;

        // Tuning against the game's own icons: 1.0 is the game's symbol size; StrokeGrow thickens the strokes (the default drawing uses 1.25 px).
        private const double SymbolScale = 1.05;
        private const double StrokeGrow = 0.5;

        // Two-coloured badges. The left half is the chemical's own colour, from its definition; the right half says what kind of
        // thing it is: grey for an acid, the game's water blue for a solution in water (all of ours are). Bleach is an exception: yellow and
        // chlorine green. Phosphoric Acid Solution is both, and is grey and blue; Hydroiodic Acid is split like an acid, purple and grey. A long formula goes on two lines.
        private const string WaterBlue = "#00509C", AcidGrey = "#8E8E8E", ChlorineGreen = "#A6D820", SaltWhite = "#E2DED2", AlcoholBrown = "#673A00";
        // SaltWhite is the pale half of a molten salt and of a salt vapour. It is off pure white because on pure white the white rim,
        // droplet and wave and the white strokes of the lettering beside a dark half had nothing to stand against.
        private const string OwnColour = ""; // no colour to read, so that half takes the definition's colour

        private struct Halves
        {
            public readonly string Right, Top, Bottom, Left; // Left: only where the left half is not the definition's colour
            public Halves(string right, string top, string bottom = null, string left = null) { Right = right; Top = top; Bottom = bottom; Left = left; }
        }

        private static readonly Dictionary<string, Halves> Splits = new Dictionary<string, Halves>
        {
            { "regolith:sulphuric_acid", new Halves(AcidGrey, "H2", "SO4") },
            { "regolith:liquid_sulphuric_acid", new Halves(AcidGrey, "H2", "SO4") },
            { "regolith:nitric_acid", new Halves(AcidGrey, "HNO3") },
            { "regolith:liquid_nitric_acid", new Halves(AcidGrey, "HNO3") },
            { "halogens:hydrogen_fluoride", new Halves(AcidGrey, "HF") },          // the Halogens pack's badge, drawn to match the game's HCl
            { "halogens:liquid_hydrogen_fluoride", new Halves(AcidGrey, "HF") },
            // the base game's boiled-off salt and alcohol, drawn as the game draws their liquids
            { "regolith:sodium_chloride_vapour", new Halves(OwnColour, "NaCl", null, SaltWhite) },
            { "regolith:alcohol_vapour", new Halves(AlcoholBrown, "ALC", null, AlcoholBrown) },
            { "regolith:sodium_chloride_solution", new Halves(WaterBlue, "NaCl") },
            { "regolith:magnesium_sulphate_solution", new Halves(WaterBlue, "Mg", "SO4") },
            { "regolith:perchlorate_solution", new Halves(WaterBlue, "Ca", "ClO4") },
            { "regolith:aluminium_chloride_solution", new Halves(WaterBlue, "Al", "Cl3") },
            { "regolith:calcium_chloride_solution", new Halves(WaterBlue, "Ca", "Cl2") },
            { "regolith:sodium_carbonate_solution", new Halves(WaterBlue, "Na2", "CO3") },
            { "regolith:aluminium_sulphate_solution", new Halves(WaterBlue, "Al", "SO4") },
            { "regolith:potassium_sulphate_solution", new Halves(WaterBlue, "K2", "SO4") },
            { "regolith:phosphoric_acid_solution", new Halves(WaterBlue, "H3", "PO4") },
            { "regolith:sodium_sulphate_solution", new Halves(WaterBlue, "Na2", "SO4") },
            { "regolith:potassium_nitrate_solution", new Halves(WaterBlue, "KNO3") },
            { "regolith:calcium_nitrate_solution", new Halves(WaterBlue, "Ca", "NO3") },
            { "regolith:liquid_calcium_nitrate", new Halves(OwnColour, "Ca", "NO3", SaltWhite) }, // a molten salt, styled as the game's molten sodium chloride: white left, its own colour right
            { "regolith:liquid_calcium_chloride_hydrate", new Halves(OwnColour, "Ca", "Cl2", SaltWhite) }, // a molten salt, styled as the molten nitrate
            { "regolith:liquid_ammonium_nitrate", new Halves(OwnColour, "NH4", "NO3", SaltWhite) }, // a molten salt, in its solution's sage
            // Molten salts, one liquid per salt: white left, right half the colour of the non-blue half of the salt's solution badge
            // (the blue half is the water, and a melt has none). The halides also boil, so each has a vapour, drawn like the Sodium Chloride Vapour above.
            // Calcium fluoride, sodium sulphide, sodium silicate, cryolite, vanadium pentoxide, lead sulphide and iron sulphide have no solution badge:
            // their colours are proposals, not yet agreed.
            { "regolith:liquid_sodium_chloride", new Halves(OwnColour, "NaCl", null, SaltWhite) },
            { "regolith:liquid_potassium_chloride", new Halves(OwnColour, "KCl", null, SaltWhite) },
            { "regolith:potassium_chloride_vapour", new Halves(OwnColour, "KCl", null, SaltWhite) },
            { "regolith:liquid_lithium_chloride", new Halves(OwnColour, "LiCl", null, SaltWhite) },
            { "regolith:lithium_chloride_vapour", new Halves(OwnColour, "LiCl", null, SaltWhite) },
            { "regolith:liquid_sodium_bromide", new Halves(OwnColour, "NaBr", null, SaltWhite) },
            { "regolith:sodium_bromide_vapour", new Halves(OwnColour, "NaBr", null, SaltWhite) },
            { "regolith:liquid_sodium_iodide", new Halves(OwnColour, "NaI", null, SaltWhite) },
            { "regolith:sodium_iodide_vapour", new Halves(OwnColour, "NaI", null, SaltWhite) },
            { "regolith:liquid_magnesium_chloride", new Halves(OwnColour, "Mg", "Cl2", SaltWhite) },
            { "regolith:magnesium_chloride_vapour", new Halves(OwnColour, "Mg", "Cl2", SaltWhite) },
            { "regolith:liquid_calcium_chloride", new Halves(OwnColour, "Ca", "Cl2", SaltWhite) },
            { "regolith:calcium_chloride_vapour", new Halves(OwnColour, "Ca", "Cl2", SaltWhite) },
            { "regolith:liquid_calcium_fluoride", new Halves(OwnColour, "CaF2", null, SaltWhite) },
            { "regolith:calcium_fluoride_vapour", new Halves(OwnColour, "CaF2", null, SaltWhite) },
            { "regolith:liquid_sodium_sulphate", new Halves(OwnColour, "Na2", "SO4", SaltWhite) },
            { "regolith:liquid_potassium_sulphate", new Halves(OwnColour, "K2", "SO4", SaltWhite) },
            { "regolith:liquid_lithium_sulphate", new Halves(OwnColour, "Li2", "SO4", SaltWhite) },
            { "regolith:liquid_sodium_carbonate", new Halves(OwnColour, "Na2", "CO3", SaltWhite) },
            { "regolith:liquid_lithium_carbonate", new Halves(OwnColour, "Li2", "CO3", SaltWhite) },
            { "regolith:liquid_sodium_hydroxide", new Halves(OwnColour, "NaOH", null, SaltWhite) },
            { "regolith:sodium_hydroxide_vapour", new Halves(OwnColour, "NaOH", null, SaltWhite) }, // it boils too. The melt and vapour do not follow the solution's near-black #00000F: a dark indigo-slate in the definition
            { "regolith:liquid_lithium_hydroxide", new Halves(OwnColour, "LiOH", null, SaltWhite) },
            { "regolith:liquid_sodium_nitrate", new Halves(OwnColour, "Na", "NO3", SaltWhite) },
            { "regolith:liquid_potassium_nitrate", new Halves(OwnColour, "KNO3", null, SaltWhite) },
            { "regolith:liquid_sodium_sulphide", new Halves(OwnColour, "Na2S", null, SaltWhite) },
            { "regolith:liquid_sodium_silicate", new Halves(OwnColour, "Na2", "SiO3", SaltWhite) },
            { "regolith:liquid_cryolite", new Halves(OwnColour, "Na3", "AlF6", SaltWhite) },
            { "regolith:liquid_vanadium_pentoxide", new Halves(OwnColour, "V2O5", null, SaltWhite) },
            { "regolith:liquid_lead_sulphide", new Halves(OwnColour, "PbS", null, SaltWhite) },
            { "regolith:lead_sulphide_vapour", new Halves(OwnColour, "PbS", null, SaltWhite) },   // it boils too
            { "regolith:sodium_vapour", new Halves(OwnColour, "Na", null, SaltWhite) },             // sodium metal boiled off; no solution badge to follow: sodium-lamp amber, proposed
            { "regolith:sodium_tetrafluoroaluminate_vapour", new Halves(OwnColour, "Na", "AlF4", SaltWhite) }, // the vapour of cryolite's breakdown: a darker cousin of cryolite's colour, proposed
            { "regolith:liquid_iron_sulphide", new Halves(OwnColour, "FeS", null, SaltWhite) },
            { "regolith:potassium_chloride_solution", new Halves(WaterBlue, "KCl") },
            { "regolith:monoammonium_phosphate_solution", new Halves(WaterBlue, "MAP") },
            { "regolith:diammonium_phosphate_solution", new Halves(WaterBlue, "DAP") },
            { "regolith:sodium_hydroxide_solution", new Halves(WaterBlue, "NaOH") },
            { "regolith:bleach_solution", new Halves(ChlorineGreen, "Na", "OCl") },
            { "regolith:calcium_hypochlorite_solution", new Halves(ChlorineGreen, "Ca", "OCl") }, // as bleach: calcium's colour with chlorine green
            { "regolith:calcium_chlorate_solution", new Halves(WaterBlue, "Ca", "ClO3") },
            { "regolith:sulphurous_acid_solution", new Halves(AcidGrey, "H2", "SO3") }, // an acid: sulphur dioxide's colour and grey
            { "regolith:sodium_aluminate_solution", new Halves(WaterBlue, "Na", "AlO2") },
            { "regolith:magnesium_chloride_solution", new Halves(WaterBlue, "Mg", "Cl2") },
            { "regolith:ammonium_chloride_solution", new Halves(WaterBlue, "NH4", "Cl") },
            { "regolith:sodium_nitrate_solution", new Halves(WaterBlue, "Na", "NO3") },
            { "regolith:monosodium_phosphate_solution", new Halves(WaterBlue, "NaH2", "PO4") },
            { "regolith:disodium_phosphate_solution", new Halves(WaterBlue, "Na2H", "PO4") },
            { "regolith:trisodium_phosphate_solution", new Halves(WaterBlue, "Na3", "PO4") },
            { "regolith:sodium_iodide_solution", new Halves(WaterBlue, "NaI") },
            { "regolith:sodium_sulphite_solution", new Halves(WaterBlue, "Na2", "SO3") },
            { "regolith:sodium_metavanadate_solution", new Halves(WaterBlue, "Na", "VO3") },
            { "regolith:sodium_nitrite_solution", new Halves(WaterBlue, "Na", "NO2") },
            { "regolith:ammonia_solution", new Halves(WaterBlue, "NH3") },
            { "regolith:lithium_chloride_solution", new Halves(WaterBlue, "LiCl") },
            { "regolith:ammonium_sulphate_solution", new Halves(WaterBlue, "NH4", "SO4") },
            { "regolith:ammonium_nitrate_solution", new Halves(WaterBlue, "NH4", "NO3") },
            { "regolith:sodium_bicarbonate_solution", new Halves(WaterBlue, "Na", "HCO3") },
            { "regolith:sodium_bromide_solution", new Halves(WaterBlue, "NaBr") },
            { "regolith:hydroiodic_acid_solution", new Halves(AcidGrey, "HI") },
            { "regolith:hydroiodic_acid", new Halves(AcidGrey, "HI") },
            { "regolith:liquid_phosphoric_acid", new Halves(AcidGrey, "H3", "PO4") },
            { "regolith:liquid_pyrophosphoric_acid", new Halves(AcidGrey, "H4", "P2O7") },
            { "regolith:liquid_metaphosphoric_acid", new Halves(AcidGrey, "HPO3") },
            { "regolith:sodium_chlorate_solution", new Halves(WaterBlue, "Na", "ClO3") },
            { "regolith:sodium_perchlorate_solution", new Halves(WaterBlue, "Na", "ClO4") },
            { "regolith:lithium_hydroxide_solution", new Halves(WaterBlue, "LiOH") },
            { "regolith:calcium_iodate_solution", new Halves(WaterBlue, "Ca", "IO3") },
            { "regolith:lithium_sulphate_solution", new Halves(WaterBlue, "Li2", "SO4") },
            { "regolith:lithium_carbonate_solution", new Halves(WaterBlue, "Li2", "CO3") },
        };

        // A hydrate that melts in its own water carries a water-blue stripe along the upper right edge, on the salt-coloured half:
        // blue is the water in this scheme. It tells Molten Calcium Chloride Hexahydrate from the anhydrous Molten Calcium Chloride; Molten Calcium Nitrate Tetrahydrate has it too. The lettering is drawn over it.
        private static readonly HashSet<string> HydrateMelts = new HashSet<string> { "regolith:liquid_calcium_chloride_hydrate", "regolith:liquid_calcium_nitrate" };
        private const double StripeFrom = 26.5; // distance from the centre towards the upper right edge; the stripe is 13 px wide (twice a first 6.5 px so it shows on the tablet) and runs out to the body's edge at 39.5, so it lies under the rim, the droplet and the lettering

        private static bool HydrateStripe(double x, double yUp)
        {
            double towardsEdge = ((x - 64.0) + (yUp - 64.0)) * 0.7071067811865476;
            return towardsEdge >= StripeFrom;
        }

        private static bool InsideRoundedDiamond(double x, double y, double half, double radius)
        {
            double dx = x - 64.0, dy = y - 64.0;
            double a = Math.Abs((dx + dy) * 0.7071067811865476), b = Math.Abs((dy - dx) * 0.7071067811865476);
            double inner = half - radius;
            double ea = a - inner, eb = b - inner;
            double outside = Math.Sqrt(Math.Max(ea, 0) * Math.Max(ea, 0) + Math.Max(eb, 0) * Math.Max(eb, 0));
            double inside = Math.Min(Math.Max(ea, eb), 0);
            return outside + inside <= radius;
        }

        private static bool LiquidMarker(double x, double topDownY)
        {
            double wave = 96.5 + 3.0 * Math.Sin((x - 11.0) * Math.PI * 2.0 / 43.0); // wave band across the bottom
            if (topDownY >= wave) return true;
            if (topDownY < 17.0 || topDownY > 43.0) return false;                    // droplet at the top
            double halfWidth = topDownY <= 34.0 ? 9.0 * (topDownY - 17.0) / 17.0 : Math.Sqrt(Math.Max(0.0, 81.0 - (topDownY - 34.0) * (topDownY - 34.0)));
            return Math.Abs(x - 64.0) <= halfWidth;
        }

        private static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        private static bool IsLight(Color c) => 0.2126 * Linear(c.r) + 0.7152 * Linear(c.g) + 0.0722 * Linear(c.b) >= 0.36;

        private static Sprite Draw(Color body, bool liquid, string symbol, string key)
        {
            bool twoTone = Splits.TryGetValue(key, out var halves);
            var right = body;
            if (twoTone && !ColorUtility.TryParseHtmlString(halves.Right, out right)) right = body;
            if (twoTone && halves.Left != null && ColorUtility.TryParseHtmlString(halves.Left, out var left)) body = left;
            Color dark = new Color(0.07f, 0.07f, 0.07f), white = Color.white;
            // The lettering on each half takes the ink that reads on it; the rim and markers are dark only on a badge that is light all over.
            Color32 leftInk = IsLight(body) ? dark : white, rightInk = IsLight(right) ? dark : white;
            var pixels = new Color32[N * N];
            Color32 bodyC = body, rightC = right, inkC = IsLight(body) && IsLight(right) ? dark : white;   // rim and markers
            bool hydrate = HydrateMelts.Contains(key);
            ColorUtility.TryParseHtmlString(WaterBlue, out var water);
            Color32 waterC = water;
            for (int row = 0; row < N; row++)
            {
                for (int col = 0; col < N; col++)
                {
                    double r = 0, g = 0, b = 0; int hit = 0;
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                        {
                            double x = col + (sx + 0.5) / 4.0;
                            double yUp = N - (row + (sy + 0.5) / 4.0);
                            if (!InsideRoundedDiamond(x, yUp, 43.5, 7.5)) continue;
                            var c = inkC;
                            if (InsideRoundedDiamond(x, yUp, 39.5, 5.5) && !(liquid && LiquidMarker(x, yUp))) c = hydrate && HydrateStripe(x, yUp) ? waterC : x < 64.0 ? bodyC : rightC;
                            r += c.r; g += c.g; b += c.b; hit++;
                        }
                    if (hit > 0) pixels[row * N + col] = new Color32((byte)Math.Round(r / hit), (byte)Math.Round(g / hit), (byte)Math.Round(b / hit), (byte)Math.Round(255.0 * hit / 16.0));
                }
            }
            if (!twoTone) Symbol(pixels, inkC, symbol, liquid);
            else if (halves.Bottom == null) Line(pixels, halves.Top, liquid ? 67.0 : 64.0, halves.Top.Length >= 4 ? 72.0 : 56.0, liquid ? 29.0 : 33.0, leftInk, rightInk);
            else
            {
                Line(pixels, halves.Top, liquid ? 55.0 : 49.0, 60.0, 21.0, leftInk, rightInk);
                Line(pixels, halves.Bottom, liquid ? 80.0 : 77.0, 66.0, 21.0, leftInk, rightInk);
            }

            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "RegolithGasBadge_" + key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = "RegolithGasBadge_" + key;
            return sprite;
        }

        private static void Symbol(Color32[] pixels, Color32 ink, string symbol, bool liquid)
        {
            var mask = _getMask.Invoke(null, new object[] { symbol });
            if (mask == null || !(bool)_maskHasPixels.GetValue(mask)) return;
            double aspect = (double)_maskAspect.GetValue(mask);
            if (double.IsNaN(aspect) || double.IsInfinity(aspect) || aspect <= 0) aspect = 1.0;

            // the game's layout (at most 49 x 33 px, or 69 wide for four or more characters), made larger inside the diamond
            bool longSymbol = symbol.Trim().Length >= 4;
            double maxW = longSymbol ? 69.0 : 49.0;
            if (longSymbol) aspect = Math.Min(aspect, 2.65);
            double w, h;
            if (aspect >= maxW / 33.0) { w = maxW; h = maxW / aspect; } else { w = 33.0 * aspect; h = 33.0; }
            double f = SymbolScale;
            w *= f; h *= f;
            double wCap = longSymbol ? 72.0 : 56.0, hCap = liquid ? 34.0 : 38.0;
            if (w > wCap) { h *= wCap / w; w = wCap; }
            if (h > hCap) { w *= hCap / h; h = hCap; }

            // rows run bottom-up: liquids sit a little lower, clear of the droplet
            Stamp(pixels, mask, 64.0 - w / 2.0, 64.0 - h / 2.0 - (liquid ? 3.0 : 0.0), w, h, ink, ink);
        }

        /// <summary>One line of a two-coloured badge's lettering, centred <paramref name="centre"/> pixels down from the top, as large as the box allows.</summary>
        private static void Line(Color32[] pixels, string text, double centre, double maxW, double maxH, Color32 leftInk, Color32 rightInk)
        {
            var mask = _getMask.Invoke(null, new object[] { text });
            if (mask == null || !(bool)_maskHasPixels.GetValue(mask)) return;
            double aspect = (double)_maskAspect.GetValue(mask);
            if (double.IsNaN(aspect) || double.IsInfinity(aspect) || aspect <= 0) aspect = 1.0;
            double h = maxH, w = h * aspect;
            if (w > maxW) { w = maxW; h = w / aspect; }
            Stamp(pixels, mask, 64.0 - w / 2.0, N - centre - h / 2.0, w, h, leftInk, rightInk);
        }

        /// <summary>Writes a symbol mask into the box whose lower left corner is (left, bottom), rows running bottom-up.</summary>
        private static void Stamp(Color32[] pixels, object mask, double left, double bottom, double w, double h, Color32 leftInk, Color32 rightInk)
        {
            for (int y = Math.Max(0, (int)Math.Floor(bottom)); y <= Math.Min(N - 1, (int)Math.Ceiling(bottom + h)); y++)
            {
                double v = (y + 0.5 - bottom) / h;
                if (v < 0 || v > 1) continue;
                for (int x = Math.Max(0, (int)Math.Floor(left)); x <= Math.Min(N - 1, (int)Math.Ceiling(left + w)); x++)
                {
                    double u = (x + 0.5 - left) / w;
                    if (u < 0 || u > 1) continue;
                    float cover = 0f;
                    double du = StrokeGrow / w, dv = StrokeGrow / h;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                            cover = Math.Max(cover, (float)_maskSample.Invoke(mask, new object[] { u + i * du, v + j * dv }));
                    if (cover <= 0f) continue;
                    int at = y * N + x;
                    var bg = pixels[at];
                    var ink = x < N / 2 ? leftInk : rightInk;
                    cover = Mathf.Clamp01(cover);
                    pixels[at] = new Color32((byte)Math.Round(bg.r + (ink.r - bg.r) * cover), (byte)Math.Round(bg.g + (ink.g - bg.g) * cover), (byte)Math.Round(bg.b + (ink.b - bg.b) * cover), bg.a);
                }
            }
        }
    }
}
