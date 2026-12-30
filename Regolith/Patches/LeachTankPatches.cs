using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Leach Tank, placeholder body: a copy of the vanilla Water Purifier (chute in, liquid in, liquid out, power, data).
    /// Soluble salt items go in on the chute; water arrives on the liquid input; each salt dissolves into a saturated brine
    /// (a GasCore liquid, one species per salt) that leaves on the liquid output. Items that do not dissolve, such as gypsum,
    /// are put back out on the ground as residue.
    ///
    /// The vanilla purifier logic (it needs charcoal and turns polluted water into water) is switched off for this prefab.
    /// </summary>
    internal static class LeachTank
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.LeachTankName);

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        public class Salt
        {
            public string Item;          // item prefab name
            public string Brine;         // GasCore liquid it dissolves into
            public float BrineMoles;     // moles of brine per item (one item is 100 g of salt)
            public float WaterPerBrine;  // moles of water each brine mole carries (the solubility)
            public float LitresPerBrine; // volume of one brine mole as a liquid (molarVolumeLiquidLPerMol in the gas pack)
            public float JoulesPerItem;  // heat given to the brine as an item dissolves; 0 = not modelled (all salts but anhydrous calcium nitrate)
            public int Hash;
        }

        /// <summary>Soluble salts, from solubility at 20 C: sodium chloride about 360 g/L, magnesium sulphate about 350 g/L.</summary>
        public static readonly Dictionary<int, Salt> Salts = Build(
            new Salt { Item = ContentRegistry.HaliteName, Brine = "regolith:sodium_chloride_solution", BrineMoles = 1.71f, WaterPerBrine = 9f, LitresPerBrine = 0.184f },
            // Epsomite (MgSO4.7H2O, 246.5 g/mol): 100 g is 0.406 mol; the brine carries 19 mol of water per mole, 7 of them the crystal's own, so 12 are taken from the inlet.
            new Salt { Item = ContentRegistry.EpsomiteName, Brine = "regolith:magnesium_sulphate_solution", BrineMoles = 0.406f, WaterPerBrine = 12f, LitresPerBrine = 0.37f },
            new Salt { Item = ContentRegistry.MagnesiumSulphateName, Brine = "regolith:magnesium_sulphate_solution", BrineMoles = 0.83f, WaterPerBrine = 19f, LitresPerBrine = 0.37f },
            // Niter (KNO3, 101.1 g/mol): 31.6 g dissolve in 100 g of water at 20 C, so 17.76 mol of water per mole; 100 g is 0.9891 mol. Sylvite (KCl, 74.55 g/mol): 34.0 g in 100 g, 12.17 mol of water per mole; 100 g is 1.3414 mol.
            new Salt { Item = ContentRegistry.NiterName, Brine = "regolith:potassium_nitrate_solution", BrineMoles = 0.9891f, WaterPerBrine = 17.76f, LitresPerBrine = 0.351f },
            new Salt { Item = ContentRegistry.SylviteName, Brine = "regolith:potassium_chloride_solution", BrineMoles = 1.3414f, WaterPerBrine = 12.17f, LitresPerBrine = 0.251f },
            // Calcium nitrate (Ca(NO3)2.4H2O, 236.15 g/mol): 100 g is 0.4235 mol; the solution holds 7.52 mol of water per mole, 4 of them the crystal's own, so 3.52 are taken from the inlet.
            // The rest of the salts the Crystalliser and pipe scale give: each back into the solution it came from, the water the inlet gives being the
            // solution's less what the crystal brings (aluminium chloride and calcium chloride hexahydrates 6, aluminium sulphate 18, lithium sulphate 1).
            new Salt { Item = ContentRegistry.AluminiumChlorideName, Brine = "regolith:aluminium_chloride_solution", BrineMoles = 0.4143f, WaterPerBrine = 10f, LitresPerBrine = 0.33f },
            new Salt { Item = ContentRegistry.CalciumChlorideName, Brine = "regolith:calcium_chloride_solution", BrineMoles = 0.4566f, WaterPerBrine = 2f, LitresPerBrine = 0.18f },
            new Salt { Item = ContentRegistry.SodiumSulphateName, Brine = "regolith:sodium_sulphate_solution", BrineMoles = 0.7040f, WaterPerBrine = 40.4f, LitresPerBrine = 0.737f },
            new Salt { Item = ContentRegistry.PotassiumSulphateName, Brine = "regolith:potassium_sulphate_solution", BrineMoles = 0.5739f, WaterPerBrine = 87.1f, LitresPerBrine = 1.61f },
            new Salt { Item = ContentRegistry.AluminiumSulphateName, Brine = "regolith:aluminium_sulphate_solution", BrineMoles = 0.1501f, WaterPerBrine = 34.2f, LitresPerBrine = 0.99f },
            new Salt { Item = ContentRegistry.MonoammoniumPhosphateName, Brine = "regolith:monoammonium_phosphate_solution", BrineMoles = 0.8693f, WaterPerBrine = 17.3f, LitresPerBrine = 0.356f },
            new Salt { Item = ContentRegistry.DiammoniumPhosphateName, Brine = "regolith:diammonium_phosphate_solution", BrineMoles = 0.7572f, WaterPerBrine = 12.64f, LitresPerBrine = 0.281f },
            new Salt { Item = ContentRegistry.SodiumChlorateName, Brine = "regolith:sodium_chlorate_solution", BrineMoles = 0.9395f, WaterPerBrine = 21.3f, LitresPerBrine = 0.423f },
            new Salt { Item = ContentRegistry.BleachingPowderName, Brine = "regolith:calcium_hypochlorite_solution", BrineMoles = 0.7875f, WaterPerBrine = 22.1f, LitresPerBrine = 0.44f },
            new Salt { Item = ContentRegistry.CalciumChlorateName, Brine = "regolith:calcium_chlorate_solution", BrineMoles = 0.4115f, WaterPerBrine = 4f, LitresPerBrine = 0.185f },
            new Salt { Item = ContentRegistry.LithiumSulphateName, Brine = "regolith:lithium_sulphate_solution", BrineMoles = 0.7815f, WaterPerBrine = 16.5f, LitresPerBrine = 0.364f },
            new Salt { Item = ContentRegistry.SodiumPerchlorateName, Brine = "regolith:sodium_perchlorate_solution", BrineMoles = 0.8167f, WaterPerBrine = 20.3f, LitresPerBrine = 0.415f },
            // The salts of acid and base mixed, each back into its solution. Heat of dissolving not modelled (lithium chloride really warms the water strongly).
            new Salt { Item = ContentRegistry.SodiumNitrateName, Brine = "regolith:sodium_nitrate_solution", BrineMoles = 1.1766f, WaterPerBrine = 5.18f, LitresPerBrine = 0.128f },
            new Salt { Item = ContentRegistry.MonosodiumPhosphateName, Brine = "regolith:monosodium_phosphate_solution", BrineMoles = 0.8335f, WaterPerBrine = 7.01f, LitresPerBrine = 0.176f },
            new Salt { Item = ContentRegistry.DisodiumPhosphateName, Brine = "regolith:disodium_phosphate_solution", BrineMoles = 0.7044f, WaterPerBrine = 65.7f, LitresPerBrine = 1.205f },
            new Salt { Item = ContentRegistry.TrisodiumPhosphateName, Brine = "regolith:trisodium_phosphate_solution", BrineMoles = 0.3676f, WaterPerBrine = 59.0f, LitresPerBrine = 1.214f },
            new Salt { Item = ContentRegistry.SodiumIodideName, Brine = "regolith:sodium_iodide_solution", BrineMoles = 0.6672f, WaterPerBrine = 4.67f, LitresPerBrine = 0.123f },
            new Salt { Item = ContentRegistry.SodiumSulphiteName, Brine = "regolith:sodium_sulphite_solution", BrineMoles = 0.7934f, WaterPerBrine = 22.6f, LitresPerBrine = 0.427f },
            new Salt { Item = ContentRegistry.SodiumMetavanadateName, Brine = "regolith:sodium_metavanadate_solution", BrineMoles = 0.8201f, WaterPerBrine = 35.07f, LitresPerBrine = 0.655f },
            new Salt { Item = ContentRegistry.SodiumNitriteName, Brine = "regolith:sodium_nitrite_solution", BrineMoles = 1.4493f, WaterPerBrine = 4.52f, LitresPerBrine = 0.106f },
            new Salt { Item = ContentRegistry.LithiumChlorideName, Brine = "regolith:lithium_chloride_solution", BrineMoles = 2.359f, WaterPerBrine = 2.8f, LitresPerBrine = 0.072f },
            new Salt { Item = ContentRegistry.AmmoniumSulphateName, Brine = "regolith:ammonium_sulphate_solution", BrineMoles = 0.7568f, WaterPerBrine = 9.65f, LitresPerBrine = 0.247f },
            // Lithium hydroxide (23.95 g/mol; 10.4 waters, 12.8 g per 100 g of water at 20 C). The monohydrate brings one of its waters and gives off 6.3 kJ/mol; the anhydrous gives off 23.6 kJ/mol (NBS).
            new Salt { Item = ContentRegistry.LithiumHydroxideMonohydrateName, Brine = "regolith:lithium_hydroxide_solution", BrineMoles = 2.3832f, WaterPerBrine = 9.4f, LitresPerBrine = 0.188f, JoulesPerItem = 15000f },
            new Salt { Item = ContentRegistry.LithiumHydroxideName, Brine = "regolith:lithium_hydroxide_solution", BrineMoles = 4.1754f, WaterPerBrine = 10.4f, LitresPerBrine = 0.188f, JoulesPerItem = 98500f },
            // Glauber's salt (322.2 g/mol) brings 10 of the sodium sulphate solution's 40.4 waters. Its dissolving takes heat: not modelled.
            new Salt { Item = ContentRegistry.GlaubersSaltName, Brine = "regolith:sodium_sulphate_solution", BrineMoles = 0.3104f, WaterPerBrine = 30.4f, LitresPerBrine = 0.737f },
            new Salt { Item = ContentRegistry.SodiumAluminateName, Brine = "regolith:sodium_aluminate_solution", BrineMoles = 1.2199f, WaterPerBrine = 14f, LitresPerBrine = 0.2532f },
            new Salt { Item = ContentRegistry.LithiumCarbonateName, Brine = "regolith:lithium_carbonate_solution", BrineMoles = 1.3533f, WaterPerBrine = 308.4f, LitresPerBrine = 5.59f },
            new Salt { Item = ContentRegistry.CalciumNitrateName, Brine = "regolith:calcium_nitrate_solution", BrineMoles = 0.4235f, WaterPerBrine = 3.52f, LitresPerBrine = 0.19f },
            // The dry salt (Ca(NO3)2, 164.09 g/mol): 100 g is 0.6094 mol and takes all 7.52 waters from the inlet; dissolving gives off 19.4 kJ per mole (formation enthalpies from memory).
            new Salt { Item = ContentRegistry.CalciumNitrateAnhydrousName, Brine = "regolith:calcium_nitrate_solution", BrineMoles = 0.6094f, WaterPerBrine = 7.52f, LitresPerBrine = 0.19f, JoulesPerItem = 11800f },
            // Sodium hydroxide (40.0 g/mol): 109 g dissolve in 100 g of water at 20 C, so 2.04 mol of water per mole; 100 g is 2.5 mol.
            new Salt { Item = ContentRegistry.SodiumHydroxideName, Brine = "regolith:sodium_hydroxide_solution", BrineMoles = 2.5f, WaterPerBrine = 2.04f, LitresPerBrine = 0.0536f },
            // Bischofite (MgCl2.6H2O, 203.3 g/mol): 100 g is 0.4919 mol; the brine carries 9.73 mol of water per mole, 6 of them the crystal's own, so 3.73 are taken from the inlet.
            new Salt { Item = ContentRegistry.BischofiteName, Brine = "regolith:magnesium_chloride_solution", BrineMoles = 0.4919f, WaterPerBrine = 3.73f, LitresPerBrine = 0.202f },
            // Ammonium chloride (53.49 g/mol): 100 g is 1.8695 mol; 7.98 mol of water per mole.
            new Salt { Item = ContentRegistry.AmmoniumChlorideName, Brine = "regolith:ammonium_chloride_solution", BrineMoles = 1.8695f, WaterPerBrine = 7.98f, LitresPerBrine = 0.184f },
            new Salt { Item = ContentRegistry.AmmoniumNitrateName, Brine = "regolith:ammonium_nitrate_solution", BrineMoles = 1.2493f, WaterPerBrine = 2.314f, LitresPerBrine = 0.093f }, // the cold of dissolving is left out, as for the other salts
            // Sodium bromide (102.894 g/mol): 100 g is 0.9719 mol; it dissolves 90.8 g in 100 g of water at 20 C (Lange's, as quoted by Albemarle), so 6.29 mol of water per mole. Litres: 6.29 x 0.018015 plus 0.032 for the salt.
            new Salt { Item = ContentRegistry.SodiumBromideName, Brine = "regolith:sodium_bromide_solution", BrineMoles = 0.9719f, WaterPerBrine = 6.29f, LitresPerBrine = 0.145f },
            // Calcium iodate (Ca(IO3)2, 389.88 g/mol): 100 g is 0.2565 mol; it dissolves 0.24 g in 100 mL of water at 20 C (Wikipedia, Calcium iodate), so 9,017 mol of water per mole of salt: about 42 litres of water for each item. Litres: 9,017 x 0.018015 plus 0.086 for the salt (density 4.52 g/cm3, one source).
            new Salt { Item = ContentRegistry.LautariteName, Brine = "regolith:calcium_iodate_solution", BrineMoles = 0.2565f, WaterPerBrine = 9017f, LitresPerBrine = 162.53f },
            // Perchlorate salt (hydrated calcium perchlorate): 100 g is 0.295 mol; 12 mol of water per mole, what the liquid itself carries and gives off when boiled.
            new Salt { Item = ContentRegistry.PerchlorateName, Brine = "regolith:perchlorate_solution", BrineMoles = 0.295f, WaterPerBrine = 12f, LitresPerBrine = 0.26f },
            // Soda ash (Na2CO3, 105.99 g/mol): 100 g is 0.9435 mol; the soda solution holds 27.4 mol of water per mole (21.5 g per 100 g of water at 20 C), 0.50 L. The monohydrate (124.00 g/mol): 100 g is 0.8065 mol, and
            // its own water is one of the 27.4, so 26.4 are taken from the inlet (the Crystalliser in reverse). Heat of solution not modelled, as for the other salts.
            new Salt { Item = ContentRegistry.SodaAshName, Brine = "regolith:sodium_carbonate_solution", BrineMoles = 0.9435f, WaterPerBrine = 27.4f, LitresPerBrine = 0.50f },
            new Salt { Item = ContentRegistry.SodaMonohydrateName, Brine = "regolith:sodium_carbonate_solution", BrineMoles = 0.8065f, WaterPerBrine = 26.4f, LitresPerBrine = 0.50f },
            // The game's own sodium chloride ice is the same salt as halite, and is treated item for item (by mass an ice item holds far more).
            new Salt { Item = "ItemPureIceLiquidSodiumChloride", Brine = "regolith:sodium_chloride_solution", BrineMoles = 1.71f, WaterPerBrine = 9f, LitresPerBrine = 0.184f });

        public class Hydration
        {
            public string Item;           // calcium sulphate item that takes up water
            public string Product;        // item made
            public float WaterPerItem;    // moles of water taken per item
            public float ProductPerItem;  // product items per item
            public bool Rewet;            // a Crude X item taking its mother liquor's water back up (from the precipitate data, SetRewets)
            public int Hash;
            public int ProductHash;
        }

        /// <summary>Calcium sulphates that set with water: anhydrite (CaSO4) and plaster (CaSO4.1/2 H2O) both become gypsum (CaSO4.2 H2O). Mass is conserved.</summary>
        public static readonly Dictionary<int, Hydration> Hydrations = BuildHydrations(
            new Hydration { Item = ContentRegistry.AnhydriteName, Product = ContentRegistry.GypsumName, WaterPerItem = 1.47f, ProductPerItem = 1.265f }, // 100 g CaSO4 is 0.7345 mol: 1.469 mol of water, 126.5 g of gypsum
            new Hydration { Item = ContentRegistry.PlasterName, Product = ContentRegistry.GypsumName, WaterPerItem = 1.03f, ProductPerItem = 1.186f },
            // Kieserite (MgSO4.H2O, 138.4 g/mol) takes up six more waters to become epsomite (MgSO4.7H2O, 246.5 g/mol): 100 g is 0.7227 mol, 4.336 mol of water, 178.1 g of epsomite.
            new Hydration { Item = ContentRegistry.KieseriteName, Product = ContentRegistry.EpsomiteName, WaterPerItem = 4.336f, ProductPerItem = 1.781f },
            // Bassanite is the same compound as plaster (CaSO4.1/2 H2O) and sets the same way, but as a raw mineral.
            // Slaking: CaO + H2O gives Ca(OH)2. Quicklime (56.08 g/mol): 100 g is 1.783 mol, so 1.783 mol of water and 132.1 g of slaked lime (74.09 g/mol).
            new Hydration { Item = ContentRegistry.QuicklimeName, Product = ContentRegistry.SlakedLimeName, WaterPerItem = 1.783f, ProductPerItem = 1.321f },
            new Hydration { Item = ContentRegistry.BassaniteName, Product = ContentRegistry.GypsumName, WaterPerItem = 1.03f, ProductPerItem = 1.186f });

        /// <summary>
        /// Crude X back to Wet X with water: drying run backwards, so the figures come from the precipitate's entry
        /// (Precipitate.RewetWaterMol, WetPerCrude). Called whenever the precipitates are read.
        /// </summary>
        public static void SetRewets(IEnumerable<Precipitate> precipitates)
        {
            foreach (var old in Hydrations.Where(h => h.Value.Rewet).Select(h => h.Key).ToList()) Hydrations.Remove(old);
            foreach (var p in precipitates)
            {
                var h = new Hydration { Item = p.CrudeItem, Product = p.WetItem, WaterPerItem = p.RewetWaterMol, ProductPerItem = p.WetPerCrude, Rewet = true };
                h.Hash = Animator.StringToHash(h.Item); h.ProductHash = Animator.StringToHash(h.Product);
                Hydrations[h.Hash] = h;
            }
        }

        /// <summary>Acid leach (Phase 6A): an aluminosilicate item dissolved by hydrochloric acid into chloride brines, leaving silica as residue.</summary>
        public class Leach
        {
            public string Item;
            public float HClPerItem;                              // moles of liquid hydrochloric acid used per item
            public float WaterPerItem;                            // moles of water taken from the inlet per item, net of the water the reaction makes
            public (string Brine, float Moles, float Litres)[] Brines;
            public string AcidKey;                                // GasCore liquid acid used, or null for the game's hydrochloric acid
            public Leach Alt;                                     // the same item leached with another acid (used when this one is not on the inlet)
            public string Residue = ContentRegistry.TailingsName; // the silica left behind
            public float ResiduePerItem;
            public string Residue2;                               // a second solid left behind (calcium sulphate as gypsum beside the silica), or null
            public float Residue2PerItem;
            public string With;                                   // a second solid the leach takes (lithium carbonate beside slaked lime), or null
            public float WithPerItem;                             // items of it per item
            public int Hash, ResidueHash, Residue2Hash, WithHash;
            public float LitresPerItem => Brines.Sum(b => b.Moles * b.Litres);
        }

        /// <summary>
        /// Calcined clay (metakaolin, 222 g/mol): Al2Si2O7 + 6 HCl gives 2 AlCl3 + 2 SiO2 + 3 H2O, so 100 g is 0.45 mol, 0.90 mol AlCl3, 2.70 mol HCl and 54 g of silica.
        /// Anorthite (278 g/mol): CaAl2Si2O8 + 8 HCl gives CaCl2 + 2 AlCl3 + 2 SiO2 + 4 H2O, so 100 g is 0.36 mol, 0.72 mol AlCl3, 0.36 mol CaCl2, 2.88 mol HCl, 43 g silica.
        /// The brines carry 16 (AlCl3) and 8 (CaCl2) moles of water per brine mole.
        /// </summary>
        public static readonly Dictionary<int, Leach> Leaches = BuildLeaches(
            new Leach { Item = ContentRegistry.CalcinedClayName, HClPerItem = 2.70f, WaterPerItem = 13.07f, ResiduePerItem = 0.54f,
                        Brines = new[] { ("regolith:aluminium_chloride_solution", 0.901f, 0.33f) },
                        // The sulphate route: Al2Si2O7 + 3 H2SO4 gives Al2(SO4)3 + 2 SiO2 + 3 H2O, so 100 g (0.45 mol) takes 1.35 mol of acid, gives 0.45 mol of aluminium sulphate and 54 g of silica,
                        // and the brine carries 52.2 mol of water per mole (36.4 g per 100 g of water): 0.45 x 52.2 - 1.35 made = 22.14 mol of water taken.
                        Alt = new Leach { Item = ContentRegistry.CalcinedClayName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 1.35f, WaterPerItem = 22.14f, ResiduePerItem = 0.54f,
                                          Brines = new[] { ("regolith:aluminium_sulphate_solution", 0.45f, 0.99f) } } },
            new Leach { Item = ContentRegistry.AnorthiteName, HClPerItem = 2.88f, WaterPerItem = 12.94f, ResiduePerItem = 0.43f,
                        Brines = new[] { ("regolith:aluminium_chloride_solution", 0.719f, 0.33f), ("regolith:calcium_chloride_solution", 0.360f, 0.18f) } },
            // Black ash (Leblanc process) is sodium carbonate and calcium sulphide, 1 : 1 by mole, so 100 g is 0.5614 mol of each. Only the soda dissolves, in about 27.4 mol of water
            // per mole (21.5 g per 100 g of water at 20 C); the calcium sulphide stays behind as the residue: 100 g + 15.38 mol of water gives 59.5 g of soda in solution and 40.5 g of residue.
            // Roasted alunite is potassium sulphate and alumina, 36.3 : 63.7 by mass, so 100 g is 0.2083 mol of K2SO4 and 63.7 g of alumina. Only the potassium sulphate dissolves, in 87.1 mol of water per mole
            // (11.1 g per 100 g of water at 20 C): 100 g + 18.15 mol of water gives 36.3 g in solution and 63.7 g of alumina left behind.
            new Leach { Item = ContentRegistry.RoastedAluniteName, HClPerItem = 0f, WaterPerItem = 18.15f, ResiduePerItem = 0.637f, Residue = ContentRegistry.AluminaName,
                        Brines = new[] { ("regolith:potassium_sulphate_solution", 0.2083f, 1.61f) } },
            // Roasted spodumene (DESIGN-NOTES-LITHIUM.md section 10): a water leach. 100 g holds 0.21265 mol of lithium sulphate (23.4 g) and 76.6 g of HAlSi2O6, which does not dissolve; the sulphate leaves as the pack's lithium sulphate
            // solution (17.5 mol of water per mole, so 3.718 mol of water per item), the residue as tailings (0.766 item).
            new Leach { Item = ContentRegistry.RoastedSpodumeneName, HClPerItem = 0f, WaterPerItem = 3.718f, ResiduePerItem = 0.766f,
                        Brines = new[] { ("regolith:lithium_sulphate_solution", 0.21265f, 0.364f) } },
            // Roasted vanadium ore (Fe2O3 98.07 g and NaVO3 1.93 g in 100 g): a water leach. Only the sodium metavanadate dissolves, 0.01583 mol an item, in the 35.07 mol of water a mole of its
            // solution carries (0.5552 mol of water an item, 0.655 L a mole); the iron(III) oxide stays behind as 0.9807 items of iron ore (an ore item is 100 g of the oxide).
            new Leach { Item = ContentRegistry.RoastedVanadiumOreName, HClPerItem = 0f, WaterPerItem = 0.5552f, ResiduePerItem = 0.9807f, Residue = "ItemIronOre",
                        Brines = new[] { ("regolith:sodium_metavanadate_solution", 0.01583f, 0.655f) } },
            new Leach { Item = ContentRegistry.BlackAshName, HClPerItem = 0f, WaterPerItem = 15.38f, ResiduePerItem = 0.405f, Residue = ContentRegistry.CalciumSulphideName,
                        Brines = new[] { ("regolith:sodium_carbonate_solution", 0.5614f, 0.50f) } },
            // Apatite as fluorapatite (504.3 g/mol), the wet process: Ca5(PO4)3F + 5 H2SO4 + 10 H2O gives 3 H3PO4 + 5 CaSO4.2H2O + HF. 100 g is 0.1983 mol, so it takes 0.9915 mol of sulphuric acid
            // and gives 0.5949 mol of phosphoric acid, 0.1983 mol of liquid hydrogen fluoride and 170.7 g of gypsum (the residue). The phosphoric acid leaves as the pure liquid with its water beside it, a 40 percent mix (8.17 mol of
            // water per mol of acid, 0.196 L per mol), so the inlet water taken is the 4.86 mol in the solution plus the 1.98 mol bound in the gypsum, 6.84 mol.
            new Leach { Item = ContentRegistry.ApatiteName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.9915f, WaterPerItem = 6.843f, ResiduePerItem = 1.707f, Residue = ContentRegistry.GypsumName,
                        Brines = new[] { ("regolith:liquid_phosphoric_acid", 0.5949f, 0.0525f), ("Water", 4.86f, 0.018f), ("halogens:liquid_hydrogen_fluoride", 0.1983f, 0.0202f) }  },
            // Olivine as forsterite (140.7 g/mol): Mg2SiO4 + 2 H2SO4 gives 2 MgSO4 + SiO2 + 2 H2O. 100 g is 0.7108 mol: 1.4216 mol of acid, 1.4216 mol of magnesium sulphate brine (19 mol of water and 0.37 L per brine mole, as the
            // epsomite salt), 42.7 g of silica left as tailings. Water taken from the inlet: 27.0 mol in the brine less the 1.42 mol the reaction makes, 25.59 mol.
            new Leach { Item = ContentRegistry.OlivineName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 1.4216f, WaterPerItem = 25.59f, ResiduePerItem = 0.427f,
                        Brines = new[] { ("regolith:magnesium_sulphate_solution", 1.4216f, 0.37f) },
                        // Hydrochloric route: Mg2SiO4 + 4 HCl gives 2 MgCl2 + SiO2 + 2 H2O. 100 g is 0.7108 mol: 2.8432 mol of acid, 1.4216 mol of magnesium chloride brine (9.73 mol of water each, 13.83 in all), 42.7 g of silica;
                        // water taken 13.83 less the 1.42 mol the reaction makes, 12.41 mol.
                        Alt = new Leach { Item = ContentRegistry.OlivineName, HClPerItem = 2.8432f, WaterPerItem = 12.41f, ResiduePerItem = 0.427f,
                                          Brines = new[] { ("regolith:magnesium_chloride_solution", 1.4216f, 0.202f) } } },
            // Augite as diopside (CaMgSi2O6, 216.55 g/mol): CaMgSi2O6 + 2 H2SO4 gives CaSO4.2H2O + MgSO4 + 2 SiO2 (no free water: the two waters of the gypsum are the two the acid brings). 100 g is 0.4618 mol:
            // 0.9235 mol of acid, 0.4618 mol of magnesium sulphate brine (19 mol of water and 0.37 L per brine mole, as the epsomite salt), 79.5 g of gypsum (172.17 g/mol) as the second residue and 55.5 g of silica as tailings.
            // Water taken from the inlet is the 8.774 mol carried in the brine. Calcium sulphate is nearly insoluble (about 2 g/L), so all of it is taken to settle out as gypsum, as in the apatite leach.
            new Leach { Item = ContentRegistry.AugiteName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.9235f, WaterPerItem = 8.774f, ResiduePerItem = 0.5549f,
                        Residue2 = ContentRegistry.GypsumName, Residue2PerItem = 0.7950f,
                        Brines = new[] { ("regolith:magnesium_sulphate_solution", 0.4618f, 0.37f) },
                        // Hydrochloric route: CaMgSi2O6 + 4 HCl gives CaCl2 + MgCl2 + 2 SiO2 + 2 H2O. 100 g is 0.4618 mol: 1.8471 mol of acid, 0.4618 mol each of calcium chloride brine (8 mol of water each, 0.18 L)
                        // and magnesium chloride brine (9.73 mol of water each, 0.202 L), 55.5 g of silica; water taken 8.19 in the brines less the 0.92 mol the reaction makes, 7.26 mol.
                        Alt = new Leach { Item = ContentRegistry.AugiteName, HClPerItem = 1.8471f, WaterPerItem = 7.263f, ResiduePerItem = 0.5549f,
                                          Brines = new[] { ("regolith:calcium_chloride_solution", 0.4618f, 0.18f), ("regolith:magnesium_chloride_solution", 0.4618f, 0.202f) } } },
            // Orthopyroxene as enstatite (MgSiO3, 100.39 g/mol): MgSiO3 + H2SO4 gives MgSO4 + SiO2 + H2O. 100 g is 0.9961 mol: 0.9961 mol of acid, 0.9961 mol of magnesium sulphate brine (19 mol of water and 0.37 L per brine mole,
            // as the epsomite salt), 59.85 g of silica left as tailings. Water taken from the inlet: 18.93 mol in the brine less the 1.00 mol the reaction makes, 17.93 mol.
            new Leach { Item = ContentRegistry.OrthopyroxeneName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.9961f, WaterPerItem = 17.93f, ResiduePerItem = 0.5985f,
                        Brines = new[] { ("regolith:magnesium_sulphate_solution", 0.9961f, 0.37f) },
                        // Hydrochloric route: MgSiO3 + 2 HCl gives MgCl2 + SiO2 + H2O. 100 g is 0.9961 mol: 1.9923 mol of acid, 0.9961 mol of magnesium chloride brine (9.73 mol of water each, 9.69 in all), 59.85 g of silica;
                        // water taken 9.69 less the 1.00 mol the reaction makes, 8.70 mol.
                        Alt = new Leach { Item = ContentRegistry.OrthopyroxeneName, HClPerItem = 1.9923f, WaterPerItem = 8.70f, ResiduePerItem = 0.5985f,
                                          Brines = new[] { ("regolith:magnesium_chloride_solution", 0.9961f, 0.202f) } } },
            // Serpentine (277.1 g/mol): Mg3Si2O5(OH)4 + 3 H2SO4 gives 3 MgSO4 + 2 SiO2 + 5 H2O. 100 g is 0.3609 mol: 1.0826 mol of acid and of brine, 43.4 g of silica; water taken 20.57 less 1.80 made, 18.77 mol.
            new Leach { Item = ContentRegistry.SerpentineName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 1.0826f, WaterPerItem = 18.77f, ResiduePerItem = 0.4336f,
                        Brines = new[] { ("regolith:magnesium_sulphate_solution", 1.0826f, 0.37f) },
                        // Hydrochloric route: Mg3Si2O5(OH)4 + 6 HCl gives 3 MgCl2 + 2 SiO2 + 5 H2O. 100 g is 0.3609 mol: 2.1652 mol of acid, 1.0826 mol of brine (10.53 mol of water), 43.4 g of silica; water taken 10.53 less 1.80 made, 8.73 mol.
                        Alt = new Leach { Item = ContentRegistry.SerpentineName, HClPerItem = 2.1652f, WaterPerItem = 8.73f, ResiduePerItem = 0.4336f,
                                          Brines = new[] { ("regolith:magnesium_chloride_solution", 1.0826f, 0.202f) } } },
            // Albite (NaAlSi3O8, 262.2 g/mol), hot concentrated acid: 2 NaAlSi3O8 + 4 H2SO4 gives Na2SO4 + Al2(SO4)3 + 6 SiO2 + 4 H2O. 100 g is 0.3814 mol: 0.7627 mol of acid, 0.1907 mol each of the two brines
            // (52.2 and 40.4 mol of water per brine mole), 68.7 g of silica. Water taken: 9.95 + 7.70 in the brines, less the 0.76 mol made, 16.89 mol.
            new Leach { Item = ContentRegistry.AlbiteName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.7627f, WaterPerItem = 16.89f, ResiduePerItem = 0.6874f,
                        Brines = new[] { ("regolith:aluminium_sulphate_solution", 0.1907f, 0.99f), ("regolith:sodium_sulphate_solution", 0.1907f, 0.737f) } },
            // Orthoclase (KAlSi3O8, 278.3 g/mol): 2 KAlSi3O8 + 4 H2SO4 gives K2SO4 + Al2(SO4)3 + 6 SiO2 + 4 H2O. 100 g is 0.3593 mol: 0.7186 mol of acid, 0.1796 mol each of aluminium sulphate (52.2 mol of water per
            // mole) and potassium sulphate (87.1), 64.8 g of silica. Water taken: 9.38 + 15.65, less the 0.72 mol made, 24.31 mol.
            new Leach { Item = ContentRegistry.OrthoclaseName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.7186f, WaterPerItem = 24.31f, ResiduePerItem = 0.6476f,
                        Brines = new[] { ("regolith:aluminium_sulphate_solution", 0.1796f, 0.99f), ("regolith:potassium_sulphate_solution", 0.1796f, 1.61f) } },
            // Causticising (two solids): Li2CO3 + Ca(OH)2 gives 2 LiOH + CaCO3, in the dilute liquor it really needs (about 77 waters per mole of Li2CO3, 10 g/L Li) and with 88 % conversion. Per item of
            // slaked lime (1.3497 mol) with 0.9973 items of lithium carbonate: 2.3755 mol of lithium hydroxide solution, the 12 % unconverted carbonate staying dissolved (0.162 mol of its solution), 29.27 mol
            // of free water, 1.1888 Limestone and the unconverted 0.12 Slaked Lime. Water taken: 103.93 mol. The reaction's 21 kJ/mol and its 30 C are not modelled.
            new Leach { Item = ContentRegistry.SlakedLimeName, With = ContentRegistry.LithiumCarbonateName, WithPerItem = 0.9973f, HClPerItem = 0f, WaterPerItem = 103.93f,
                        Residue = ContentRegistry.LimestoneName, ResiduePerItem = 1.1888f, Residue2 = ContentRegistry.SlakedLimeName, Residue2PerItem = 0.12f,
                        Brines = new[] { ("regolith:lithium_hydroxide_solution", 2.3755f, 0.188f), ("regolith:lithium_carbonate_solution", 0.162f, 5.59f), ("Water", 29.27f, 0.018f) } },
            // Alumina route B, step 2 (the alkaline leach): the sinter (CaAl2O4 + 2 Ca2SiO4, 502.5 g per formula unit) is leached with sodium carbonate solution: CaAl2O4 + Na2CO3 gives 2 NaAlO2 + CaCO3.
            // 100 g of sinter holds 0.199 mol of CaAl2O4, so it takes 0.199 mol of soda solution (one brine mole is one Na2CO3 with 27.4 mol of water), gives 0.398 mol of sodium aluminate liquor (14.0 mol of water per mole,
            // 5.57 in all, of which 5.45 came with the soda) and leaves 88.5 g of calcium carbonate and silicate as tailings. Water taken from the inlet: 0.12 mol (a little water must be on the inlet).
            new Leach { Item = ContentRegistry.AluminateSinterName, AcidKey = "regolith:sodium_carbonate_solution", HClPerItem = 0.199f, WaterPerItem = 0.12f, ResiduePerItem = 0.8847f,
                        Brines = new[] { ("regolith:sodium_aluminate_solution", 0.398f, 0.2532f) } });

        /// <summary>The poppy chain's leach (Mining/PoppyChain.cs), added once the Gardens mod is known to be there: a 100 g item of straw holds 0.10 mol of the invented base B and 70 g of plant matter; B and sulphuric acid make the
        /// salt (2 B + H2SO4 gives (BH)2SO4, 0.05 mol, 34.9 g) and as much acid again stays free, 0.10 mol of acid in all. 0.05 mol of the acidified extract (2,237.34 g/mol, with 80 waters) carries 4 mol of water. In: 100 g
        /// straw, 9.81 g acid, 72.06 g water = 181.87 g. Out: 111.87 g of extract and 70 g of plant matter, as 0.7 of an item of Biomass.</summary>
        public static void AddPoppy()
        {
            var leach = new Leach { Item = Murk.Regolith.Mining.PoppyChain.StrawName, AcidKey = "regolith:liquid_sulphuric_acid", HClPerItem = 0.10f, WaterPerItem = 4.0f,
                                    Residue = Murk.Regolith.Mining.PoppyChain.BiomassName, ResiduePerItem = Murk.Regolith.Mining.PoppyChain.BiomassPerStraw,
                                    Brines = new[] { (Murk.Regolith.Mining.PoppyChain.AcidExtract, Murk.Regolith.Mining.PoppyChain.ExtractMolPerStraw, Murk.Regolith.Mining.PoppyChain.ExtractLitresPerMol) } };
            leach.Hash = Animator.StringToHash(leach.Item);
            leach.ResidueHash = Animator.StringToHash(leach.Residue);
            Leaches[leach.Hash] = leach;
        }

        private static Dictionary<int, Leach> BuildLeaches(params Leach[] list)
        {
            foreach (var l in list)
                for (var x = l; x != null; x = x.Alt) { x.Hash = Animator.StringToHash(x.Item); x.ResidueHash = Animator.StringToHash(x.Residue); x.Residue2Hash = x.Residue2 == null ? 0 : Animator.StringToHash(x.Residue2); x.WithHash = x.With == null ? 0 : Animator.StringToHash(x.With); }
            return list.ToDictionary(l => l.Hash);
        }

        private static Dictionary<int, Hydration> BuildHydrations(params Hydration[] list)
        {
            foreach (var h in list) { h.Hash = Animator.StringToHash(h.Item); h.ProductHash = Animator.StringToHash(h.Product); }
            return list.ToDictionary(h => h.Hash);
        }

        private static Dictionary<int, Salt> Build(params Salt[] salts)
        {
            foreach (var s in salts) s.Hash = Animator.StringToHash(s.Item);
            return salts.ToDictionary(s => s.Hash);
        }

        /// <summary>Per tank: salt items waiting to dissolve, by item hash.</summary>
        public class State
        {
            [JsonProperty("charges")] public Dictionary<int, float> Charges = new Dictionary<int, float>();
            [JsonProperty("pending")] public Dictionary<int, float> Pending = new Dictionary<int, float>();   // product item hash -> items ready to leave
            [JsonIgnore] public float LogClock;
            [JsonIgnore] public float Total { get { lock (this) return Charges.Values.Sum(); } }
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, Thing> Instances = new Dictionary<long, Thing>();
        private static float _nextOut;

        /// <summary>Main thread: send the finished products (gypsum from hydrating) out of each tank's outlet, a stack at a time.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Time.unscaledTime < _nextOut) return;
            _nextOut = Time.unscaledTime + 1f;
            List<KeyValuePair<long, Thing>> tanks;
            lock (States) tanks = Instances.ToList();
            foreach (var kv in tanks)
            {
                var machine = kv.Value;
                if (machine == null || machine.ThingTransform == null) continue;
                State state;
                lock (States) States.TryGetValue(kv.Key, out state);
                if (state == null) continue;

                int product = 0;
                float items = 0f;
                lock (state)
                {
                    bool done = state.Charges.Values.Sum() <= 1e-3f;
                    foreach (var p in state.Pending.ToList())
                    {
                        float v = p.Value;
                        // A part item waits for the next batch: rounding it up would make matter out of nothing.
                        if (done && v >= 0.999f && v < 1f) state.Pending[p.Key] = v = 1f;
                        if (!FullStacks.Waits(machine, p.Key, v) && v >= 1f && v > items) { items = v; product = p.Key; }
                    }
                }
                if (product == 0) continue;

                var prefab = Prefab.Find<Ore>(product);
                if (prefab == null) { lock (state) state.Pending.Remove(product); continue; }
                // Out through the machine's export port (slot, doors, chute connection: RegolithExport); 0 means the output is busy, so it waits.
                int qty = RegolithExport.Send(machine, prefab, items);
                if (qty <= 0) continue;
                FullStacks.Sent(machine, product);
                lock (state) { state.Pending.TryGetValue(product, out var now); state.Pending[product] = Mathf.Max(0f, now - qty); }   // off what waits now: the chemistry may have added since
                Plugin.Debug($"Leach Tank {kv.Key}: sent out {qty} {prefab.PrefabName}.");
            }
        }


        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                Instances[t.ReferenceId] = t;
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot()
        {
            lock (States) return new Dictionary<long, State>(States);
        }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }
    }

    /// <summary>The vanilla purifier needs charcoal to run and would also pass water through; never operable for the Leach Tank.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "IsOperable", MethodType.Getter)]
    internal static class LeachTankNotAPurifierPatch
    {
        private static bool Prefix(WaterPurifier __instance, ref bool __result)
        {
            if (!LeachTank.Is(__instance) && !PrecastPlant.Is(__instance)) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>Items, on the server tick: salts are taken into the charge; anything else goes back out as residue.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "OnServerImportTick")]
    internal static class LeachTankImportPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!LeachTank.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted) return false;

            if (__instance.IsNextImportReady) __instance.TryChuteImport();
            bool waiting = FeedBinHold.Waiting(__instance, __instance.ImportSlot); // a refused item sits in the open bin: do not shut the door on it
            if (!waiting && __instance.CanBeginImport) OnServer.Interact(__instance.InteractImport, 1);

            if (__instance.IsImportClosed)
            {
                var thing = __instance.ImportingThing;
                if (waiting) OnServer.Interact(__instance.InteractImport, 0);
                else if (thing != null) Handle(__instance, thing);
                else OnServer.Interact(__instance.InteractImport, 0);
            }
            if (!__instance.OnOff) OnServer.Interact(__instance.InteractImport, 0);
            return false;
        }

        internal static void Handle(WaterPurifier tank, DynamicThing thing)
        {
            var state = LeachTank.For(tank);
            if (LeachTank.Hydrations.TryGetValue(thing.PrefabHash, out var hydrate))
            {
                float hqty = thing is Stackable hstack ? hstack.Quantity : 1f;
                float hroom = LeachTankTuning.ChargeCap - state.Total;
                if (hroom < 1f) { FeedBinHold.Refuse(tank, tank.InteractImport, thing, Loc.T("RegolithLeachRefuseTankFull", "the tank is full"), 20); return; }
                int htake = Mathf.FloorToInt(Mathf.Min(hqty, hroom));
                lock (state)
                {
                    state.Charges.TryGetValue(hydrate.Hash, out var hhave);
                    state.Charges[hydrate.Hash] = hhave + htake;
                }
                if (htake >= hqty || !(thing is Stackable hs)) OnServer.Destroy(thing);
                else hs.SetQuantity((int)(hqty - htake));
                Plugin.Debug($"Leach Tank {tank.ReferenceId}: took {htake} {thing.PrefabName} to hydrate (charge {state.Total:0.#} / {LeachTankTuning.ChargeCap:0}).");
            }
            else if (LeachTank.Leaches.TryGetValue(thing.PrefabHash, out var leach))
            {
                float lqty = thing is Stackable lstack ? lstack.Quantity : 1f;
                float lroom = LeachTankTuning.ChargeCap - state.Total;
                if (lroom < 1f) { FeedBinHold.Refuse(tank, tank.InteractImport, thing, Loc.T("RegolithLeachRefuseTankFull", "the tank is full"), 20); return; }
                int ltake = Mathf.FloorToInt(Mathf.Min(lqty, lroom));
                lock (state)
                {
                    state.Charges.TryGetValue(leach.Hash, out var lhave);
                    state.Charges[leach.Hash] = lhave + ltake;
                }
                if (ltake >= lqty || !(thing is Stackable ls)) OnServer.Destroy(thing);
                else ls.SetQuantity((int)(lqty - ltake));
                Plugin.Debug($"Leach Tank {tank.ReferenceId}: took {ltake} {thing.PrefabName} to leach with acid (charge {state.Total:0.#} / {LeachTankTuning.ChargeCap:0}).");
            }
            else if (LeachTank.Salts.TryGetValue(thing.PrefabHash, out var salt))
            {
                float qty = thing is Stackable stack ? stack.Quantity : 1f;
                float room = LeachTankTuning.ChargeCap - state.Total;
                if (room < 1f) { FeedBinHold.Refuse(tank, tank.InteractImport, thing, Loc.T("RegolithLeachRefuseTankFull", "the tank is full"), 20); return; } // full: it waits in the OPEN bin and is tried again (behind the shut door it locked the bin)
                int take = Mathf.FloorToInt(Mathf.Min(qty, room));
                lock (state)
                {
                    state.Charges.TryGetValue(salt.Hash, out var have);
                    state.Charges[salt.Hash] = have + take;
                }
                if (take >= qty || !(thing is Stackable s)) OnServer.Destroy(thing);
                else s.SetQuantity((int)(qty - take));
                Plugin.Debug($"Leach Tank {tank.ReferenceId}: took {take} {thing.PrefabName} (charge {state.Total:0.#} / {LeachTankTuning.ChargeCap:0}).");
            }
            else
            {
                // Residue (gypsum barely dissolves) and anything else stays in the bin, with the bin open, as on the game's own machines.
                // It used to be thrown out of the feed side (refused inputs flew out sideways).
                Plugin.Debug($"Leach Tank {tank.ReferenceId}: {thing.PrefabName} does not dissolve or set; left in the open bin.");
                FeedBinHold.Refuse(tank, tank.InteractImport, thing, Loc.T("RegolithLeachRefuseNoReaction", "it does not dissolve or set"), 0);
            }
        }
    }

    /// <summary>
    /// The vanilla purifier re-opens its door the moment it closes on anything but charcoal, which spat salt back out before the
    /// server tick could take it. Take the item right after that happens.
    /// </summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnImportClosingComplete))]
    internal static class LeachTankClosedPatch
    {
        private static void Postfix(WaterPurifier __instance)
        {
            if (!LeachTank.Is(__instance) || !GameManager.RunSimulation) return;
            var thing = __instance.ImportingThing;
            if (thing != null) LeachTankImportPatch.Handle(__instance, thing);
        }
    }

    /// <summary>The purifier's Error light means "no charcoal". For the Leach Tank it only means the connections or build are not ready.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.AssessError))]
    internal static class LeachTankErrorPatch
    {
        private static bool Prefix(WaterPurifier __instance)
        {
            if (!LeachTank.Is(__instance) && !PrecastPlant.Is(__instance)) return true;
            // The Precast Plant has no liquid output (its connection was converted into the chute output), so it only needs the water inlet.
            bool needsOutput = !PrecastPlant.Is(__instance);
            bool ready = __instance.InputNetwork != null && (!needsOutput || __instance.OutputNetwork != null) && __instance.IsStructureCompleted; // not IsInputValid: it flickers while the network processes events
            if (GameManager.RunSimulation && __instance.HasErrorState && __instance.Error == 0 && !ready)
                OnServer.Interact(__instance.InteractError, 1);
            else if ((GameManager.RunSimulation && __instance.HasErrorState && __instance.Error == 1 && ready) || !__instance.OnOff || !__instance.Powered)
                OnServer.Interact(__instance.InteractError, 0);
            return false;
        }
    }

    /// <summary>The info panel says it needs charcoal; replace that with what the tank is doing.</summary>
    [HarmonyPatch(typeof(WaterPurifier), "GetInfoPanelOperationText")]
    internal static class LeachTankPanelPatch
    {
        private static void Postfix(WaterPurifier __instance, ref StringBuilder __result)
        {
            if (!LeachTank.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.IsClient) { __result = new StringBuilder(Murk.Regolith.Multiplayer.ClientNote); return; }
            __result = new StringBuilder(LeachTankText.Summary(__instance));
        }
    }

    /// <summary>The same summary anywhere on the machine, not only over its screen (and when it is unpowered).</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class LeachTankTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!LeachTank.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            RegolithText.Append(ref __result, LeachTankText.Summary(__instance));
        }
    }

    internal static class LeachTankText
    {
        /// <summary>What is in the tank by item, what is waiting to leave by item, and why nothing is happening when nothing is.</summary>
        public static string Summary(Thing tank)
        {
            var state = LeachTank.For(tank);
            var sb = new StringBuilder();
            float total;
            lock (state)
            {
                total = state.Total;
                var dissolving = state.Charges.Where(c => LeachTank.Salts.ContainsKey(c.Key)).ToList();
                var hydrating = state.Charges.Where(c => LeachTank.Hydrations.TryGetValue(c.Key, out var hy) && !hy.Rewet).ToList();
                var rewetting = state.Charges.Where(c => LeachTank.Hydrations.TryGetValue(c.Key, out var rw) && rw.Rewet).ToList();
                var leaching = state.Charges.Where(c => LeachTank.Leaches.ContainsKey(c.Key)).ToList();
                sb.Append(Loc.T("RegolithLeachCharge", "Charge {0:0.#} / {1:0} items", total, LeachTankTuning.ChargeCap));
                string d = RegolithText.List(dissolving), h = RegolithText.List(hydrating);
                if (d.Length > 0) sb.Append(Loc.T("RegolithLeachDissolving", "\nDissolving into brine: {0}", d));
                if (h.Length > 0) sb.Append(Loc.T("RegolithLeachSettingGypsum", "\nSetting to gypsum: {0}", h));
                string r = RegolithText.List(rewetting);
                if (r.Length > 0) sb.Append(Loc.T("RegolithLeachRewetting", "\nRe-wetting: {0}", r));
                string lc = RegolithText.List(leaching);
                if (lc.Length > 0) sb.Append(Loc.T("RegolithLeachLeaching", "\nLeaching: {0}", lc));
                if (d.Length == 0 && h.Length == 0 && r.Length == 0 && lc.Length == 0) sb.Append(Loc.T("RegolithLeachEmpty", "\nEmpty"));
                string leaving = RegolithText.List(state.Pending);
                if (leaving.Length > 0) sb.Append(Loc.T("RegolithLeachWaitingToLeave", "\nWaiting to leave: {0}", leaving));
            }
            string why = Stalled(tank as WaterPurifier, total);
            if (why != null) sb.Append("\n" + why);
            string inBin = FeedBinHold.Describe(tank);
            if (inBin != null) sb.Append("\n" + inBin);
            return sb.ToString();
        }

        private static string Stalled(WaterPurifier tank, float total)
        {
            if (tank == null) return null;
            try
            {
                if (!tank.IsStructureCompleted) return null;
                if (tank.InputNetwork == null) return Loc.T("RegolithLeachNoWaterPipe", "No water pipe on the inlet.");
                if (tank.OutputNetwork == null) return Loc.T("RegolithLeachNoBrinePipe", "No brine pipe on the outlet.");
                if (total < 0.05f) return null;
                if (!tank.OnOff) return Loc.T("RegolithCommonSwitchedOff", "Switched off.");
                if (!tank.Powered) return Loc.T("RegolithCommonNoPower", "No power.");
                var input = tank.InputNetwork.Atmosphere; var output = tank.OutputNetwork.Atmosphere;
                if (input == null || input.GasMixture.Water.Quantity.ToFloat() < 0.5f) return Loc.T("RegolithLeachWaitingForWater", "Waiting for water on the inlet.");
                if (output != null && (output.PressureGassesAndLiquids.ToFloat() > LeachTankTuning.MaxOutputKPa || 0.9f * output.Volume.ToFloat() - output.TotalVolumeLiquids.ToFloat() <= 0.001f))
                    return Loc.T("RegolithLeachBrinePipeFull", "Brine pipe full");
            }
            catch { /* a network changing under us: say nothing this frame */ }
            return null;
        }
    }

    /// <summary>Dissolving, on the atmosphere tick: water from the liquid input becomes brine on the liquid output.</summary>
    [HarmonyPatch(typeof(WaterPurifier), nameof(WaterPurifier.OnAtmosphericTick))]
    internal static class LeachTankDissolvePatch
    {
        /// <summary>Moles of the leach's acid on the inlet: the game's hydrochloric acid, or a GasCore liquid acid by key.</summary>
        internal static float AcidOnInlet(Atmosphere input, LeachTank.Leach leach)
        {
            if (leach.HClPerItem <= 0f) return float.MaxValue;
            return leach.AcidKey == null ? input.GasMixture.LiquidHydrochloricAcid.Quantity.ToFloat() : GasCoreGas.Moles(input, leach.AcidKey);
        }

        /// <summary>
        /// Dissolving a soluble salt in water is quick, so it goes by the liquor made (LeachTankTuning.DissolveLitresPerTick), taking as many items a tick as that needs: how much a recipe puts out
        /// no longer depends on how little water it takes. A recipe so dilute that the item rate alone already makes more liquor than that (calcium iodate: about 42 litres an item) keeps the item rate,
        /// so nothing runs slower than before. Acid leaches are reactions and keep the item rate.
        /// </summary>
        private static bool DissolvesByFlow(float litresPerItem, float dt) => litresPerItem * LeachTankTuning.ItemsPerSecond * dt < LeachTankTuning.DissolveLitresPerTick;

        private static void Postfix(WaterPurifier __instance)
        {
            if (!LeachTank.Is(__instance) || !__instance.IsStructureCompleted) return;
            var state = LeachTank.For(__instance);
            if (state.Charges.Count == 0) return;
            if (!__instance.OnOff || !__instance.Powered) return;

            var input = __instance.InputNetwork?.Atmosphere;
            var output = __instance.OutputNetwork?.Atmosphere;
            if (input == null || output == null) return;

            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
            lock (input)
            lock (output)
            lock (state)
            {
                float budget = LeachTankTuning.ItemsPerSecond * dt; // items reacted this tick at most: setting plasters and acid leaches
                float waterFlow = LeachTankTuning.DissolveLitresPerTick; // liquor made this tick by plain dissolving and water leaches: as many items as it takes
                // Brine is a liquid: it takes up volume, and a liquid pipe that is overfilled goes to enormous pressure. Leave 10% free
                // and move at most a modest volume per tick, like the vanilla purifier does.
                float freeLitres = 0.9f * output.Volume.ToFloat() - output.TotalVolumeLiquids.ToFloat();
                float flowLitres = Mathf.Min(LeachTankTuning.FlowLitresPerTick, freeLitres);
                if (flowLitres <= 0.001f || output.PressureGassesAndLiquids.ToFloat() > LeachTankTuning.MaxOutputKPa) return;
                foreach (var hash in state.Charges.Keys.ToList())
                {
                    if (budget <= 1e-6f && waterFlow <= 1e-6f) break;
                    float items = state.Charges[hash];
                    if (items > 0f && LeachTank.Hydrations.TryGetValue(hash, out var hyd))
                    {
                        float hwater = input.GasMixture.Water.Quantity.ToFloat();
                        float hn = Mathf.Min(items, budget, hwater * 0.95f / hyd.WaterPerItem);
                        if (hn <= 1e-5f) continue; // no water: it waits
                        input.GasMixture.Water.Remove(new MoleQuantity(hn * hyd.WaterPerItem));
                        state.Charges[hash] = items - hn;
                        state.Pending.TryGetValue(hyd.ProductHash, out var made);
                        state.Pending[hyd.ProductHash] = made + hn * hyd.ProductPerItem;
                        budget -= hn;
                        continue;
                    }
                    if (items > 0f && LeachTank.Leaches.TryGetValue(hash, out var leach))
                    {
                        // The acid that is on the inlet: the game's hydrochloric acid, or the item's alternative (sulphuric acid) when there is none of it.
                        var useLeach = leach;
                        if (useLeach.HClPerItem > 0f && AcidOnInlet(input, useLeach) < 0.05f && leach.Alt != null && AcidOnInlet(input, leach.Alt) >= 0.05f) useLeach = leach.Alt;
                        float acid = AcidOnInlet(input, useLeach);
                        float lwater = input.GasMixture.Water.Quantity.ToFloat();
                        float acidLimit = useLeach.HClPerItem > 0f ? acid * 0.95f / useLeach.HClPerItem : float.MaxValue; // a water leach (black ash) needs no acid
                        bool byFlow = useLeach.HClPerItem <= 0f && DissolvesByFlow(useLeach.LitresPerItem, dt);
                        float allowed = byFlow ? waterFlow / Mathf.Max(0.001f, useLeach.LitresPerItem) : budget;
                        float ln = Mathf.Min(items, allowed, acidLimit, lwater * 0.95f / Mathf.Max(0.01f, useLeach.WaterPerItem), flowLitres / Mathf.Max(0.001f, useLeach.LitresPerItem));
                        float withHeld = 0f;
                        if (useLeach.With != null) { state.Charges.TryGetValue(useLeach.WithHash, out withHeld); ln = Mathf.Min(ln, withHeld / useLeach.WithPerItem); }
                        if (ln <= 1e-5f) continue; // no acid, water or second solid: it waits
                        if (useLeach.With != null) state.Charges[useLeach.WithHash] = withHeld - ln * useLeach.WithPerItem;
                        if (useLeach.HClPerItem > 0f)
                        {
                            if (useLeach.AcidKey == null) input.GasMixture.LiquidHydrochloricAcid.Remove(new MoleQuantity(ln * useLeach.HClPerItem));
                            else GasCoreGas.Remove(input, useLeach.AcidKey, ln * useLeach.HClPerItem);
                        }
                        input.GasMixture.Water.Remove(new MoleQuantity(ln * useLeach.WaterPerItem));
                        float lkelvin = input.Temperature.ToFloat();
                        if (!(lkelvin > 1f)) lkelvin = 293.15f;
                        foreach (var b in useLeach.Brines) Gases.Add(output, b.Brine, ln * b.Moles, lkelvin); // a GasCore liquid or the game's water
                        state.Charges[hash] = items - ln;
                        state.Pending.TryGetValue(useLeach.ResidueHash, out var lmade);
                        state.Pending[useLeach.ResidueHash] = lmade + ln * useLeach.ResiduePerItem;
                        if (useLeach.Residue2 != null)
                        {
                            state.Pending.TryGetValue(useLeach.Residue2Hash, out var lmade2);
                            state.Pending[useLeach.Residue2Hash] = lmade2 + ln * useLeach.Residue2PerItem;
                        }
                        if (byFlow) waterFlow -= ln * useLeach.LitresPerItem; else budget -= ln;
                        flowLitres -= ln * useLeach.LitresPerItem;
                        continue;
                    }
                    if (items <= 0f || !LeachTank.Salts.TryGetValue(hash, out var salt)) continue;
                    // A salt that is the second solid of a leach whose first solid is in the tank is kept for that reaction instead of dissolving.
                    if (LeachTank.Leaches.Values.Any(l => l.WithHash == hash && state.Charges.TryGetValue(l.Hash, out var first) && first > 1e-4f)) continue;

                    float water = input.GasMixture.Water.Quantity.ToFloat();
                    float perItemWater = salt.BrineMoles * salt.WaterPerBrine;
                    float litresPerItem = Mathf.Max(0.001f, salt.BrineMoles * salt.LitresPerBrine);
                    bool quick = DissolvesByFlow(litresPerItem, dt);
                    float n = Mathf.Min(items, quick ? waterFlow / litresPerItem : budget, water * 0.95f / perItemWater, flowLitres / litresPerItem);
                    if (n <= 1e-5f) continue; // no water: nothing dissolves

                    input.GasMixture.Water.Remove(new MoleQuantity(n * perItemWater));
                    float kelvin = input.Temperature.ToFloat();
                    if (!(kelvin > 1f)) kelvin = 293.15f; // an empty network reads 0 K
                    GasCoreGas.Add(output, salt.Brine, n * salt.BrineMoles, kelvin);
                    if (salt.JoulesPerItem > 0f) output.GasMixture.AddEnergy(new MoleEnergy(n * salt.JoulesPerItem));
                    state.Charges[hash] = items - n;
                    if (quick) waterFlow -= n * litresPerItem; else budget -= n;
                    flowLitres -= n * litresPerItem;
                }
                foreach (var key in state.Charges.Where(kv => kv.Value <= 1e-4f).Select(kv => kv.Key).ToList()) state.Charges.Remove(key);

                state.LogClock += dt;
                if (state.LogClock >= 10f && Settings.VerboseMachineLogging.Value)
                {
                    state.LogClock = 0f;
                    Plugin.Debug($"Leach Tank {__instance.ReferenceId}: charge {state.Total:0.##} items, input water {input.GasMixture.Water.Quantity.ToFloat():0.#} mol.");
                }
            }
        }
    }

    internal static class LeachTankTuning
    {
        public static float ItemsPerSecond = 0.5f;   // salt items dissolved per second at most
        public static float ChargeCap = 60f;         // salt items held before the door stops taking more
        public static float FlowLitresPerTick = 0.5f; // brine volume made per tick at most, whatever the recipe
        public static float DissolveLitresPerTick = 0.25f; // liquor plain dissolving and water leaches aim to make a tick (the Crystalliser's intake)
        public static float MaxOutputKPa = 2000f;     // stop while the output pipe is above this pressure
    }
}
