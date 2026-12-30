using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json.Linq;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Acids and bases react where they meet: in a pipe network, a tank, a canister or a room that holds both, at least one of them as a liquid. Two gases do not react, and a
    /// machine's own chamber is left to the machine, which is the controlled way to do it. The equations and their heats are data (Recipes/neutralisation.json, written and
    /// balanced by Tools/make_neutralisation.py). No catalyst: none is used in reality.
    ///
    /// Pace: a fifth of what can react on each atmosphere tick (really as fast as the two mix). The salt takes the water its solution needs from what the reagents bring and the free water
    /// there; short of water, the rest is left as pipe scale (nothing dissolved is deleted; with scale switched off the reaction stops when the water runs out). Gases leave as they form.
    /// The heat is real; what it does to the pipe (boiling, bursting) is the game's own physics.
    ///
    /// Gases into liquids, and gas pairs, from the same table. A gas goes into a liquid slowly (1 % of what can react a
    /// second, at most a tenth of the Gas Absorber's rate): carbon dioxide, sulphur dioxide and chlorine into bases, with the wrong product if overfed or hot; nitric oxide, sulphur
    /// dioxide and hydrogen chloride into water; the Solvay and aluminate precipitations, whose solid stays in the pipe crude until the piece is taken out. Ammonia with hydrogen chloride,
    /// sulphuric or nitric acid vapour makes its salt as scale. Chlorine cleans polluted water at the Gas Absorber's own proportions.
    ///
    /// Acid also attacks scale it really reacts with: caustic soda, lithium hydroxide, soda ash, lithium carbonate, di- and trisodium
    /// phosphate, and the crude baking soda of a Solvay line, liquid or vapour, at the same pace as in solution and with the heat of the solid dissolving added (NBS, from
    /// memory; none for the trisodium phosphate hexahydrate, for which no figure is known). Carbonates give off their carbon dioxide. Plain salts only come off with water.
    /// </summary>
    internal static class Neutralisation
    {
        private const double Share = 0.2, Finish = 0.001, Least = 1e-6;
        internal const double FloorKelvin = 260.0;

        private class Form { public string Key; public bool Gas; public double Less; public double Water; }   // Water: moles of water a mole of this form carries and gives back when it is used (ammonia solution)
        private class Species { public string Name; public double Water; public Form[] Forms; public string Solution; public int Slot; }
        private class Reaction
        {
            public (Species S, double N)[] In; public (Species S, double N)[] Out; public (string Key, double N)[] Gas; public double Water, Joules; public string Equation;
            public double Pace, Cap;                 // gas into liquid: share a second, and runs a second at most (0: as fast as acids and bases)
            public double Min, Max;                  // kelvin; 0: no limit
            public bool Wet, Gases;                  // taken up by the free water; two gases making a solid left as scale
            public (string Item, double N)[] Solid;  // solids that stay in the pipe
            public Species[] When, Absent;           // must be there, must not be
            public Species[] WhenAny;                // at least one of these must be there (an acid that only has to be present, as the catalyst of nitrite and ammonium: it is not used up)
            public double PerWater;                  // the most of the product a mole of water takes (0: no limit)
        }

        /// <summary>A scale acid can attack: which base it is, how it is kept, and what comes with it.</summary>
        private class Source
        {
            public string Species, Key;
            public double Per = 1;          // moles of the base in one of the store's counts
            public double Water;            // crystal water each mole of it gives up
            public double Joules;           // heat of the solid dissolving, per mole (given off)
            public string Also; public double AlsoPer;   // a salt that was in it, left as scale (per store count)
        }

        private static List<(Reaction R, Source From)> _descale;
        private static readonly string[] Acids = { "HCl", "H2SO4", "HNO3", "H3PO4", "HI", "SO2" };

        private static List<(Reaction, Source)> Descaling(List<Reaction> all)
        {
            var sources = new List<Source>();
            void Salt(string species, string solution, double joules) =>
                sources.Add(new Source { Species = species, Key = "regolith:" + solution, Water = PipeScale.Crystal("regolith:" + solution), Joules = joules });
            Salt("NaOH", "sodium_hydroxide_solution", 44500);
            Salt("LiOH", "lithium_hydroxide_solution", 6300);
            Salt("Na2CO3", "sodium_carbonate_solution", 11900);
            Salt("Li2CO3", "lithium_carbonate_solution", 18200);
            Salt("Na2HPO4", "disodium_phosphate_solution", 24300);
            Salt("Na3PO4", "trisodium_phosphate_solution", 0);
            // baking soda is only ever in a pipe as the Solvay line's crude solid, with some ammonium chloride dried into it
            foreach (var p in Murk.Regolith.Mining.Precipitates.All)
            {
                if (p.Id != "sodium_bicarbonate" || p.CrudePerWet <= 0f) continue;
                var salt = p.Entrained.FirstOrDefault(e => e.Liquid == "regolith:ammonium_chloride_solution");
                sources.Add(new Source { Species = "NaHCO3", Key = "solid:" + p.CrudeItem, Per = p.ProductMolPerItem / p.CrudePerWet, Joules = -18700,
                                         Also = salt?.Liquid, AlsoPer = salt == null ? 0 : salt.Mol / p.CrudePerWet });
            }
            var found = new List<(Reaction, Source)>();
            foreach (var r in all)
            {
                if (r.Pace > 0 || r.Gases || r.In.Length != 2) continue;
                foreach (var source in sources)
                    if (r.In.Any(x => x.S.Name == source.Species) && r.In.Any(x => Acids.Contains(x.S.Name)))
                        found.Add((r, source));
            }
            return found;
        }

        private static List<Reaction> _reactions;
        private static Species[] _starters;     // the first reagent of each reaction: nothing can happen without one of these
        private static Species[] _wet;          // gases the free water alone takes up
        private static Species _ammonia;        // the gas pairs all use it, and need no liquid at all
        private static readonly object LoadGate = new object();

        private static List<Reaction> Reactions
        {
            get
            {
                if (_reactions != null) return _reactions;
                lock (LoadGate)
                {
                    if (_reactions != null) return _reactions;
                    var found = new List<Reaction>();
                    try
                    {
                        var path = Path.Combine(Profiles.ProfileStore.OwnRoot ?? "", "Regolith", "Recipes", "neutralisation.json");
                        var data = JObject.Parse(File.ReadAllText(path));
                        if (Murk.Regolith.Mining.PoppyChain.Active)   // the secret recipe's own rows (Mining/PoppyChain.cs), added after the others so their slots do not move
                        {
                            var more = Path.Combine(Path.GetDirectoryName(path) ?? "", "poppy-neutralisation.json");
                            if (File.Exists(more))
                            {
                                var extra = JObject.Parse(File.ReadAllText(more));
                                foreach (var p in (JObject)extra["species"]) ((JObject)data["species"])[p.Key] = p.Value.DeepClone();
                                foreach (var r in (JArray)extra["reactions"]) ((JArray)data["reactions"]).Add(r.DeepClone());
                            }
                        }
                        var species = new Dictionary<string, Species>();
                        foreach (var p in (JObject)data["species"])
                        {
                            var forms = p.Value["forms"].Select(f => new Form { Key = (string)f["key"], Gas = (bool)f["gas"], Less = (double)f["less"], Water = (double?)f["water"] ?? 0 }).OrderBy(f => f.Gas).ToArray(); // liquids are used first
                            species[p.Key] = new Species { Name = p.Key, Water = (double)p.Value["water"], Forms = forms, Solution = forms[0].Key, Slot = species.Count };
                        }
                        foreach (var r in data["reactions"])
                            found.Add(new Reaction
                            {
                                In = ((JObject)r["in"]).Properties().Select(x => (species[x.Name], (double)x.Value)).ToArray(),
                                Out = ((JObject)r["out"]).Properties().Select(x => (species[x.Name], (double)x.Value)).ToArray(),
                                Gas = ((JObject)r["gas"]).Properties().Select(x => (x.Name, (double)x.Value)).ToArray(),
                                Water = (double)r["water"], Joules = (double)r["joules"], Equation = (string)r["equation"],
                                Pace = (double?)r["pace"] ?? 0, Cap = (double?)r["cap"] ?? 0, Min = (double?)r["min"] ?? 0, Max = (double?)r["max"] ?? 0,
                                Wet = (bool?)r["wet"] ?? false, Gases = (bool?)r["gases"] ?? false, PerWater = (double?)r["perWater"] ?? 0,
                                Solid = (r["solid"] as JObject)?.Properties().Select(x => (x.Name, (double)x.Value)).ToArray() ?? new (string, double)[0],
                                When = r["when"]?.Select(x => species[(string)x]).ToArray() ?? new Species[0],
                                Absent = r["absent"]?.Select(x => species[(string)x]).ToArray() ?? new Species[0],
                                WhenAny = r["whenAny"]?.Select(x => species[(string)x]).ToArray() ?? new Species[0],
                            });
                        _starters = found.Select(r => r.In[0].S).Distinct().ToArray();
                        _wet = found.Where(r => r.Wet).Select(r => r.In[0].S).Distinct().ToArray();
                        species.TryGetValue("NH3g", out _ammonia);
                        Plugin.Log.LogInfo($"[Regolith] Pipe chemistry: {found.Count} reactions loaded.");
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Pipe chemistry will not run: " + e.Message); _starters = _wet = new Species[0]; }
                    return _reactions = found;
                }
            }
        }

        public static void Preload() { _ = Reactions; }

        /// <summary>Startup data check: the table loads. (The fluids it names are checked against the definitions when Tools/make_neutralisation.py writes it.)</summary>
        public static void SelfTest(Action<bool, string> check)
        {
            var all = Reactions;
            check(all.Count > 0, $"pipe chemistry: {all.Count} reactions loaded");
            double p = AmmoniaSolution.PressureKPa(0.30, 313.15);   // the table: 162 kPa at 40 C
            check(p > 150 && p < 175, $"ammonia solution fit: 30 % at 40 C holds {p:0.#} kPa (table 162); that GasCore has both gases is shown by its own registry line, which comes later");
        }

        private static double Moles(Atmosphere a, Species s)
        {
            double sum = 0;
            foreach (var f in s.Forms) sum += Gases.Moles(a, f.Key);
            return sum;
        }

        public static void Step(Atmosphere a)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            if (a.Mode != AtmosphereHelper.AtmosphereMode.Network && a.Thing != null && !PipeScale.Keeps(a.Thing)) return; // a machine's chamber
            lock (a)
            {
                AmmoniaSolution.Run(a);   // ammonia gas and water, whatever else is in the pipe
                var all = Reactions;
                double water = a.GasMixture.Water.Quantity.ToDouble();
                bool liquid = a.TotalMolesLiquids.ToDouble() - water > 1e-9;
                bool uptake = false;
                if (water > Least) foreach (var s in _wet) if (Moles(a, s) > Least) { uptake = true; break; }
                bool scaled = PipeScale.On && PipeScale.Any(a);
                if (!liquid && !uptake && !scaled && !(_ammonia != null && Moles(a, _ammonia) > Least)) return;
                bool any = false;
                foreach (var s in _starters) if (Moles(a, s) > Least) { any = true; break; }
                if (any) foreach (var r in all) Run(a, r);
                if (any && scaled)   // acid that the liquid did not use goes for the scale
                {
                    if (_descale == null) _descale = Descaling(all);
                    foreach (var (r, from) in _descale) Run(a, r, from);
                }
                if (liquid) Chlorinate(a);
            }
        }

        /// <summary>Chlorine cleans polluted water, in the proportions and temperatures of the Gas Absorber's chlorinate-polluted-water, at a pipe's pace.</summary>
        private static void Chlorinate(Atmosphere a)
        {
            const double Chlorine = 1e-6, Acid = 2e-6, RunsASecond = 2.0;
            double dirty = a.GasMixture.PollutedWater.Quantity.ToDouble();
            if (!(dirty > Least)) return;
            float kelvin = a.Temperature.ToFloat();
            if (kelvin < 275f || kelvin > 365f) return;
            double chlorine = Gases.Moles(a, "halogens:chlorine");
            if (!(chlorine > 0)) return;
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
            double n = dirty < Finish ? dirty : Math.Min(dirty * 0.01 * dt, RunsASecond * dt);
            n = Math.Min(n, chlorine / Chlorine);
            if (!(n > Least)) return;
            double before = a.GasMixture.TotalEnergy.ToDouble();
            Gases.Remove(a, "PollutedWater", (float)n);
            Gases.Remove(a, "halogens:chlorine", (float)(n * Chlorine));
            Gases.Add(a, "Water", (float)n, kelvin);
            Gases.Add(a, "HydrochloricAcid", (float)(n * Acid), kelvin);
            SetEnergy(a, before);
        }

        internal static void SetEnergy(Atmosphere a, double target)
        {
            double now = a.GasMixture.TotalEnergy.ToDouble();
            if (target > now) a.GasMixture.AddEnergy(new MoleEnergy(target - now));
            else if (now > target) a.GasMixture.RemoveEnergy(new MoleEnergy(Math.Min(now - target, now * 0.9)));
        }

        private static void Run(Atmosphere a, Reaction r, Source from = null)
        {
            float kelvin = a.Temperature.ToFloat();
            if ((r.Min > 0 && kelvin < r.Min) || (r.Max > 0 && kelvin >= r.Max)) return;
            double extent = double.MaxValue;
            bool liquid = false;
            foreach (var (s, n) in r.In)
            {
                double have = 0;
                if (from != null && s.Name == from.Species) have = PipeScale.Amount(a, from.Key) * from.Per;
                else foreach (var f in s.Forms)
                {
                    double m = Gases.Moles(a, f.Key);
                    have += m;
                    if (!f.Gas && m > Least) liquid = true;
                }
                if (!(have > Least)) return;
                extent = Math.Min(extent, have / n);
            }
            if (r.Wet) liquid = a.GasMixture.Water.Quantity.ToDouble() > Least;
            if (!liquid && !r.Gases && from == null) return;   // two gases (acids and bases), or no water to take the gas up; a solid needs neither
            foreach (var s in r.When) if (!(Moles(a, s) > Least)) return;
            if (r.WhenAny.Length > 0 && !r.WhenAny.Any(s => Moles(a, s) > Least)) return;
            foreach (var s in r.Absent) if (Moles(a, s) > Finish) return;
            if ((r.Gases || r.Solid.Length > 0) && !PipeScale.On) return;   // its solid would have nowhere to go
            float dt = AtmosphericsManager.Instance.TickSpeedSeconds;
            double times = extent < Finish ? extent : extent * (r.Pace > 0 ? r.Pace * dt : Share);
            if (r.Cap > 0) times = Math.Min(times, r.Cap * dt);
            if (r.PerWater > 0)
                times = Math.Min(times, Math.Max(0.0, a.GasMixture.Water.Quantity.ToDouble() * r.PerWater - Moles(a, r.Out[0].S)) / r.Out[0].N);

            // water: what the reagents carry and the reaction makes, against what the salts' solutions need (or, short of that, what their scale holds)
            double gain = r.Water, need = 0, held = 0;
            foreach (var (s, n) in r.In) gain += n * (from != null && s.Name == from.Species ? from.Water : s.Water);
            double baseGain = gain;   // without the water a form carries, which is counted once it is used
            if (from == null && times > Least)   // a form that carries water (the ammonia solution) gives it back when used: what it would give, a share of the run
            {
                double carry = 0;
                foreach (var (s, n) in r.In)
                {
                    double left = n * times;
                    foreach (var f in s.Forms)
                    {
                        double take = Math.Min(left, Gases.Moles(a, f.Key));
                        carry += take * f.Water;
                        left -= take;
                    }
                }
                gain += carry / times;
            }
            bool canScale = PipeScale.On;
            foreach (var (s, n) in r.Out)
            {
                need += n * s.Water;
                if (!PipeScale.Takes(s.Solution)) canScale = false;
                else held += n * PipeScale.Crystal(s.Solution);
            }
            double free = a.GasMixture.Water.Quantity.ToDouble();
            double least = canScale ? held : need;
            if (!r.Gases && least > gain) times = Math.Min(times, free / (least - gain));
            if (!(times > Least)) return;

            // heat: an endothermic pair never chills the contents below the floor
            double expected = r.Joules * times;
            foreach (var (s, n) in r.In)
            {
                if (from != null && s.Name == from.Species) { expected += from.Joules * n * times; continue; }
                double left = n * times;
                foreach (var f in s.Forms)
                {
                    double take = Math.Min(left, Gases.Moles(a, f.Key));
                    expected -= take * f.Less;
                    left -= take;
                }
            }
            if (expected < 0)
            {
                double room = a.GasMixture.HeatCapacity.ToDouble() * Math.Max(0.0, kelvin - FloorKelvin);
                if (-expected > room) times *= room / -expected;
                if (!(times > Least)) return;
            }

            double before = a.GasMixture.TotalEnergy.ToDouble();
            double heat = r.Joules * times, carried = 0;
            foreach (var (s, n) in r.In)
            {
                if (from != null && s.Name == from.Species)
                {
                    double units = PipeScale.Take(a, from.Key, n * times / from.Per);
                    heat += from.Joules * n * times;
                    if (from.Also != null) PipeScale.Leave(a, from.Also, units * from.AlsoPer);
                    continue;
                }
                double left = n * times;
                foreach (var f in s.Forms)
                {
                    double take = Math.Min(left, Gases.Moles(a, f.Key));
                    if (!(take > 0)) continue;
                    Gases.Remove(a, f.Key, (float)take);
                    heat -= take * f.Less;
                    carried += take * f.Water;
                    left -= take;
                }
            }

            foreach (var (item, n) in r.Solid) PipeScale.LeaveSolid(a, item, n * times);
            foreach (var (key, n) in r.Gas) Gases.Add(a, key, (float)(n * times), kelvin);
            if (r.Gases)
            {
                foreach (var (s, n) in r.Out) PipeScale.Leave(a, s.Solution, n * times);
                SetEnergy(a, before + heat);
                return;
            }

            double water = free + baseGain * times + carried;
            double dissolved = water >= need * times || need - held <= 0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, (water - held * times) / ((need - held) * times)));
            foreach (var (s, n) in r.Out)
            {
                double made = n * times * dissolved, scaled = n * times - made;
                if (made > 0) Gases.Add(a, s.Solution, (float)made, kelvin);
                if (scaled > Least) PipeScale.Leave(a, s.Solution, scaled);
            }
            double after = Math.Max(0.0, water - times * (dissolved * need + (1 - dissolved) * held));
            if (after > free) Gases.Add(a, "Water", (float)(after - free), kelvin);
            else if (free > after) Gases.Remove(a, "Water", (float)(free - after));

            SetEnergy(a, before + heat);   // the heat that was there, and the reaction's
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class NeutralisationStatePatch
    {
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { Neutralisation.Step(__instance); }
            catch (Exception e) { Plugin.Debug("Neutralisation tick failed: " + e.Message); }
        }
    }
}
