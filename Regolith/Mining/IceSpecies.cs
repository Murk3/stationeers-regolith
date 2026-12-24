using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// The ices a world's soil and stone can hold (DESIGN-NOTES-ICE-IN-GROUND.md). A profile lists each as a share of the layer's mass, like a mineral;
    /// the Rock Crusher and the Trommel take that share out first as ice items (50 mol each, the game's size for one ice unit) and process the rest as before.
    /// Moles per Stone or soil item = share x 100 g / molar mass.
    /// </summary>
    internal static class IceSpecies
    {
        /// <summary>The mod's item mass: one Stone or soil item stands for this much rock (Yields.StoneItems of them make one Stone unit).</summary>
        public const float GramsPerItem = 100f;

        /// <summary>Moles in one ice item (one unit, not a stack): PureIce.DESIRED_MOLES_PER_ICE in the game and GeneratedSolidRules.IceMolesPerUnit in GasCore.</summary>
        public const float MolesPerIce = 50f;

        internal sealed class Kind
        {
            public string Key;          // the species name in a profile
            public string Label;        // English, for tooltips (translated through Loc)
            public float MolarMass;     // g/mol
            public string VanillaPrefab; // the game's own ice prefab, or null
            public string GasCoreKey;   // GasCore's gas whose generated ice is used, or null
            public int PrefabHash;      // resolved once
        }

        public static readonly Kind[] All =
        {
            new Kind { Key = "waterIce",          Label = "water ice",          MolarMass = 18.015f, VanillaPrefab = "ItemPureIce" },
            new Kind { Key = "carbonDioxideIce",  Label = "carbon dioxide ice", MolarMass = 44.009f, VanillaPrefab = "ItemPureIceCarbonDioxide" },
            new Kind { Key = "methaneIce",        Label = "methane ice",        MolarMass = 16.043f, VanillaPrefab = "ItemPureIceVolatiles" },
            new Kind { Key = "sulphurDioxideIce", Label = "sulphur dioxide ice", MolarMass = 64.066f, GasCoreKey = "regolith:sulphur_dioxide" },
            new Kind { Key = "nitrogenIce",       Label = "nitrogen ice",       MolarMass = 28.014f, VanillaPrefab = "ItemPureIceNitrogen" }, // for very cold worlds; no shipped profile uses it yet
            new Kind { Key = "oxygenIce",           Label = "oxygen ice",            MolarMass = 31.999f, VanillaPrefab = "ItemPureIceOxygen" },
            new Kind { Key = "hydrogenPeroxideIce", Label = "hydrogen peroxide ice", MolarMass = 34.015f, GasCoreKey = "regolith:hydrogen_peroxide" },
            new Kind { Key = "sulphuricAcidIce",    Label = "sulphuric acid ice",    MolarMass = 98.079f, GasCoreKey = "regolith:sulphuric_acid" },
        };

        /// <summary>Moles waiting to leave, by machine (ReferenceId), one number per kind in <see cref="All"/>.</summary>
        internal sealed class Store
        {
            private readonly Dictionary<long, float[]> _d = new Dictionary<long, float[]>();

            public float[] For(Thing t)
            {
                lock (_d)   // the logic tick reads through here while the main thread adds machines
                {
                    if (!_d.TryGetValue(t.ReferenceId, out var a)) _d[t.ReferenceId] = a = new float[All.Length];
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
                            var padded = new float[All.Length];
                            System.Array.Copy(kv.Value, padded, System.Math.Min(kv.Value.Length, padded.Length));
                            _d[kv.Key] = padded;
                        }
                }
            }
        }

        public static readonly Store Crusher = new Store();
        public static readonly Store Trommel = new Store();

        public static bool IsIce(string species)
        {
            foreach (var k in All) if (k.Key == species) return true;
            return false;
        }

        /// <summary>The share of a layer (0..1) that is ice of any of these kinds.</summary>
        public static float Fraction(Dictionary<string, float> shares)
        {
            if (shares == null) return 0f;
            float sum = 0f;
            foreach (var k in All) if (shares.TryGetValue(k.Key, out var s) && s > 0f) sum += s;
            return Mathf.Clamp01(sum);
        }

        /// <summary>Adds the ice of <paramref name="items"/> Stone or soil items of a layer, scaled by <paramref name="weight"/> (the region's part of the stack), to the moles waiting.</summary>
        public static void Add(float[] moles, Dictionary<string, float> shares, float weight, float items)
        {
            if (shares == null) return;
            for (int i = 0; i < All.Length; i++)
                if (shares.TryGetValue(All[i].Key, out var s) && s > 0f)
                    moles[i] += weight * items * GramsPerItem * s / All[i].MolarMass;
        }

        /// <summary>Whole ice items waiting (for the machine's backlog).</summary>
        public static float ItemsWaiting(float[] moles)
        {
            float sum = 0f;
            foreach (var m in moles) sum += m / MolesPerIce;
            return sum;
        }

        /// <summary>The ice waiting as moles by kind, for a tooltip; empty when there is none.</summary>
        public static string Describe(float[] moles)
        {
            var parts = new List<string>();
            for (int i = 0; i < All.Length; i++)
                if (moles[i] >= 0.05f) parts.Add(Murk.Regolith.Patches.Loc.T("RegolithIce_" + All[i].Key, All[i].Label) + " " + moles[i].ToString("0.#") + " mol");
            return string.Join(", ", parts);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GasCorePrefab(string key)
        {
            var registry = GasCore.Runtime.GasCoreApi.Registry;
            if (registry == null || !registry.TryGetByKey(key, out var entry)) return 0;
            return GasCore.Runtime.GasCoreApi.TryGetGeneratedPrefab(entry.Id, GasCore.Runtime.GeneratedGasItemKind.Ice, out int hash) ? hash : 0;
        }

        private static int _sulphurIceHash;
        /// <summary>The prefab hash of GasCore's generated ice of elemental sulphur, or 0 while the registry is not ready. Used to tell sulphur ice from the other
        /// sulphur-named ices (sulphur dioxide, hydrogen sulphide, sulphuric acid).</summary>
        public static int SulphurIceHash()
        {
            if (_sulphurIceHash != 0) return _sulphurIceHash;
            try { _sulphurIceHash = GasCorePrefab("regolith:sulphur_vapour"); } catch (System.Exception) { }
            return _sulphurIceHash;
        }

        /// <summary>Is this item the ice of elemental sulphur? By prefab when GasCore can say; otherwise by name, leaving out the sulphur compounds.</summary>
        public static bool IsSulphurIce(Thing t)
        {
            if (t == null) return false;
            int hash = SulphurIceHash();
            if (hash != 0) return t.PrefabHash == hash;
            string n = t.DisplayName;
            if (n == null || n.IndexOf("sulphur", System.StringComparison.OrdinalIgnoreCase) < 0) return false;
            foreach (var other in new[] { "dioxide", "sulphide", "sulphuric", "acid", "hydrogen" })
                if (n.IndexOf(other, System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        private static bool _warned;

        private static DynamicThing PrefabOf(Kind k)
        {
            if (k.PrefabHash == 0)
            {
                try { k.PrefabHash = k.VanillaPrefab != null ? Animator.StringToHash(k.VanillaPrefab) : (k.GasCoreKey != null ? GasCorePrefab(k.GasCoreKey) : 0); }
                catch (System.Exception e) { if (!_warned) { _warned = true; Plugin.Log.LogWarning("[Regolith] Ice lookup failed: " + e.Message); } }
            }
            return k.PrefabHash == 0 ? null : Prefab.Find<DynamicThing>(k.PrefabHash);
        }

        /// <summary>Puts one stack of the ice with the most moles waiting (at least one whole item) into the slot. False if there is none, the slot is taken or the item is not loaded.</summary>
        public static bool Emit(Thing machine, float[] moles, Transform at, Slot slot)
        {
            if (slot == null || slot.Occupant != null) return false;
            int best = -1;
            float most = 0f;
            for (int i = 0; i < All.Length; i++)
                if (moles[i] + 1e-3f >= MolesPerIce && moles[i] > most) { most = moles[i]; best = i; }
            if (best < 0) return false;

            var prefab = PrefabOf(All[best]);
            if (prefab == null)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning($"[Regolith] No ice item found for {All[best].Key}; the ice stays in the machine."); }
                return false;
            }
            int whole = Mathf.FloorToInt((moles[best] + 1e-3f) / MolesPerIce);
            int max = prefab is Stackable stackPrefab ? (int)stackPrefab.MaxQuantity : 1;
            int qty = Mathf.Max(1, Mathf.Min(whole, max));
            var made = Thing.Create<DynamicThing>(prefab, at);
            made.ParentSlot = null;
            if (made is Stackable stack) stack.SetQuantity(qty);
            OnServer.MoveToSlot(made, slot);
            moles[best] -= qty * MolesPerIce;
            Plugin.Debug($"{machine.ReferenceId}: ice output {qty} {All[best].Key} ({moles[best]:0.#} mol left).");
            return true;
        }
    }
}
