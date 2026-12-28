using System;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Phase 1a placeholder prefabs: runtime copies of vanilla ones, added to the source list just before the game
    /// registers prefabs (the same moment LaunchPadBooster uses). Meshes come later (Art assets tab).
    /// </summary>
    internal static class ContentRegistry
    {
        public const string StoneName = "ItemRegolithStone";
        public const string SoilCanName = "ItemRegolithSoilCan";

        public const string RockCrusherName = "StructureRegolithRockCrusher";
        public const string RockCrusherKitName = "ItemKitRegolithRockCrusher";
        public const string TrommelName = "StructureRegolithTrommel";
        public const string TrommelKitName = "ItemKitRegolithTrommel";
        public const string LimestoneName = "ItemRegolithLimestone";
        public const string QuicklimeName = "ItemRegolithQuicklime";
        public const string KilnName = "StructureRegolithBasicKiln";
        public const string KilnKitName = "ItemKitRegolithBasicKiln";
        public const string SpoilTipName = "StructureRegolithSpoilTip";
        public const string SpoilTipKitName = "ItemKitRegolithSpoilTip";
        public const string PozzolanName = "ItemRegolithPozzolan";
        public const string GypsumName = "ItemRegolithGypsum";
        public const string PlasterName = "ItemRegolithPlaster";
        public const string AnhydriteName = "ItemRegolithAnhydrite";
        public const string EpsomiteName = "ItemRegolithEpsomite";
        public const string MagnesiumSulphateName = "ItemRegolithMagnesiumSulphate";
        public const string HaliteName = "ItemRegolithHalite";
        public const string PyriteName = "ItemRegolithPyrite";
        public const string TroiliteName = "ItemRegolithTroilite";
        public const string LeachTankName = "StructureRegolithLeachTank";
        public const string LeachTankKitName = "ItemKitRegolithLeachTank";
        public const string CrystalliserName = "StructureRegolithCrystalliser";
        public const string CrystalliserKitName = "ItemKitRegolithCrystalliser";
        public const string PrecipitationTankName = "StructureRegolithPrecipitationTank";
        public const string PrecipitationTankKitName = "ItemKitRegolithPrecipitationTank";
        public const string BeltFilterName = "StructureRegolithBeltFilter";
        public const string BeltFilterMirroredName = "StructureRegolithBeltFilterMirrored";
        public const string BeltFilterKitName = "ItemKitRegolithBeltFilter";
        public const string PaddleDryerName = "StructureRegolithPaddleDryer";                 // the built hand: feed on the left, dry product out on the right, seen from the front
        public const string PaddleDryerMirroredName = "StructureRegolithPaddleDryerMirrored";
        public const string PaddleDryerKitName = "ItemKitRegolithPaddleDryer";
        public const string NutrientDoserName = "StructureRegolithNutrientDoser";
        public const string NutrientDoserKitName = "ItemKitRegolithNutrientDoser";
        public const string SoilBagName = "ItemRegolithSoilBag";
        public static int SoilBagHash => Animator.StringToHash(SoilBagName);
        public const string ElectricKilnName = "StructureRegolithElectricKiln";
        public const string ElectricKilnKitName = "ItemKitRegolithElectricKiln";
        public const string SpongeIronName = "ItemRegolithSpongeIron";
        /// <summary>Sponge iron items made from one iron ore item by reduction (mass balance of Fe2O3 to Fe); a sponge item smelts to the reciprocal of an ore's iron.</summary>
        public const float SpongeIronPerOre = 0.699f;
        public const string AnorthiteName = "ItemRegolithAnorthite";
        public const string IlmeniteName = "ItemRegolithIlmenite";
        public const string MagnesiaName = "ItemRegolithMagnesia";
        // Phase 6A, the chloride route to alumina
        public const string AluminaName = "ItemRegolithAlumina";
        public const string AluminiumChlorideName = "ItemRegolithAluminiumChloride";
        public const string CalciumChlorideName = "ItemRegolithCalciumChloride";
        public const string CalciumChlorideAnhydrousName = "ItemRegolithCalciumChlorideAnhydrous";
        public const string SodiumSulphideName = "ItemRegolithSodiumSulphide";
        public const string BlackAshName = "ItemRegolithBlackAsh";
        public const string CalciumSulphideName = "ItemRegolithCalciumSulphide";
        public const string SodaMonohydrateName = "ItemRegolithSodiumCarbonateMonohydrate";
        public const string SodaAshName = "ItemRegolithSodiumCarbonate";
        public const string AluminiumSulphateName = "ItemRegolithAluminiumSulphate";
        public const string AluniteName = "ItemRegolithAlunite";
        public const string RoastedAluniteName = "ItemRegolithRoastedAlunite";
        public const string PotassiumSulphateName = "ItemRegolithPotassiumSulphate";
        public const string SodiumName = "ItemRegolithSodium";
        public const string SodiumHydroxideName = "ItemRegolithSodiumHydroxide";
        public const string SodiumPeroxideName = "ItemRegolithSodiumPeroxide"; // Na2O2 (DESIGN-NOTES-PEROXIDE.md)
        public const string SodiumChlorateName = "ItemRegolithSodiumChlorate"; // NaClO3 (DESIGN-NOTES-PHASE-AUDIT.md)
        public const string SodiumPerchlorateName = "ItemRegolithSodiumPerchlorate"; // NaClO4, from chlorate solution in the Electrolyzer (DESIGN-NOTES-UNUSED-SALTS.md)
        public const string LithiumHydroxideMonohydrateName = "ItemRegolithLithiumHydroxideMonohydrate"; // LiOH.H2O
        public const string LithiumHydroxideName = "ItemRegolithLithiumHydroxide"; // LiOH
        public const string GlaubersSaltName = "ItemRegolithGlaubersSalt"; // Na2SO4.10H2O
        public const string LithiumSulphateName = "ItemRegolithLithiumSulphate"; // Li2SO4.H2O
        public const string SodiumAluminateName = "ItemRegolithSodiumAluminate"; // NaAlO2
        public const string SodiumSilicateName = "ItemRegolithSodiumSilicate";
        public const string SodiumSulphateName = "ItemRegolithSodiumSulphate";
        // Phase 6: the reactors on the kiln engine, and their products
        public const string BulkHopperName = "StructureRegolithBulkHopper";
        public const string BulkHopperKitName = "ItemKitRegolithBulkHopper";
        public const string SiloName = "StructureRegolithSilo";
        public const string SiloKitName = "ItemKitRegolithSilo";
        public const string MagneticSeparatorName = "StructureRegolithMagneticSeparator";
        public const string MagneticSeparatorKitName = "ItemKitRegolithMagneticSeparator";
        public const string ElectrolyserName = "StructureRegolithElectrolyser";
        public const string ElectrolyserKitName = "ItemKitRegolithElectrolyser";
        public const string KrollName = "StructureRegolithKrollReactor";
        public const string KrollKitName = "ItemKitRegolithKrollReactor";
        public const string ChlorinatorName = "StructureRegolithChlorinator";
        public const string ChlorinatorKitName = "ItemKitRegolithChlorinator";
        public const string AirSeparatorName = "StructureRegolithAirSeparator", AirSeparatorKitName = "ItemKitRegolithAirSeparator";
        public const string AcidPlantName = "StructureRegolithAcidPlant";
        public const string AcidPlantKitName = "ItemKitRegolithAcidPlant";
        public const string ClausConverterName = "StructureRegolithClausConverter";
        public const string GasAbsorberName = "StructureRegolithGasAbsorber";
        public const string UvLampName = "StructureRegolithUvLamp", UvLampKitName = "ItemKitRegolithUvLamp"; // the UV ozone lamp (Patches/OzonePatches.cs)
        public const string CoronaGeneratorName = "StructureRegolithCoronaGenerator", CoronaGeneratorKitName = "ItemKitRegolithCoronaGenerator"; // the corona ozone generator (Patches/CoronaPatches.cs)
        public const string MembraneCellName = "StructureRegolithMembraneCell", MembraneCellKitName = "ItemKitRegolithMembraneCell"; // the chlor-alkali / hydrochloric acid cell (Patches/MembraneCellPatches.cs)
        public const string GasAbsorberKitName = "ItemKitRegolithGasAbsorber";
        public const string ClausConverterKitName = "ItemKitRegolithClausConverter";
        public const string HighPressureConverterName = "StructureRegolithHighPressureConverter";
        public const string HighPressureConverterKitName = "ItemKitRegolithHighPressureConverter";
        public const string LeadAcidBatteryName = "StructureRegolithLeadAcidBattery";
        public const string LeadAcidBatteryKitName = "ItemKitRegolithLeadAcidBattery";
        public const string FluoriteName = "ItemRegolithFluorite";
        public const string CryoliteName = "ItemRegolithCryolite";
        public const string BusBarName = "ItemRegolithBusBar";
        public const string BusBarAluminiumName = "ItemRegolithBusBarAluminium";
        public const string AluminiumIngotName = "ItemRegolithAluminiumIngot";
        public const string MagnesiumIngotName = "ItemRegolithMagnesiumIngot";
        public const string MagnesiumChlorideName = "ItemRegolithMagnesiumChloride";
        public const string RutileName = "ItemRegolithRutile";
        public const string TitaniumSpongeName = "ItemRegolithTitaniumSponge";
        public const string TitaniumIngotName = "ItemRegolithTitaniumIngot";
        public const string AluminiumWallKitName = "ItemKitRegolithAluminiumHullWall";
        public const string TitaniumWallKitName = "ItemKitRegolithTitaniumHullWall";
        public const string AluminiumSheetsName = "ItemRegolithAluminiumSheets";
        public const string TitaniumSheetsName = "ItemRegolithTitaniumSheets";
        public const string TitaniumDoorKitName = "ItemKitRegolithTitaniumDoor";
        public const string AluminiumDoorKitName = "ItemKitRegolithAluminiumDoor";
        public const string ConcreteBlockName = "StructureRegolithConcreteBlock";
        public const string MarscreteBlockName = "StructureRegolithMarscreteBlock";
        public const string ConcreteRampName = "StructureRegolithConcreteRamp";
        public const string MarscreteRampName = "StructureRegolithMarscreteRamp";
        public const string ConcreteSteepRampName = "StructureRegolithConcreteRampSteep";   // one cell long, rising one cell: the second thing a ramp kit builds
        public const string MarscreteSteepRampName = "StructureRegolithMarscreteRampSteep";
        public const string ConcreteFoundationName = "StructureRegolithConcreteFoundation1x1";
        public const string MarscreteFoundationName = "StructureRegolithMarscreteFoundation1x1";
        public const string ConcreteWallName = "StructureRegolithConcreteWall";
        public const string MarscreteWallName = "StructureRegolithMarscreteWall";
        public const string PrecastPlantName = "StructureRegolithPrecastPlant";
        public const string PrecastPlantKitName = "ItemKitRegolithPrecastPlant";
        public const string MouldSlabName = "ItemRegolithMouldSlab";
        public const string MouldWindowName = "ItemRegolithMouldWindow";
        public const string ConcreteWindowName = "StructureRegolithConcreteWindowWall";
        public const string MarscreteWindowName = "StructureRegolithMarscreteWindowWall";
        public const string ConcreteWindowKitName = "ItemKitRegolithConcreteWindow";
        public const string PlasterCladdingName = "StructureRegolithPlasterCladding", PlasterCladdingWindowName = "StructureRegolithPlasterCladdingWindow";
        public const string PlasterCladdingKitName = "ItemKitRegolithPlasterCladding", PlasterCladdingWindowKitName = "ItemKitRegolithPlasterCladdingWindow";
        public const string FlameRetardantCladdingName = "StructureRegolithFlameRetardantCladding", FlameRetardantCladdingKitName = "ItemKitRegolithFlameRetardantCladding";
        public const string DryPowderExtinguisherName = "ItemRegolithDryPowderExtinguisher";
        public const string OxygenCandleName = "StructureRegolithOxygenCandle", OxygenCandleKitName = "ItemKitRegolithOxygenCandle"; // the reusable oxygen candle burner (Patches/OxygenCandlePatches.cs)
        public const string MarscreteWindowKitName = "ItemKitRegolithMarscreteWindow";
        public const string MouldRampName = "ItemRegolithMouldRamp";
        public const string MouldBlockName = "ItemRegolithMouldBlock";
        public const string Co2RackName = "StructureRegolithCo2Rack", Co2RackKitName = "ItemKitRegolithCo2Rack"; // the passive lithium hydroxide curtain (Patches/Co2RackPatches.cs)
        public const string ConcreteSlabKitName = "ItemKitRegolithConcreteSlab";
        // Fast-set (sodium aluminate accelerator): their own kits and pieces, with a lower pressure rating (DESIGN-NOTES-UNUSED-SALTS.md).
        public const string ConcreteSlabFastKitName = "ItemKitRegolithConcreteSlabFastSet", ConcreteWindowFastKitName = "ItemKitRegolithConcreteWindowFastSet";
        public const string ConcreteWallFastName = "StructureRegolithConcreteWallFastSet", ConcreteWindowFastName = "StructureRegolithConcreteWindowWallFastSet";
        public const string ConcreteRampKitName = "ItemKitRegolithConcreteRamp";
        public const string ConcreteBlockKitName = "ItemKitRegolithConcreteBlock";
        public const string MarscreteSlabKitName = "ItemKitRegolithMarscreteSlab";
        public const string MarscreteRampKitName = "ItemKitRegolithMarscreteRamp";
        public const string MarscreteBlockKitName = "ItemKitRegolithMarscreteBlock";
        /// <summary>Puts a piece on a Block kit's mouse wheel: built from, and given back as, this many blocks.</summary>
        private static void OnBlockKit(MultiConstructor kit, Structure piece, int blocks)
        {
            if (piece?.BuildStates == null || piece.BuildStates.Count == 0 || piece.BuildStates[0].Tool == null) return;
            piece.BuildStates[0].Tool.ToolEntry = kit;
            piece.BuildStates[0].Tool.EntryQuantity = blocks;
            kit.Constructables.Add(piece);
        }

        /// <summary>Bigger solid foundations (cells across x along), built from the Block kit.</summary>
        public static readonly (int Across, int Along)[] BlockSizes = { (1, 2), (1, 3), (1, 4), (1, 5), (1, 10), (2, 2), (2, 4), (2, 5), (3, 3) };
        public static string BlockKitName(bool marscrete, int a, int b) => $"ItemKitRegolith{(marscrete ? "Marscrete" : "Concrete")}Block{a}x{b}";
        public static string FoundationName(bool marscrete, int a, int b) => $"StructureRegolith{(marscrete ? "Marscrete" : "Concrete")}Foundation{a}x{b}";
        public const string PerchlorateName = "ItemRegolithPerchlorate";
        public const string ClayName = "ItemRegolithClay";
        public const string CalcinedClayName = "ItemRegolithCalcinedClay";
        public const string ClinkerName = "ItemRegolithClinker";
        public const string PortlandCementName = "ItemRegolithPortlandCement";
        public const string GravelName = "ItemRegolithGravel";
        public const string SandName = "ItemRegolithSand";
        public const string TailingsName = "ItemRegolithTailings";
        // The compounds the region chemistry brings (DESIGN-NOTES-NEW-COMPOUNDS.md): sulphide ores, nitrogen salts, phosphate, iron, magnesium and potassium minerals.
        public const string ChalcopyriteName = "ItemRegolithChalcopyrite";
        public const string BorniteName = "ItemRegolithBornite";     // Cu5FeS4: the copper sulphide of the dry worlds (DESIGN-NOTES-COPPER.md)
        public const string MalachiteName = "ItemRegolithMalachite"; // Cu2CO3(OH)2: the copper carbonate of wet, oxidised ground
        public const string GalenaName = "ItemRegolithGalena";
        public const string PentlanditeName = "ItemRegolithPentlandite";
        public const string NiterName = "ItemRegolithNiter";
        public const string CalciumNitrateName = "ItemRegolithCalciumNitrate"; // Ca(NO3)2.4H2O: melts at 42.7 C (Patches/CalciumNitratePatches.cs)
        public const string CalciumChlorateName = "ItemRegolithCalciumChlorate"; // Ca(ClO3)2.2H2O, dried from the hot hypochlorite's solution
        public const string CalciumNitrateAnhydrousName = "ItemRegolithCalciumNitrateAnhydrous"; // Ca(NO3)2: what is left when its water boils off
        public const string AmmoniumSulphateName = "ItemRegolithAmmoniumSulphate";
        public const string AmmoniumChlorideName = "ItemRegolithAmmoniumChloride";
        public const string ApatiteName = "ItemRegolithApatite";
        public const string KieseriteName = "ItemRegolithKieserite";
        public const string JarositeName = "ItemRegolithJarosite";
        public const string MagnetiteName = "ItemRegolithMagnetite";
        public const string OlivineName = "ItemRegolithOlivine";
        public const string AugiteName = "ItemRegolithAugite";
        public const string LithiumCarbonateName = "ItemRegolithLithiumCarbonate";
        public const string SpodumeneName = "ItemRegolithSpodumene";
        public const string BetaSpodumeneName = "ItemRegolithBetaSpodumene";
        public const string RoastedSpodumeneName = "ItemRegolithRoastedSpodumene";
        public const string OrthopyroxeneName = "ItemRegolithOrthopyroxene";
        public const string SerpentineName = "ItemRegolithSerpentine";
        public const string MagnesiteName = "ItemRegolithMagnesite";
        public const string DolomiteName = "ItemRegolithDolomite";
        public const string SylviteName = "ItemRegolithSylvite";
        public const string PyrrhotiteName = "ItemRegolithPyrrhotite";
        public const string GreigiteName = "ItemRegolithGreigite";
        public const string MarcasiteName = "ItemRegolithMarcasite";
        public const string SideriteName = "ItemRegolithSiderite";
        public const string AlbiteName = "ItemRegolithAlbite";
        public const string OrthoclaseName = "ItemRegolithOrthoclase";
        public const string BoraxName = "ItemRegolithBorax";
        public const string NiningeriteName = "ItemRegolithNiningerite";
        public const string BassaniteName = "ItemRegolithBassanite";
        public const string MethaneClathrateName = "ItemRegolithMethaneClathrate"; // CH4.5.75H2O (DESIGN-NOTES-ICE-IN-GROUND.md)
        public const string AmmoniaHydrateName = "ItemRegolithAmmoniaHydrate";     // NH3.2H2O
        public const string AmmoniumNitrateName = "ItemRegolithAmmoniumNitrate";
        public const string AluminateSinterName = "ItemRegolithAluminateSinter";
        public const string AluminiumHydroxideName = "ItemRegolithAluminiumHydroxide";
        public const string BischofiteName = "ItemRegolithBischofite";
        public const string MagnesiumHydroxychlorideName = "ItemRegolithMagnesiumHydroxychloride"; // Mg(OH)Cl: what bischofite becomes when roasted below 650 K without hydrogen chloride
        public const string NativeSulphurName = "ItemRegolithNativeSulphur";
        public const string SodiumBicarbonateName = "ItemRegolithSodiumBicarbonate";
        public const string UreaName = "ItemRegolithUrea";
        public const string SlakedLimeName = "ItemRegolithSlakedLime";
        public const string BleachingPowderName = "ItemRegolithBleachingPowder";
        public const string MonoammoniumPhosphateName = "ItemRegolithMonoammoniumPhosphate";
        public const string DiammoniumPhosphateName = "ItemRegolithDiammoniumPhosphate";
        // Halogen sources (DESIGN-NOTES-BROMINE-IODINE.md): calcium iodate (the caliche mineral) and sodium bromide (the soluble bromide salt of Mars soil and veins).
        public const string LautariteName = "ItemRegolithLautarite";
        public const string SodiumBromideName = "ItemRegolithSodiumBromide";
        // The salts of acid and base mixed: each boiled from its solution in a Crystalliser. Trisodium phosphate is the hexahydrate.
        public const string SodiumNitrateName = "ItemRegolithSodiumNitrate";
        public const string MonosodiumPhosphateName = "ItemRegolithMonosodiumPhosphate";
        public const string DisodiumPhosphateName = "ItemRegolithDisodiumPhosphate";
        public const string TrisodiumPhosphateName = "ItemRegolithTrisodiumPhosphate";
        public const string SodiumIodideName = "ItemRegolithSodiumIodide";
        public const string SodiumSulphiteName = "ItemRegolithSodiumSulphite";
        public const string LithiumChlorideName = "ItemRegolithLithiumChloride";
        // Vanadium: the trace ore, the roast-leach-precipitate-calcine chain to vanadium pentoxide, and the catalyst made from it
        // (source-check-vanadium-2026-12-11.md). Sodium nitrite is the other salt of the nitrogen routes (source-check-nitrate-nitrogen-2026-12-11.md).
        public const string VanadiferousMagnetiteName = "ItemRegolithVanadiferousMagnetite"; // vanadium-bearing (titano)magnetite concentrate: 98.76 % Fe3O4 and 1.24 % V2O3 (1.5 % V2O5 as vanadium pentoxide)
        public const string RoastedVanadiumOreName = "ItemRegolithRoastedVanadiumOre";     // the soda roast of it: iron(III) oxide and sodium metavanadate
        public const string SodiumMetavanadateName = "ItemRegolithSodiumMetavanadate";     // NaVO3
        public const string AmmoniumMetavanadateName = "ItemRegolithAmmoniumMetavanadate"; // NH4VO3
        public const string VanadiumPentoxideName = "ItemRegolithVanadiumPentoxide";       // V2O5
        public const string VanadiumCatalystName = "ItemRegolithVanadiumCatalyst";         // 7 % V2O5 on silica: the contact process and SCR catalyst (a used-up item)
        public const string SodiumNitriteName = "ItemRegolithSodiumNitrite";               // NaNO2
        // Zinc: the trace ore and its roast (Tools/zinc_chain.py)
        public const string SphaleriteName = "ItemRegolithSphalerite";                     // ZnS, 100 g an item
        public const string ZincOxideName = "ItemRegolithZincOxide";                       // ZnO, the roast of it
        // Breakdown products of the molten salts and decomposers (Tools/make_molten_salts.py, Tools/molten_decomposers.py)
        public const string SodiumOxideName = "ItemRegolithSodiumOxide";                   // Na2O: what Na2O2 and NaNO2 leave, and what molten Na2SO4 and Na2CO3 break down into
        public const string LithiumOxideName = "ItemRegolithLithiumOxide";                 // Li2O
        public const string PotassiumOxideName = "ItemRegolithPotassiumOxide";             // K2O
        public const string PotassiumNitriteName = "ItemRegolithPotassiumNitrite";         // KNO2
        public const string VanadiumTetroxideName = "ItemRegolithVanadiumTetroxide";       // V2O4
        public const string SodiumFluorideName = "ItemRegolithSodiumFluoride";             // NaF

        /// <summary>Which vanilla lump each rock or crystal item wears (mesh and normal map borrowed at run time; the paint is ours, made to that mesh by Art/blender/make_lumps.py).</summary>
        internal static readonly System.Collections.Generic.Dictionary<string, string> LumpMeshes = new System.Collections.Generic.Dictionary<string, string>
        {
            { LimestoneName, "ItemSilverOre" }, { QuicklimeName, "ItemNickelOre" }, { AnhydriteName, "ItemLeadOre" }, { AnorthiteName, "ItemGoldOre" },
            { IlmeniteName, "ItemCoalOre" }, { TroiliteName, "ItemSpaceOre" }, { ClayName, "ItemReagentMix" }, { CalcinedClayName, "ItemCharcoal" },
            { SpongeIronName, "ItemIronOre" }, { ClinkerName, "ItemCopperOre" }, { PyriteName, "ItemCobaltOre" }, // sponge iron on the iron ore lump (it should look like iron ore)
            { GypsumName, "ItemIce" }, { HaliteName, "ItemPureIce" }, { AluminiumChlorideName, "ItemOxite" }, { CalciumChlorideName, "ItemNitrice" }, { SodiumSulphateName, "ItemUraniumOre" }, { EpsomiteName, "ItemOxite" }, { PerchlorateName, "ItemVolatiles" }, { FluoriteName, "ItemSpaceIce" }, { CryoliteName, "ItemPureIce" }, { MagnesiumSulphateName, "ItemNitrice" },
            { SodiumSulphideName, "ItemSiliconOre" }, { BlackAshName, "ItemSpaceOre" }, { CalciumSulphideName, "ItemReagentMix" }, { SodaMonohydrateName, "ItemSpaceIce" }, { AluminiumSulphateName, "ItemVolatiles" },
            { AluniteName, "ItemDirtyOre" }, { RoastedAluniteName, "ItemCopperOre" }, { PotassiumSulphateName, "ItemCobaltOre" }, { SodiumSilicateName, "ItemSiliconOre" }, // reasons in make_lumps.py // Leblanc soda items: reasons for each lump in make_lumps.py
            // New compounds: lump choices follow the art pass (Art/blender/make_lumps.py, appended at the end).
            { ChalcopyriteName, "ItemLeadOre" },
            { BorniteName, "ItemGoldOre" },      // tarnished purple and peacock blue on the blocky Gold Ore lump
            { MalachiteName, "ItemCharcoal" },   // bent bands of dark and light green on the round Charcoal lump
            { GalenaName, "ItemIronOre" },
            { PentlanditeName, "ItemCharcoal" },
            { NiterName, "ItemIce" },
            { CalciumNitrateName, "ItemIce" },
            { CalciumChlorateName, "ItemIce" },   // own wedge crystal (make_crystals.py); the ice donor gives the material only
            { CalciumNitrateAnhydrousName, "ItemNickelOre" },   // a curved sherd of boiled-dry scale, own mesh and matte specular
            { AmmoniumSulphateName, "ItemNitrice" },
            { AmmoniumChlorideName, "ItemOxite" },
            { ApatiteName, "ItemGoldOre" },
            { KieseriteName, "ItemPureIce" },
            { JarositeName, "ItemNickelOre" },
            { MagnetiteName, "ItemSilverOre" },
            { VanadiferousMagnetiteName, "ItemCobaltOre" },   // dark steel-grey ore lump: stand-in until it gets its own mesh
            { SphaleriteName, "ItemUraniumOre" },              // honey-brown translucent lump painted for the Uranium Ore donor (Art/blender/make_lumps.py)
            { RoastedVanadiumOreName, "ItemCopperOre" },      // the roast turns the magnetite to red-brown hematite: stand-in until it gets its own mesh
            { OlivineName, "ItemVolatiles" },
            { LithiumCarbonateName, "ItemUraniumOre" },   // cold white on the terraced Uranium Ore lump (Art/blender/make_lumps.py)
            { SpodumeneName, "ItemIce" },                // a lilac lath, own mesh, translucent on the ice shader (Art/review/spodumene_concept.md)
            { BetaSpodumeneName, "ItemNickelOre" },      // the same lath swollen and broken, own mesh and matte specular, on an ore lump's shader
            { RoastedSpodumeneName, "ItemNickelOre" },  // the broken blocks caked into a buff clump by the acid roast, own mesh and matte specular (Art/review/roasted_spodumene_concept.md)
            { AugiteName, "ItemGoldOre" },          // green-black on the blocky Gold Ore lump (Art/blender/make_lumps.py)
            { OrthopyroxeneName, "ItemCoalOre" },   // bronze-brown banded on the angular Coal lump
            { SerpentineName, "ItemReagentMix" },
            { MagnesiteName, "ItemCoalOre" },
            { DolomiteName, "ItemSpaceOre" },
            { SylviteName, "ItemUraniumOre" },
            { PyrrhotiteName, "ItemSilverOre" },
            { GreigiteName, "ItemIronOre" },
            { MarcasiteName, "ItemCobaltOre" },
            { SideriteName, "ItemGoldOre" },
            { AlbiteName, "ItemCoalOre" },
            { OrthoclaseName, "ItemNickelOre" },
            { BoraxName, "ItemCharcoal" },
            { NiningeriteName, "ItemLeadOre" },
            { BassaniteName, "ItemSpaceOre" },
            { MethaneClathrateName, "ItemIce" },   // own mesh
            { AmmoniaHydrateName, "ItemIce" },       // own mesh
            { LautariteName, "ItemSiliconOre" },   // Art/blender/make_lumps.py
            { SodiumBromideName, "ItemSilverOre" },
            { NativeSulphurName, "ItemSpaceOre" },
            { SodiumPeroxideName, "ItemNickelOre" },   // a knobbly primrose floret off a burnt crust, own mesh, matte
            { SodiumChlorateName, "ItemIce" },         // own meshes
            { SodiumPerchlorateName, "ItemIce" },      // own mesh
            { LithiumHydroxideMonohydrateName, "ItemIce" },   // own mesh
            { LithiumHydroxideName, "ItemNickelOre" },        // own mesh, matte
            { GlaubersSaltName, "ItemIce" },                  // own mesh
            { LithiumSulphateName, "ItemIce" },
            { SodiumAluminateName, "ItemNickelOre" },
            { AluminateSinterName, "ItemCobaltOre" },
            { BischofiteName, "ItemSpaceIce" },
            { MagnesiumHydroxychlorideName, "ItemNickelOre" },   // a blistered kiln crust, own mesh and matte specular, on an ore lump's shader
            { MagnesiumChlorideName, "ItemNickelOre" },          // the anhydrous salt: a leaning book of six-sided leaves, own mesh and pearly specular
        };

        /// <summary>Bags are the vanilla waste bag, 2x (0.43 m tall, about the size of an ore lump): 1.0x and 1.5x both read as too small, and Stack Scale shrinks small stacks further.</summary>
        private const float BagScale = 2.0f;

        /// <summary>Tailings stack to 25, half of what ore does (50).</summary>
        private const int TailingsStack = 25;

        internal struct Processed { public string Name; public Color Colour; public float Contrast; public float Scale; public bool Metal; }

        /// <summary>Items the Rock Crusher and Trommel make. Colour is the mid-tone; sand is pale, gravel neutral grey, tailings dark.</summary>
        internal static readonly Processed[] ProcessedItems =
        {
            new Processed { Name = GravelName,   Colour = new Color(0.50f, 0.49f, 0.47f), Contrast = 0.7f,  Scale = 0.55f },
            new Processed { Name = SandName,     Colour = new Color(0.82f, 0.70f, 0.48f), Contrast = 0.35f, Scale = 0.45f },
            new Processed { Name = LimestoneName, Colour = new Color(0.80f, 0.70f, 0.46f), Contrast = 0.55f, Scale = 0.55f },
            new Processed { Name = QuicklimeName, Colour = new Color(0.97f, 0.97f, 1.00f), Contrast = 0.15f, Scale = 0.50f },
            new Processed { Name = PozzolanName, Colour = new Color(0.60f, 0.42f, 0.44f), Contrast = 0.30f, Scale = 0.40f },
            new Processed { Name = GypsumName, Colour = new Color(0.90f, 0.87f, 0.80f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = PlasterName, Colour = new Color(0.93f, 0.91f, 0.86f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = AnhydriteName, Colour = new Color(0.72f, 0.76f, 0.84f), Contrast = 0.45f, Scale = 0.5f },
            new Processed { Name = EpsomiteName, Colour = new Color(0.94f, 0.96f, 0.98f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = MagnesiumSulphateName, Colour = new Color(0.88f, 0.90f, 0.92f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = FluoriteName, Colour = new Color(0.52f, 0.40f, 0.70f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = CryoliteName, Colour = new Color(0.94f, 0.95f, 0.97f), Contrast = 0.2f, Scale = 0.5f },
            new Processed { Name = HaliteName, Colour = new Color(0.90f, 0.82f, 0.80f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = PyriteName, Colour = new Color(0.80f, 0.66f, 0.26f), Contrast = 0.7f, Scale = 0.5f, Metal = true },
            new Processed { Name = TroiliteName, Colour = new Color(0.42f, 0.34f, 0.26f), Contrast = 0.55f, Scale = 0.5f, Metal = true },
            new Processed { Name = SoilBagName, Colour = new Color(0.70f, 0.52f, 0.38f), Contrast = 0.3f, Scale = 0.8f },
            new Processed { Name = SpongeIronName, Colour = new Color(0.36f, 0.34f, 0.33f), Contrast = 0.8f, Scale = 0.55f, Metal = true },
            new Processed { Name = AnorthiteName, Colour = new Color(0.88f, 0.88f, 0.90f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = IlmeniteName, Colour = new Color(0.17f, 0.17f, 0.20f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = MagnesiaName, Colour = new Color(0.96f, 0.96f, 0.93f), Contrast = 0.2f, Scale = 0.45f },
            new Processed { Name = AluminaName, Colour = new Color(0.97f, 0.97f, 0.98f), Contrast = 0.15f, Scale = 0.45f },
            new Processed { Name = MagnesiumHydroxychlorideName, Colour = new Color(0.84f, 0.88f, 0.84f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = AluminiumChlorideName, Colour = new Color(0.96f, 0.95f, 0.80f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = CalciumChlorideName, Colour = new Color(0.92f, 0.94f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = CalciumChlorideAnhydrousName, Colour = new Color(0.93f, 0.94f, 0.95f), Contrast = 0.25f, Scale = 0.45f },
            new Processed { Name = SodiumSulphideName, Colour = new Color(0.70f, 0.36f, 0.26f), Contrast = 0.4f, Scale = 0.45f },
            new Processed { Name = BlackAshName, Colour = new Color(0.14f, 0.13f, 0.13f), Contrast = 0.5f, Scale = 0.45f },
            new Processed { Name = CalciumSulphideName, Colour = new Color(0.80f, 0.78f, 0.70f), Contrast = 0.35f, Scale = 0.45f },
            new Processed { Name = SodaMonohydrateName, Colour = new Color(0.95f, 0.96f, 0.97f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodaAshName, Colour = new Color(0.97f, 0.97f, 0.97f), Contrast = 0.2f, Scale = 0.45f },
            new Processed { Name = AluniteName, Colour = new Color(0.92f, 0.86f, 0.82f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = RoastedAluniteName, Colour = new Color(0.78f, 0.76f, 0.72f), Contrast = 0.35f, Scale = 0.45f },
            new Processed { Name = PotassiumSulphateName, Colour = new Color(0.96f, 0.96f, 0.95f), Contrast = 0.25f, Scale = 0.45f },
            new Processed { Name = SodiumName, Colour = new Color(0.62f, 0.72f, 0.60f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = SodiumHydroxideName, Colour = new Color(0.97f, 0.97f, 0.98f), Contrast = 0.2f, Scale = 0.45f },
            new Processed { Name = SodiumPeroxideName, Colour = new Color(0.93f, 0.85f, 0.48f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumChlorateName, Colour = new Color(0.89f, 0.93f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumPerchlorateName, Colour = new Color(0.93f, 0.92f, 0.97f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = LithiumHydroxideMonohydrateName, Colour = new Color(0.96f, 0.96f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = LithiumHydroxideName, Colour = new Color(0.96f, 0.95f, 0.93f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = GlaubersSaltName, Colour = new Color(0.75f, 0.86f, 0.93f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = LithiumSulphateName, Colour = new Color(0.94f, 0.95f, 0.95f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumAluminateName, Colour = new Color(0.89f, 0.88f, 0.83f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumSilicateName, Colour = new Color(0.85f, 0.90f, 0.92f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = AluminiumSulphateName, Colour = new Color(0.94f, 0.95f, 0.97f), Contrast = 0.25f, Scale = 0.45f },
            new Processed { Name = SodiumSulphateName, Colour = new Color(0.95f, 0.95f, 0.97f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumNitrateName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = MonosodiumPhosphateName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = DisodiumPhosphateName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = TrisodiumPhosphateName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumIodideName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = SodiumSulphiteName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = LithiumChlorideName, Colour = new Color(0.95f, 0.95f, 0.96f), Contrast = 0.3f, Scale = 0.45f },
            // Ingots: the colour is the vanilla ingot material's colour property (ItemArt.ApplyIngot), as the game tells its own ingots apart. As real as the
            // metals allow while staying apart from each other and from the vanilla greys: aluminium the brightest, a cool white silver; magnesium a paler,
            // duller silver with a warm cast; titanium a darker grey with the faint mauve of its oxide film. Art/blender/make_ingots.py holds the same values.
            // Revised values, set against the vanilla colours the game logged: the vanilla greys fill the neutral line from Lead 0.35 through
            // Steel 0.58, Solder 0.69, Waspaloy 0.75 and Iron 0.82 to Silver 1.00, and Invar is a blue grey (0.74, 0.78, 0.88). The first magnesium was
            // 0.07 from Waspaloy and the first titanium 0.07 from Steel. Each of ours is now at least 0.11 from every vanilla ingot and from the others.
            new Processed { Name = AluminiumIngotName, Colour = new Color(0.88f, 0.95f, 1.00f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = MagnesiumIngotName, Colour = new Color(0.94f, 0.90f, 0.76f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = MagnesiumChlorideName, Colour = new Color(0.93f, 0.94f, 0.95f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = RutileName, Colour = new Color(0.58f, 0.24f, 0.17f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = TitaniumIngotName, Colour = new Color(0.50f, 0.44f, 0.58f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = TitaniumSpongeName, Colour = new Color(0.58f, 0.58f, 0.60f), Contrast = 0.7f, Scale = 0.5f, Metal = true },
            new Processed { Name = MouldSlabName, Colour = new Color(0.55f, 0.58f, 0.62f), Contrast = 0.6f, Scale = 0.9f, Metal = true },
            new Processed { Name = MouldWindowName, Colour = new Color(0.55f, 0.58f, 0.62f), Contrast = 0.6f, Scale = 0.9f, Metal = true },
            new Processed { Name = MouldRampName, Colour = new Color(0.55f, 0.58f, 0.62f), Contrast = 0.6f, Scale = 0.9f, Metal = true },
            new Processed { Name = MouldBlockName, Colour = new Color(0.55f, 0.58f, 0.62f), Contrast = 0.6f, Scale = 0.9f, Metal = true },
            new Processed { Name = PerchlorateName, Colour = new Color(0.86f, 0.80f, 0.62f), Contrast = 0.3f, Scale = 0.45f },
            new Processed { Name = ClayName, Colour = new Color(0.63f, 0.47f, 0.37f), Contrast = 0.35f, Scale = 0.45f },
            new Processed { Name = CalcinedClayName, Colour = new Color(0.74f, 0.40f, 0.28f), Contrast = 0.4f, Scale = 0.45f },
            new Processed { Name = ClinkerName, Colour = new Color(0.17f, 0.19f, 0.17f), Contrast = 0.6f, Scale = 0.45f },
            new Processed { Name = PortlandCementName, Colour = new Color(0.55f, 0.56f, 0.55f), Contrast = 0.2f, Scale = 0.40f },
            new Processed { Name = ChalcopyriteName, Colour = new Color(0.74f, 0.6f, 0.2f), Contrast = 0.7f, Scale = 0.5f, Metal = true },
            new Processed { Name = BorniteName, Colour = new Color(0.55f, 0.38f, 0.40f), Contrast = 0.7f, Scale = 0.5f, Metal = true },
            new Processed { Name = MalachiteName, Colour = new Color(0.16f, 0.55f, 0.36f), Contrast = 0.6f, Scale = 0.5f },
            new Processed { Name = GalenaName, Colour = new Color(0.52f, 0.54f, 0.58f), Contrast = 0.7f, Scale = 0.5f, Metal = true },
            new Processed { Name = PentlanditeName, Colour = new Color(0.7f, 0.62f, 0.36f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = NiterName, Colour = new Color(0.93f, 0.94f, 0.95f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = CalciumNitrateName, Colour = new Color(0.94f, 0.93f, 0.92f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = CalciumChlorateName, Colour = new Color(0.93f, 0.94f, 0.9f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = CalciumNitrateAnhydrousName, Colour = new Color(0.95f, 0.94f, 0.90f), Contrast = 0.25f, Scale = 0.45f },
            new Processed { Name = AmmoniumSulphateName, Colour = new Color(0.9f, 0.86f, 0.76f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = AmmoniumChlorideName, Colour = new Color(0.94f, 0.92f, 0.84f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = ApatiteName, Colour = new Color(0.45f, 0.68f, 0.58f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = KieseriteName, Colour = new Color(0.86f, 0.84f, 0.7f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = JarositeName, Colour = new Color(0.72f, 0.56f, 0.22f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = MagnetiteName, Colour = new Color(0.1f, 0.1f, 0.12f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = VanadiferousMagnetiteName, Colour = new Color(0.14f, 0.15f, 0.18f), Contrast = 0.6f, Scale = 0.5f, Metal = true },
            new Processed { Name = RoastedVanadiumOreName, Colour = new Color(0.45f, 0.2f, 0.14f), Contrast = 0.5f, Scale = 0.5f },
            new Processed { Name = SodiumMetavanadateName, Colour = new Color(0.93f, 0.9f, 0.7f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = AmmoniumMetavanadateName, Colour = new Color(0.95f, 0.93f, 0.78f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = VanadiumPentoxideName, Colour = new Color(0.95f, 0.6f, 0.1f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = VanadiumCatalystName, Colour = new Color(0.55f, 0.42f, 0.18f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SodiumNitriteName, Colour = new Color(0.96f, 0.95f, 0.86f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = SphaleriteName, Colour = new Color(0.30f, 0.21f, 0.12f), Contrast = 0.6f, Scale = 0.5f },
            new Processed { Name = ZincOxideName, Colour = new Color(0.96f, 0.96f, 0.93f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = SodiumOxideName, Colour = new Color(0.97f, 0.93f, 0.78f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = LithiumOxideName, Colour = new Color(0.97f, 0.97f, 0.96f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = PotassiumOxideName, Colour = new Color(0.90f, 0.88f, 0.72f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = PotassiumNitriteName, Colour = new Color(0.96f, 0.95f, 0.86f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = VanadiumTetroxideName, Colour = new Color(0.15f, 0.18f, 0.30f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SodiumFluorideName, Colour = new Color(0.96f, 0.97f, 0.98f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = OlivineName, Colour = new Color(0.52f, 0.66f, 0.26f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = LithiumCarbonateName, Colour = new Color(0.94f, 0.96f, 0.99f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = SpodumeneName, Colour = new Color(0.82f, 0.74f, 0.88f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = BetaSpodumeneName, Colour = new Color(0.88f, 0.87f, 0.83f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = RoastedSpodumeneName, Colour = new Color(0.75f, 0.65f, 0.47f), Contrast = 0.35f, Scale = 0.5f },
            new Processed { Name = AugiteName, Colour = new Color(0.08f, 0.21f, 0.12f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = OrthopyroxeneName, Colour = new Color(0.48f, 0.39f, 0.22f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SerpentineName, Colour = new Color(0.28f, 0.42f, 0.28f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = MagnesiteName, Colour = new Color(0.92f, 0.92f, 0.9f), Contrast = 0.2f, Scale = 0.5f },
            new Processed { Name = DolomiteName, Colour = new Color(0.88f, 0.8f, 0.8f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = SylviteName, Colour = new Color(0.92f, 0.74f, 0.7f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = PyrrhotiteName, Colour = new Color(0.51f, 0.32f, 0.23f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = GreigiteName, Colour = new Color(0.11f, 0.14f, 0.27f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = MarcasiteName, Colour = new Color(0.84f, 0.81f, 0.56f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SideriteName, Colour = new Color(0.72f, 0.58f, 0.36f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = AlbiteName, Colour = new Color(0.9f, 0.92f, 0.95f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = OrthoclaseName, Colour = new Color(0.9f, 0.65f, 0.56f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = BoraxName, Colour = new Color(0.92f, 0.95f, 0.97f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = NiningeriteName, Colour = new Color(0.48f, 0.43f, 0.37f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = BassaniteName, Colour = new Color(0.96f, 0.95f, 0.89f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = MethaneClathrateName, Colour = new Color(0.96f, 0.97f, 0.98f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = AmmoniaHydrateName, Colour = new Color(0.75f, 0.89f, 0.93f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = AmmoniumNitrateName, Colour = new Color(0.97f, 0.97f, 0.96f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = MonoammoniumPhosphateName, Colour = new Color(0.94f, 0.9f, 0.8f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = DiammoniumPhosphateName, Colour = new Color(0.71f, 0.76f, 0.69f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SlakedLimeName, Colour = new Color(0.95f, 0.95f, 0.93f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = BleachingPowderName, Colour = new Color(0.92f, 0.94f, 0.9f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = SodiumBicarbonateName, Colour = new Color(0.97f, 0.97f, 0.98f), Contrast = 0.2f, Scale = 0.45f },
            new Processed { Name = UreaName, Colour = new Color(0.95f, 0.97f, 0.98f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = NativeSulphurName, Colour = new Color(0.96f, 0.86f, 0.24f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = AluminateSinterName, Colour = new Color(0.4f, 0.35f, 0.31f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = AluminiumHydroxideName, Colour = new Color(0.96f, 0.96f, 0.97f), Contrast = 0.2f, Scale = 0.45f },
            new Processed { Name = LautariteName, Colour = new Color(0.94f, 0.91f, 0.78f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = SodiumBromideName, Colour = new Color(0.94f, 0.945f, 0.945f), Contrast = 0.3f, Scale = 0.5f },
            new Processed { Name = BischofiteName, Colour = new Color(0.78f, 0.91f, 0.89f), Contrast = 0.4f, Scale = 0.5f },
            new Processed { Name = TailingsName, Colour = new Color(0.27f, 0.24f, 0.22f), Contrast = 0.5f,  Scale = 0.60f },
        };

        public static int StoneHash { get; private set; }
        public static int SoilCanHash { get; private set; }

        private static GameObject _holder;

        private static readonly Color DefaultStoneColour = new Color(0.72f, 0.49f, 0.31f);
        private const float StoneContrast = 0.6f;
        private static Ore _stone;
        private static Texture _ironTexture;
        private static Sprite _ironThumbnail;
        private static Sprite[] _ironThumbnails;
        private static string _colouredFor;
        private static readonly System.Collections.Generic.List<(Ore Item, Profiles.WorldProfile Profile)> _moddedStones = new System.Collections.Generic.List<(Ore, Profiles.WorldProfile)>();
        private static bool _moddedStonesDressed;

        /// <summary>A world mod's Stone wears the texture and icon its profile names, and plain Stone's in the profile's stoneColor for whichever it does not.</summary>
        private static void DressModdedStones()
        {
            Murk.Regolith.Mining.WorldStones.RegisterNames();
            if (_moddedStonesDressed || _ironTexture == null) return;
            _moddedStonesDressed = true;
            foreach (var (ore, profile) in _moddedStones)
            {
                try
                {
                    var c = profile.StoneColor;
                    var mid = c != null && c.Length == 3 ? new Color(c[0], c[1], c[2]) : DefaultStoneColour;
                    var tint = mid * 2f;
                    tint.a = 1f;
                    Texture tex = null;
                    var texPath = Murk.Regolith.Mining.WorldStones.FileOf(profile, profile.Stone.Texture);
                    if (texPath != null)
                    {
                        var own = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        if (own.LoadImage(System.IO.File.ReadAllBytes(texPath))) { own.name = ore.PrefabName + "_art"; own.wrapMode = TextureWrapMode.Repeat; tex = own; }
                    }
                    if (tex == null) tex = TintTexture(_ironTexture, tint, StoneContrast);
                    foreach (var r in ore.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                            if (m != null && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                    var iconPath = Murk.Regolith.Mining.WorldStones.FileOf(profile, profile.Stone.Icon);
                    if (iconPath != null) ItemArt.ApplyThumbnail(ore, iconPath);
                    else
                    {
                        ore.Thumbnail = TintSprite(_ironThumbnail, tint, StoneContrast);
                        if (_ironThumbnails != null) ore.Thumbnails = _ironThumbnails.Select(s => TintSprite(s, tint, StoneContrast)).ToArray();
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not set the look of {ore.PrefabName}: {e.Message}"); }
            }
        }
        public static void Arm() => WorldManager.OnGameDataLoaded += ApplyWorldColour;

        /// <summary>
        /// Re-tint Stone (3D texture and icons) to the current world's stoneColor. Stone is one item, so this just
        /// replaces its own copy of the texture. Cheap when the world has not changed.
        /// </summary>
        public static void ApplyWorldColour()
        {
            try
            {
                DressModdedStones();
                var id = WorldManager.CurrentWorldId;
                if (_stone == null || _ironTexture == null) return;
                var key = string.IsNullOrEmpty(id) ? "(no world)" : id; // before a world is known the stone still gets the default colour, not bare grey
                if (_colouredFor == key) return;
                var c = string.IsNullOrEmpty(id) ? null : Profiles.ProfileStore.Current.StoneColor;
                var mid = c != null && c.Length == 3 ? new Color(c[0], c[1], c[2]) : DefaultStoneColour;
                var tint = mid * 2f; // the texture is flattened around mid-grey (0.5), so tint = colour / 0.5
                tint.a = 1f;

                var tex = TintTexture(_ironTexture, tint, StoneContrast);
                foreach (var r in _stone.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);

                var cache = new System.Collections.Generic.Dictionary<Sprite, Sprite>();
                Sprite Convert(Sprite s)
                {
                    if (s == null) return null;
                    if (!cache.TryGetValue(s, out var made)) cache[s] = made = TintSprite(s, tint, StoneContrast);
                    return made;
                }
                _stone.Thumbnail = Convert(_ironThumbnail);
                if (_ironThumbnails != null)
                    _stone.Thumbnails = _ironThumbnails.Select(Convert).ToArray();

                _colouredFor = key;
                Plugin.Log.LogInfo($"[Regolith] Stone colour for world '{key}': {mid}.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Could not apply the world's stone colour: " + e.Message);
            }
        }

        public static void Register()
        {
            var sources = WorldManager.Instance.SourcePrefabs;
            if (sources.Any(p => p != null && p.PrefabName == StoneName)) return;

            _holder = new GameObject("~RegolithPrefabs");
            _holder.SetActive(false); // inactive parent: clones never run Awake
            UnityEngine.Object.DontDestroyOnLoad(_holder);

            var stone = Clone<Ore>(sources, "ItemIronOre", StoneName, ore =>
            {
                ore.SpawnContents?.Clear(); // rock must not release iron ore's gases when heated
                ore.CreatedReagentMixture = new Reagents.ReagentMixture(); // and must not smelt into iron
                // Dull warm sandstone grey: flat contrast, no metallic shine, so it can't be mistaken for iron ore.
                // Brownish rock: strongly red-shifted so lighting cannot push it green (copper ore is the green one).
                // Replaced per world by ApplyWorldColour; this is the colour until a world is known.
                ItemArt.ApplyLump(ore, sources.Find(q => q != null && q.PrefabName == "ItemDirtyOre")); // our own neutral grey paint on the vanilla lump; ApplyWorldColour tints OUR texture
            });
            StoneHash = stone != null ? stone.PrefabHash : 0;
            if (stone != null)
            {
                _stone = stone;
                var ironSrc = stone; // the stone's own painted texture and icon are what the world colour tints (never a vanilla texture)
                _ironTexture = ironSrc.GetComponentsInChildren<Renderer>(true)
                    .Select(r => r.sharedMaterial).Where(m => m != null && m.HasProperty("_MainTex"))
                    .Select(m => m.GetTexture("_MainTex")).FirstOrDefault(t => t != null);
                _ironThumbnail = ironSrc.Thumbnail;
                _ironThumbnails = ironSrc.Thumbnails != null ? (Sprite[])ironSrc.Thumbnails.Clone() : null;
            }

            foreach (var (itemName, _) in Murk.Regolith.Mining.WorldStones.All)
                Clone<Ore>(sources, "ItemIronOre", itemName, o =>
                {
                    o.SpawnContents?.Clear();
                    o.CreatedReagentMixture = new Reagents.ReagentMixture();
                    ItemArt.ApplyLump(o, sources.Find(q => q != null && q.PrefabName == "ItemDirtyOre"), sharedSpec: StoneName); // Stone's lump in the world's own paint and icon
                });

            foreach (var added in Murk.Regolith.Mining.WorldStones.FromProfiles())
            {
                var ore = Clone<Ore>(sources, "ItemIronOre", added.Item, o =>
                {
                    o.SpawnContents?.Clear();
                    o.CreatedReagentMixture = new Reagents.ReagentMixture();
                    ItemArt.ApplyLump(o, sources.Find(q => q != null && q.PrefabName == "ItemDirtyOre"), artName: StoneName); // DressModdedStones puts its own look on
                });
                if (ore != null) _moddedStones.Add((ore, added.Profile));
            }

            // Crusher and Trommel outputs: plain ore clones with their own dull colours (real meshes come with Phase 1b).
            foreach (var p in ProcessedItems)
            {
                Clone<Ore>(sources, "ItemIronOre", p.Name, ore =>
                {
                    ore.SpawnContents?.Clear();
                    if (p.Name == NativeSulphurName) ore.gameObject.AddComponent<Murk.Regolith.Patches.NativeSulphurMelt>(); // melts to liquid sulphur above 389 K, as the game's ice does
                    if (p.Name == CalciumNitrateName) ore.gameObject.AddComponent<Murk.Regolith.Patches.CalciumNitrateMelt>(); // melts in its own water at 42.7 C
                    if (p.Name == CalciumChlorideName) ore.gameObject.AddComponent<Murk.Regolith.Patches.CalciumChlorideMelt>(); // melts in its own water at 29 C
                    if (Murk.Regolith.Patches.SaltMelt.ForItem(p.Name) is { InTable: true }) ore.gameObject.AddComponent<Murk.Regolith.Patches.TableSaltMelt>(); // a salt of the molten salts table (Data/Recipes/molten_salts.json)
                    if (p.Name == SodiumName) ore.gameObject.AddComponent<Murk.Regolith.Patches.SodiumWaterWatch>(); // reacts with liquid water and lights the room
                    if (p.Name == AmmoniumNitrateName) ore.gameObject.AddComponent<Murk.Regolith.Patches.AmmoniumNitrateMelt>(); // melts at 169.6 C; a loose heap of 10 or more holds together and detonates instead
                    // Cloned from iron ore, so it would smelt into iron: only sponge iron should. (Degassed already: spawn contents cleared.)
                    if (p.Name != SpongeIronName) ore.CreatedReagentMixture = new Reagents.ReagentMixture();
                    else if (ore.CreatedReagentMixture != null)
                    {
                        // An ore reduces to 0.699 of an item of sponge iron by mass (Fe2O3 + 3 H2 -> 2 Fe + 3 H2O), so an item of sponge smelts to 1 / 0.699 of the iron an ore item does: no iron is made or lost.
                        var spongeMix = new Reagents.ReagentMixture(ore.CreatedReagentMixture);
                        spongeMix.Iron = new Reagents.Iron(spongeMix.Iron.Quantity / SpongeIronPerOre);
                        ore.CreatedReagentMixture = spongeMix;
                    }
                    bool mould = p.Name == MouldSlabName || p.Name == MouldRampName || p.Name == MouldBlockName || p.Name == MouldWindowName;
                    LumpMeshes.TryGetValue(p.Name, out var lumpMesh); // rock lumps and crystals: a vanilla ore or ice lump with our own paint
                    // Loose material is carried in a bag (one rigid object): the vanilla waste bag with our own printed label. Nothing is tinted.
                    bool sack = p.Name == SandName || p.Name == GravelName || p.Name == TailingsName || p.Name == PortlandCementName || p.Name == PlasterName
                                || p.Name == PozzolanName || p.Name == MagnesiaName || p.Name == AluminaName || p.Name == SoilBagName
                                || p.Name == SodaAshName || p.Name == CalciumChlorideAnhydrousName || p.Name == SodiumHydroxideName || p.Name == SlakedLimeName || p.Name == BleachingPowderName || p.Name == AluminiumHydroxideName || p.Name == SodiumBicarbonateName // white powders: sacks lettered SODA ASH and CaCl2
                                || p.Name == AmmoniumNitrateName || p.Name == UreaName || p.Name == MonoammoniumPhosphateName || p.Name == DiammoniumPhosphateName // fertiliser granules: loose material, so sacks
                                || p.Name == SodiumNitrateName || p.Name == MonosodiumPhosphateName || p.Name == DisodiumPhosphateName || p.Name == TrisodiumPhosphateName || p.Name == SodiumIodideName || p.Name == SodiumSulphiteName || p.Name == LithiumChlorideName // white powders in lettered sacks
                                || p.Name == SodiumMetavanadateName || p.Name == AmmoniumMetavanadateName || p.Name == VanadiumPentoxideName || p.Name == VanadiumCatalystName || p.Name == SodiumNitriteName || p.Name == ZincOxideName
                                || p.Name == SodiumOxideName || p.Name == LithiumOxideName || p.Name == PotassiumOxideName || p.Name == PotassiumNitriteName || p.Name == VanadiumTetroxideName || p.Name == SodiumFluorideName; // vanadium and nitrite powders: sacks until they get their own lettering
                    bool ingot = p.Name == AluminiumIngotName || p.Name == MagnesiumIngotName || p.Name == TitaniumIngotName || p.Name == SodiumName; // the vanilla ingot in the metal's own colour
                    if (!mould && !sack && !ingot && lumpMesh == null)
                    {
                        Tint(ore.gameObject, p.Colour * 2f, matte: !p.Metal, contrast: p.Contrast); // metals keep iron ore's specular map and gloss
                        TintIcons(ore, p.Colour * 2f, p.Contrast);
                    }
                    // Smaller, draggy and grippy so a dropped stack sits like a heap instead of rolling away.
                    ItemPhysics.Setup(ore, new ItemPhysics.Look { Scale = lumpMesh != null || ingot ? 1f : sack ? BagScale : p.Scale, Drag = 0.6f, AngularDrag = 6f }); // lumps are the size of the vanilla ore they wear
                    // Tailings are waste: a half-size stack makes dumping them on the floor a hassle, so the Spoil Tip is the sensible disposal (with loose-item settling off).
                    if (p.Name == TailingsName) ore.MaxQuantity = TailingsStack;
                    if (mould)
                    {
                        ore.MaxQuantity = 1; // a mould is one tool, not a stack
                        ItemArt.ApplyKit(ore, ItemArt.FindPalette(sources)); // a steel form box on the game's palette (Art/blender/make_kits.py)
                    }
                    else if (ingot)
                    {
                        ItemArt.ApplyIngot(ore, sources.Find(q => q != null && q.PrefabName == "ItemSteelIngot"), p.Colour);
                        ore.SlotType = Assets.Scripts.Objects.Slot.Class.Ingot; // the class vanilla ingots have, so an ingot-only slot (the Autolathe's import) takes it
                        // Vanilla ingots cannot be split from the R menu; ours are ore stacks, whose prefab carries the two split buttons. Remove them.
                        try
                        {
                            int removed = ore.Interactables == null ? 0 : ore.Interactables.RemoveAll(i => i != null && (i.Action == InteractableType.Button1 || i.Action == InteractableType.Button2));
                            Plugin.Debug($"{p.Name}: {removed} split button(s) removed from the R menu (vanilla ingots cannot be split).");
                        }
                        catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] {p.Name}: split buttons not removed: {e.Message}"); }
                    }
                    else if (sack)
                        ItemArt.ApplyLump(ore, sources.Find(q => q != null && q.PrefabName == "ItemWasteBagFilled"), boxCollider: true); // the vanilla waste bag with our label (Art/blender/make_bags.py)
                    else if (lumpMesh != null)
                        // The pale salts on ice lumps must not glow with the ice's own colour (Magnesium Sulphate on Nitrice showed green in the shade).
                        // Perchlorate and Pyrite keep their borrowed material as it is.
                        ItemArt.ApplyLump(ore, sources.Find(q => q != null && q.PrefabName == lumpMesh),
                            ownTint: p.Name == MagnesiumSulphateName || p.Name == EpsomiteName || p.Name == GypsumName || p.Name == HaliteName
                                  || p.Name == AluminiumChlorideName || p.Name == CalciumChlorideName || p.Name == SodiumSulphateName
                                  || p.Name == FluoriteName || p.Name == CryoliteName
                                  || p.Name == SodaMonohydrateName || p.Name == SodiumSulphideName || p.Name == AluminiumSulphateName || p.Name == SodiumSilicateName
                                  || p.Name == NiterName || p.Name == CalciumNitrateName || p.Name == CalciumChlorateName || p.Name == AmmoniumSulphateName || p.Name == AmmoniumChlorideName || p.Name == KieseriteName || p.Name == OlivineName || p.Name == SylviteName || p.Name == LithiumCarbonateName || p.Name == SpodumeneName || p.Name == BischofiteName || p.Name == LautariteName || p.Name == SodiumChlorateName || p.Name == SodiumPerchlorateName || p.Name == LithiumHydroxideMonohydrateName || p.Name == GlaubersSaltName || p.Name == LithiumSulphateName || p.Name == MethaneClathrateName || p.Name == AmmoniaHydrateName); // the Phase 6A salts and the two fluorides are on ice lumps too. Art/blender/make_lumps.py
                    else
                        ItemArt.Apply(ore); // real mesh, texture and thumbnail if the art files are in the mod folder
                });
            }

            // Generated precipitate items (DESIGN-NOTES-BELT-FILTER.md, Mining/Precipitates.cs): per precipitate, "Wet X" (out of the Precipitation Tank), "X Filter Cake" (out of the
            // Belt Filter) and, where drying unwashed leaves salts in it, "Crude X", in the product's colour on SHARED meshes (Art/review/wet_items_concept.md: a slab-like puck for the cake,
            // a blob for the wet item). All are ore clones like every Processed item. Names come from the language files (Tools/gen_precipitate_text.py). Wet X and the cake dry
            // (Patches/PrecipitateDrying.cs); Crude X is already dry and is re-wetted in the Leach Tank.
            foreach (var prec in Murk.Regolith.Mining.Precipitates.All)
            {
                var product = ProcessedItems.Where(q => q.Name == prec.Product).Select(q => (Color?)q.Colour).FirstOrDefault();
                Color? colour = prec.Colour != null ? new Color(prec.Colour[0], prec.Colour[1], prec.Colour[2]) : product;
                if (colour == null) { Plugin.Log.LogWarning($"[Regolith] Precipitate {prec.Id}: product {prec.Product} is not a processed item and the entry has no colour; no wet or cake item made."); continue; }
                var made = new System.Collections.Generic.List<(string, string, bool)> { (prec.WetItem, "SharedWetPrecipitate", true) };
                if (!prec.DryOnly && !prec.SharedCake) made.Add((prec.CakeItem, "SharedFilterCake", true)); // a dryOnly wet item is never washed (Wet Chalk Mud)
                if (prec.HasCrude) made.Add((prec.CrudeItem, "SharedCrudePrecipitate", false));
                foreach (var (itemName, artName, dries) in made)
                {
                    Clone<Ore>(sources, "ItemIronOre", itemName, ore =>
                    {
                        ore.SpawnContents?.Clear();
                        ore.CreatedReagentMixture = new Reagents.ReagentMixture(); // cloned from iron ore, so it would smelt into iron
                        ItemArt.ApplyLump(ore, sources.Find(q => q != null && q.PrefabName == "ItemIronOre"), artName: artName, multiply: colour);
                        TintIcons(ore, colour.Value); // the neutral grey icon times the product's colour
                        ItemPhysics.Setup(ore, new ItemPhysics.Look { Scale = 1f, Drag = 0.6f, AngularDrag = 6f }); // the mesh is modelled at its real size
                        if (dries) ore.gameObject.AddComponent<Murk.Regolith.Patches.PrecipitateDrying>(); // dries in the open above 323 K (Patches/PrecipitateDrying.cs)
                    });
                }
            }

            // Bus Bar for the Molten-Salt Electrolyser: a consumable cartridge (a gas filter clone: a Consumable whose Quantity is its condition) that plugs into a
            // port on the machine. Its slot class is one no other port in the game takes (Torpedo), and the machine's port also names its hash (BusBarPatches.cs).
            // Worn out it stays an item, recyclable like an empty filter. Its look is the filter's until the art pass gives it its own.
            foreach (var barName in new[] { BusBarName, BusBarAluminiumName })
            Clone<Assets.Scripts.Objects.Items.GasFilter>(sources, "ItemGasFilterCarbonDioxide", barName, f =>
            {
                f.SlotType = Assets.Scripts.Objects.Slot.Class.Cartridge;
                f.MaxQuantity = 100f;
                f.Quantity = 100f;
                // Art (Art/blender/make_kits.py bus_bar): a copper bar with silver-plated contact ends and an insulated grip, on the game's palette, at its
                // modelled size (0.084 x 0.116 x 0.287 m, long axis z). The socket on the Electrolyser is drawn to it (make_electrolyser.py BUS_*).
                ItemArt.ApplyKit(f, ItemArt.FindPalette(sources));
            });

            // Ingot colour check: the game's own ingots' material colours, and how far each of ours is from the nearest of them and from each
            // other (distance in RGB, 0..1.73). Ours must stay clear of all of them; under 0.10 is too close to tell apart.
            try
            {
                var vanillaIngots = new System.Collections.Generic.List<(string name, Color colour)>();
                foreach (var q in sources)
                {
                    if (q == null || q.PrefabName == null || !q.PrefabName.EndsWith("Ingot") || q.PrefabName.StartsWith("ItemRegolith")) continue;
                    var m = q.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
                    if (m == null || !m.HasProperty("_Color")) continue;
                    vanillaIngots.Add((q.PrefabName, m.GetColor("_Color")));
                }
                Plugin.Log.LogInfo($"[Regolith] Vanilla ingot colours: {string.Join("; ", vanillaIngots.Select(v => $"{v.name} ({v.colour.r:0.00}, {v.colour.g:0.00}, {v.colour.b:0.00})"))}.");
                float Dist(Color a, Color b) => Mathf.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));
                var ours = ProcessedItems.Where(p => p.Name == AluminiumIngotName || p.Name == MagnesiumIngotName || p.Name == TitaniumIngotName).ToList();
                foreach (var p in ours)
                {
                    var others = vanillaIngots.Concat(ours.Where(o => o.Name != p.Name).Select(o => (o.Name, o.Colour))).OrderBy(v => Dist(v.Item2, p.Colour)).ToList();
                    if (others.Count == 0) continue;
                    float d = Dist(others[0].Item2, p.Colour);
                    var line = $"[Regolith] Ingot colour {p.Name} ({p.Colour.r:0.00}, {p.Colour.g:0.00}, {p.Colour.b:0.00}): nearest is {others[0].Item1} at distance {d:0.00}.";
                    if (d < 0.10f) Plugin.Log.LogWarning(line + " TOO CLOSE: change it."); else Plugin.Log.LogInfo(line);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Ingot colour check failed: {e.Message}"); }

            var can = Clone<global::Objects.DirtCanister>(sources, "ItemDirtCanister", SoilCanName, c =>
            {
                c.MaxCollectedDirt = 100f; // the Dirt Canister holds 64; 32 made the can pointless
                // Its look. It was a TINTED COPY of every texture the canister wears, the five fill lights included (they went pale and
                // hard to read), and a tinted copy of its icon. Now nothing of the game's is altered: the body's one painted part, the
                // band, wears the game's own white paint material where the Dirt Canister wears orange, the fill lights keep their own
                // colours, and the icon is our own render (Art/blender/make_soilcan.py).
                Material white = null;
                foreach (var src in sources)
                {
                    if (src == null) continue;
                    foreach (var r in src.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                            if (m != null && m.name == "ColorWhite") { white = m; break; }
                    if (white != null) break;
                }
                var body = c.GetComponent<MeshRenderer>();
                if (white != null && body != null)
                {
                    var was = body.sharedMaterials;
                    var now = new Material[was.Length];
                    for (int i = 0; i < was.Length; i++) now[i] = was[i] != null && was[i] == c.PaintableMaterial ? white : was[i];
                    if (c.PaintableMaterial == null || !was.Contains(c.PaintableMaterial)) for (int i = 0; i < now.Length; i++) now[i] = white; // one painted slot, whatever it is called
                    body.sharedMaterials = now;
                    c.PaintableMaterial = white; // so a spray can still repaints it, from white
                    Plugin.Log.LogInfo($"[Regolith] Soil Can: body on the game's {white.name} material (was [{string.Join(", ", was.Select(m => m == null ? "none" : m.name))}]); fill lights untouched.");
                }
                else Plugin.Log.LogWarning($"[Regolith] Soil Can keeps the Dirt Canister's look (white paint material found {white != null}, body renderer {body != null}).");
                ItemArt.Apply(c); // the icon only: there is no model file for it
            });
            SoilCanHash = can != null ? can.PrefabHash : 0;

            // Rock Crusher: a copy of the Recycler body plus its kit. Behaviour comes from CrusherPatches.
            var crusher = Clone<Structure>(sources, "StructureRecycler", RockCrusherName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var kit = Clone<MultiConstructor>(sources, "ItemKitRecycler", RockCrusherKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (crusher != null) k.Constructables.Add(crusher);
            });
            if (crusher != null && kit != null && crusher.BuildStates != null && crusher.BuildStates.Count > 0 && crusher.BuildStates[0].Tool != null)
                crusher.BuildStates[0].Tool.ToolEntry = kit; // building and deconstructing hand out our kit, not the Recycler's

            // Trommel: a copy of the Sorter body (chute in, two chute outs) plus its kit. Behaviour comes from TrommelPatches.
            var trommel = Clone<Structure>(sources, "StructureSorter", TrommelName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var trommelKit = Clone<MultiConstructor>(sources, "ItemKitSorter", TrommelKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (trommel != null) k.Constructables.Add(trommel);
            });
            if (trommel != null && trommelKit != null && trommel.BuildStates != null && trommel.BuildStates.Count > 0 && trommel.BuildStates[0].Tool != null)
                trommel.BuildStates[0].Tool.ToolEntry = trommelKit;

            // Rock Crusher: a double-roll crusher designed as one machine on the Recycler's frame (Art/blender/make_crusher.py). New body and rolls;
            // the Recycler's doors, bin, switch and window stay. Body panels repaint; guard, hazard blocks, icon, liners and rolls are fixed colours.
            // The Recycler's own connection plates (power, data) and recessed switch bezel are kept: the same boxes as KEEP in make_crusher.py.
            Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }
            MachineArt.ReplaceMeshes(crusher, "RockCrusher_Body",
                new[] { Box(-0.055f, 0.055f, -0.06f, 0.13f, 0.225f, 0.26f), Box(0.445f, 0.555f, -0.06f, 0.13f, 0.225f, 0.26f), Box(-0.165f, 0.005f, 0.675f, 0.78f, 0.23f, 0.256f) },
                null, null, ("Spin1", "RockCrusher_RollA"), ("Spin2", "RockCrusher_RollB"));
            MachineArt.StagesFromBody(crusher); // construction stages show our body going up, not the donor (all machines)
            // Emptying levers (Patches/EmptyLeverPatches.cs): the Evaporation Chamber's Open lever, copied onto the four machines whose bodies have none.
            var chamberForLever = sources.Find(p => p != null && p.PrefabName == "StructureEvaporationChamber");
            Murk.Regolith.Patches.EmptyLever.Install(crusher, chamberForLever, new Vector3(0.0965f, -0.406f, 0.033f));   // on the front below the icon plate, centre (-0.075, 0.23)
            MachineArt.RemakeGlass(crusher); // the Recycler's pane shows no haze on our body: make the glass again as a plain object (replaces the GlassTest copy)

            // Trommel: a rotary screen designed as one machine on the Sorter's frame (Art/blender/make_trommel.py). The Sorter's body is the child
            // "BuildState1"; its combined power and data plate and its switch bezel are kept (the same boxes as KEEP in the script). The screen drum
            // is our own object on a spinner, in the quarter the Sorter leaves empty. The bins, arrows and switch are untouched; the Sorter icon is hidden.
            MachineArt.ReplaceMeshes(trommel, "Trommel_Body",
                new[] { Box(-0.058f, 0.058f, -0.06f, 0.13f, 0.215f, 0.26f), Box(-0.225f, -0.035f, 0.645f, 0.795f, 0.23f, 0.27f) }, null, "BuildState1");
            MachineArt.StagesFromBody(trommel, "BuildState1");
            Murk.Regolith.Patches.EmptyLever.Install(trommel, chamberForLever, new Vector3(0.1715f, -0.421f, 0.035f));   // on the front below the icon plate, centre (0, 0.215)
            MachineArt.AddSpinner(trommel, "Trommel_Drum", new Vector3(-0.19f, 0.535f, -0.50f), Vector3.forward, 90f);
            MachineArt.Hide(trommel, "SorterIcon");

            // Basic Kiln: a copy of the Furnace body plus its kit. Behaviour comes from KilnPatches.
            var kiln = Clone<Structure>(sources, "StructureFurnace", KilnName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            // Basic Kiln (Art/blender/make_kiln.py): the Furnace's frame, vessel, controls, pipes and data port are kept; its pedestal and bin collar
            // are dropped; a brick base to the floor, a lid, and a feed and a discharge housing are added. Feed and discharge move from top and
            // bottom to the sides: the bin to the +z side at the upper level, the doors to the -z side at floor level, and the chute connections
            // to the cells beside them. Everything is in the Furnace's root frame (y up), so the placement rotation does not enter.
            if (kiln != null)
            {
                // The feed bin, laid on its side, reaches back to z 0.23, inside the vessel (radius 0.40): cut the vessel's wall away inside the bin, so
                // the hatch opens into the kiln. CUT in the script.
                MachineArt.CutVanilla = new[] { Box(-0.190f, 0.190f, 0.312f, 0.688f, 0.20f, 0.47f) };
                MachineArt.ReplaceMeshes(kiln, "BasicKiln_Body",
                    new[] { Box(-5f, 5f, -5f, 5f, -5f, 5f) },
                    new[] { Box(-0.40f, 0.40f, -0.30f, 0.075f, -0.40f, 0.40f), Box(-0.30f, 0.215f, 0.60f, 0.80f, -0.36f, 0.36f),
                            Box(-0.32f, 0.32f, 0.28f, 0.61f, 0.36f, 0.56f) }, null); // third box: the two curved frame bands where they crossed the feed opening
                var onSide = Quaternion.Euler(90f, 0f, 0f); // up (+y) becomes outwards (+z)
                // Whole groups, in root space: the bin hangs under 'ImportBinHazardStripes', the doors and export slot under 'ExportGate'.
                // The bin is also rolled a quarter turn about the outward axis, so its hazard strip lies along the top of its mouth (unrolled it stood
                // upright across one side of the opening).
                MachineArt.Relocate(kiln, Quaternion.Euler(0f, 0f, -90f) * onSide, new Vector3(0f, 0.50f, -0.17f), "ImportBinHazardStripes", "BoxColliderTriggerImport"); // bin centre (0, 0.59, 0) -> (0, 0.50, 0.42)
                MachineArt.Relocate(kiln, onSide, new Vector3(0f, -0.50f, -0.355f), "ExportGate");                                       // doors from underneath to the face at z -0.60, floor level
                MachineArt.MoveConnection(kiln, "Chute", "Input", new Vector3(0f, 0.5f, 1.04f), Vector3.back);       // was above, facing down
                MachineArt.MoveConnection(kiln, "Chute", "Output", new Vector3(0f, -0.5f, -0.93f), Vector3.forward); // was below, facing up; now in the floor-level cell
                MachineArt.StagesFromBody(kiln, null, // designed stages: the same boxes as STAGES in Art/blender/review_stages.py
                    new[] { Box(-0.52f, 0.52f, -1.05f, 0.085f, -0.52f, 0.52f) },      // the brick base
                    new[] { Box(-0.80f, 0.56f, -1.05f, 0.600f, -0.535f, 0.535f) });  // vessel and frame: no lid, flue or housings
                MachineArt.GhostFromBody(kiln);
                // The brick base runs from the floor (y -1.0) to the vessel (y 0.10), below the donor Furnace's own colliders: small items fell into
                // it and rolled under, and the analyser tablet's ray passed through it. A solid drum of the base's own size (footing radius 0.54).
                MachineArt.AddDrumCollision(kiln, -1.0f, 0.10f, 0.52f);
                MachineArt.DescribeColliders(kiln);   // the donor's colliders and ours, read in the log to confirm where the donor's stop
            }            var kilnKit = Clone<MultiConstructor>(sources, "ItemKitFurnace", KilnKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (kiln != null) k.Constructables.Add(kiln);
            });
            if (kiln != null && kilnKit != null && kiln.BuildStates != null && kiln.BuildStates.Count > 0 && kiln.BuildStates[0].Tool != null)
                kiln.BuildStates[0].Tool.ToolEntry = kilnKit;
            // The basic kiln is the entry-level machine: its vessel stage takes iron sheets, not the steel ones the donor Furnace asks for.
            if (kiln != null && kiln.BuildStates != null)
            {
                var ironSheets = sources.FirstOrDefault(q => q != null && q.PrefabName == "ItemIronSheets") as Item;
                foreach (var bs in kiln.BuildStates)
                {
                    var tool = bs?.Tool;
                    if (tool == null || ironSheets == null) continue;
                    if (tool.ToolEntry != null && tool.ToolEntry.PrefabName == "ItemSteelSheets") tool.ToolEntry = ironSheets;
                    if (tool.ToolEntry2 != null && tool.ToolEntry2.PrefabName == "ItemSteelSheets") tool.ToolEntry2 = ironSheets;
                }
            }

            // Spoil Tip: a copy of the Chute Outlet body plus its own kit (the outlet is built from the shared chute kit).
            var spoilTip = Clone<Structure>(sources, "StructureChuteOutlet", SpoilTipName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var spoilKit = Clone<MultiConstructor>(sources, "ItemKitChute", SpoilTipKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (spoilTip != null) k.Constructables.Add(spoilTip);
            });
            if (spoilTip != null && spoilKit != null && spoilTip.BuildStates != null && spoilTip.BuildStates.Count > 0 && spoilTip.BuildStates[0].Tool != null)
            {
                spoilTip.BuildStates[0].Tool.ToolEntry = spoilKit;
                spoilTip.BuildStates[0].Tool.EntryQuantity = 1; // the shared chute kit takes 2; one Spoil Tip kit builds one tip
            }

            // Spoil Tip (Art/blender/make_spoiltip.py): the Chute Outlet's cube becomes a quarter-round discharge elbow. Its door collar, inlet flange
            // and data plate are kept (the same boxes as KEEP in the script); the doors are separate objects and untouched. No connection moves.
            if (spoilTip != null)
            {
                MachineArt.ReplaceMeshes(spoilTip, "SpoilTip_Body",
                    new[] { Box(-0.30f, 0.30f, -0.30f, 0.35f, 0.245f, 0.40f), Box(-0.30f, 0.30f, -0.30f, -0.215f, -0.30f, 0.40f), Box(0.245f, 0.40f, -0.13f, 0.13f, -0.11f, 0.11f) }, null, null); // from x 0.245: the plate's back is at exactly 0.250, and a box starting there dropped the plate and kept only its icon
                MachineArt.StagesFromBody(spoilTip);
                MachineArt.GhostFromBody(spoilTip);
            }

            // Leach Tank: a copy of the Water Purifier body plus its kit. Behaviour comes from LeachTankPatches.
            var leach = Clone<Structure>(sources, "StructureWaterPurifier", LeachTankName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var leachKit = Clone<MultiConstructor>(sources, "ItemKitWaterPurifier", LeachTankKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (leach != null) k.Constructables.Add(leach);
            });
            if (leach != null && leachKit != null && leach.BuildStates != null && leach.BuildStates.Count > 0 && leach.BuildStates[0].Tool != null)
                leach.BuildStates[0].Tool.ToolEntry = leachKit;

            // Leach Tank (Art/blender/make_leachtank.py): on the Water Purifier's base stand a square feed housing round the bin and a round
            // stirred vat. Kept from vanilla (the same boxes as KEEP in the script): the base with both pipe stubs and both plates, the bin's
            // hazard sill, the faces behind the screen and switch. The body mesh is on the child 'BuildState02'. No connection moves.
            // Solids leave by the outlet on the vat's back: the behaviour code looks for a child called "SaltOutlet" and feeds a chute there.
            if (leach != null)
            {
                MachineArt.ReplaceMeshes(leach, "LeachTank_Body",
                    new[] { Box(-0.40f, 0.90f, -0.20f, 0.145f, -0.30f, 0.30f), Box(-0.23f, 0.23f, 0.295f, 0.345f, 0.21f, 0.26f), Box(0.33f, 0.66f, 0.55f, 0.875f, 0.19f, 0.27f) },
                    null, "BuildState02");
                MachineArt.AddMarker(leach, "SaltOutlet", new Vector3(0.5f, 0.5f, -0.5f)); // OUTLET in the script: the chute cell behind the vat
                // The outlet wears the game's own export doors: the Advanced Furnace's two leaves, turned from its -x face to our -z (DOOR_SHIFT in the script).
                MachineArt.CopyParts(leach, sources.Find(p => p != null && p.PrefabName == "StructureAdvancedFurnace"), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.5f, 0.462f, 0.528f), "Open1", "Open2");
                // A real output (Patches/RegolithExport.cs): export slot in the hollow behind the doors, a Chute/Output connection to the chute
                // cell behind the vat, and the two leaves hinged on their outer edges, swinging inwards.
                MachineArt.AddExport(leach, new Vector3(0.5f, 0.42f, -0.13f), new Vector3(0.5f, 0.5f, -0.5f), Vector3.forward,
                    "RegolithOpen1", new Vector3(0.743f, 0.5f, -0.221f), 80f, "RegolithOpen2", new Vector3(0.257f, 0.5f, -0.221f), -80f);
                MachineArt.StagesFromBody(leach, "BuildState02", // designed stages: the same boxes as STAGES in Art/blender/review_stages.py
                    new[] { Box(-0.45f, 0.95f, -0.20f, 0.31f, -0.35f, 0.35f) },       // the base and the first course of the feed housing
                    new[] { Box(-0.45f, 0.95f, -0.20f, 0.985f, -0.262f, 0.30f) });   // housing and vat to their rims: no caps, drives, feeder or outlet housing
                MachineArt.GhostFromBody(leach, "BuildState02");
                Murk.Regolith.Patches.EmptyLever.Install(leach, chamberForLever, new Vector3(0.6615f, -0.196f, -0.0005f)); // on the control plate below the screen, centre (0.49, 0.44)
            }

            // Crystalliser: a copy of the Evaporation Chamber body plus its kit. Behaviour comes from CrystalliserPatches.
            var cryst = Clone<Structure>(sources, "StructureEvaporationChamber", CrystalliserName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var crystKit = Clone<MultiConstructor>(sources, "ItemKitEvaporationChamber", CrystalliserKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (cryst != null) k.Constructables.Add(cryst);
            });
            if (cryst != null && crystKit != null && cryst.BuildStates != null && cryst.BuildStates.Count > 0 && cryst.BuildStates[0].Tool != null)
                cryst.BuildStates[0].Tool.ToolEntry = crystKit;

            // Precipitation Tank (DESIGN-NOTES-PRECIPITATION-TANK.md): a clone of the Evaporation Chamber, like the Crystalliser, with its kit cloned from the
            // vanilla liquid tank kit (printed at the Pipe Bender; Regolith/GameData/pipebender.xml). Model, ports and chute: Content/PrecipitationTankArt.cs (applied below once it exists).
            // Behaviour: Patches/PrecipitationTankPatches.cs.
            var precip = Clone<Structure>(sources, "StructureEvaporationChamber", PrecipitationTankName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var precipKit = Clone<MultiConstructor>(sources, "ItemKitLiquidTank", PrecipitationTankKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (precip != null) k.Constructables.Add(precip);
            });
            if (precipKit == null) Plugin.Log.LogWarning("[Regolith] Precipitation Tank kit: ItemKitLiquidTank was not found or is not a MultiConstructor.");
            if (precip != null && precipKit != null && precip.BuildStates != null && precip.BuildStates.Count > 0 && precip.BuildStates[0].Tool != null)
                precip.BuildStates[0].Tool.ToolEntry = precipKit;
            // The look (Art/review/precipitation_tank_wiring.md): body, plates to the back, grey, doors, chute, the two added liquid ports, moves, collision, stages, ghost.
            if (precip != null) PrecipitationTankArt.Apply(sources, precip);

            // Belt Filter (DESIGN-NOTES-BELT-FILTER.md): a clone of the Water Purifier, like the Leach Tank, with its kit cloned from the Water Purifier kit. The look, ports and
            // chute: Content/BeltFilterArt.cs (Art/review/belt_filter_wiring.md). The filter behaviour is Patches/BeltFilterPatches.cs.
            var belt = Clone<Structure>(sources, "StructureWaterPurifier", BeltFilterName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            // The other hand (an optional build choice via the mouse wheel at build time): a second structure,
            // mirrored in x, on the same kit. The built hand stays first, so it is what the kit offers to begin with. Both behave alike (BeltFilter.Is).
            var beltMirrored = Clone<Structure>(sources, "StructureWaterPurifier", BeltFilterMirroredName, st => { });
            var beltKit = Clone<MultiConstructor>(sources, "ItemKitWaterPurifier", BeltFilterKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (belt != null) k.Constructables.Add(belt);
                if (beltMirrored != null) k.Constructables.Add(beltMirrored);
            });
            foreach (var hand in new[] { belt, beltMirrored })
            {
                if (hand != null && beltKit != null && hand.BuildStates != null && hand.BuildStates.Count > 0 && hand.BuildStates[0].Tool != null)
                    hand.BuildStates[0].Tool.ToolEntry = beltKit;
                if (hand is Assets.Scripts.Objects.Pipes.Device beltDevice) beltDevice.UsedPower = Murk.Regolith.Patches.BeltFilterTuning.OnWatts; // a flat draw while on, so it stays powered when idle (the game unpowers a device that draws nothing)
            }
            if (belt != null) BeltFilterArt.Apply(sources, belt);
            if (beltMirrored != null) BeltFilterArt.Apply(sources, beltMirrored, leftToRight: true);

            // Paddle Dryer (DESIGN-NOTES-PADDLE-DRYER.md): a clone of the Water Purifier like the Belt Filter, both hands on one kit.
            // Look and ports: Content/PaddleDryerArt.cs (Art/review/paddle_dryer_wiring.md). Behaviour: Patches/PaddleDryerPatches.cs.
            var dryer = Clone<Structure>(sources, "StructureWaterPurifier", PaddleDryerName, st => { });
            var dryerMirrored = Clone<Structure>(sources, "StructureWaterPurifier", PaddleDryerMirroredName, st => { });
            var dryerKit = Clone<MultiConstructor>(sources, "ItemKitWaterPurifier", PaddleDryerKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (dryer != null) k.Constructables.Add(dryer);
                if (dryerMirrored != null) k.Constructables.Add(dryerMirrored);
            });
            foreach (var hand in new[] { dryer, dryerMirrored })
            {
                if (hand != null && dryerKit != null && hand.BuildStates != null && hand.BuildStates.Count > 0 && hand.BuildStates[0].Tool != null)
                    hand.BuildStates[0].Tool.ToolEntry = dryerKit;
                if (hand is Assets.Scripts.Objects.Pipes.Device dryerDevice) dryerDevice.UsedPower = Murk.Regolith.Patches.DryerTuning.IdleWatts;
            }
            if (dryer != null) { PaddleDryerArt.Apply(sources, dryer); Murk.Regolith.Patches.DryerElementButton.Install(dryer, true); }
            if (dryerMirrored != null) { PaddleDryerArt.Apply(sources, dryerMirrored, leftToRight: false); Murk.Regolith.Patches.DryerElementButton.Install(dryerMirrored, false); }

            // Nutrient Doser (DESIGN-NOTES-LIQUID-FEED.md): a clone of the one-cell in-line liquid tank, built from its kit alone.
            // Look: Art/blender/make_nutrientdoser.py (Art/review/nutrient_doser_wiring.md). Behaviour: Patches/NutrientDoserPatches.cs.
            var doser = Clone<Structure>(sources, "StructureInLineTankLiquid1x1", NutrientDoserName,
                st => HarmonyLib.AccessTools.Field(typeof(Assets.Scripts.Objects.Pipes.Pipe), "volume").SetValue(st, Murk.Regolith.Patches.NutrientDoser.PipeLitres));
            var doserKit = Clone<MultiConstructor>(sources, "ItemKitWaterPurifier", NutrientDoserKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (doser != null) k.Constructables.Add(doser);
            });
            if (doser != null && doserKit != null) NutrientDoserArt.Apply(sources, doser, doserKit);

            // Crystalliser (Art/blender/make_crystalliser.py): the Evaporation Chamber's jacket, base, console and pipe stubs are kept. Its cone
            // and ribbed neck (styling only) are dropped for a settling cone on legs; its rim, lid, top lugs and four tie rods are cut away for
            // a dished head; and the heat pipe (the Crystalliser heats electrically) gives its cell and its connection to the salt outlet: a
            // cowl from the chamber to the game's export doors, with a real chute output. The body mesh is on the child 'BuildState02'.
            if (cryst != null)
            {
                const float rod = 0.3635f, vx = -0.25f, vz = -0.25f, domeY = 1.105f; // CUTS, ROD_OFF and DOME_Y in the script. The rods are 0.3635 from the axis on each of x and z (measured from their triangles; radius 0.015). It was 0.379, taken from the lugs, which put the rod's inner edge 0.6 mm outside the cut box and left a hairline of each rod standing.
                var cuts = new System.Collections.Generic.List<Bounds> { Box(0.010f, 0.268f, 0.293f, 0.707f, -0.743f, -0.257f),   // the door hollow: the leaves swing in here
                                              Box(-0.68f, 0.18f, domeY, 1.30f, -0.68f, 0.155f) };       // rim, lid and top lugs
                foreach (var sx in new[] { -1f, 1f })
                    foreach (var sz in new[] { -1f, 1f })
                        cuts.Add(Box(vx + sx * rod - 0.03f, vx + sx * rod + 0.03f, 0.20f, domeY + 0.01f, vz + sz * rod - 0.03f, vz + sz * rod + 0.03f)); // tie rods
                MachineArt.CutVanilla = cuts.ToArray();
                MachineArt.DropVanillaCylinders = new[] { (vx, vz, 0.52f, 0.125f, 0.556f) };            // the cone and ribbed neck
                MachineArt.ReplaceMeshes(cryst, "Crystalliser_Body", new[] { Box(-2f, 2f, -2f, 2f, -2f, 2f) }, null, "BuildState02");
                // The doors: the Advanced Furnace's two leaves, turned half round to face +x (DOOR_SHIFT in the script).
                MachineArt.CopyParts(cryst, sources.Find(p => p != null && p.PrefabName == "StructureAdvancedFurnace"), Quaternion.Euler(0f, 180f, 0f), new Vector3(-0.528f, 0.462f, -0.5f), "Open1", "Open2");
                // A real output: export slot in the hollow, the heat connection (Pipe/Input2) converted in place into the Chute/Output at the
                // centre of the chute cell on the +x side, and the two leaves hinged on their outer edges.
                MachineArt.AddExport(cryst, new Vector3(0.12f, 0.42f, -0.5f), new Vector3(0.5f, 0.5f, -0.5f), Vector3.left,
                    "RegolithOpen1", new Vector3(0.221f, 0.5f, -0.257f), 80f, "RegolithOpen2", new Vector3(0.221f, 0.5f, -0.743f), -80f, "Pipe", "Input2");
                MachineArt.StagesFromBody(cryst, "BuildState02", // designed stages: the same boxes as STAGES in Art/blender/review_stages.py
                    new[] { Box(-9f, 9f, -9f, 0.20f, -9f, 9f) },                      // the base ring, deck and feet
                    new[] { Box(-9f, 9f, -9f, 1.09f, -9f, 9f) });                     // legs, cone, cowl and chamber: no head
                MachineArt.GhostFromBody(cryst, "BuildState02");
            }

            // Electric Kiln: a copy of the Advanced Furnace body (power, gas pumps) plus its kit. Behaviour comes from KilnPatches.
            var electric = Clone<Structure>(sources, "StructureAdvancedFurnace", ElectricKilnName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            // Electric Kiln (Art/blender/make_electrickiln.py): the whole Advanced Furnace body is kept (one keep-all box; its mesh is not
            // script-readable, so it comes back from the graphics card with its normals) and a firebrick jacket with heating elements is added
            // on the drum between the straps. One colour slot: our fixed colours are palette cells on it. No connection, control or door moves.
            if (electric != null)
            {
                // The console's top: the two orange handles either side of the pressure gauge are dropped, stems and all; the gauge
                // moves to the wheel side (its triangles here, its needle below); the temperature dial takes the lever side. Boxes = DROP, MOVE and
                // GAUGE_SHIFT in the script.
                var gaugeShift = new Vector3(-0.149f, 0f, 0f);
                MachineArt.MoveVanilla = new[] { (Box(-0.126f, 0.126f, 0.385f, 0.70f, 0.60f, 0.80f), gaugeShift), (Box(-0.08f, 0.08f, 0.385f, 0.70f, 0.555f, 0.70f), gaugeShift) };
                MachineArt.ReplaceMeshes(electric, "ElectricKiln_Body", new[] { Box(-5f, 5f, -5f, 5f, -5f, 5f) },
                    new[] { Box(0.095f, 0.40f, 0.40f, 0.70f, 0.60f, 0.71f), Box(-0.40f, -0.095f, 0.40f, 0.70f, 0.60f, 0.71f),
                            Box(0.10f, 0.24f, 0.25f, 0.42f, 0.636f, 0.69f), Box(-0.24f, -0.10f, 0.25f, 0.42f, 0.636f, 0.69f),
                            Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),
                            Box(0.42f, 0.56f, 0.371f, 0.63f, -0.24f, 0.115f), Box(-0.56f, -0.42f, 0.371f, 0.63f, -0.24f, 0.115f) }, null); // last two: the orange valve handles on top of the two side housings (x +-0.451..0.540, y 0.372..0.618, z -0.235..0.108, by palette cell): they turn nothing (controls with no function are removed). Fifth box: the hazard frame and recess the igniter button sat in (x -0.223..-0.099, y 0.197..0.328, z 0.739..0.793, by palette cell). The console's red face behind it (one quad at z 0.753, wider than the box) stays.
                MachineArt.Relocate(electric, Quaternion.identity, gaugeShift, "Needle");
                MachineArt.Hide(electric, "InteriorGlow"); // six small pieces of the donor's glow, left bare where the handles they sat under were dropped (black cold, red hot)
                MachineArt.StageWholeParts = new[] { true, true, false }; // stages 1 and 2 are whole parts of the finished body, picked by the boxes below; stage 3 keeps the triangle rule
                MachineArt.StagesFromBody(electric, null, // designed stages: the same boxes as STAGES in Art/blender/review_stages.py
                    // THREE stages: the Advanced Furnace has three stage objects, and with two arrays the code fell back to height slices.
                    new[] { Box(-0.553f, -0.545f, -0.556f, -0.548f, 0.726f, 0.734f) },   // pick: the donor's frame, with the power and data feet
                    new[] { Box(-0.537f, -0.529f, -0.504f, -0.496f, -0.504f, -0.496f),   // pick: hoops and side housings
                            Box(-0.004f, 0.004f, -0.287f, -0.279f, -0.544f, -0.536f),    // pick: the bare drum
                            Box(-0.004f, 0.004f, -0.604f, -0.596f, -0.754f, -0.746f) },  // pick: the liquid stub
                    new[] { Box(-9f, 9f, -9f, 0.74f, -9f, 0.56f), Box(-9f, 9f, -0.30f, 9f, -9f, 0.688f), Box(-9f, 9f, -9f, 9f, -9f, 0.55f) }); // the whole drum in its brick, and the front CLOSED (FRONT in review_stages.py: all behind the console's plane; the last stage used to be open at the front): no console, gauges or plates
                MachineArt.GhostFromBody(electric);
                // The temperature dial: a bezel like the gauge's (in the body mesh), a knob that turns, two click zones.
                Murk.Regolith.Patches.ElectricKilnDial.Install(electric, "ElectricKiln_Knob", new Vector3(0.144f, 0.505f, 0.744f)); // DIAL in the script
                // The Advanced Furnace's igniter button lights a fire; the Electric Kiln has none (it only set a flag nothing read). No
                // control may exist that does nothing on the redesigned machine.
                MachineArt.RemoveControl(electric, InteractableType.Activate, "ActivateButtonBase", "ActivateButtonRenderer");
            }
            var electricKit = Clone<MultiConstructor>(sources, "ItemKitAdvancedFurnace", ElectricKilnKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (electric != null) k.Constructables.Add(electric);
            });
            if (electric != null && electricKit != null && electric.BuildStates != null && electric.BuildStates.Count > 0 && electric.BuildStates[0].Tool != null)
                electric.BuildStates[0].Tool.ToolEntry = electricKit;

            // Magnetic Separator: a copy of the Sorter body (like the Trommel, which keeps its own look); behaviour in MagneticSeparatorPatches.
            var magSep = Clone<Structure>(sources, "StructureSorter", MagneticSeparatorName, st => { });
            var furnaceTemplate = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureAdvancedFurnace") as Structure; // its three build states are the pattern for staged machines
            // Of the Sorter's fittings (all under its body object) a stage draws only the bins with their hazard lips, and only from the second stage, where the
            // roof and its bin pockets exist; arrows, icon and switch come with the finished machine.
            MachineArt.StageKeeps = (name, stage) => stage >= 1 && (name == "Bin" || name == "BinImport");
            if (magSep is Assets.Scripts.Objects.Pipes.Device sepDevice) sepDevice.UsedPower = Murk.Regolith.Mining.MachinePower.SeparatorWatts; // the Sorter's own draw until now; a flat figure (yields.json machinePower)
            MachineArt.AddBuildStates(magSep, furnaceTemplate, 2, "BuildState1"); // the Sorter has one state; two construction stages are added (designed boxes follow from the art pass)
            MachineArt.StageKeeps = null;
            var magSepKit = Clone<MultiConstructor>(sources, "ItemKitSorter", MagneticSeparatorKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (magSep != null) k.Constructables.Add(magSep);
            });
            if (magSep != null && magSepKit != null && magSep.BuildStates != null && magSep.BuildStates.Count > 0 && magSep.BuildStates[0].Tool != null)
                magSep.BuildStates[0].Tool.ToolEntry = magSepKit;
            // Art (Art/blender/make_separator.py): its own body on the Sorter's frame. The electromagnet lies in a trough across the roof and the
            // -x rear quarter is closed by a drum-end cover, so it is not a Trommel. Kept from the Sorter: the three bins, the arrows, the switch
            // and its bezel, the power and data plate (the same two boxes as the Trommel keeps). No port is added or moved.
            // Paintable: the shell. Fixed: plinth, magnet, cover, dial plate and scale, lamp bezel, icon plate, output marks, vent.
            MachineArt.ReplaceMeshes(magSep, "Separator_Body",
                new[] { Box(-0.058f, 0.058f, -0.06f, 0.13f, 0.215f, 0.26f), Box(-0.225f, -0.035f, 0.645f, 0.795f, 0.23f, 0.27f) }, null, "BuildState1");
            // Two designed stages (the clone has three build states since AddBuildStates). 1: plinth and the open shell, walls up to the top of
            // the bin pockets. 2: + roof with its trough, and the front face (above the power and data plate, which comes last).
            // Finished: magnet, drum cover, dial, lamp, icon plate, output marks, vent, the power and data plate and the switch bezel.
            MachineArt.StagesFromBody(magSep, "BuildState1",
                new[] { Box(-0.35f, 0.35f, -0.06f, 0.745f, -0.765f, 0.24f) },
                new[] { Box(-0.35f, 0.35f, -0.06f, 0.818f, -0.765f, 0.24f), Box(-0.35f, 0.35f, 0.74f, 0.875f, -0.126f, 0.24f), Box(-0.35f, 0.35f, 0.74f, 0.875f, -0.765f, -0.374f),
                        Box(0.299f, 0.35f, 0.74f, 0.875f, -0.38f, -0.12f), Box(-0.35f, -0.299f, 0.74f, 0.875f, -0.38f, -0.12f), // the roof round the trough, not the magnet lying in it
                        Box(-0.35f, 0.35f, 0.126f, 0.875f, 0.23f, 0.2555f) });
            MachineArt.Hide(magSep, "SorterIcon");
            Murk.Regolith.Patches.SeparatorDial.Install(magSep, "Separator_Knob", new Vector3(0.20f, 0.715f, 0.267f));   // Field dial = logic Setting (Patches/SeparatorDialPatches.cs)
            MachineArt.AddIndicator(magSep, "RegolithFieldLamp", new Vector3(0.02f, 0.742f, 0.265f), new Vector3(0.05f, 0.03f, 0.008f), "SeparatorField"); // lit while on and powered
            MachineArt.LinkFinishedParts(magSep); // decals, arrows, dial and lamp belong to the finished machine only
            // No emptying lever: the separator is not in RegolithLogic.Emptiable. If it becomes emptiable, the lever goes where the Trommel's is:
            // EmptyLever.Install(magSep, chamberForLever, new Vector3(0.1715f, -0.421f, 0.035f)).

            // Bulk Hopper and Silo: copies of the Recycler body (chute in, chute out, power, data), plain until the art pass dresses them; behaviour in SiloPatches.
            foreach (var (siloStruct, siloKitName) in new[] { (BulkHopperName, BulkHopperKitName), (SiloName, SiloKitName) })
            {
                var silo = Clone<Structure>(sources, "StructureRecycler", siloStruct, st => { });
                MachineArt.AddBuildStates(silo, furnaceTemplate, 2);
                var siloKit = Clone<MultiConstructor>(sources, "ItemKitRecycler", siloKitName, k =>
                {
                    k.Constructables = new System.Collections.Generic.List<Structure>();
                    if (silo != null) k.Constructables.Add(silo);
                });
                if (silo != null && siloKit != null && silo.BuildStates != null && silo.BuildStates.Count > 0 && silo.BuildStates[0].Tool != null)
                    silo.BuildStates[0].Tool.ToolEntry = siloKit;
                // Art (Art/blender/make_silo.py): designed from scratch on the Recycler's class, as the Kroll Retort is on the furnace's. Kept from
                // the Recycler: its bin (moved up to a feed head above the vessel), its door pair and chute out (unmoved), its switch and bezel,
                // its power and data plates. Its rolls and window are hidden. A vessel on four legs with a free-hanging cone, a screw conveyor
                // to the outlet, a control panel on two posts. Hopper: square bin, 4 cells high. Silo: cylinder, 6 cells high.
                // Paintable: vessel, outlet housing, feed head, control panel; the default is WHITE (real silos are often white).
                // Fixed: legs, bracing, posts, conveyor, lid or dust cap, flange rings, gauge and lamp frames.
                // PROBES: the moved bin, the white default, the new collision, the taller cell box, the discharge button and the level bar.
                if (silo != null)
                {
                    bool tall = siloStruct == SiloName;
                    float binUp = tall ? 2.0f : 1.0f;                                    // the bin's row: 2.5 on the silo, 1.5 on the hopper (it is on 0.5)
                    MachineArt.ReplaceMeshes(silo, tall ? "Silo_Body" : "BulkHopper_Body",
                        new[] { Box(-0.055f, 0.055f, -0.06f, 0.13f, 0.225f, 0.26f), Box(0.445f, 0.555f, -0.06f, 0.13f, 0.225f, 0.26f), Box(-0.165f, 0.005f, 0.675f, 0.78f, 0.23f, 0.256f) }, // power plate, data plate, switch bezel
                        null, null);
                    MachineArt.Hide(silo, "Spin1", "Spin2", "WindowPaneNoShadow");
                    Material whitePaint = furnaceTemplate != null ? furnaceTemplate.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name == "ColorWhite") : null;
                    MachineArt.SetDefaultColour(silo, whitePaint);
                    MachineArt.MoveGroup(silo, new Vector3(0f, binUp, 0f), "BinSlot1");
                    MachineArt.MoveConnection(silo, "Chute", "Input", new Vector3(1.0f, 0.5f + binUp, -0.5f), Vector3.left);
                    // Collision: vessel, panel, outlet housing, feed head. Cells: the Bounds box raised to the machine's own height.
                    if (tall) MachineArt.SetCollision(silo, Box(-0.20f, 0.70f, 1.10f, 2.33f, -0.70f, 0.20f), Box(-0.22f, 0.56f, -0.05f, 1.00f, 0.165f, 0.24f), Box(-0.21f, 0.04f, -0.05f, 0.78f, -0.755f, -0.245f),
                                                      Box(0.37f, 0.80f, 2.30f, 2.75f, -0.75f, -0.25f), Box(0.05f, 0.45f, 0.45f, 1.10f, -0.45f, -0.05f));
                    else MachineArt.SetCollision(silo, Box(-0.16f, 0.66f, 1.10f, 1.26f, -0.66f, 0.16f), Box(-0.22f, 0.56f, -0.05f, 1.00f, 0.165f, 0.24f), Box(-0.21f, 0.04f, -0.05f, 0.78f, -0.755f, -0.245f),
                                                 Box(0.37f, 0.80f, 1.25f, 1.78f, -0.75f, -0.25f), Box(0.05f, 0.45f, 0.45f, 1.10f, -0.45f, -0.05f));
                    var siloCells = silo.Bounds; siloCells.SetMinMax(siloCells.min, new Vector3(siloCells.max.x, tall ? 2.70f : 1.70f, siloCells.max.z));
                    MachineArt.SetFootprint(silo, siloCells, solid: false);
                    // Controls on the panel (PANEL, LEVERS, BUTTON, GAUGE, LAMP in the script): emptying lever, discharge button, level bar, running lamp.
                    Murk.Regolith.Patches.EmptyLever.Install(silo, chamberForLever, new Vector3(0.1915f, -0.186f, 0.020f));   // lever centre (0.02, 0.45) on the panel face
                    Murk.Regolith.Patches.SiloControls.InstallButton(silo, furnaceTemplate, new Vector3(0.20f, 0.62f, 0.243f));
                    MachineArt.AddIndicator(silo, Murk.Regolith.Patches.SiloControls.BarName, new Vector3(0.46f, 0.68f, 0.243f), new Vector3(0.05f, 0.50f, 0.008f), "SiloLevel", "ColorOrange");
                    Murk.Regolith.Patches.SiloControls.InstallLevelBar(silo, Murk.Regolith.Patches.SiloControls.BarName, 0.50f);
                    MachineArt.AddIndicator(silo, "RegolithRunningLamp", new Vector3(0.12f, 0.90f, 0.243f), new Vector3(0.06f, 0.035f, 0.008f), "SiloRunning");
                    // Stages (need the build states AddBuildStates adds; with one state these do nothing). 1: legs, bracing, posts, outlet housing
                    // and conveyor. 2: + the vessel (cone or pyramid, and shell). Finished: lid or roof fittings, feed head, panel, plates, bezel.
                    MachineArt.StagesFromBody(silo, null,
                        new[] { Box(-0.30f, 0.80f, -0.06f, 1.05f, -0.80f, 0.16f), Box(-0.30f, 0.80f, 1.05f, 1.149f, -0.80f, 0.20f), // (z to 0.16 low down keeps the panel's posts out)
                                    // everything under the vessel behind the panel's plane: bracing, outlet, conveyor (the cone comes with the vessel)
                                Box(-0.25f, -0.09f, -0.06f, 1.80f, -0.81f, -0.67f), Box(0.59f, 0.75f, -0.06f, 1.80f, -0.81f, -0.67f),   // the four legs to their tops (a leg is one box,
                                Box(-0.25f, -0.09f, -0.06f, 1.80f, 0.09f, 0.25f), Box(0.59f, 0.75f, -0.06f, 1.80f, 0.09f, 0.25f) },      // so it needs a box that holds all of it)
                        new[] { Box(-0.30f, 0.80f, -0.06f, tall ? 2.29f : 1.23f, -0.80f, 0.16f), Box(-0.30f, 0.80f, 1.05f, tall ? 2.29f : 1.23f, -0.80f, 0.26f) }); // second box: the vessel's front, above the panel
                    MachineArt.GhostFromBody(silo);
                }
                MachineArt.LinkFinishedParts(silo); // lamps, button, level bar belong to the finished machine only
            }

            // Phase 6 reactors: more copies of the Advanced Furnace body, running the kiln engine with their own recipe families
            // (KilnPatches: electrolyser, kroll, acid). Plain bodies until the art pass dresses them; the igniter button does nothing on them, so it goes.
            foreach (var (structName, kitName6) in new[] { (ElectrolyserName, ElectrolyserKitName), (KrollName, KrollKitName), (ChlorinatorName, ChlorinatorKitName), (AcidPlantName, AcidPlantKitName), (ClausConverterName, ClausConverterKitName), (HighPressureConverterName, HighPressureConverterKitName), (GasAbsorberName, GasAbsorberKitName), (MembraneCellName, MembraneCellKitName), (CoronaGeneratorName, CoronaGeneratorKitName) })
            {
                if (structName == CoronaGeneratorName && !System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Machines", "CoronaGenerator_Body_paint.obj"))) { Plugin.Log.LogWarning("[Regolith] Corona Generator: no model yet (Art/Machines/CoronaGenerator_Body_paint.obj missing); not registered."); continue; }
                if (structName == MembraneCellName && !System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Machines", "MembraneCell_Body_paint.obj"))) { Plugin.Log.LogWarning("[Regolith] Membrane Cell: no model yet (Art/Machines/MembraneCell_Body_paint.obj missing); not registered."); continue; }
                var reactor = Clone<Structure>(sources, "StructureAdvancedFurnace", structName, st => { });
                var reactorKit = Clone<MultiConstructor>(sources, "ItemKitAdvancedFurnace", kitName6, k =>
                {
                    k.Constructables = new System.Collections.Generic.List<Structure>();
                    if (reactor != null) k.Constructables.Add(reactor);
                });
                if (reactor == null || reactorKit == null) continue;
                if (reactor.BuildStates != null && reactor.BuildStates.Count > 0 && reactor.BuildStates[0].Tool != null) reactor.BuildStates[0].Tool.ToolEntry = reactorKit;
                MachineArt.RemoveControl(reactor, InteractableType.Activate, "ActivateButtonBase", "ActivateButtonRenderer");
                if (structName == HighPressureConverterName) ClausConverterArt.Apply(sources, reactor, highPressure: true); // Art/blender/make_hpconverter.py: the same machine in a thick-walled barrel
                if (structName == CoronaGeneratorName) CoronaGeneratorArt.Apply(sources, reactor); // Art/blender/make_coronagenerator.py
                if (structName == MembraneCellName) MembraneCellArt.Apply(sources, reactor); // Art/blender/make_membrane_cell.py
                if (structName == GasAbsorberName) GasAbsorberArt.Apply(sources, reactor); // Art/blender/make_absorber.py: from scratch, a bubble column on a skirt
                if (structName == ClausConverterName) ClausConverterArt.Apply(sources, reactor); // Art/blender/make_claus.py: from scratch, a horizontal vessel on saddles
                // Art, machine by machine. Electrolyser (Art/blender/make_electrolyser.py): the whole Advanced Furnace body is kept and boxed in as a
                // pot: a steel shell and a paintable hood between the frame hoops, a flat cradled wall over the door dome, a copper bus bar and six
                // anode stems on top, and a slot in the hood's front that glows while the bath is hot. The console is treated as the Electric Kiln's
                // (same boxes: the two dead handles and the igniter's frame dropped, the gauge moved, the temperature dial added; the reactors are
                // Kiln.IsElectric, so the dial's own patches apply). No port, door or control moves. Paintable: the vanilla body, hood and wall.
                if (structName == ElectrolyserName)
                {
                    var gaugeShift6 = new Vector3(-0.149f, 0f, 0f);
                    MachineArt.MoveVanilla = new[] { (Box(-0.126f, 0.126f, 0.385f, 0.70f, 0.60f, 0.80f), gaugeShift6), (Box(-0.08f, 0.08f, 0.385f, 0.70f, 0.555f, 0.70f), gaugeShift6) };
                    MachineArt.ReplaceMeshes(reactor, "Electrolyser_Body", new[] { Box(-5f, 5f, -5f, 5f, -5f, 5f) },
                        new[] { Box(0.095f, 0.40f, 0.40f, 0.70f, 0.60f, 0.71f), Box(-0.40f, -0.095f, 0.40f, 0.70f, 0.60f, 0.71f),
                                Box(0.10f, 0.24f, 0.25f, 0.42f, 0.636f, 0.69f), Box(-0.24f, -0.10f, 0.25f, 0.42f, 0.636f, 0.69f),
                                Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),
                                Box(0.42f, 0.56f, 0.371f, 0.63f, -0.24f, 0.115f), Box(-0.56f, -0.42f, 0.371f, 0.63f, -0.24f, 0.115f) }, null); // last two: the dead valve handles on the side housings
                    MachineArt.Relocate(reactor, Quaternion.identity, gaugeShift6, "Needle");
                    MachineArt.StageWholeParts = new[] { true, true, false }; // stages 1 and 2 are whole parts of the finished body, picked by the boxes below; stage 3 keeps the triangle rule
                    MachineArt.StagesFromBody(reactor, null, // the same boxes as STAGES in Art/blender/review_stages.py
                        new[] { Box(-0.553f, -0.545f, -0.556f, -0.548f, 0.726f, 0.734f) },   // pick: the donor's frame, with the power and data feet
                        new[] { Box(-0.537f, -0.529f, -0.504f, -0.496f, -0.504f, -0.496f),   // pick: hoops and side housings
                                Box(-0.004f, 0.004f, -0.287f, -0.279f, -0.544f, -0.536f),    // pick: the bare drum
                                Box(-0.004f, 0.004f, -0.604f, -0.596f, -0.754f, -0.746f) },  // pick: the liquid stub
                        new[] { Box(-9f, 9f, -9f, 0.87f, -9f, 0.56f), Box(-0.60f, 0.60f, -0.33f, 0.79f, 0.25f, 0.688f), Box(-9f, 9f, -0.30f, 9f, -9f, 0.688f), Box(-9f, 9f, -9f, 9f, -9f, 0.55f) }); // + hood, front wall and all behind the console's plane (FRONT): no anodes, bus bar, cradle, console or gauges
                    MachineArt.GhostFromBody(reactor);
                    // The donor's glow strips (InteriorGlow: x +-0.451, y 0.44..0.58) lie inside ITS drum but outside our hood, whose sides are at x +-0.42: when the
                    // cell was hot they stuck out of the hood as red crescents (seen in game). The bath glow in the hood's slot is this machine's sign of heat.
                    MachineArt.Hide(reactor, "InteriorGlow");
                    Murk.Regolith.Patches.ElectricKilnDial.Install(reactor, "ElectricKiln_Knob", new Vector3(0.144f, 0.505f, 0.744f));
                    // Bath glow: the lens in the hood's slot (SLOT in the script), lit while the chamber is at 900 K or more, whether or not it is switched on.
                    // Bus bar port: two spring jaws on the hood's top at the -x end (make_electrolyser.py BUS_X, BUS_Y, BUS_Z = -0.30, 0.945, -0.005: the bar's centre
                    // line), clear of the console, every connection and control. The slot's place is where the ITEM's origin goes: the bar's centre line is
                    // 0.066 below it (the item keeps the gas filter's mesh centre, 0.048 under its origin, and the grip lifts the model's middle 0.018).
                    // The click zone is dropped by the same amount so it wraps the bar. PROBE: where the game puts a slot's occupant is not yet seen.
                    Murk.Regolith.Patches.BusBar.Install(reactor, new Vector3(-0.30f, 1.011f, -0.005f), new Vector3(0.12f, 0.14f, 0.31f), new Vector3(0f, -0.058f, 0f));
                    MachineArt.AddIndicator(reactor, "RegolithBathGlow", new Vector3(0f, 0.817f, 0.154f), new Vector3(0.44f, 0.036f, 0.008f), "ReactorHot", "ColorOrange", 1.2f);
                }
                // Kroll Retort and Chlorinator: designed FROM SCRATCH (Art/blender/make_kroll.py, make_chlorinator.py). The donor's
                // body is not kept. Only its widgets are: the console and the pressure gauge (kept from its mesh), the two front feet with the
                // power and data plates (kept from its mesh), and its separate objects (bin, door pair, lever, wheels, switch, screen, needle).
                // Everything else is ours, and the ports are where each machine needs them on the small grid (cell centres in the scripts'
                // headers). Pipe connections sit 0.19 inside their pipe's cell, as the donor's do (z -0.81 for the cell at z -1.0).
                //   Kroll Retort: three chambers: reduction retort in its furnace and argon jacket on a four-legged stand, a melting chamber
                //     under it with two electrodes, a casting chamber on -x that the product chute leaves from. 3 x 3 cells, 5 high.
                //   Chlorinator: a fluidised-bed column (wind box, bed, cone, wide top) with a cyclone on its vapour outlet. 3 x 3 cells, 4 high.
                // Paintable: cabinet, chute housings, ducts, pipes and flanges, the Chlorinator's column (and the kept console frame and feet).
                // Fixed: stand, furnace lagging and bands, retort, melting and casting chambers' trim, electrodes, wind box, cyclone, bezels.
                // PROBES in this block: moved pipe connections, the moved bin, the added port, the new collision and the taller cell box.
                if (structName == KrollName || structName == ChlorinatorName)
                {
                    bool retort = structName == KrollName;
                    var gaugeShift6 = new Vector3(-0.149f, 0f, 0f);
                    MachineArt.MoveVanilla = new[] { (Box(-0.126f, 0.126f, 0.385f, 0.70f, 0.60f, 0.80f), gaugeShift6), (Box(-0.08f, 0.08f, 0.385f, 0.70f, 0.555f, 0.70f), gaugeShift6) };
                    MachineArt.ReplaceMeshes(reactor, retort ? "Kroll_Body" : "Chlorinator_Body",
                        new[] { Box(-0.30f, 0.30f, -0.60f, 0.40f, 0.60f, 0.82f),          // console
                                Box(-0.13f, 0.13f, 0.385f, 0.70f, 0.555f, 0.80f),         // pressure gauge and its stem (moved)
                                Box(-0.62f, 0.62f, -0.62f, -0.36f, 0.55f, 0.85f) },       // front feet, power and data plates
                        new[] { Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f) }, null); // the igniter's frame
                    MachineArt.Relocate(reactor, Quaternion.identity, gaugeShift6, "Needle");
                    MachineArt.Hide(reactor, "InteriorGlow"); // the donor's glow mesh was inside its drum; here it would hang in the open
                    // Ports. Chute out stays in the donor's cell (-1.0, 0, 0) with its doors. The bin and chute in go up the +x side.
                    float binUp = retort ? 1.0f : 0.5f;
                    MachineArt.MoveByOffset = true;   // the furnace drives its bin at run time: see MoveByOffset
                    MachineArt.MoveGroup(reactor, new Vector3(0f, binUp, 0f), "BinSlot1", "BoxColliderTriggerEntry");
                    MachineArt.MoveByOffset = false;
                    MachineArt.MoveConnection(reactor, "Chute", "Input", new Vector3(1.0f, binUp, 0f), Vector3.left);
                    if (retort)
                    {
                        MachineArt.AddBoilerPorts(reactor, new Vector3(0.5f, 1.0f, -0.81f), Vector3.forward);                         // ADDED: hot argon out (Pipe/Output2); the liquid stub becomes PipeLiquid/Input2
                        MachineArt.MoveConnection(reactor, "Pipe", "Input", new Vector3(0.5f, 0.5f, -0.81f), Vector3.forward);        // argon in: foot of the jacket
                        MachineArt.MoveConnection(reactor, "Pipe", "Output", new Vector3(-0.5f, 1.5f, -0.81f), Vector3.forward);      // vent and vacuum: the retort's head
                        MachineArt.MoveConnection(reactor, "PipeLiquid", "Input2", new Vector3(0f, 1.5f, -0.81f), Vector3.forward);   // liquid tetrachloride: the retort's head
                    }
                    else
                    {
                        MachineArt.RemoveConnection(reactor, "PipeLiquid", "Output2");                                                // no liquid port on this machine
                        MachineArt.MoveConnection(reactor, "Pipe", "Input", new Vector3(0f, 0f, -0.81f), Vector3.forward);            // chlorine in: the wind box
                        MachineArt.MoveConnection(reactor, "Pipe", "Output", new Vector3(0f, 1.0f, -0.81f), Vector3.forward);         // vapour out: after the cyclone
                    }
                    if (reactor is Assets.Scripts.Objects.Pipes.DeviceInputOutput ports6)
                    {
                        string At(Connection c) => c == null ? "none" : c.Transform == null ? "no transform" : $"{c.ConnectionType}/{c.ConnectionRole} {reactor.transform.InverseTransformPoint(c.Transform.position):0.00}";
                        Plugin.Log.LogInfo($"[Regolith] {structName} device connection fields after the moves: Input {At(ports6.InputConnection)}; Input2 {At(ports6.InputConnection2)}; Output {At(ports6.OutputConnection)}; Output2 {At(ports6.OutputConnection2)}.");
                    }
                    // Collision in our own shape (boxes: vessel, cabinet, feed housing, the low chamber on -x) and the cells the machine occupies.
                    if (retort) MachineArt.SetCollision(reactor, Box(-0.37f, 0.37f, -0.60f, 1.74f, -0.37f, 0.37f), Box(-0.30f, 0.30f, -0.60f, 0.72f, 0.36f, 0.70f),
                                                        Box(0.26f, 0.78f, 0.80f, 1.28f, -0.25f, 0.25f), Box(-0.72f, -0.30f, -0.60f, 0.31f, -0.28f, 0.28f));
                    else MachineArt.SetCollision(reactor, Box(-0.36f, 0.36f, -0.60f, 1.14f, -0.36f, 0.36f), Box(-0.30f, 0.30f, -0.60f, 0.72f, 0.36f, 0.70f),
                                                 Box(0.26f, 0.78f, 0.30f, 0.78f, -0.25f, 0.25f), Box(-0.72f, -0.30f, -0.60f, 0.31f, -0.28f, 0.28f), Box(-0.42f, 0.42f, 0.74f, 1.14f, -0.42f, 0.42f));
                    var cells6 = reactor.Bounds; cells6.SetMinMax(cells6.min, new Vector3(cells6.max.x, retort ? 1.70f : 1.20f, cells6.max.z));
                    MachineArt.SetFootprint(reactor, cells6, solid: false); // 5 cells high (retort) or 4 (chlorinator); the collision above is the solid part
                    MachineArt.StagesFromBody(reactor, null, // the same boxes as STAGES in Art/blender/review_stages.py; z below 0.45 leaves out the cabinet and console
                        // Retort: 1 stand (four legs, ring beam), furnace and reduction retort; 2 + melting chamber and electrodes; 3 + casting
                        // chamber with its spout, and the feed housing. Chlorinator: 1 wind box; 2 + the column; 3 + both chute housings and the
                        // cyclone. Pipes, flanges, cabinet, console, gauges and the power and data feet come only with the finished machine.
                        retort ? new[] { Box(0.29f, 0.46f, -0.61f, 0.46f, 0.29f, 0.46f), Box(0.29f, 0.46f, -0.61f, 0.46f, -0.46f, -0.29f), Box(-0.46f, -0.29f, -0.61f, 0.46f, 0.29f, 0.46f), Box(-0.46f, -0.29f, -0.61f, 0.46f, -0.46f, -0.29f),
                                         Box(-0.54f, 0.54f, 0.385f, 0.455f, -0.54f, 0.54f), Box(-0.46f, 0.46f, 0.44f, 1.80f, -0.46f, 0.46f) }
                               : new[] { Box(-0.42f, 0.42f, -0.61f, 0.14f, -0.42f, 0.42f) },
                        retort ? new[] { Box(-0.37f, 0.58f, -0.61f, 0.46f, -0.375f, 0.375f) }
                               : new[] { Box(-0.48f, 0.48f, -0.61f, 1.20f, -0.48f, 0.48f) },
                        retort ? new[] { Box(-0.76f, -0.29f, -0.61f, 0.46f, -0.30f, 0.30f), Box(0.25f, 0.78f, 0.68f, 1.30f, -0.26f, 0.26f), Box(-0.31f, 0.31f, -0.61f, 0.73f, 0.30f, 0.695f) } // + the control cabinet, blank (CABINET)
                               : new[] { Box(0.25f, 0.78f, 0.25f, 0.80f, -0.26f, 0.26f), Box(-0.72f, -0.29f, -0.61f, 0.30f, -0.30f, 0.30f), Box(-0.13f, 0.13f, 0.40f, 1.30f, -0.70f, -0.15f), Box(-0.31f, 0.31f, -0.61f, 0.73f, 0.30f, 0.695f) });
                    MachineArt.GhostFromBody(reactor);
                    Murk.Regolith.Patches.ElectricKilnDial.Install(reactor, "ElectricKiln_Knob", new Vector3(0.144f, 0.505f, 0.744f));
                    // Hot lamp: the lens in the cabinet's top edge (SLOT in the scripts), lit while the chamber is at 900 K or more.
                    MachineArt.AddIndicator(reactor, "RegolithHotSlot", new Vector3(0f, 0.672f, 0.697f), new Vector3(0.28f, 0.034f, 0.008f), "ReactorHot", "ColorOrange", 1.2f);
                    // Melt glow (retort only): a sight glass on the melting chamber between its two electrodes (+x side), lit while the electrodes
                    // are melting sponge (KrollRetort.Stage.Melting).
                    if (retort) MachineArt.AddIndicator(reactor, "RegolithMeltGlow", new Vector3(0.326f, 0f, 0f), new Vector3(0.014f, 0.07f, 0.08f), "KrollMelting", "ColorYellow", 1.0f, new Color(1f, 0.85f, 0.5f));
                }
                // Acid Plant (Art/blender/make_acidplant.py): the whole body kept; a dark plenum over the drum, a flanged converter and a yellow gas
                // loop on top, and at the front a header for the instruments between two boiler shells. Console as the Electric Kiln's.
                // Cooling is open loop, water in and steam out: the donor's liquid stub becomes the water inlet and a gas port is ADDED for
                // the steam at (0.50, 0.50, -0.81), one cell to +x of the gas outlet (MachineArt.AddBoilerPorts; its stub is in the model).
                // The behaviour (boiling, heat exchange with the chamber) is separate code, on InputNetwork2 (water) and OutputNetwork2 (steam).
                // Paintable: the vanilla body, converter, header, wing panels and the steam stub's pipe.
                if (structName == AcidPlantName)
                {
                    var gaugeShift6 = new Vector3(-0.149f, 0f, 0f);
                    MachineArt.MoveVanilla = new[] { (Box(-0.126f, 0.126f, 0.385f, 0.70f, 0.60f, 0.80f), gaugeShift6), (Box(-0.08f, 0.08f, 0.385f, 0.70f, 0.555f, 0.70f), gaugeShift6) };
                    MachineArt.ReplaceMeshes(reactor, "AcidPlant_Body", new[] { Box(-5f, 5f, -5f, 5f, -5f, 5f) },
                        new[] { Box(0.095f, 0.40f, 0.40f, 0.70f, 0.60f, 0.71f), Box(-0.40f, -0.095f, 0.40f, 0.70f, 0.60f, 0.71f),
                                Box(0.10f, 0.24f, 0.25f, 0.42f, 0.636f, 0.69f), Box(-0.24f, -0.10f, 0.25f, 0.42f, 0.636f, 0.69f),
                                Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),
                                Box(0.42f, 0.56f, 0.371f, 0.63f, -0.24f, 0.115f), Box(-0.56f, -0.42f, 0.371f, 0.63f, -0.24f, 0.115f) }, null);
                    MachineArt.Relocate(reactor, Quaternion.identity, gaugeShift6, "Needle");
                    MachineArt.Hide(reactor, "InteriorGlow"); // as on the Electric Kiln: the donor's glow pieces showed bare where the valve handles were dropped
                    MachineArt.StageWholeParts = new[] { true, true, false }; // stages 1 and 2 are whole parts of the finished body, picked by the boxes below; stage 3 keeps the triangle rule
                    MachineArt.StagesFromBody(reactor, null, // the same boxes as STAGES in Art/blender/review_stages.py
                        new[] { Box(-0.553f, -0.545f, -0.556f, -0.548f, 0.726f, 0.734f) },   // pick: the donor's frame, with the power and data feet
                        new[] { Box(-0.537f, -0.529f, -0.504f, -0.496f, -0.504f, -0.496f),   // pick: hoops and side housings
                                Box(-0.004f, 0.004f, -0.287f, -0.279f, -0.544f, -0.536f),    // pick: the bare drum
                                Box(-0.004f, 0.004f, -0.604f, -0.596f, -0.754f, -0.746f) },  // pick: the liquid stub
                        new[] { Box(-9f, 9f, -9f, 1.30f, -9f, 0.25f), Box(-9f, 9f, -0.30f, 9f, -9f, 0.688f), Box(-9f, 9f, -9f, 9f, -9f, 0.55f) }); // + converter, gas loop, boiler and the closed front (FRONT in review_stages.py): no console, gauges or plates
                    MachineArt.GhostFromBody(reactor);
                    Murk.Regolith.Patches.ElectricKilnDial.Install(reactor, "ElectricKiln_Knob", new Vector3(0.144f, 0.505f, 0.744f));
                    MachineArt.AddBoilerPorts(reactor, new Vector3(0.50f, 0.50f, -0.81f), Vector3.forward);
                    // Bed lamp: green while the catalyst bed is in its working window (700 K up; RegolithIndicator.BedKelvin).
                    MachineArt.AddIndicator(reactor, "RegolithBedLamp", new Vector3(0f, 0.815f, 0.154f), new Vector3(0.16f, 0.030f, 0.008f), "BedWarm", "ColorGreen");
                    var tallAcid = reactor.Bounds; tallAcid.SetMinMax(tallAcid.min, new Vector3(tallAcid.max.x, Mathf.Max(tallAcid.max.y, 1.27f), tallAcid.max.z));
                    MachineArt.SetFootprint(reactor, tallAcid, solid: false); // PROBE, as the Kroll Reactor's: the cell above is reserved for the converter and gas loop
                }
            }

            // Precast Plant: a copy of the Water Purifier body (liquid pipe for water, chute in) plus its kit. Behaviour comes from PrecastPatches.
            var plant = Clone<Structure>(sources, "StructureWaterPurifier", PrecastPlantName, st =>
            {
                // no tint: the machine keeps the game's own colours (gauges, buttons and the paint it takes)
            });
            var plantKit = Clone<MultiConstructor>(sources, "ItemKitWaterPurifier", PrecastPlantKitName, k =>
            {
                k.Constructables = new System.Collections.Generic.List<Structure>();
                if (plant != null) k.Constructables.Add(plant);
            });
            if (plant != null && plantKit != null && plant.BuildStates != null && plant.BuildStates.Count > 0 && plant.BuildStates[0].Tool != null)
                plant.BuildStates[0].Tool.ToolEntry = plantKit;

            // Precast Plant (Art/blender/make_precastplant.py): feed housing, mixer drum, mould press and outfeed on a footprint enlarged from
            // the Purifier's 1.0 x 0.5 m to 2.0 x 1.0 m (x -0.25..1.75, z -0.75..0.25; proved by the probe, TESTING.md sections 59 and 63).
            // Kept from vanilla (KEEP in the script): the Purifier's base with the water inlet, the bin's hazard sill, the faces behind the
            // screen and switch. Its liquid OUTPUT stub is dropped (DROP) and that connection becomes the plant's Chute/Output. The data and
            // power plates move back with the rear face (MOVE), and their connections with them.
            if (plant != null)
            {
                var plateShift = new Vector3(0f, 0f, -0.503f);
                MachineArt.MoveVanilla = new[] { (Box(-0.07f, 0.07f, -0.06f, 0.13f, -0.30f, -0.230f), plateShift), (Box(0.43f, 0.57f, -0.06f, 0.13f, -0.30f, -0.230f), plateShift) };
                MachineArt.CutVanilla = new[] { Box(0.598f, 0.95f, -0.20f, 0.146f, -0.30f, 0.30f) }; // DROP in the script: the end of the Purifier's base with its water outlet stub; our plinth starts at x 0.598
                MachineArt.ReplaceMeshes(plant, "PrecastPlant_Body",
                    new[] { Box(-0.40f, 0.90f, -0.20f, 0.145f, -0.30f, 0.30f), Box(-0.23f, 0.23f, 0.295f, 0.345f, 0.21f, 0.26f), Box(0.33f, 0.66f, 0.55f, 0.875f, 0.19f, 0.27f) },
                    null, "BuildState02"); // the outlet stub is taken off by the cut box set just above, not by a drop box (the stub is at x 0.604..0.750; the drop box 0.70..0.90 missed it)
                MachineArt.SetFootprint(plant, Box(-0.25f, 1.75f, -0.13f, 1.15f, -0.75f, 0.25f));
                MachineArt.MoveConnection(plant, "Data", "None", new Vector3(0f, 0f, -0.86f), Vector3.forward);    // was (0, 0, -0.36): back by 0.5 with its plate
                MachineArt.MoveConnection(plant, "Power", "None", new Vector3(0.5f, 0f, -0.86f), Vector3.forward);
                // The outfeed's doors: the Advanced Furnace's two leaves, turned half round to face +x (DOOR_SHIFT in the script); a real output port.
                MachineArt.CopyParts(plant, sources.Find(p => p != null && p.PrefabName == "StructureAdvancedFurnace"), Quaternion.Euler(0f, 180f, 0f), new Vector3(0.972f, 0.462f, -0.5f), "Open1", "Open2");
                MachineArt.AddExport(plant, new Vector3(1.62f, 0.42f, -0.5f), new Vector3(2.0f, 0.5f, -0.5f), Vector3.left,
                    "RegolithOpen1", new Vector3(1.721f, 0.5f, -0.257f), 80f, "RegolithOpen2", new Vector3(1.721f, 0.5f, -0.743f), -80f, "PipeLiquid", "Output");
                MachineArt.StagesFromBody(plant, "BuildState02", // designed stages: the same boxes as STAGES in Art/blender/review_stages.py
                    new[] { Box(-0.45f, 1.85f, -0.20f, 0.26f, -0.85f, 0.35f) },       // plinth and the drum's cradles
                    new[] { Box(-0.45f, 0.262f, -0.20f, 0.985f, -0.85f, 0.35f), Box(0.25f, 1.0f, -0.20f, 0.94f, -0.85f, 0.35f),     // feed housing to its rim; the drum, no drive
                            Box(0.99f, 1.80f, -0.20f, 0.41f, -0.30f, 0.35f), Box(1.0f, 1.80f, -0.20f, 0.80f, -0.85f, -0.25f) });     // press table, no gantry; outfeed body, no cap or arm
                MachineArt.GhostFromBody(plant, "BuildState02");
                Murk.Regolith.Patches.EmptyLever.Install(plant, chamberForLever, new Vector3(0.6615f, -0.196f, -0.0005f)); // on the control plate below the screen, centre (0.49, 0.44)
                // Curing lamp on the control plate, beside the switch and above the screen: lit while a batch cures.
                // The fitted mould, shown on the press bed (MOULD_AT and MOULD_SCALE in the script).
                Murk.Regolith.Patches.PrecastMouldDisplay.Install(plant, new Vector3(1.375f, 0.404f, 0f), 0.58f);
                // The pour and the rising fill on the bed (Patches/PrecastCastingFx.cs); SPOUT_TIP in the script.
                Murk.Regolith.Patches.PrecastCastingFx.Install(plant, new Vector3(1.375f, 0.404f, 0f), new Vector3(1.300f, 0.700f, 0f)); // the spout now reaches x 1.32, over the inside of the short block mould too
                // Heating elements under the platen (y 0.78): four bars, grey when cold, glowing orange while a heated batch (marscrete) cures.
                // Second version (the first element was hard to see at eye level and its glow slightly too subtle): the
                // bars were 14 mm thin and tucked up against the platen. Now 34 mm square, hanging clear below it, the outer two out at the
                // platen's edges where they are seen from in front; and a warm point light under the middle of the platen that is on only
                // while they glow, so the mould and the bed are lit orange as well.
                foreach (var hz in new[] { -0.165f, -0.080f, 0.080f, 0.165f }) // the inner two moved out from +-0.055: the longer spout (z +-0.04, to x 1.32) runs between them
                    MachineArt.AddIndicator(plant, "RegolithHeatingElement", new Vector3(1.435f, 0.752f, hz), new Vector3(0.40f, 0.034f, 0.034f), "PrecastHeating", "ColorOrange"); // x 1.235..1.635: clear of the spout's end (x 1.215); y 0.735..0.769 under the platen (0.78), above the tallest mould (0.672)
                MachineArt.AddIndicator(plant, "RegolithHeatingGlow", new Vector3(1.480f, 0.762f, 0f), new Vector3(0.24f, 0.012f, 0.02f), "PrecastHeating", "ColorOrange", lightRange: 1.1f, lightIntensity: 2.2f);
                MachineArt.AddIndicator(plant, "RegolithCuringLamp", new Vector3(0.40f, 0.812f, 0.2255f), new Vector3(0.09f, 0.07f, 0.012f), "PrecastCuring");
            }

            // Placeholder construction kits: copies of vanilla kits (a grating floor, stairs, a flat wall) that build the vanilla
            // structure until the real foundation, ramp and block meshes exist. Concrete is grey, marscrete is sulphur yellow-brown.
            var concrete = new Color(0.78f, 0.78f, 0.76f);
            var marscrete = new Color(1.05f, 0.88f, 0.55f);
            foreach (var (to, from, colour) in new[]
            {
                (ConcreteSlabKitName, "ItemKitCompositeFloorGrating", concrete), (ConcreteRampKitName, "ItemKitStairs", concrete), (ConcreteBlockKitName, "ItemKitWallFlat", concrete),
                (ConcreteWindowKitName, "ItemKitCompositeFloorGrating", concrete), (ConcreteSlabFastKitName, "ItemKitCompositeFloorGrating", concrete), (ConcreteWindowFastKitName, "ItemKitCompositeFloorGrating", concrete), (Co2RackKitName, "ItemKitCompositeFloorGrating", concrete), (MarscreteWindowKitName, "ItemKitCompositeFloorGrating", marscrete),
                (PlasterCladdingKitName, "ItemKitCompositeFloorGrating", concrete), (PlasterCladdingWindowKitName, "ItemKitCompositeFloorGrating", concrete), (OxygenCandleKitName, "ItemKitCompositeFloorGrating", concrete),
                (MarscreteSlabKitName, "ItemKitCompositeFloorGrating", marscrete), (MarscreteRampKitName, "ItemKitStairs", marscrete), (MarscreteBlockKitName, "ItemKitWallFlat", marscrete),
            })
            {
                var colourCopy = colour;
                Clone<Thing>(sources, from, to, k =>
                {
                    DescribeBuilds(k, from);
                });
            }

            // Construction pieces with their own models. First slice: the 1x1 foundation, from the slab kits. The other pieces follow once
            // this one is confirmed in the game.
#if REGOLITH_DEV
            foreach (var template in new[] { "StructureCompositeFloorGrating", "StructureStairs4x2", "StructureWallFlat", "StructureFrameCorner" })
                if (Settings.VerboseMachineLogging.Value) StructureArt.Dump(sources, template);
            // The vanilla bodies the machines are copied from: their geometry, ports, levers and slots, for the machine models.
            foreach (var body in new[] { "StructureRecycler", "StructureSorter", "StructureFurnace", "StructureAdvancedFurnace", "StructureChuteOutlet", "StructureWaterPurifier", "StructureEvaporationChamber", "StructureFiltration", "StructurePoweredVentLarge", "StructureActiveVent", "StructureBattery", "StructureGasMixer", "StructureLiquidTankBig", "StructureLiquidTankSmall", "StructureLiquidTankBigInLine", "StructureLiquidTankSmallInLine", "StructureInLineTankLiquid1x1", "StructureInLineTankLiquid1x2", "StructureInLineTankLiquid1x3" })
                if (Settings.VerboseMachineLogging.Value) StructureArt.DumpMachine(sources, body);
            if (Settings.VerboseMachineLogging.Value)
                StructureArt.DumpItems(sources, new[]
                {
                    "ItemKitRecycler", "ItemKitSorter", "ItemKitFurnace", "ItemKitAdvancedFurnace", "ItemKitChute", "ItemKitWaterPurifier", "ItemKitEvaporationChamber",
                    "ItemKitCompositeFloorGrating", "ItemKitStairs", "ItemKitWallFlat", "ItemKitFrame", "ItemKitPipe", "ItemKitSolarPanel", "ItemKitBatteryLarge",
                    "ItemIronOre", "ItemCopperOre", "ItemCoalOre", "ItemSiliconOre", "ItemIronIngot", "ItemCopperIngot", "ItemSteelIngot", "ItemIronSheets", "ItemSteelSheets",
                    "ItemCharcoal", "ItemPlasticSheets", "ItemDirtCanister", "ItemCableCoil", "ItemGasFilterCarbonDioxide", "ItemSpaceIce",
                    "ItemGoldOre", "ItemSilverOre", "ItemLeadOre", "ItemNickelOre", "ItemCobaltOre", "ItemUraniumOre", "ItemDirtyOre", "ItemSpaceOre",
                    "ItemIce", "ItemOxite", "ItemNitrice", "ItemVolatiles", "ItemBiomass", "ItemReagentMix", "ItemPureIce", "ItemFlour", "ItemCocoaPowder", "ItemWasteBagFilled", "ItemWasteBagEmpty", "ItemCerealBarBag", "ItemCannedPowderedEggs", "ItemEggCarton", "ItemWaterBottleBag", "ItemKitStairs", "ItemKitChute", "ItemKitAdvancedFurnace"
                });
#endif
            // Bigger foundations: a structure per size, all built from the one Block kit (mouse wheel), one block per cell. The old per-size kits are kept only so that saves load
            // (Patches/LegacyBlockKits.cs turns them into Block kits).
            var biggerFoundations = new System.Collections.Generic.Dictionary<bool, System.Collections.Generic.List<(Structure Piece, int Cells)>> { { false, new System.Collections.Generic.List<(Structure, int)>() }, { true, new System.Collections.Generic.List<(Structure, int)>() } };
            foreach (var marscreteSize in new[] { false, true })
                foreach (var (across, along) in BlockSizes)
                {
                    var colourCopy = marscreteSize ? marscrete : concrete;
                    var kitName = BlockKitName(marscreteSize, across, along);
                    Clone<Thing>(sources, "ItemKitWallFlat", kitName, k =>
                    {
                        DescribeBuilds(k, "ItemKitWallFlat");
                    });
                    var piece = StructureArt.Create(sources, "StructureFrameCorner", FoundationName(marscreteSize, across, along), $"SolidBlock_{across}x{along}", marscreteSize ? "tex_marscrete" : "tex_cast", StructureArt.Align.Corner);
                    CopyAirFlags(sources, piece);
                    if (piece != null) piece.AllowMounting = true;
                    var sizeKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName) as MultiConstructor;
                    if (piece == null || sizeKit == null) continue;
                    sizeKit.Constructables = new System.Collections.Generic.List<Structure> { piece };
                    sizeKit.HideInStationpedia = true;
                    sizeKit.gameObject.tag = "NotSpawnable";   // out of the creative spawn menu too; the prefab is still registered, so saves load it
                    biggerFoundations[marscreteSize].Add((piece, across * along));
                    ItemArt.ApplyKit(sizeKit, ItemArt.FindPalette(sources)); // its own model: blocks laid out as the foundation it builds (make_kits.py block_kit). Every size used to wear the 1x1 kit's.
                }

            // Slab kits build a cast wall panel (a vanilla floor/wall panel carries it: single state, any face); Block kits build a
            // foundation (a solid cast cube filling one cell, from the single-state frame piece).
            foreach (var (structName, kitName2, tex) in new[] { (ConcreteWallName, ConcreteSlabKitName, "tex_cast"), (ConcreteWallFastName, ConcreteSlabFastKitName, "tex_cast_fastset"), (MarscreteWallName, MarscreteSlabKitName, "tex_marscrete") })
            {
                var pieceKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName2) as MultiConstructor;
                var offered = new System.Collections.Generic.List<Structure>();
                // The 1x1 panel and the 2x2: the same slab kit builds both, picked with the mouse wheel.
                // A 2x2 takes four kits, and has the 1x1's rating and health.
                foreach (bool large in new[] { false, true })
                {
                    string pieceName = large ? structName + "2x2" : structName;
                    StructureArt.PanelOuterFace = StructureArt.WallOuterFace;   // stood as a vanilla wall: outer face on the cell's face, mitred ends meet in corners (mitre_walls.py)
                    var piece = StructureArt.Create(sources, "StructureCompositeFloorGrating", pieceName, large ? "Wall_Plain_2x2" : "Wall_Plain", tex, StructureArt.Align.Centre, frame: StructureArt.Frame.Panel, large: large);
                    StructureArt.PanelOuterFace = null;
                    if (piece == null) continue;
                    CopyAirFlags(sources, piece);
                    // a pressure rating, so a pressurised room of slab walls can fail: the game's own wall stress and failure handling applies to anything with one
                    var vanillaWall = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureWallFlat") as Structure;
                    piece.maxPressureDelta = structName == MarscreteWallName ? Murk.Regolith.Mining.StructureTuning.MarscreteWallKPa : Murk.Regolith.Mining.StructureTuning.ConcreteWallKPa;
                    if (structName == ConcreteWallFastName) piece.maxPressureDelta *= Murk.Regolith.Mining.StructureTuning.FastSetFactor;
                    float was = piece.ThingHealth;
                    if (vanillaWall != null) piece.ThingHealth = vanillaWall.ThingHealth;
                    Plugin.Debug($"Wall {pieceName}: pressure rating {piece.maxPressureDelta:0} kPa, health {was:0} -> {piece.ThingHealth:0} (vanilla wall: rating {vanillaWall?.maxPressureDelta:0} kPa, health {vanillaWall?.ThingHealth:0}).");

                    if (large)
                    {
                        if (!MetalWalls.CoverFourFaces(piece)) continue;
                        MetalWalls.LargeHashes.Add(UnityEngine.Animator.StringToHash(pieceName)); // placement guard, leaks, heat, cladding
                    }
                    var tool = piece.BuildStates != null && piece.BuildStates.Count > 0 ? piece.BuildStates[0].Tool : null;
                    if (pieceKit != null && tool != null)
                    {
                        tool.ToolEntry = pieceKit;
                        if (large) { tool.EntryQuantity = 4; if (tool.ExitQuantity > 0) tool.ExitQuantity = 4; }
                        if (large) Plugin.Log.LogInfo($"[Regolith] {pieceName}: {piece.maxPressureDelta:0} kPa, slab kit x{tool.EntryQuantity}, four faces.");
                    }
                    offered.Add(piece);
                }

                if (offered.Count > 0 && pieceKit != null) pieceKit.Constructables = offered;
            }
            // Plaster cladding: a thin, weak, paintable render for the face of a cast wall, so an interior can be made flush with a door. A solid panel
            // and one with the window opening; each is made in the Precast Plant from plaster in the slab / window mould. It needs a cast piece behind it (CladdingBackingPatch)
            // and is no wall: 5 kPa, low health. Models come from the art pass (Art/Structures/Cladding_Slab.obj, Cladding_Window.obj); without them nothing is registered.
            var claddedKits = new System.Collections.Generic.HashSet<string>();
            foreach (var (structName, kitName6, model) in new[] { (PlasterCladdingName, PlasterCladdingKitName, "Cladding_Slab"), (PlasterCladdingWindowName, PlasterCladdingWindowKitName, "Cladding_Window"),
                (PlasterCladdingName + "Outer", PlasterCladdingKitName, "Cladding_Slab"), (PlasterCladdingWindowName + "Outer", PlasterCladdingWindowKitName, "Cladding_Window") })
            {
                StructureArt.PanelOuterFace = StructureArt.WallOuterFace;
                var piece = StructureArt.Create(sources, "StructureCompositeFloorGrating", structName, model, structName.EndsWith("Outer") ? "tex_render" : "tex_plaster", StructureArt.Align.Centre, frame: StructureArt.Frame.Panel);
                StructureArt.PanelOuterFace = null;
                if (piece == null) continue;
                CopyAirFlags(sources, piece);
                piece.maxPressureDelta = Murk.Regolith.Mining.StructureTuning.CladdingKPa;
                var vanillaWall3 = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureWallFlat") as Structure;
                if (vanillaWall3 != null) piece.ThingHealth = vanillaWall3.ThingHealth * 0.1f;
                piece.StructureCollisionType = CollisionType.BlockCustom; // it sits on the face a wall already holds; CladdingBackingPatch keeps two off one face
                var claddingKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName6) as MultiConstructor;
                if (claddingKit == null) continue;
                if (claddedKits.Add(kitName6) || claddingKit.Constructables == null) claddingKit.Constructables = new System.Collections.Generic.List<Structure>(); // the donor kit's own floor gratings go; inner face first, outer face the kit's second choice (the first build of these kits made the vanilla Composite Floor Grating)
                claddingKit.Constructables.Add(piece);
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null) piece.BuildStates[0].Tool.ToolEntry = claddingKit;
                piece.gameObject.AddComponent<Murk.Regolith.Patches.CladdingWatch>(); // wrecks when its backing goes
            }
            // Oxygen Candle Burner: a reusable burner for chemical oxygen candles (Patches/OxygenCandlePatches.cs). It is a copy of the Beacon (StructureBeacon: a small-grid piece that stands off the face it is fixed to,
            // z up in its own frame, 0.39 x 0.51 x 0.86 m), for a beacon's size and mounting rules (a first build on the composite floor grating, a large-grid piece, was placed sideways and snapped to the large grid).
            // The model (Art/Structures/OxygenCandle.obj, z 0 the standing face, up to 0.805) replaces the beacon's, its power and data connections are taken off, and its
            // one click zone is made the igniter (Activate). Without the model nothing is registered.
            {
                var artFolder2 = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");
                if (System.IO.File.Exists(System.IO.Path.Combine(artFolder2, "OxygenCandle.obj")))
                {
                    var burner = Clone<Structure>(sources, "StructureBeacon", OxygenCandleName, st => { st.gameObject.AddComponent<Murk.Regolith.Patches.OxygenCandleWork>(); });
                    var burnerKit = sources.FirstOrDefault(q => q != null && q.PrefabName == OxygenCandleKitName) as MultiConstructor;
                    if (burner != null && burnerKit != null)
                    {
                        burnerKit.Constructables = new System.Collections.Generic.List<Structure> { burner };
                        if (burner.BuildStates != null && burner.BuildStates.Count > 0 && burner.BuildStates[0].Tool != null) burner.BuildStates[0].Tool.ToolEntry = burnerKit;
                        OxygenCandleArt.Apply(sources, burner);
                    }
                    else Plugin.Log.LogWarning($"[Regolith] Oxygen candle burner not registered: beacon clone {burner != null}, kit {burnerKit != null}.");
                }
                else Plugin.Log.LogWarning("[Regolith] Oxygen candle burner: no model yet (Art/Structures/OxygenCandle.obj missing); not registered.");
            }
            // Flame-retardant cladding: the ten flat-faced vanilla composite cladding pieces themselves, cloned whole (shape, colliders, placement, strength, painting all vanilla's) so that they match the vanilla cladding shapes,
            // on one kit of their own made in the Precast Plant (precast.json). What is different: a mark of a flame in a shield on each (Content/FlameRetardantArt.cs) and the fire protection (Patches/FlameRetardantCladding.cs).
            {
                var frKit = Clone<MultiConstructor>(sources, "ItemKitCompositeCladding", FlameRetardantCladdingKitName, k => DescribeBuilds(k, "ItemKitCompositeCladding"));
                if (frKit != null)
                {
                    var frPieces = new System.Collections.Generic.List<Structure>();
                    foreach (var shape in FlameRetardantArt.Shapes)
                    {
                        var piece = Clone<Structure>(sources, "StructureCompositeCladding" + shape, FlameRetardantCladdingName + shape, null);
                        if (piece == null) continue;
                        if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null) piece.BuildStates[0].Tool.ToolEntry = frKit;
                        { var guard = piece.gameObject.AddComponent<Murk.Regolith.Patches.FlameRetardantCladding>(); var front = FlameRetardantArt.Front(shape); guard.FrontPos = front.Pos; guard.FrontNormal = front.Normal.normalized; }
                        FlameRetardantArt.Apply(piece, shape);
                        frPieces.Add(piece);
                    }
                    frKit.Constructables = frPieces;
                    Plugin.Log.LogInfo($"[Regolith] Flame-retardant cladding: {frPieces.Count} shapes cloned from the vanilla composite cladding; mark art {(FlameRetardantArt.HaveArt ? "present" : "MISSING")}.");
                }
            }
            // Dry-powder extinguisher: the vanilla fire extinguisher with a powder slot in place of its canister slot (Patches/DryPowderExtinguisher.cs). The slot takes
            // monoammonium phosphate or sodium bicarbonate only. Looks as the vanilla extinguisher until its own model is there.
            Clone<Thing>(sources, "ItemReusableFireExtinguisher", DryPowderExtinguisherName, ext =>
            {
                if (ext.Slots != null && ext.Slots.Count > 0)
                {
                    var powderSlot = ext.Slots[0];
                    powderSlot.Type = Slot.Class.None;
                    powderSlot.SpecificTypePrefabHashes = new[] { Animator.StringToHash(MonoammoniumPhosphateName), Animator.StringToHash(SodiumBicarbonateName) };
                    powderSlot.StringKey = "RegolithDryPowder";
                    powderSlot.StringHash = Animator.StringToHash("RegolithDryPowder");
                    powderSlot.HidesOccupant = true;
                }
                else Plugin.Log.LogWarning("[Regolith] Dry-powder extinguisher: the vanilla extinguisher has no slot to change.");
                ext.gameObject.AddComponent<Murk.Regolith.Patches.DryPowderSprayer>();
            });
            // CO2 Rack: a thin passive panel hung against a wall (Patches/Co2RackPatches.cs). It does not seal: the grating donor's air flags are kept. Until its own model is there it wears
            // the plaster cladding's panel.
            {
                var artFolder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");
                bool ownModel = System.IO.File.Exists(System.IO.Path.Combine(artFolder, "Co2Rack.obj"));
                StructureArt.PanelOuterFace = StructureArt.WallOuterFace;
                var rack = StructureArt.Create(sources, "StructureCompositeFloorGrating", Co2RackName, ownModel ? "Co2Rack" : "Cladding_Slab", ownModel ? "tex_co2rack" : "tex_plaster", StructureArt.Align.Centre, frame: StructureArt.Frame.Panel, faceIn: true);
                StructureArt.PanelOuterFace = null;
                var rackKit = sources.FirstOrDefault(q => q != null && q.PrefabName == Co2RackKitName) as MultiConstructor;
                if (rack != null && rackKit != null)
                {
                    rack.StructureCollisionType = CollisionType.BlockCustom; // it hangs on the face a wall already holds
                    rackKit.Constructables = new System.Collections.Generic.List<Structure> { rack };
                    if (rack.BuildStates != null && rack.BuildStates.Count > 0 && rack.BuildStates[0].Tool != null) rack.BuildStates[0].Tool.ToolEntry = rackKit;
                    rack.gameObject.AddComponent<Murk.Regolith.Patches.Co2RackWork>();
                    // a wall piece's cell is the side its Bounds centre lies on; the rack's must be the side it is drawn on
                    if (rack.Bounds.center.z < 0.01f) { var cellBox = rack.Bounds; cellBox.center = new UnityEngine.Vector3(cellBox.center.x, cellBox.center.y, 0.06f); rack.Bounds = cellBox; }
                    bool? Mounts(string name) => (sources.FirstOrDefault(q => q != null && q.PrefabName == name) as Structure)?.AllowMounting;
                    Plugin.Log.LogInfo($"[Regolith] CO2 rack: cell offset {rack.Bounds.center:0.00}; accepts mounting: concrete wall {Mounts(ConcreteWallName)}, vanilla wall {Mounts("StructureWallFlat")}, steel frame {Mounts("StructureFrame")}, concrete foundation {Mounts(ConcreteFoundationName)}.");
                }
            }

            // Window walls: the same cast panel with a window opening, in two build states. State 0 is the open frame (placed from the kit), state 1 is
            // glazed (needs glass sheets). The pressure rating is the solid wall's times the vanilla window-to-wall ratio (8,000 to 10,000). The model
            // (Art/Structures/Wall_Window.obj) comes from the art pass; without it the piece is not registered and its kit stays a plain item.
            foreach (var (structName, kitName5, tex) in new[] { (ConcreteWindowName, ConcreteWindowKitName, "tex_cast"), (ConcreteWindowFastName, ConcreteWindowFastKitName, "tex_cast_fastset"), (MarscreteWindowName, MarscreteWindowKitName, "tex_marscrete") })
            {
                StructureArt.PanelOuterFace = StructureArt.WallOuterFace;   // as the plain wall, so the two stand in one plane (the sill and lintel stand proud of it)
                var piece = StructureArt.Create(sources, "StructureCompositeFloorGrating", structName, "Wall_Window", tex, StructureArt.Align.Centre, frame: StructureArt.Frame.Panel);
                StructureArt.PanelOuterFace = null;
                if (piece == null) continue;
                CopyAirFlags(sources, piece);
                piece.maxPressureDelta = Murk.Regolith.Mining.StructureTuning.WindowFactor * (structName == MarscreteWindowName ? Murk.Regolith.Mining.StructureTuning.MarscreteWallKPa : Murk.Regolith.Mining.StructureTuning.ConcreteWallKPa);
                if (structName == ConcreteWindowFastName) piece.maxPressureDelta *= Murk.Regolith.Mining.StructureTuning.FastSetFactor;
                var vanillaWall2 = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureWallFlat") as Structure;
                if (vanillaWall2 != null) piece.ThingHealth = vanillaWall2.ThingHealth;
                var windowKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName5) as MultiConstructor;
                if (windowKit == null) continue;
                windowKit.Constructables = new System.Collections.Generic.List<Structure> { piece };
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null) piece.BuildStates[0].Tool.ToolEntry = windowKit;
                MachineArt.AddGlazedState(piece, sources, "ItemGlassSheets", 1, "ItemIronSheets", 1); // cast slab, then an iron frame, then the glass
            }
            foreach (var (structName, kitName3, tex) in new[] { (ConcreteFoundationName, ConcreteBlockKitName, "tex_cast"), (MarscreteFoundationName, MarscreteBlockKitName, "tex_marscrete") })
            {
                var piece = StructureArt.Create(sources, "StructureFrameCorner", structName, "SolidBlock_1x1", tex, StructureArt.Align.Centre);
                CopyAirFlags(sources, piece);
                if (piece != null) piece.AllowMounting = true; // the corner frame it is cloned from does not allow mounting; a full frame (and a foundation) must, or an RTG/furnace cannot be placed on it
                var pieceKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName3) as MultiConstructor;
                if (piece == null || pieceKit == null) continue;
                pieceKit.Constructables = new System.Collections.Generic.List<Structure> { piece };
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null) piece.BuildStates[0].Tool.ToolEntry = pieceKit;
                foreach (var (bigger, cells) in biggerFoundations[structName == MarscreteFoundationName])
                    OnBlockKit(pieceKit, bigger, cells);
                // 5 x 5: only ever a wheel choice, so it has no one-size kit of the old sort and is not in BlockSizes.
                var pad = StructureArt.Create(sources, "StructureFrameCorner", FoundationName(structName == MarscreteFoundationName, 5, 5), "SolidBlock_5x5", tex, StructureArt.Align.Corner);
                if (pad != null)
                {
                    CopyAirFlags(sources, pad);
                    pad.AllowMounting = true;
                    OnBlockKit(pieceKit, pad, 25);
                }
                // Roads: full-height cast blocks with a smooth lined top and parapets, on the same wheel, priced in blocks.
                bool marscreteRoad = structName == MarscreteFoundationName;
                foreach (var (suffix, model, across, along, blocks) in new[] { ("Road2x4", "Road_Straight_2x4", 2, 4, 5), ("Road2x8", "Road_Straight_2x8", 2, 8, 10), ("RoadLeft2x2", "Road_Left_2x2", 2, 2, 3), ("RoadRight2x2", "Road_Right_2x2", 2, 2, 3), ("Road2x1", "Road_Short_2x1", 2, 1, 2) })
                {
                    var road = StructureArt.Create(sources, "StructureFrameCorner", "StructureRegolith" + (marscreteRoad ? "Marscrete" : "Concrete") + suffix, model, marscreteRoad ? "tex_road_marscrete" : "tex_road_cast",
                        StructureArt.Align.CornerFloor, meshCollider: true, seal: true);
                    if (road == null) continue;
                    CopyAirFlags(sources, road);
                    road.AllowMounting = true;
                    MachineArt.SetFootprint(road, Box(-1f, -1f + 2f * across, -1f, 1f, -1f, -1f + 2f * along), solid: false); // its cells only: the parapets do not take the cell above
                    OnBlockKit(pieceKit, road, blocks);
                }
            }
            foreach (var (structName, kitName4, tex) in new[] { (ConcreteRampName, ConcreteRampKitName, "tex_cast"), (MarscreteRampName, MarscreteRampKitName, "tex_marscrete") })
            {
                var piece = StructureArt.Create(sources, "StructureStairs4x2", structName, "Ramp_Gentle_1x2", tex, StructureArt.Align.Surface, meshCollider: true, reverse: true);
                // the vanilla stairs come apart with a drill; a cast piece should use what the other cast pieces do
                var frameTool = (sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureFrameCorner") as Structure)?.BuildStates?.FirstOrDefault()?.Tool;
                var rampTool = piece?.BuildStates?.FirstOrDefault()?.Tool;
                if (frameTool != null && rampTool != null) { rampTool.ToolExit = frameTool.ToolExit; rampTool.ExitTime = frameTool.ExitTime; rampTool.ExitQuantity = frameTool.ExitQuantity; }
                var pieceKit = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName4) as MultiConstructor;
                if (piece == null || pieceKit == null) continue;
                pieceKit.Constructables = new System.Collections.Generic.List<Structure> { piece };
                if (piece.BuildStates != null && piece.BuildStates.Count > 0 && piece.BuildStates[0].Tool != null) piece.BuildStates[0].Tool.ToolEntry = pieceKit;

                // The steep ramp: one cell long, rising one cell (45 degrees). Its model has existed since the first ramp and was never
                // loaded. It is the same kit's second choice (as the vanilla stairs kit offers its railed variants), so it needs no
                // item, mould or recipe of its own. Built on the two-cell stairs, so: turned by force (it is nearly square in plan),
                // put in the cell the cursor is on, and its occupied cells cut down to that one cell.
                var steepName = structName == ConcreteRampName ? ConcreteSteepRampName : MarscreteSteepRampName;
                var steep = StructureArt.Create(sources, "StructureStairs4x2", steepName, "Ramp_Steep_1x1", tex, StructureArt.Align.Surface, meshCollider: true, reverse: true,
                    forceTurn: true, centreAt: Vector2.zero);
                if (steep != null)
                {
                    var steepTool = steep.BuildStates?.FirstOrDefault()?.Tool;
                    if (frameTool != null && steepTool != null) { steepTool.ToolExit = frameTool.ToolExit; steepTool.ExitTime = frameTool.ExitTime; steepTool.ExitQuantity = frameTool.ExitQuantity; }
                    if (steepTool != null) steepTool.ToolEntry = pieceKit;
                    MachineArt.SetFootprint(steep, Box(-1f, 1f, -1f, 1.2f, -1f, 1f), solid: false); // the stairs' own height (y -1..1.2), one cell in plan
                    pieceKit.Constructables.Add(steep);
                }
                // Double-width ramps (two single ramps side by side have their parapets between them). Two ramp kits each; they grow sideways from the aimed cell.
                bool marscreteRamp = structName == MarscreteRampName;
                foreach (var (suffix, model, middleZ, farZ) in new[] { ("RampWide", "Ramp_Gentle_2x2", 1f, 3f), ("RampSteepWide", "Ramp_Steep_2x1", 0f, 1f) })
                {
                    var wide = StructureArt.Create(sources, "StructureStairs4x2", "StructureRegolith" + (marscreteRamp ? "Marscrete" : "Concrete") + suffix, model, tex, StructureArt.Align.Surface, meshCollider: true, reverse: true,
                        forceTurn: true, centreAt: new Vector2(1f, middleZ));
                    if (wide == null) continue;
                    var wideTool = wide.BuildStates?.FirstOrDefault()?.Tool;
                    if (frameTool != null && wideTool != null) { wideTool.ToolExit = frameTool.ToolExit; wideTool.ExitTime = frameTool.ExitTime; wideTool.ExitQuantity = frameTool.ExitQuantity; }
                    MachineArt.SetFootprint(wide, Box(-1f, 3f, -1f, 1.2f, -1f, farZ), solid: false);
                    OnBlockKit(pieceKit, wide, 2);
                }
            }

            // Trace Gas Capture: the argon source. A copy of the Filtration machine and its kit; behaviour in AirSeparatorPatches.cs. Looks are the donor's until the art pass.
            {
                var filtration = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureFiltration") as Structure;
                var donorKit = filtration?.BuildStates != null && filtration.BuildStates.Count > 0 ? filtration.BuildStates[0].Tool?.ToolEntry : null;
                if (filtration != null && donorKit != null)
                {
                    var airSep = Clone<Structure>(sources, "StructureFiltration", AirSeparatorName, st => { });
                    var airKit = Clone<MultiConstructor>(sources, donorKit.PrefabName, AirSeparatorKitName, k =>
                    {
                        k.Constructables = new System.Collections.Generic.List<Structure>();
                        if (airSep != null) k.Constructables.Add(airSep);
                    });
                    if (airSep != null && airKit != null && airSep.BuildStates != null && airSep.BuildStates.Count > 0 && airSep.BuildStates[0].Tool != null)
                        airSep.BuildStates[0].Tool.ToolEntry = airKit;
                    if (airSep is Assets.Scripts.Objects.Pipes.Device airDevice) airDevice.UsedPower = Murk.Regolith.Patches.AirSeparator.BaseWatts;
                    AirSeparatorArt.Apply(sources, airSep); // the look: intake barrel, fan, skid, cells, stages; the gas input connection is removed there
                    var ventLarge = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructurePoweredVentLarge") as Assets.Scripts.Objects.Pipes.DeviceAtmospherics;
                    if (ventLarge != null) Murk.Regolith.Patches.AirSeparator.StepKPa = ventLarge.PressurePerTick.ToFloat() * Murk.Regolith.Patches.AirSeparator.IntakeShare;
                    Plugin.Log.LogInfo($"[Regolith] Trace Gas Capture intake: {Murk.Regolith.Patches.AirSeparator.IntakeShare * 100f:0} % of a Powered Vent Large ({(ventLarge != null ? ventLarge.PressurePerTick.ToFloat().ToString("0.##") + " kPa per tick" : "NOT FOUND, using the default")}) = {Murk.Regolith.Patches.AirSeparator.StepKPa:0.##} kPa per tick.");
                    Plugin.Log.LogInfo($"[Regolith] Air Separator registered from StructureFiltration and {donorKit.PrefabName}; base power {Murk.Regolith.Patches.AirSeparator.BaseWatts:0} W.");
                }
                else Plugin.Log.LogWarning("[Regolith] Air Separator not registered: StructureFiltration or its kit not found.");
            }

            // UV Ozone Lamp (Patches/OzonePatches.cs): a copy of the long tube light and its kit. Looks are the donor's until its model is in.
            {
                var tube = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureLightLong") as Structure;
                var tubeKit = tube?.BuildStates != null && tube.BuildStates.Count > 0 ? tube.BuildStates[0].Tool?.ToolEntry : null;
                if (tube != null && tubeKit != null)
                {
                    var lamp = Clone<Structure>(sources, "StructureLightLong", UvLampName, st => { st.gameObject.AddComponent<Murk.Regolith.Patches.UvLamp>(); });
                    var lampKit = Clone<MultiConstructor>(sources, tubeKit.PrefabName, UvLampKitName, k =>
                    {
                        k.Constructables = new System.Collections.Generic.List<Structure>();
                        if (lamp != null) k.Constructables.Add(lamp);
                    });
                    if (lamp != null && lampKit != null && lamp.BuildStates != null && lamp.BuildStates.Count > 0 && lamp.BuildStates[0].Tool != null)
                        lamp.BuildStates[0].Tool.ToolEntry = lampKit;
                    UvLampArt.Apply(lamp); // the look: reflector trough, wire guard, end caps, the lit tube
                    if (lamp is Assets.Scripts.Objects.Pipes.Device lampDevice) lampDevice.UsedPower = Murk.Regolith.Patches.UvLamp.Watts;
                    Plugin.Log.LogInfo($"[Regolith] UV Ozone Lamp registered from StructureLightLong and {tubeKit.PrefabName}: {Murk.Regolith.Patches.UvLamp.Watts:0} W, {Murk.Regolith.Patches.UvLamp.JoulesPerMole / 1e6f:0.0} MJ a mole of ozone.");
                }
                else Plugin.Log.LogWarning("[Regolith] UV Ozone Lamp not registered: StructureLightLong or its kit not found.");
            }

            // Lead-acid battery bank (Patches/LeadAcidBattery.cs): a copy of the Station Battery that works only with sulphuric acid in it, fed and emptied through
            // a liquid port (the art pass adds the port and the emptying lever). Capacity is a fraction of the donor's, set at run time from the acid held.
            {
                var bank = Clone<Structure>(sources, "StructureBattery", LeadAcidBatteryName, st =>
                {
                    var comp = st.gameObject.AddComponent<Murk.Regolith.Patches.LeadAcidBank>();
                    if (st is Assets.Scripts.Objects.Electrical.Battery donorBattery) comp.DonorMax = donorBattery.PowerMaximum;
                });
                var bankKit = Clone<MultiConstructor>(sources, "ItemKitBattery", LeadAcidBatteryKitName, k =>
                {
                    k.Constructables = new System.Collections.Generic.List<Structure>();
                    if (bank != null) k.Constructables.Add(bank);
                });
                if (bank != null && bankKit != null && bank.BuildStates != null && bank.BuildStates.Count > 0 && bank.BuildStates[0].Tool != null)
                    bank.BuildStates[0].Tool.ToolEntry = bankKit;
                LeadAcidArt.Apply(sources, bank); // the look: cells on a bunded tray, the added acid port, emptying lever, level gauge, stages
                Plugin.Log.LogInfo($"[Regolith] Lead-acid bank: structure {(bank != null)}, kit {(bankKit != null)}, build states {(bank?.BuildStates?.Count ?? 0)}.");
            }

            // Kits: pallets of parts and strapped stacks on the game's own palette material (the kit prefabs were created above).
            var palette = ItemArt.FindPalette(sources);
            foreach (var kitName in new[] { RockCrusherKitName, TrommelKitName, KilnKitName, ElectricKilnKitName, SpoilTipKitName, LeachTankKitName, CrystalliserKitName, PrecipitationTankKitName, BeltFilterKitName, PaddleDryerKitName, NutrientDoserKitName, PrecastPlantKitName, MagneticSeparatorKitName, BulkHopperKitName, SiloKitName, ElectrolyserKitName, KrollKitName, ChlorinatorKitName, AcidPlantKitName, ClausConverterKitName, HighPressureConverterKitName, LeadAcidBatteryKitName, AirSeparatorKitName, GasAbsorberKitName, MembraneCellKitName, CoronaGeneratorKitName, UvLampKitName,
                                            ConcreteSlabKitName, ConcreteRampKitName, ConcreteBlockKitName, MarscreteSlabKitName, MarscreteRampKitName, MarscreteBlockKitName, ConcreteWindowKitName, MarscreteWindowKitName, PlasterCladdingKitName, PlasterCladdingWindowKitName })
            {
                var kitThing = sources.FirstOrDefault(q => q != null && q.PrefabName == kitName);
                if (kitThing != null) ItemArt.ApplyKit(kitThing, palette);
            }
            // The fast-set kits have their own models: the ordinary ones with orange straps and corner guards.
            foreach (var fastKit in new[] { ConcreteSlabFastKitName, ConcreteWindowFastKitName })
                if (sources.FirstOrDefault(q => q != null && q.PrefabName == fastKit) is Thing fast) ItemArt.ApplyKit(fast, palette);
            if (sources.FirstOrDefault(q => q != null && q.PrefabName == Co2RackKitName) is Thing co2Kit)
            {
                var kitFolder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Items");
                ItemArt.ApplyKit(co2Kit, palette, System.IO.File.Exists(System.IO.Path.Combine(kitFolder, Co2RackKitName + ".obj")) ? null : PlasterCladdingKitName);
            }

            if (sources.FirstOrDefault(q => q != null && q.PrefabName == OxygenCandleKitName) is Thing candleKit)
            {
                var kitFolder3 = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Items");
                if (System.IO.File.Exists(System.IO.Path.Combine(kitFolder3, OxygenCandleKitName + ".obj"))) ItemArt.ApplyKit(candleKit, palette);
            }
            // The flame-retardant cladding kit has its own model; until it is there the kit wears the vanilla cladding kit's look.
            if (sources.FirstOrDefault(q => q != null && q.PrefabName == FlameRetardantCladdingKitName) is Thing frKitThing)
            {
                var kitFolder2 = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Items");
                if (System.IO.File.Exists(System.IO.Path.Combine(kitFolder2, FlameRetardantCladdingKitName + ".obj"))) ItemArt.ApplyKit(frKitThing, palette);
                else Plugin.Log.LogWarning($"[Regolith] {FlameRetardantCladdingKitName}: no kit art yet; it wears the vanilla cladding kit.");
            }

            if (sources.FirstOrDefault(q => q != null && q.PrefabName == DryPowderExtinguisherName) is Thing dryExt) ItemArt.ApplyInPlace(dryExt, palette);   // its own model, in the vanilla extinguisher's frame

            MetalWalls.Register(sources, palette); // aluminium and titanium hull walls, their kits and sheets
            TitaniumPlumbing.Register(sources, palette); // titanium pipes (and, to follow, tanks and canisters): three times the pressure, Pipe Bender tier two

            // Which printer tier makes each machine kit: any printer for the simple machines; the Precast Plant is made with steel on a tier one printer (about "tier 1.5":
            // it needs a working furnace but no upgrade; the feeder infrastructure around it is the real work), and the electrical and high-heat machines need the upgraded (tier two) printer.
            // Only tiers one and two exist.
            var tierTwoKits = new[] { CoronaGeneratorKitName, MembraneCellKitName, GasAbsorberKitName, HighPressureConverterKitName, ElectricKilnKitName, ChlorinatorKitName, AcidPlantKitName, ElectrolyserKitName, KrollKitName, AirSeparatorKitName };
            var tierOneKits = new[] { NutrientDoserKitName, LeadAcidBatteryKitName, ClausConverterKitName, PrecastPlantKitName, RockCrusherKitName, TrommelKitName, KilnKitName, SpoilTipKitName, LeachTankKitName, CrystalliserKitName, PrecipitationTankKitName, BeltFilterKitName, PaddleDryerKitName, MagneticSeparatorKitName, BulkHopperKitName, SiloKitName };
            foreach (var kitName in tierTwoKits) if (sources.FirstOrDefault(q => q != null && q.PrefabName == kitName) is DynamicThing t2) t2.RecipeTier = MachineTier.TierTwo;
            foreach (var kitName in tierOneKits) if (sources.FirstOrDefault(q => q != null && q.PrefabName == kitName) is DynamicThing t1) t1.RecipeTier = MachineTier.TierOne;

            // A machine kit is one machine, so it does not stack (the vanilla machine kits do not either).
            foreach (var kitName in new[] { RockCrusherKitName, TrommelKitName, KilnKitName, ElectricKilnKitName, SpoilTipKitName, LeachTankKitName, CrystalliserKitName, PrecipitationTankKitName, BeltFilterKitName, PaddleDryerKitName, NutrientDoserKitName, PrecastPlantKitName, MagneticSeparatorKitName, BulkHopperKitName, SiloKitName, ElectrolyserKitName, KrollKitName, ChlorinatorKitName, AcidPlantKitName, ClausConverterKitName, HighPressureConverterKitName, LeadAcidBatteryKitName, GasAbsorberKitName, MembraneCellKitName, CoronaGeneratorKitName })
                if (sources.FirstOrDefault(q => q != null && q.PrefabName == kitName) is Stackable machineKit) machineKit.MaxQuantity = 1;

            // Wreckage audit: one log line per Regolith structure saying what it shows when broken (the donor's wrecked mesh, until replaced).
            // What each construction step needs, to fit what it makes appear (Art/blender/review_stages.py has the stages; Art/MACHINE-ART.md the rule).
            // Structure: welded steel sheet. Finishing a plain mechanical machine: cable and a screwdriver, or a wrench where only a head or lid
            // is bolted on. Finishing a machine with a console and instruments: electronic parts.
            {
                const string sheet = "ItemSteelSheets", ironSheet = "ItemIronSheets", weld = "ItemWeldingTorch", cable = "ItemCableCoil", driver = "ItemScrewdriver", wrench = "ItemWrench", parts = "ItemElectronicParts";
                var stageTools = new System.Collections.Generic.Dictionary<string, (string, int, string)[]>
                {
                    { KilnName,              new[] { (ironSheet, 2, weld), ((string)null, 0, wrench) } },         // vessel and frame in iron, the entry-level machine; lid, flue and housings bolted on
                    { LeachTankName,         new[] { (sheet, 2, weld), (cable, 2, driver) } },                    // housing and vat; caps, drives, feeder
                    { PrecastPlantName,      new[] { (sheet, 2, weld), (cable, 5, driver) } },                    // housing, drum, press table; drive, gantry, arm
                    { CrystalliserName,      new[] { (sheet, 2, weld), ((string)null, 0, wrench) } },             // legs, cone, chamber; the head bolted on
                    { BeltFilterName,        new[] { (sheet, 2, weld), (parts, 1, driver) } },                    // stage 1 is the skid, legs and rails (the kit); welded sheet raises the rollers, vacuum box, drum, hopper and cake box; electronic parts and a screwdriver finish the casing, cloth, pipes, drive, console and plates (the art note's suggestion)
                    { BeltFilterMirroredName, new[] { (sheet, 2, weld), (parts, 1, driver) } }, // the other hand, built the same way
                    { PaddleDryerName,         new[] { (sheet, 2, weld), (parts, 1, driver) } }, // stage 1 (the kit) is the saddles, drive frame and trough; welded sheet raises cover, hopper, hood and outlet box; electronic parts finish it
                    { PaddleDryerMirroredName, new[] { (sheet, 2, weld), (parts, 1, driver) } },
                    { PrecipitationTankName, new[] { (sheet, 2, weld), (cable, 2, driver), (parts, 1, driver) } }, // stage 1 (the kit) is the plinth and skirt; welded sheet raises the vessel, heater band and chute box; 2 cable wires it; electronic parts and a screwdriver finish. Four build states (PrecipitationTankArt)
                    { MagneticSeparatorName, new[] { (sheet, 1, weld), (cable, 5, driver) } },                    // roof and front; the magnet (a coil), cover, dial
                    { BulkHopperName,        new[] { (sheet, 2, weld), (cable, 2, driver) } },                    // the bin; lid, feed head, panel with its button and lamp
                    { SiloName,              new[] { (sheet, 4, weld), (cable, 2, driver) } },                    // the shell and cone; roof fittings, feed head, panel
                    { ElectricKilnName,      new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // drum; drum casing; elements, console, gauges
                    { ElectrolyserName,      new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // pot shell; hood and wall; anodes, bus bar, console
                    { AcidPlantName,         new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // drum and plenum; converter and gas loop; boiler, console
                    { LeadAcidBatteryName,   new[] { ("ItemIronSheets", 2, weld), ("ItemPlasticSheets", 2, driver) } },  // the printed plates are the kit; the rack is welded from iron sheet, the case is closed with two plastic sheets
                    { HighPressureConverterName, new[] { (sheet, 2, weld), (TitaniumIngotName, 4, weld), ((string)null, 0, wrench) } },  // heavier: thick-walled vessel and stand; the shell and bed lined with titanium; flanges bolted on
                    { CoronaGeneratorName,   new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // frame and cabinet; tube bundle and water jacket; transformer, bus bars, console
                    { MembraneCellName,      new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // skid; end plates, frames and drums; rectifier, bus bars, pipes, console
                    { GasAbsorberName,       new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // skirt and plinth; the column; housings, bonnet, pedestal, pump and console
                    { ClausConverterName,    new[] { (sheet, 2, weld), (sheet, 2, weld), ((string)null, 0, wrench) } },  // vessel and stand; catalyst shell and bed, reheat jacket; heads and flanges bolted on
                    { KrollName,             new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // melting chamber; casting chamber and feed housing; pipes, cabinet, console
                    { ChlorinatorName,       new[] { (sheet, 2, weld), (sheet, 2, weld), (parts, 1, driver) } },  // the column; chute housings and cyclone in steel, as a real chlorinator's brick-lined steel shell (titanium here made titanium unobtainable); vapour pipe, cabinet, console
                };
                foreach (var q in sources) if (q is Structure staged && q.PrefabName != null && stageTools.TryGetValue(q.PrefabName, out var steps)) MachineArt.SetStageTools(sources, staged, steps);
            }
            foreach (var q in sources) if (q is Structure wreckAudit && q.PrefabName != null && q.PrefabName.StartsWith("StructureRegolith")) { MachineArt.FinishedOnly(wreckAudit); if (wreckAudit.Interactables != null && wreckAudit.Interactables.Count > 0) MachineArt.DescribeZones(wreckAudit); MachineArt.BrokenFromBody(wreckAudit); MachineArt.DescribeBroken(wreckAudit); } // the wreck of each machine that has a recipe (Art/out/Machines/wrecks.json), then the audit line

            MachineArt.EnsurePortCells(sources); // every port of a machine must face one of its own cells, or nothing connects there

            MetalWalls.RegisterDoors(sources, palette); // after the pass above: it must not take a door's parts for a machine's

            // Cast pieces (blocks, walls, window walls, foundations, ramps) are cut away with the angle grinder, not the crowbar. The glass of a window
            // wall keeps the crowbar: that exit was copied before this runs.
            {
                var grinder = sources.FirstOrDefault(q => q != null && q.PrefabName == "ItemAngleGrinder") as Item;
                int cut = 0;
                if (grinder != null)
                    foreach (var q in sources)
                        if (q is Structure cast && q.PrefabName != null && (q.PrefabName.StartsWith("StructureRegolithConcrete") || q.PrefabName.StartsWith("StructureRegolithMarscrete")) && cast.BuildStates != null && cast.BuildStates.Count > 0 && cast.BuildStates[0].Tool != null)
                        { cast.BuildStates[0].Tool.ToolExit = grinder; cut++; }
                Plugin.Log.LogInfo($"[Regolith] Cast pieces taken apart with the angle grinder: {cut} (grinder {(grinder != null ? "found" : "NOT FOUND")}).");
            }
            // Cast walls are not airtight: CastSeepage on every cast slab wall and window wall (plaster cladding seals it), host side.
            {
                int seep = 0;
                foreach (var q in sources)
                    if (q is Structure castWall && q.PrefabName != null && (q.PrefabName == "StructureRegolithConcreteWall" || q.PrefabName == "StructureRegolithMarscreteWall" || q.PrefabName == "StructureRegolithConcreteWindowWall" || q.PrefabName == ConcreteWallFastName || q.PrefabName == ConcreteWindowFastName || q.PrefabName == "StructureRegolithMarscreteWindowWall" || MetalWalls.LargeHashes.Contains(UnityEngine.Animator.StringToHash(q.PrefabName)) && (q.PrefabName.Contains("Concrete") || q.PrefabName.Contains("Marscrete"))))
                    { castWall.gameObject.AddComponent<Murk.Regolith.Patches.CastSeepage>(); seep++; }
                Plugin.Log.LogInfo($"[Regolith] Seepage added to {seep} cast wall pieces.");
            }
            // Marscrete starts brown, so spraying it brown restores the plain cast texture and any other colour, white included, is a real coat.
            // The game takes a piece's starting colour from its PaintableMaterial, and a placed piece's from its kit, so both are set to the game's brown swatch.
            {
                int pieces = 0, kits = 0; Material brown = null;
                try
                {
                    var swatch = Assets.Scripts.GameManager.Instance?.CustomColors?.FirstOrDefault(c => c != null && c.Normal != null && (c.Name ?? "").IndexOf("brown", StringComparison.OrdinalIgnoreCase) >= 0);
                    brown = swatch?.Normal;
                    if (brown == null) foreach (var q in sources) { if (q is Structure) foreach (var r in q.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null && m.name == "ColorBrown") brown = m; if (brown != null) break; }
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Marscrete brown default: " + e.Message); }
                if (brown != null)
                    foreach (var q in sources)
                    {
                        if (q == null || q.PrefabName == null) continue;
                        if (q is Structure && q.PrefabName.StartsWith("StructureRegolithMarscrete")) { q.PaintableMaterial = brown; pieces++; }
                        else if (q is Item && q.PrefabName.StartsWith("ItemKitRegolithMarscrete")) { q.PaintableMaterial = brown; kits++; }
                    }
                Murk.Regolith.Patches.PieceColourPatch.BrownDefault = pieces > 0;
                Plugin.Log.LogInfo($"[Regolith] Marscrete default colour: brown swatch {(brown != null ? "'" + brown.name + "'" : "NOT FOUND")}; {pieces} pieces and {kits} kits set (cast texture kept for brown, any other colour is a coat).");
            }
            // Concrete starts grey, for the same reason: with no colour of its own a kit hands over white, and every placed concrete piece got a white coat
            // (a save showed colour 6 on them). Built in grey it wears its cast texture.
            {
                var grey = (sources.FirstOrDefault(q => q != null && q.PrefabName == "ItemSprayCanGrey") as Assets.Scripts.Objects.Items.SprayCan)?.PaintMaterial;
                int pieces = 0, kits = 0;
                if (grey != null)
                    foreach (var q in sources)
                    {
                        if (q == null || q.PrefabName == null) continue;
                        if (q is Structure && q.PrefabName.StartsWith("StructureRegolithConcrete")) { q.PaintableMaterial = grey; pieces++; }
                        else if (q is Item && q.PrefabName.StartsWith("ItemKitRegolithConcrete")) { q.PaintableMaterial = grey; kits++; }
                    }
                Plugin.Log.LogInfo($"[Regolith] Concrete default colour: grey {(grey != null ? "'" + grey.name + "'" : "NOT FOUND")}; {pieces} pieces and {kits} kits set.");
            }
            // Marscrete softens with heat (sulphur melts at 115 C): MarscreteHeat on every marscrete piece (wall, window wall, block, foundation, ramp), host side.
            {
                int hot = 0;
                foreach (var q in sources) if (q is Structure marscretePiece && q.PrefabName != null && q.PrefabName.StartsWith("StructureRegolithMarscrete")) { marscretePiece.gameObject.AddComponent<Murk.Regolith.Patches.MarscreteHeat>(); hot++; }
                Plugin.Log.LogInfo($"[Regolith] Marscrete heat softening added to {hot} pieces.");
            }
            // The cracking of a stressed cast wall stops when the overpressure does (the game never clears the flag): CastWallStress on every concrete and marscrete wall and window wall.
            {
                int walls = 0;
                foreach (var q in sources) if (q is Assets.Scripts.Objects.Wall castWall && q.PrefabName != null && (q.PrefabName.StartsWith("StructureRegolithConcrete") || q.PrefabName.StartsWith("StructureRegolithMarscrete"))) { castWall.gameObject.AddComponent<Murk.Regolith.Patches.CastWallStress>(); walls++; }
                Plugin.Log.LogInfo($"[Regolith] Cast wall stress release added to {walls} walls.");
            }
            // Repair of cast pieces (a marscrete wall asked for a welding torch and 2 steel sheets): the torch (it warms and sets the patch) and a bag of plaster; marscrete
            // takes a block of sulphur ice instead, which the torch melts into the crack. Every cast piece carried the donor's steel repair.
            {
                var torch = sources.FirstOrDefault(q => q != null && q.PrefabName == "ItemWeldingTorch") as Item;
                var plaster = sources.FirstOrDefault(q => q != null && q.PrefabName == PlasterName) as Item;
                Item sulphurIce = null;
                foreach (var q in sources)
                {
                    if (!(q is Item it) || !Murk.Regolith.Mining.IceSpecies.IsSulphurIce(it)) continue;
                    for (var ty = it.GetType(); ty != null; ty = ty.BaseType) if (ty.Name == "PureIce") { sulphurIce = it; break; }
                    if (sulphurIce != null) break;
                }
                int fixedCount = 0;
                if (torch != null && plaster != null)
                    foreach (var q in sources)
                        if (q is Structure cast && q.PrefabName != null && cast.RepairTools != null && cast.RepairTools.ToolEntry != null
                            && (q.PrefabName.StartsWith("StructureRegolithConcrete") || q.PrefabName.StartsWith("StructureRegolithMarscrete") || q.PrefabName.StartsWith("StructureRegolithPlasterCladding")))
                        {
                            var material = q.PrefabName.StartsWith("StructureRegolithMarscrete") && sulphurIce != null ? sulphurIce : plaster;
                            cast.RepairTools = new ToolBasic { ToolEntry = torch, ToolEntry2 = material, EntryTime = cast.RepairTools.EntryTime, EntryQuantity = 0, EntryQuantity2 = MetalWalls.LargeHashes.Contains(UnityEngine.Animator.StringToHash(q.PrefabName)) ? 4 : 1 }; // a 2x2 four times over, as the metal 2x2s are repaired with their own multiple
                            fixedCount++;
                        }
                Plugin.Log.LogInfo($"[Regolith] Cast pieces repaired with a welding torch and plaster / sulphur ice: {fixedCount} (torch {(torch != null ? "found" : "NOT FOUND")}, plaster {(plaster != null ? "found" : "NOT FOUND")}, sulphur ice {(sulphurIce != null ? sulphurIce.PrefabName : "not found: marscrete uses plaster")}).");
            }
            // Fire: only real fuels burn. Every item of ours had kept iron ore's ignition temperatures, so sand and salt could burn. Black ash, a mixture, keeps the game's
            // burning; the other fuels burn to their real products (Patches/ItemHeatPatches.cs, which also does what heat alone does to a loose item).
            int fireproof = 0;
            foreach (var q in sources)
            {
                Murk.Regolith.Patches.LegacyBlockKits.Attach(q);
                if (!(q is Ore own) || own.PrefabName == null || !own.PrefabName.StartsWith("ItemRegolith")) continue;
                if (own.PrefabName != BlackAshName) { own.flashpointTemperature = -1f; own.autoignitionTemperature = -1f; fireproof++; }
                own.gameObject.AddComponent<Murk.Regolith.Patches.ItemHeatWatch>();
            }
            Plugin.Log.LogInfo($"[Regolith] {fireproof} items no longer burn the game's way (black ash still does).");

            MachineArt.ApplyStructureThumbnails(sources); // Stationpedia and inventory pictures: ours where Art/Machines or Art/Structures has one
            MachineArt.LogDevicePower(sources); // base power of every device, vanilla and ours, for balancing
            MachineArt.LogBuildStages(sources); // one line per Regolith structure: what each build state asks for
            ApplyWorldColour(); // the default stone colour until a world is known
            GasIconArt.TryInstall(); // GasCore is certainly loaded by now
            Murk.Regolith.Patches.SolutionHeat.TryInstall(Plugin.HarmonyInstance); // before any world loads

            Plugin.Log.LogInfo($"[Regolith] Registered placeholder prefabs: Stone={(stone != null)} SoilCan={(can != null)}.");
        }

        /// <summary>Log what a copied kit builds, so a placeholder that builds the wrong thing can be diagnosed from the log.</summary>
        private static void DescribeBuilds(Thing kit, string from)
        {
#if REGOLITH_DEV
            try
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var f in kit.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                {
                    var value = f.GetValue(kit);
                    if (value is Structure single) names.Add($"{f.Name}={single.PrefabName}");
                    else if (value is System.Collections.IEnumerable list && !(value is string))
                        foreach (var item in list) if (item is Structure s) names.Add($"{f.Name}[]={s.PrefabName}");
                }
                Plugin.Debug($"Placeholder kit {kit.PrefabName} (copy of {from}, {kit.GetType().Name}) builds: {(names.Count > 0 ? string.Join(", ", names) : "unknown")}.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Could not describe kit {from}: {e.Message}");
            }
#endif
        }

        /// <summary>
        /// Rooms are found from which structures stop air: a build state's BlockAir (and AlwaysBlockAir, BlockLight, BlockGravity). The wall panel is cloned from the
        /// floor grating, which lets air through, so a room of cast walls was never a room. Give a solid cast piece the flags of a finished vanilla wall.
        /// </summary>
        internal static void CopyAirFlags(System.Collections.Generic.List<Thing> sources, Structure piece, string vanillaWall = "StructureWallFlat")
        {
            var wall = sources.FirstOrDefault(q => q != null && q.PrefabName == vanillaWall) as Structure;
            var done = wall?.BuildStates?.LastOrDefault();
            if (piece == null || done == null || piece.BuildStates == null) return;
            foreach (var bs in piece.BuildStates)
            {
                bs.BlockAir = done.BlockAir; bs.AlwaysBlockAir = done.AlwaysBlockAir; bs.BlockLight = done.BlockLight; bs.BlockGravity = done.BlockGravity;
            }
            Plugin.Debug($"Air flags of {piece.PrefabName} copied from {vanillaWall}: blockAir {done.BlockAir}, alwaysBlockAir {done.AlwaysBlockAir}, blockLight {done.BlockLight}, blockGravity {done.BlockGravity}.");
        }

        internal static Structure CloneStructure(System.Collections.Generic.List<Thing> sources, string from, string to, Action<Structure> setup) => Clone<Structure>(sources, from, to, setup);

        /// <summary>Give a structure clone its own tinted materials (so the vanilla shared ones are never touched), ready for an art texture.</summary>
        internal static void TintForArt(GameObject go) => Tint(go, Color.white);

        /// <summary>Hashes of every prefab the mod makes (all of them come through Clone).</summary>
        internal static readonly System.Collections.Generic.HashSet<int> OurPrefabs = new System.Collections.Generic.HashSet<int>();

        internal static T Clone<T>(System.Collections.Generic.List<Thing> sources, string from, string to, Action<T> setup) where T : Thing
        {
            var src = sources.FirstOrDefault(p => p != null && p.PrefabName == from);
            if (src == null)
            {
                Plugin.Log.LogError($"[Regolith] Cannot clone {from}: prefab not found.");
                return null;
            }
            var go = UnityEngine.Object.Instantiate(src.gameObject, _holder.transform);
            go.name = to;
            var thing = go.GetComponent<T>();
            if (thing == null)
            {
                Plugin.Log.LogError($"[Regolith] Clone of {from} has no {typeof(T).Name}.");
                UnityEngine.Object.Destroy(go);
                return null;
            }
            thing.PrefabName = to;
            thing.PrefabHash = Animator.StringToHash(to);
            OurPrefabs.Add(thing.PrefabHash);
            setup?.Invoke(thing);
            sources.Add(thing);
            return thing;
        }

        private static readonly string[] ColorProps = { "_Color", "_BaseColor", "_Tint" };

        /// <summary>Give the clone its own tinted materials so the vanilla shared ones are never touched.</summary>
        private static void Tint(GameObject go, Color color, bool matte = false, float contrast = 1f)
        {
            try
            {
                var textures = new System.Collections.Generic.Dictionary<Texture, Texture2D>();
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials.Select(m => m == null ? null : new Material(m)).ToArray();
                    foreach (var m in mats)
                    {
                        if (m == null) continue;
                        var prop = ColorProps.FirstOrDefault(p => m.HasProperty(p));
                        if (prop != null) m.SetColor(prop, color);

                        // The item shader (Custom/StandardInstancedIndirect) has no colour property, only textures, so tint a copy of the main texture.
                        if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") is Texture main && main != null)
                        {
                            if (!textures.TryGetValue(main, out var tinted))
                                textures[main] = tinted = TintTexture(main, color, contrast);
                            m.SetTexture("_MainTex", tinted);
                            if (matte)
                            {
                                Plugin.Debug($"Matte {go.name}/{r.name}: textures [{string.Join(",", m.GetTexturePropertyNames())}], props spec={m.HasProperty("_SpecularTex")} gloss={m.HasProperty("_Glossiness")} metallic={m.HasProperty("_Metallic")} colour={(m.HasProperty("_Color") ? m.GetColor("_Color").ToString() : "none")}");
                                // Metal shine comes from the specular map and glossiness; replace with a dull flat one.
                                if (m.HasProperty("_SpecularTex")) m.SetTexture("_SpecularTex", MatteSpecular());
                                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
                                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                            }
                            Plugin.Debug($"Tint {go.name}/{r.name}: shader '{m.shader.name}', main texture {main.name} {main.width}x{main.height} tinted copy made");
                        }
                        else
                        {
                            Plugin.Log.LogInfo($"[Regolith] Tint {go.name}/{r.name}: shader '{m.shader.name}' has no main texture to tint (colour property {prop ?? "none"}).");
                        }
                    }
                    r.sharedMaterials = mats;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Tint failed: " + e.Message);
            }
        }

        /// <summary>
        /// The inventory and Stationpedia icon is a stored sprite, not the 3D mesh, so a clone needs its own icon to look
        /// different. Copies the sprite (via a render texture, since source textures are usually unreadable), turns it
        /// grey and applies the tint.
        /// </summary>
        private static Texture2D _matte;

        internal static Texture2D MatteSpecularTexture() => MatteSpecular();

        private static Texture2D MatteSpecular()
        {
            if (_matte != null) return _matte;
            _matte = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.06f, 0.06f, 0.06f, 0.1f);
            _matte.SetPixels(px);
            _matte.Apply();
            _matte.name = "regolith_matte_spec";
            return _matte;
        }

        private static void TintIcons(Thing thing, Color tint, float contrast = 1f)
        {
            try
            {
                var cache = new System.Collections.Generic.Dictionary<Sprite, Sprite>();
                Sprite Convert(Sprite s)
                {
                    if (s == null) return null;
                    if (!cache.TryGetValue(s, out var made)) cache[s] = made = TintSprite(s, tint, contrast);
                    return made;
                }
                thing.Thumbnail = Convert(thing.Thumbnail);
                if (thing.Thumbnails != null)
                    for (int i = 0; i < thing.Thumbnails.Length; i++) thing.Thumbnails[i] = Convert(thing.Thumbnails[i]);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Icon tint failed for {thing.PrefabName}: {e.Message}");
            }
        }

        /// <summary>The tinted copies already made: many pieces start from the same vanilla texture, and each copy is slow to make.</summary>
        private static readonly System.Collections.Generic.Dictionary<(Texture, Color, float), Texture2D> TintedTextures =
            new System.Collections.Generic.Dictionary<(Texture, Color, float), Texture2D>();

        /// <summary>A grey-and-tinted copy of a whole texture (via a render texture, as source textures are usually unreadable).
        /// The copy is shared by everything asking for the same texture, tint and contrast, so never write into it.</summary>
        private static Texture2D TintTexture(Texture source, Color tint, float contrast = 1f)
        {
            if (TintedTextures.TryGetValue((source, tint, contrast), out var made) && made != null) return made;
            var rt =RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true);
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                var px = copy.GetPixels();
                for (int i = 0; i < px.Length; i++)
                {
                    float lum = px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f;
                    lum = 0.5f + (lum - 0.5f) * contrast;
                    px[i] = new Color(lum * tint.r, lum * tint.g, lum * tint.b, px[i].a);
                }
                copy.SetPixels(px);
                copy.Apply(true);
                copy.name = source.name + "_regolith";
                TintedTextures[(source, tint, contrast)] = copy;
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Sprite TintSprite(Sprite source, Color tint, float contrast = 1f)
        {
            var tex = source.texture;
            // textureRect can carry fractional sizes (e.g. 127.9 on a 127 px texture); Sprite.Create needs whole pixels.
            var full = source.textureRect;
            var rect = new Rect(Mathf.Floor(full.x), Mathf.Floor(full.y),
                Mathf.Min(Mathf.Floor(full.width), tex.width - Mathf.Floor(full.x)),
                Mathf.Min(Mathf.Floor(full.height), tex.height - Mathf.Floor(full.y)));
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(rect.x, rect.y, rect.width, rect.height), 0, 0);
                var px = copy.GetPixels();
                for (int i = 0; i < px.Length; i++)
                {
                    float lum = px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f;
                    lum = 0.5f + (lum - 0.5f) * contrast;
                    px[i] = new Color(lum * tint.r, lum * tint.g, lum * tint.b, px[i].a);
                }
                copy.SetPixels(px);
                copy.Apply();
                var pivot = new Vector2(source.pivot.x / rect.width, source.pivot.y / rect.height);
                var made = Sprite.Create(copy, new Rect(0, 0, rect.width, rect.height), pivot, source.pixelsPerUnit);
                made.name = source.name + "_regolith";
                return made;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }

    [HarmonyPatch(typeof(Prefab), nameof(Prefab.LoadAll))]
    internal static class PrefabLoadAllPatch
    {
        private static void Prefix()
        {
            var sources = WorldManager.Instance.SourcePrefabs;
            int before = sources.Count;
            try { ContentRegistry.Register(); }
            catch (Exception e) { Plugin.Log.LogError("[Regolith] Prefab registration failed: " + e); }
            RefreshStates(sources, before);
        }

        /// <summary>
        /// The game works out which switches and states a prefab has only on the copy it registers; the placement previews are built from our own copy, which still says what
        /// its donor said. The oxygen candle (a beacon with its on/off zone made the igniter) claimed a switch it did not have, and storm lighting, which asks every lamp
        /// whether it is on, errored on the preview every frame (seen with the Dynamic Storms mod).
        /// </summary>
        private static void RefreshStates(System.Collections.Generic.List<Thing> sources, int from)
        {
            // every state flag, so the log names anything that claimed a switch or button it does not have (the dangerous way round)
            var flags = typeof(Thing).GetFields().Where(x => x.FieldType == typeof(bool) && x.Name.StartsWith("Has") && x.Name.EndsWith("State")).ToArray();
            int done = 0;
            var wrong = new System.Collections.Generic.List<string>();
            for (int i = from; i < sources.Count; i++)
            {
                var thing = sources[i];
                if (thing == null || thing.Interactables == null) continue;
                try
                {
                    var had = flags.Where(x => (bool)x.GetValue(thing)).ToList();
                    thing.CacheStates();
                    done++;
                    var gone = had.Where(x => !(bool)x.GetValue(thing)).Select(x => x.Name.Substring(3, x.Name.Length - 8)).ToList();
                    if (gone.Count > 0) wrong.Add(thing.PrefabName + " (" + string.Join(" ", gone) + ")");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not refresh the states of {thing.PrefabName}: {e.Message}"); }
            }
            Plugin.Log.LogInfo($"[Regolith] States refreshed on {done} prefabs; {wrong.Count} claimed one they lack: {(wrong.Count > 0 ? string.Join(", ", wrong) : "none")}.");
        }
    }
}
