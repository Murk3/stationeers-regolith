using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// The poppy chain, a secret recipe the Missions mod hands out (it is in no Stationpedia page): poppy seeds and flowers from the Gardens mod are ground to poppy straw in the Rock
    /// Crusher, leached in sulphuric acid to an acidified extract, neutralised, precipitated with soda ash or ammonia and washed and dried to Strange Cake. A fictional compound:
    /// the invented base B of 300 g/mol, worked out in Regolith-work/tools/make_poppy_liquids.py and make_poppy_chain.py.
    /// It exists only where Gardens is installed: Gardens ships the two liquids (GasCore reads definitions only from a mod's own folder), and everything here is switched on by the
    /// presence of that file in an enabled mod. Regolith's own data for it sits in files of their own (poppy-precipitates.json, poppy-kiln.json, poppy-neutralisation.json), read only then.
    /// </summary>
    internal static class PoppyChain
    {
        public const string FlowerName = "ItemGardenPoppyFlower", SeedName = "ItemGardenPoppy";
        public const string StrawName = "ItemRegolithPoppyStraw", CakeName = "ItemRegolithStrangeCake";
        public const string AcidExtract = "gardens:poppy_acid_extract_solution", Extract = "gardens:poppy_extract_solution";
        /// <summary>The leftover plant matter of leached straw: the game's own Biomass.</summary>
        public const string BiomassName = "ItemBiomass";
        /// <summary>Moles of the acidified extract one 100 g straw item makes, and the litres a mole takes (molar mass 2,237.34 g/mol at 1.1 g/mL).</summary>
        public const float ExtractMolPerStraw = 0.05f, ExtractLitresPerMol = 2.034f;
        /// <summary>Items of Biomass left by one straw item: the 70 g of plant matter in it.</summary>
        public const float BiomassPerStraw = 0.7f;

        private static bool _active, _detected;

        /// <summary>True when an enabled mod ships the poppy liquids (the Gardens mod).</summary>
        public static bool Active
        {
            get
            {
                if (!_detected) Murk.Regolith.Profiles.ProfileStore.Touch();   // reads the enabled mods and calls Detect
                return _active;
            }
        }

        public static void Detect(IEnumerable<string> roots)
        {
            _detected = true;
            _active = false;
            foreach (var root in roots)
                if (!string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, "GasCore", "definitions", "poppy.json"))) { _active = true; break; }
            Plugin.Log.LogInfo($"[Regolith] Poppy chain {(_active ? "on" : "off")}.");
        }

        /// <summary>The data files to read: each mod's own file, and for this mod's folder also the poppy file when the chain is on.</summary>
        public static IEnumerable<string> DataFiles(IEnumerable<string> roots, string folder, string name, string poppyName)
        {
            string own = Murk.Regolith.Profiles.ProfileStore.OwnRoot;
            foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                yield return Path.Combine(root, "Regolith", folder, name);
                if (_active && own != null && string.Equals(Path.GetFullPath(root), Path.GetFullPath(own), StringComparison.OrdinalIgnoreCase))
                    yield return Path.Combine(root, "Regolith", folder, poppyName);
            }
        }

        /// <summary>Flowers a crusher holds and straw waiting to leave, per machine (by ReferenceId): slot 0 flowers, slot 1 straw.</summary>
        internal sealed class Store
        {
            private readonly Dictionary<long, float[]> _d = new Dictionary<long, float[]>();

            public float[] For(Thing t)
            {
                lock (_d)
                {
                    if (!_d.TryGetValue(t.ReferenceId, out var a)) _d[t.ReferenceId] = a = new float[2];
                    return a;
                }
            }

            public Dictionary<long, float[]> Snapshot()
            {
                var copy = new Dictionary<long, float[]>();
                lock (_d) foreach (var kv in _d) copy[kv.Key] = (float[])kv.Value.Clone();
                return copy;
            }

            public void Restore(Dictionary<long, float[]> saved)
            {
                lock (_d)
                {
                    _d.Clear();
                    if (saved == null) return;
                    foreach (var kv in saved)
                        if (kv.Value != null && kv.Value.Length > 0)
                        {
                            var padded = new float[2];
                            Array.Copy(kv.Value, padded, Math.Min(kv.Value.Length, 2));
                            _d[kv.Key] = padded;
                        }
                }
            }
        }

        public static readonly Store Crusher = new Store();

        /// <summary>Flowers a crusher keeps for grinding seeds (like the gypsum for cement) and straw it waits to put out.</summary>
        public const float FlowerCap = 60f;
        /// <summary>Straw one seed makes with one flower (2 items, the two inputs' mass kept).</summary>
        public const float StrawPerPair = 2f;
        public static float Flowers(Thing t) => Crusher.For(t)[0];
        public static float StrawWaiting(Thing t) => Crusher.For(t)[1];

        /// <summary>What the crusher holds of it for a tooltip: nothing at all until a flower has been fed in, so the machine tells nothing of it before.</summary>
        public static string TooltipLine(Thing t)
        {
            if (!Active) return "";
            float flowers = Flowers(t), straw = StrawWaiting(t);
            if (flowers < 0.05f && straw < 0.05f) return "";
            return Murk.Regolith.Patches.Loc.T("RegolithCrusherPoppy", "\nPoppy flowers kept {0:0.#} / {1:0}   Poppy straw waiting {2:0.#}", flowers, FlowerCap, straw);
        }

        /// <summary>The chain's own items (the generated wet, cake and crude items among them): none has a Stationpedia page.</summary>
        private static readonly HashSet<string> SecretItems = new HashSet<string>
        {
            StrawName, CakeName, "ItemRegolithWetStrangeCake", "ItemRegolithStrangeCakeFilterCake", "ItemRegolithCrudeStrangeCake",
            "ItemRegolithWetStrangeCakeAmmonia", "ItemRegolithCrudeStrangeCakeAmmonia",
        };

        public static bool IsSecretItem(string name) => name != null && SecretItems.Contains(name);

        public static void InstallPediaHide(Harmony harmony)
        {
            var register = AccessTools.Method(typeof(Stationpedia), "Register", new[] { typeof(StationpediaPage), typeof(bool) });
            if (register == null) { Plugin.Log.LogWarning("[Regolith] Secret items not hidden from the Stationpedia: Stationpedia.Register not found."); return; }
            harmony.Patch(register, prefix: new HarmonyMethod(typeof(PoppyChain).GetMethod(nameof(KeepOut), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
        }

        private static bool KeepOut(StationpediaPage page) => page == null || !SecretItems.Contains(page.Key);

        public static bool IsFlower(Thing t) => t != null && t.PrefabHash == Animator.StringToHash(FlowerName);
        public static bool IsSeed(Thing t) => t != null && t.PrefabHash == Animator.StringToHash(SeedName);
    }
}
