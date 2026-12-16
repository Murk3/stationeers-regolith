using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Trading;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Corrections to the base game's chemistry where its reactions break real chemistry. Each has its own switch.
    ///
    /// Burning, real stoichiometry (the game's in brackets), with the game's heat per mole of fuel unless the real-heat switch is on:
    ///   CH4 + 2 O2 -> CO2 + 2 H2O          [2 CH4 + O2 -> 6 CO2 + 3 Pollutant]     CH4 + 4 N2O -> CO2 + 2 H2O + 4 N2      3 CH4 + 4 O3 -> 3 CO2 + 6 H2O
    ///   2 H2 + O2 -> 2 H2O                 [-> 3 H2O]                              H2 + N2O -> H2O + N2 (already right)    3 H2 + O3 -> 3 H2O
    ///   C2H5OH + 3 O2 -> 2 CO2 + 3 H2O     [-> 8 CO2 + 2 H2O]                      C2H5OH + 6 N2O -> 2 CO2 + 3 H2O + 6 N2  C2H5OH + 2 O3 -> 2 CO2 + 3 H2O
    ///   2 N2H4 -> 2 N2 + 4 H2              [-> 8 Pollutant]
    /// Real heats (kJ per mole of fuel, water as vapour; formation enthalpies from memory) are in the table below.
    /// Boiling: molten salt gives Sodium Chloride Vapour (the game gives Pollutant) and alcohol gives Alcohol Vapour (the game gives Methane); both condense back, and the vapour burns as the
    /// liquid does. Welding fuel: a 2 : 1 methane and oxygen fill is made 1 : 2 instead, and traders buy it 1 : 2.
    ///
    /// The Stationeers Methane Combustion Fix mod does some of the burning itself. Whatever it has switched on is left to it, here and in GasCore, so the two never fight over a reaction.
    /// Two places hold the game's reactions: GasCore's list (rooms and pipes with its gases) and the game's own table (the rest, the Electrolyzer's water splitting included). Both are corrected.
    /// </summary>
    internal static class VanillaChemistry
    {
        public static ConfigEntry<bool> Burning, Hydrazine, StartingMix, SaltBoils, AlcoholEvaporates, RealHeat, RealMoltenSalt;

        private const string AlcoholVapour = "regolith:alcohol_vapour", SaltVapour = "regolith:sodium_chloride_vapour", MoltenSalt = "regolith:liquid_sodium_chloride";
        private const string OtherMod = "StationeersCombustionFix";

        private sealed class Burn
        {
            public string Kind;            // the other mod's name for it, or null where it has none
            public string[] Fuels, Oxidisers; // GasCore names without the "stationeers:"; no oxidiser = the fuel alone
            public double Fuel, Oxidiser;
            public (string Gas, double Moles)[] Out;
            public double RealKiloJoules;  // per mole of fuel
            public string Native;          // the game's own table entry
        }

        private static readonly string[] Methane = { "methane", "liquid_methane" }, Hydrogen = { "hydrogen", "liquid_hydrogen" }, Alcohol = { "liquid_alcohol" };
        private static readonly string[] Oxygen = { "oxygen", "liquid_oxygen" }, Nitrous = { "nitrous_oxide", "liquid_nitrous_oxide" }, Ozone = { "ozone", "liquid_ozone" };

        private static (string, double)[] Out(params (string, double)[] o) => o;

        private static readonly Burn[] Burns =
        {
            new Burn { Kind = "MethaneOxygen",  Fuels = Methane,  Oxidisers = Oxygen,  Fuel = 1, Oxidiser = 2, Out = Out(("carbon_dioxide", 1), ("steam", 2)), RealKiloJoules = 802.3, Native = "ResultMethaneOxygen" },
            new Burn { Kind = "MethaneNitrous", Fuels = Methane,  Oxidisers = Nitrous, Fuel = 1, Oxidiser = 4, Out = Out(("carbon_dioxide", 1), ("steam", 2), ("nitrogen", 4)), RealKiloJoules = 1130.5, Native = "ResultMethaneNitrous" },
            new Burn { Kind = "MethaneOzone",   Fuels = Methane,  Oxidisers = Ozone,   Fuel = 3, Oxidiser = 4, Out = Out(("carbon_dioxide", 3), ("steam", 6)), RealKiloJoules = 992.6, Native = "ResultMethaneOzone" },
            new Burn { Kind = "HydrogenOxygen", Fuels = Hydrogen, Oxidisers = Oxygen,  Fuel = 2, Oxidiser = 1, Out = Out(("steam", 2)), RealKiloJoules = 241.8, Native = "ResultHydrogenOxygen" },
            new Burn { Kind = null,             Fuels = Hydrogen, Oxidisers = Nitrous, Fuel = 1, Oxidiser = 1, Out = Out(("steam", 1), ("nitrogen", 1)), RealKiloJoules = 323.9, Native = "ResultHydrogenNitrous" },
            new Burn { Kind = "HydrogenOzone",  Fuels = Hydrogen, Oxidisers = Ozone,   Fuel = 3, Oxidiser = 1, Out = Out(("steam", 3)), RealKiloJoules = 289.4, Native = "ResultHydrogenOzone" },
            new Burn { Kind = "AlcoholOxygen",  Fuels = Alcohol,  Oxidisers = Oxygen,  Fuel = 1, Oxidiser = 3, Out = Out(("carbon_dioxide", 2), ("steam", 3)), RealKiloJoules = 1277.3, Native = "ResultAlcoholOxygen" },
            new Burn { Kind = "AlcoholNitrous", Fuels = Alcohol,  Oxidisers = Nitrous, Fuel = 1, Oxidiser = 6, Out = Out(("carbon_dioxide", 2), ("steam", 3), ("nitrogen", 6)), RealKiloJoules = 1769.6, Native = "ResultAlcoholNitrous" },
            new Burn { Kind = "AlcoholOzone",   Fuels = Alcohol,  Oxidisers = Ozone,   Fuel = 1, Oxidiser = 2, Out = Out(("carbon_dioxide", 2), ("steam", 3)), RealKiloJoules = 1562.7, Native = "ResultAlcoholOzone" },
        };

        // two hydrazines, one acting as the "fuel" and one as the "oxidiser" in the game's own table
        private static readonly Burn Breakdown = new Burn { Kind = null, Fuels = new[] { "hydrazine", "liquid_hydrazine" }, Oxidisers = null, Fuel = 2, Oxidiser = 0, Out = Out(("nitrogen", 2), ("hydrogen", 4)), RealKiloJoules = 95.4, Native = "ResultHydrazine" };

        private static IEnumerable<Burn> Wanted()
        {
            if (Burning.Value) foreach (var b in Burns) if (!Theirs(b.Kind)) yield return b;
            if (Hydrazine.Value) yield return Breakdown;
        }

        /// <summary>True when the other mod is installed and has this correction switched on (or cannot be asked).</summary>
        private static bool Theirs(string kind)
        {
            if (kind == null) return false;
            var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == OtherMod);
            if (assembly == null) return false;
            if (kind == "MethaneOxygen") return true;   // it has no switch for this one
            var type = assembly.GetTypes().FirstOrDefault(t => typeof(BaseUnityPlugin).IsAssignableFrom(t));
            var plugin = type == null ? null : Resources.FindObjectsOfTypeAll(type).OfType<BaseUnityPlugin>().FirstOrDefault();
            if (plugin == null) return true;
            string name = "Patch" + kind + "Reaction";
            foreach (var entry in plugin.Config)
                if (entry.Key.Key == name) return entry.Value.BoxedValue is bool on && on;
            return false;
        }

        public static void Bind(ConfigFile config)
        {
            const string section = "Base game chemistry";
            Burning = config.Bind(section, "CorrectBurning", true, "Methane, hydrogen and alcohol burn with real chemistry (CH4 + 2 O2 -> CO2 + 2 H2O and so on). Anything the Methane Combustion Fix mod handles is left to it. Restart after changing.");
            Hydrazine = config.Bind(section, "CorrectHydrazine", true, "Hydrazine breaks down into nitrogen and hydrogen instead of Pollutant. Restart after changing.");
            StartingMix = config.Bind(section, "CorrectStartingFuelMix", true, "New welders and fuel canisters that would hold 2 methane to 1 oxygen are filled 1 to 2 instead, and traders who buy that fuel mix ask for 1 to 2 (and the nitrous oxide fuel order for 1 methane to 4). The starting fuel tank holds 2,500 mol instead of 1,500. Only while CorrectBurning is on. Restart after changing.");
            SaltBoils = config.Bind(section, "SaltBoils", true, "Molten salt boils into Sodium Chloride Vapour instead of Pollutant. Restart after changing.");
            AlcoholEvaporates = config.Bind(section, "AlcoholEvaporates", true, "Alcohol evaporates into Alcohol Vapour instead of Methane. Restart after changing.");
            RealMoltenSalt = config.Bind(section, "RealMoltenSalt", true, "The game's molten salt (it freezes at 606 K and boils by a curve far off the real one) is swapped for Regolith's Molten Sodium Chloride, which melts at the real 1074 K and boils by the real curve (about 1738 K). Restart after changing.");
            RealHeat = config.Bind(section, "RealCombustionHeat", false, "Corrected burns give the real heat per mole of fuel (methane 802 kJ against the game's 286, and so on): much hotter. Restart after changing.");
        }

        private static bool _listCorrected;

        public static void Install(Harmony harmony)
        {
            try
            {
                var loader = AccessTools.TypeByName("GasCore.Registry.GasRegistryLoader");
                var method = loader == null ? null : AccessTools.GetDeclaredMethods(loader).Where(m => m.Name == "LoadJsonAndDirectoriesWithPatches").OrderByDescending(m => m.GetParameters().Length).FirstOrDefault();
                if (method == null) Plugin.Log.LogWarning("[Regolith] GasCore's loader not found: base game burning is corrected in the game's own table only.");
                else harmony.Patch(method, prefix: new HarmonyMethod(typeof(VanillaChemistry), nameof(AddToGasCore)));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Could not hook GasCore's loader: " + e.Message); }
            WorldManager.OnGameDataLoaded += CorrectGameTable;   // after every mod has started, so the other combustion mod has already done its own
            WorldManager.OnGameDataLoaded += CorrectStartingMix;
        }

        // ---- GasCore's list ----

        private static void AddToGasCore(IEnumerable<string> jsonDocuments, ref IEnumerable<string> reactionDirectoryPaths)
        {
            try
            {
                var vanilla = new Dictionary<string, JObject>();
                var token = JToken.Parse(jsonDocuments.First());
                foreach (var gas in (token as JArray ?? (JArray)token["gases"]))
                    foreach (var r in gas["combustion"]?["reactions"] ?? new JArray())
                        vanilla[(string)r["id"]] = (JObject)r;

                var overrides = new JArray();
                foreach (var b in Wanted())
                    foreach (var fuel in b.Fuels)
                        foreach (var oxidiser in b.Oxidisers ?? new[] { "self" })
                        {
                            string id = "stationeers:vanilla_" + fuel + "_" + oxidiser;
                            if (!vanilla.TryGetValue(id, out var was)) { Plugin.Log.LogWarning($"[Regolith] Base reaction {id} not found: not corrected."); continue; }
                            var now = (JObject)was.DeepClone();
                            now.Remove("id");
                            double perFuel = (double)was["energyJPerReactionMole"] / (double)was["inputs"][0]["moles"];
                            if (RealHeat.Value) perFuel = b.RealKiloJoules * 1000.0;
                            now["energyJPerReactionMole"] = perFuel * b.Fuel;
                            now["inputs"][0]["moles"] = b.Fuel;
                            if (b.Oxidisers != null) now["inputs"][1]["moles"] = b.Oxidiser;
                            now["outputs"] = Products(b);
                            overrides.Add(new JObject { ["id"] = "regolith:corrected-" + fuel + "-" + oxidiser, ["targetReaction"] = id, ["operation"] = "Replace", ["replacement"] = now });
                        }

                // the alcohol vapour burns as the liquid does, whatever the liquid is set to do
                var reactions = new JArray();
                var alcohol = Burns.Where(b => b.Fuels == Alcohol).ToArray();
                foreach (var b in alcohol)
                    foreach (var oxidiser in b.Oxidisers)
                    {
                        if (!vanilla.TryGetValue("stationeers:vanilla_liquid_alcohol_" + oxidiser, out var was)) continue;
                        bool corrected = Burning.Value || Theirs(b.Kind);
                        var now = (JObject)was.DeepClone();
                        now["id"] = "regolith:alcohol_vapour_" + oxidiser;
                        now["ownerGas"] = AlcoholVapour;
                        now["inputs"][0]["gas"] = AlcoholVapour;
                        if (corrected)
                        {
                            double perFuel = (double)was["energyJPerReactionMole"] / (double)was["inputs"][0]["moles"];
                            if (RealHeat.Value && !Theirs(b.Kind)) perFuel = b.RealKiloJoules * 1000.0;
                            now["energyJPerReactionMole"] = perFuel * b.Fuel;
                            now["inputs"][1]["moles"] = b.Oxidiser;
                            now["outputs"] = Products(b);
                        }
                        reactions.Add(now);
                    }

                var folder = Path.Combine(Paths.CachePath, "Regolith", "gascore-reactions");
                Directory.CreateDirectory(folder);
                var document = new JObject { ["schemaVersion"] = 2, ["reactions"] = reactions, ["overrides"] = overrides };
                File.WriteAllText(Path.Combine(folder, "regolith-base-game.json"), document.ToString(Formatting.Indented));
                reactionDirectoryPaths = reactionDirectoryPaths.Concat(new[] { folder }).ToArray();
                _listCorrected = true;
                Plugin.Log.LogInfo($"[Regolith] GasCore: {overrides.Count} base reactions corrected, {reactions.Count} alcohol vapour burns added.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Base game reactions not added to GasCore: " + e.Message); }
        }

        private static JArray Products(Burn b) =>
            new JArray(b.Out.Select(o => new JObject { ["gas"] = "stationeers:" + o.Gas, ["moles"] = o.Moles, ["kind"] = "Product" }));

        // ---- the game's own table ----

        private static readonly Dictionary<object, double> RealExtra = new Dictionary<object, double>(); // joules to add per mole of burned fuel (usually the whole difference from the game)
        private static bool _tableDone;

        private static Chemistry.GasType Type(string gas)
        {
            switch (gas)
            {
                case "carbon_dioxide": return Chemistry.GasType.CarbonDioxide;
                case "steam": return Chemistry.GasType.Steam;
                case "nitrogen": return Chemistry.GasType.Nitrogen;
                case "hydrogen": return Chemistry.GasType.Hydrogen;
                default: throw new ArgumentException("no game gas for " + gas);
            }
        }

        private static void CorrectGameTable()
        {
            if (_tableDone) return;
            _tableDone = true;
            try
            {
                int done = 0;
                foreach (var b in Wanted().ToList())
                {
                    var entry = AccessTools.Field(typeof(Combustion), b.Native)?.GetValue(null);
                    if (entry == null) { Plugin.Log.LogWarning($"[Regolith] The game's {b.Native} not found: not corrected."); continue; }
                    // in the game's table hydrazine is one "fuel" and one "oxidiser", both hydrazine
                    double fuel = b.Oxidisers == null ? 1 : b.Fuel, oxidiser = b.Oxidisers == null ? 1 : b.Oxidiser;
                    var outputs = b.Out.Select(o => new CombustionValue(Type(o.Gas), o.Moles)).ToArray();
                    Set(entry, "FuelMoleCount", new MoleQuantity(fuel));
                    Set(entry, "OxidiserMoleCount", new MoleQuantity(oxidiser));
                    Set(entry, "OxidiserRatio", new MoleQuantity(oxidiser) / new MoleQuantity(fuel));
                    Set(entry, "FuelRatio", new MoleQuantity(fuel) / new MoleQuantity(oxidiser));
                    Set(entry, "Outputs", outputs);
                    // one "fuel" of hydrazine in the table is two molecules, and the game counts the heat of both
                    if (RealHeat.Value) RealExtra[entry] = (b.RealKiloJoules * 1000.0 - GameHeat(b)) * (b.Oxidisers == null ? 2.0 : 1.0);
                    done++;
                }
                Plugin.Log.LogInfo($"[Regolith] {done} of the game's burn reactions corrected{(RealHeat.Value ? ", with real heats" : "")}.");
                if (!_listCorrected && (Burning.Value || Hydrazine.Value))
                    Plugin.Log.LogWarning("[Regolith] GasCore had already built its reaction list when Regolith started, so rooms and pipes holding GasCore gases may still burn the old way. Load Regolith before the Gas Framework in the mod list.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] The game's burn table could not be corrected: " + e.Message); }
        }

        private static void Set(object entry, string field, object value)
        {
            var f = AccessTools.Field(entry.GetType(), field) ?? throw new MissingFieldException(entry.GetType().Name, field);
            f.SetValue(entry, value is MoleQuantity q && f.FieldType != typeof(MoleQuantity) ? (object)q.ToDouble() : value);
        }

        /// <summary>The heat the game itself gives per mole of fuel for this reaction.</summary>
        private static double GameHeat(Burn b)
        {
            double fuel = b.Fuels == Methane ? 286000.0 : b.Fuels == Alcohol ? 566000.0 : 306000.0;
            return b.Oxidisers == Nitrous || b.Oxidisers == Ozone ? fuel * 2.0 : fuel;
        }

        [HarmonyPatch(typeof(CombustionResult), nameof(CombustionResult.RunCombustion))]
        internal static class RealHeatPatch
        {
            private static void Postfix(CombustionResult __instance, ref GasMixture __result, ref MoleEnergy combustionEnergy, ref MoleQuantity burnedFuel)
            {
                if (RealExtra.Count == 0 || !RealExtra.TryGetValue(__instance, out var perMole) || !(burnedFuel > MoleQuantity.Zero)) return;
                double extra = perMole * burnedFuel.ToDouble();
                if (extra >= 0.0) __result.AddEnergy(new MoleEnergy(extra)); else __result.RemoveEnergy(new MoleEnergy(-extra));
                combustionEnergy += new MoleEnergy(extra);
            }
        }

        // ---- boiling ----

        /// <summary>
        /// The game's boiling step is a method of Mole, which is a struct: patching it directly lost the mole it was called on, and every liquid that boiled
        /// threw "Cannot Create a mole of GasType Undefined" (fixed 2026-12-08). So the swap is made one level up, on the atmosphere: what the game has
        /// just boiled off as Pollutant or Methane becomes the right vapour, with the heat the game would have dropped.
        /// </summary>
        [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
        internal static class BoilPatch
        {
            private struct Held { public double Salt, SaltEnergy, Pollutant, Alcohol, AlcoholEnergy, Methane; }

            private static void Prefix(Atmosphere __instance, out Held __state)
            {
                __state = default;
                if (!GameManager.RunSimulation) return;
                if (RealMoltenSalt.Value) SwapMoltenSalt(__instance);   // before the boiling below looks for salt, so a swapped room has none left
                if (SaltBoils.Value)
                {
                    __state.Salt = __instance.GasMixture.LiquidSodiumChloride.Quantity.ToDouble();
                    __state.SaltEnergy = __instance.GasMixture.LiquidSodiumChloride.Energy.ToDouble();
                    __state.Pollutant = __instance.GasMixture.Pollutant.Quantity.ToDouble();
                }
                if (AlcoholEvaporates.Value)
                {
                    __state.Alcohol = __instance.GasMixture.LiquidAlcohol.Quantity.ToDouble();
                    __state.AlcoholEnergy = __instance.GasMixture.LiquidAlcohol.Energy.ToDouble();
                    __state.Methane = __instance.GasMixture.Methane.Quantity.ToDouble();
                }
            }

            /// <summary>The game's liquid sodium chloride in this air becomes Regolith's, at the same temperature (the game's liquid holds twice the heat a mole of the real one does).</summary>
            private static void SwapMoltenSalt(Atmosphere a)
            {
                try
                {
                    if (a.GasMixture.LiquidSodiumChloride.Quantity.ToDouble() < 1e-9 || !GasCoreGas.Has(MoltenSalt)) return;
                    lock (a)
                    {
                        double moles = a.GasMixture.LiquidSodiumChloride.Quantity.ToDouble();
                        if (!(moles > 1e-9)) return;
                        float kelvin = a.Temperature.ToFloat();
                        a.GasMixture.LiquidSodiumChloride.Remove(new MoleQuantity(moles));
                        GasCoreGas.Add(a, MoltenSalt, (float)moles, kelvin);
                    }
                }
                catch (Exception e) { Plugin.Debug("Molten salt swap failed: " + e.Message); }
            }

            private static void Postfix(Atmosphere __instance, Held __state)
            {
                if (__state.Salt > 0.0) Swap(__instance, Chemistry.GasType.LiquidSodiumChloride, SaltVapour, __state.Salt, __state.SaltEnergy, __state.Pollutant);
                if (__state.Alcohol > 0.0) Swap(__instance, Chemistry.GasType.LiquidAlcohol, AlcoholVapour, __state.Alcohol, __state.AlcoholEnergy, __state.Methane);
            }

            private static void Swap(Atmosphere a, Chemistry.GasType liquid, string vapour, double liquidBefore, double liquidEnergy, double gasBefore)
            {
                if (!GasCoreGas.Has(vapour)) return;
                lock (a)
                {
                    bool salt = liquid == Chemistry.GasType.LiquidSodiumChloride;
                    double liquidNow = (salt ? a.GasMixture.LiquidSodiumChloride.Quantity : a.GasMixture.LiquidAlcohol.Quantity).ToDouble();
                    double gasNow = (salt ? a.GasMixture.Pollutant.Quantity : a.GasMixture.Methane.Quantity).ToDouble();
                    double moles = Math.Min(liquidBefore - liquidNow, gasNow - gasBefore); // boiled off, not frozen out or condensed
                    if (!(moles > 1e-6)) return;
                    var taken = salt ? a.GasMixture.Pollutant.Remove(new MoleQuantity(moles)) : a.GasMixture.Methane.Remove(new MoleQuantity(moles));
                    double energy = taken.Energy.ToDouble() + liquidEnergy * (moles / liquidBefore) * (1.0 - MoleHelper.EvaporationRatio(liquid));
                    float heat = GasCoreGas.SpecificHeat(vapour);
                    float kelvin = heat > 0f ? (float)(Math.Max(energy, 0.0) / (moles * heat)) : a.Temperature.ToFloat();
                    GasCoreGas.Add(a, vapour, (float)moles, kelvin);
                }
            }
        }

        // ---- starting equipment and traders ----

        /// <summary>
        /// Every gas fill in the game's data (start kits, respawns, the creative spawn menu, traders' fuel canisters) that holds exactly 2 methane to 1 oxygen is turned into 1 to 2, the same moles in all,
        /// and a trader's order for that mix (at least 65 % methane and 32 % oxygen) asks for it the other way round. The nitrous oxide fuel order (49 % methane, 49 % nitrous oxide) asks for 19 % and 79 %,
        /// as CH4 + 4 N2O wants. The data is walked once, after it has loaded; what is already in a save is not touched.
        /// The other combustion mod corrects the spawn data alone, before this runs, so there is nothing of its left to match here; the traders are not covered by it.
        /// </summary>
        private static void CorrectStartingMix()
        {
            try
            {
                if (!Burning.Value || !StartingMix.Value) return;
                var roots = new List<object>();
                if (AccessTools.Field(typeof(DataCollection), "_dataCollectionDictionary")?.GetValue(null) is System.Collections.IDictionary all)
                    foreach (var data in all.Values) roots.Add(data);
                roots.AddRange(TraderData.AllTraderData);
                var seen = new HashSet<object>();
                int fills = 0, orders = 0;
                foreach (var root in roots) Walk(root, seen, ref fills, ref orders);
                Plugin.Log.LogInfo($"[Regolith] Welding fuel now 1 methane : 2 oxygen: {fills} fills and {orders} trader orders changed.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Starting fuel mix not changed: " + e.Message); }
        }

        private static void Walk(object node, HashSet<object> seen, ref int fills, ref int orders)
        {
            if (node == null || node is string || node is UnityEngine.Object || !seen.Add(node)) return;
            if (node is System.Collections.IEnumerable many)
            {
                var gases = new List<GasAction>();
                var wanted = new List<GasCondition>();
                foreach (var item in many)
                {
                    if (item is GasAction gas) gases.Add(gas);
                    else if (item is GasCondition condition) wanted.Add(condition);
                    else Walk(item, seen, ref fills, ref orders);
                }
                if (Flip(gases)) fills++;
                if (Flip(wanted)) orders++;
                if (Lean(wanted)) orders++;
                return;
            }
            var type = node.GetType();
            if (type.IsPrimitive || type.IsEnum || type.Assembly != typeof(DataCollection).Assembly) return;
            for (; type != null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.FieldType.IsValueType) Walk(field.GetValue(node), seen, ref fills, ref orders);
            if (node is ThingSpawnData tank && tank.PrefabId == "DynamicGasTankAdvanced") TopUp(tank.Actions);
        }

        // percentages are whole numbers (the game's order says 65 and 32), so "twice" is allowed to be one out
        private static bool Flip(List<GasCondition> wanted)
        {
            if (wanted.Count < 2) return false;
            var methane = wanted.LastOrDefault(g => g.GasType == Chemistry.GasType.Methane);
            var oxygen = wanted.LastOrDefault(g => g.GasType == Chemistry.GasType.Oxygen);
            if (methane == null || oxygen == null || oxygen.Percent <= 0 || Math.Abs(methane.Percent - 2 * oxygen.Percent) > 1) return false;
            (methane.Percent, oxygen.Percent) = (oxygen.Percent, methane.Percent);
            return true;
        }

        // an order for methane and nitrous oxide half and half becomes one part to four, with the same 2 % left over for anything else
        private static bool Lean(List<GasCondition> wanted)
        {
            if (wanted.Count < 2) return false;
            var methane = wanted.LastOrDefault(g => g.GasType == Chemistry.GasType.Methane);
            var nitrous = wanted.LastOrDefault(g => g.GasType == Chemistry.GasType.NitrousOxide);
            if (methane == null || nitrous == null || methane.Percent != nitrous.Percent) return false;
            int total = methane.Percent + nitrous.Percent;
            if (total < 95 || total > 100) return false;
            methane.Percent = total / 5;
            nitrous.Percent = total - methane.Percent;
            return true;
        }

        // The starting fuel tank: at 1 : 2 it holds half the methane it did, so it is filled to 2,500 mol (the most the game puts in that tank) instead of 1,500.
        // Runs after the mix is turned round, here or by the other combustion mod.
        private static void TopUp(List<ActionData> actions)
        {
            var gases = actions?.OfType<GasAction>().ToList();
            var methane = gases?.LastOrDefault(g => g.Type == Chemistry.GasType.Methane);
            var oxygen = gases?.LastOrDefault(g => g.Type == Chemistry.GasType.Oxygen);
            if (methane == null || oxygen == null || !(Mathf.Abs(methane.Moles - 500f) < 0.5f && Mathf.Abs(oxygen.Moles - 1000f) < 0.5f)) return;
            methane.Moles = 2500f / 3f;
            oxygen.Moles = 5000f / 3f;
            Plugin.Log.LogInfo("[Regolith] Starting fuel tank filled to 2,500 mol (833 methane, 1667 oxygen).");
        }

        private static bool Flip(List<GasAction> gases)
        {
            if (gases.Count < 2) return false;
            var methane = gases.LastOrDefault(g => g.Type == Chemistry.GasType.Methane);
            var oxygen = gases.LastOrDefault(g => g.Type == Chemistry.GasType.Oxygen);
            if (methane == null || oxygen == null || !(methane.Moles > 0f) || !(Mathf.Abs(methane.Moles - 2f * oxygen.Moles) <= 1e-4f * methane.Moles)) return false;
            float total = methane.Moles + oxygen.Moles;
            methane.Moles = total / 3f;
            oxygen.Moles = total * 2f / 3f;
            return true;
        }
    }
}
