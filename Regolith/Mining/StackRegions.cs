using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Profiles;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Which region a stack of Stone (or a Soil Bag) came from, so the Rock Crusher and the Trommel can use that region's composition
    /// (DESIGN-NOTES-REGION-CHEMISTRY.md). A stack keeps amounts per region tag, as a Soil Can does: stacks blend by quantity when they merge, and
    /// a split-off stack takes its share. A stack with no record counts as the world's default.
    /// </summary>
    internal static class StackRegions
    {
        private static readonly Dictionary<long, Dictionary<string, float>> Contents = new Dictionary<long, Dictionary<string, float>>();

        public static bool Tracks(Thing t) => t != null && (t.PrefabHash == ContentRegistry.StoneHash || t.PrefabHash == ContentRegistry.SoilBagHash);

        private static string DefaultTag() => ProfileStore.Current.World + ":" + ProfileStore.DefaultRegion;

        /// <summary>Record the whole stack as coming from this tag.</summary>
        public static void Set(Stackable stack, string tag)
        {
            if (stack == null || !Tracks(stack) || string.IsNullOrEmpty(tag)) return;
            Contents[stack.ReferenceId] = new Dictionary<string, float> { { tag, 1f } };
        }

        /// <summary>Record the stack as a blend of regions (shares by amount; a silo hands out bags this way). Does nothing for an empty blend.</summary>
        public static void SetBlend(Stackable stack, Dictionary<string, float> shares)
        {
            if (stack == null || !Tracks(stack) || shares == null || shares.Count == 0 || stack.ReferenceId == 0L) return;
            Contents[stack.ReferenceId] = new Dictionary<string, float>(shares);
        }

        /// <summary>What a stack with no record counts as: all of it from the world's default region.</summary>
        public static Dictionary<string, float> DefaultFractions() => new Dictionary<string, float> { { DefaultTag(), 1f } };

        /// <summary>Share of the stack from each region tag, summing to 1 (the world's default when nothing is recorded).</summary>
        public static Dictionary<string, float> Fractions(Thing stack)
        {
            if (stack != null && WorldStones.TryTag(stack.PrefabHash, out var home)) return new Dictionary<string, float> { { home, 1f } };
            if (stack != null && Contents.TryGetValue(stack.ReferenceId, out var held))
            {
                float sum = held.Values.Sum();
                if (sum > 1e-6f) return held.ToDictionary(kv => kv.Key, kv => kv.Value / sum);
            }
            return new Dictionary<string, float> { { DefaultTag(), 1f } };
        }

        /// <summary>The tag of the largest share, for the tooltip.</summary>
        public static string Main(Thing stack) => Fractions(stack).OrderByDescending(kv => kv.Value).First().Key;

        private static void Add(long id, Dictionary<string, float> fractions, float amount)
        {
            if (!Contents.TryGetValue(id, out var held)) Contents[id] = held = new Dictionary<string, float>();
            foreach (var kv in fractions) held[kv.Key] = (held.TryGetValue(kv.Key, out var cur) ? cur : 0f) + kv.Value * amount;
        }

        public static Dictionary<long, Dictionary<string, float>> Snapshot()
        {
            var live = new Dictionary<long, Dictionary<string, float>>();
            foreach (var kv in Contents)
                if (Thing.Find(kv.Key) is Stackable) live[kv.Key] = new Dictionary<string, float>(kv.Value);
            return live;
        }

        public static void Restore(Dictionary<long, Dictionary<string, float>> contents)
        {
            Contents.Clear();
            if (contents == null) return;
            foreach (var kv in contents) Contents[kv.Key] = new Dictionary<string, float>(kv.Value);
        }

        /// <summary>The two stacks that merge: what moves from the old one into this one.</summary>
        internal struct MergeState { public float Moved; public int ThisBefore; }

        [HarmonyPatch(typeof(Stackable), nameof(Stackable.Merge))]
        internal static class MergePatch
        {
            private static void Prefix(Stackable __instance, IMergeable mergeable, out MergeState __state)
            {
                __state = default;
                if (!Tracks(__instance) || !(mergeable is Stackable other) || !Tracks(other)) return;
                __state.ThisBefore = __instance.Quantity;
                __state.Moved = System.Math.Min(other.Quantity + __instance.Quantity, __instance.MaxQuantity) - __instance.Quantity;
            }

            private static void Postfix(Stackable __instance, IMergeable mergeable, MergeState __state)
            {
                if (__state.Moved <= 0f || !(mergeable is Stackable other)) return;
                try
                {
                    var mine = Fractions(__instance);
                    var theirs = Fractions(other);
                    Contents.Remove(__instance.ReferenceId);
                    Add(__instance.ReferenceId, mine, __state.ThisBefore);
                    Add(__instance.ReferenceId, theirs, __state.Moved);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Stack region merge failed: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(Stackable), "OnSplitStack")]
        internal static class SplitPatch
        {
            private static void Postfix(Stackable __instance, Stackable newStack)
            {
                if (!Tracks(__instance) || newStack == null || !Contents.ContainsKey(__instance.ReferenceId)) return;
                try { Contents[newStack.ReferenceId] = new Dictionary<string, float>(Fractions(__instance)); }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Stack region split failed: " + e.Message); }
            }
        }
    }
    /// <summary>The tooltip of a Stone stack or a Soil Bag: which region it came from, and, for Stone, how much native sulphur the Rock Crusher would get from it.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class StackRegionTooltipPatch
    {
        private static string ShortName(string tag)
        {
            if (WorldStones.TryWorldOfTag(tag, out _)) return Murk.Regolith.Patches.Loc.T("RegolithStackRegionBought", "ordinary rock of its home world");
            int colon = tag.IndexOf(':');
            string region = colon >= 0 ? tag.Substring(colon + 1) : tag;
            if (region == ProfileStore.DefaultRegion) return Murk.Regolith.Patches.Loc.T("RegolithStackRegionOrdinary", "ordinary rock of this world");
            int at = region.LastIndexOf("Region", System.StringComparison.Ordinal);
            return at >= 0 ? Murk.Regolith.Patches.Loc.T("RegolithStackRegionName", "{0} region", region.Substring(at + "Region".Length)) : region;
        }

        /// <summary>The "From: …" line for a blend of regions (also used by the Silo).</summary>
        internal static string FromText(Dictionary<string, float> fractions) =>
            Murk.Regolith.Patches.Loc.T("RegolithStackRegionFrom", "From: {0}", string.Join(", ", fractions.OrderByDescending(kv => kv.Value).Select(kv => Murk.Regolith.Patches.Loc.T("RegolithStackRegionShare", "{0} {1:0}%", ShortName(kv.Key), kv.Value * 100f))));

        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            bool bought = WorldStones.Is(__instance.PrefabHash); // its origin is the item itself, so there is no record to keep
            if (!bought && !StackRegions.Tracks(__instance)) return;
            if (!bought && Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return; // the region record is the host's
            try
            {
                var fractions = StackRegions.Fractions(__instance);
                string text = FromText(fractions);
                if (WorldStones.IsStone(__instance.PrefabHash))
                {
                    float share = 0f;
                    foreach (var region in fractions) share += region.Value * Minerals.ShareOfSpecies(Murk.Regolith.Patches.RockCrusher.NativeSulphur, ProfileStore.LayerForTag(region.Key));
                    if (share > 0.0005f)
                    {
                        float mol = Yields.StoneItems * Yields.CoarseMinerals * share * Murk.Regolith.Patches.RockCrusher.MolSulphurPerItem;
                        text += Murk.Regolith.Patches.Loc.T("RegolithStackRegionNativeSulphur", "\nNative sulphur: {0:0}% of its minerals, about {1:0.##} mol per Stone crushed", share * 100f, mol);
                    }
                }
                // The ice the Rock Crusher or the Trommel will hand out of one Stone (or one Soil Bag unit), by kind, in moles (50 mol is one ice item).
                bool stone = WorldStones.IsStone(__instance.PrefabHash);
                var ice = new float[IceSpecies.All.Length];
                foreach (var region in fractions)
                {
                    var layer = ProfileStore.LayerForTag(region.Key);
                    IceSpecies.Add(ice, stone ? layer?.Rock : layer?.Soil, region.Value, stone ? Yields.StoneItems : 1f);
                }
                string iceText = IceSpecies.Describe(ice);
                if (iceText.Length > 0)
                    text += stone
                        ? Murk.Regolith.Patches.Loc.T("RegolithStackIceStone", "\nIce per Stone crushed: {0}", iceText)
                        : Murk.Regolith.Patches.Loc.T("RegolithStackIceSoil", "\nIce per bag screened: {0}", iceText);
                Murk.Regolith.Patches.RegolithText.Append(ref __result, text);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Stack tooltip failed: " + e.Message); }
        }
    }
}
