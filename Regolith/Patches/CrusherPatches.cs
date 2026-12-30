using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Rock Crusher, placeholder body: a copy of the vanilla Recycler. The Recycler already does chute in, chute out,
    /// power and logic; these patches replace what it does with the item (turns Stone into gravel, sand and tailings
    /// with running totals, so the same input always gives the same output) and only for our prefab.
    /// </summary>
    internal static class RockCrusher
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.RockCrusherName);

        // Per machine (by ReferenceId): leftover fractions of gravel, sand, tailings and limestone.
        private static readonly Dictionary<long, float[]> Totals = new Dictionary<long, float[]>();

        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        /// <summary>Items waiting to leave the machine; it stops taking input above this so a blocked output backs the chute up.</summary>
        public const float BufferLimit = 100f;

        public static float Backlog(Thing t) { var a = For(t); float sum = 0f; for (int i = 0; i < Outputs.Length; i++) sum += a[i]; return sum + IceSpecies.ItemsWaiting(IceSpecies.Crusher.For(t)) + (PoppyChain.Active ? PoppyChain.StrawWaiting(t) : 0f); }

        /// <summary>Gypsum the machine holds for cement: 1 gypsum is ground in with every 19 clinker (5% of the cement).</summary>
        public const float ClinkerPerGypsum = 19f;
        public const float GypsumCap = 60f;
        public static float Gypsum(Thing t) => For(t)[Outputs.Length];
        /// <summary>How much of the additive was fed as anhydrite, so that emptying hands back what went in.</summary>
        public static int AnhydriteSlot => Outputs.Length + 2;

        /// <summary>Sends one stack of the whole additive items held; false when there are none.</summary>
        public static bool DrainAdditive(Thing machine, System.Func<Thing, DynamicThing, float, int> send)
        {
            var t = For(machine);
            float anhydrite = Mathf.Min(t[AnhydriteSlot], t[Outputs.Length]), gypsum = t[Outputs.Length] - anhydrite;
            bool dry = anhydrite + 1e-3f >= 1f;
            float have = dry ? anhydrite : gypsum;
            if (have + 1e-3f < 1f) return false;
            var prefab = Prefab.Find<DynamicThing>(Animator.StringToHash(dry ? ContentRegistry.AnhydriteName : ContentRegistry.GypsumName));
            if (prefab == null) return false;
            int sent = send(machine, prefab, Mathf.Floor(have + 1e-3f));
            t[Outputs.Length] = Mathf.Max(0f, t[Outputs.Length] - sent);
            if (dry) t[AnhydriteSlot] = Mathf.Max(0f, t[AnhydriteSlot] - sent);
            return true;
        }

        public static float[] For(Thing t)
        {
            lock (Totals)   // the logic tick reads through here while the main thread adds machines
            {
                if (!Totals.TryGetValue(t.ReferenceId, out var a)) Totals[t.ReferenceId] = a = new float[Outputs.Length + 3]; // the slot after the outputs is the gypsum credit, the last the sulphur recovered from kits (moles); neither is an output item
                return a;
            }
        }

        public static Dictionary<long, float[]> Snapshot()
        {
            var copy = new Dictionary<long, float[]>();
            lock (Totals) foreach (var kv in Totals) copy[kv.Key] = (float[])kv.Value.Clone();
            return copy;
        }

        public static void Restore(Dictionary<long, float[]> saved)
        {
            lock (Totals)
            {
                Totals.Clear();
                if (saved == null) return;
                foreach (var kv in saved)
                    if (kv.Value != null && kv.Value.Length > 0)
                    {
                        var padded = new float[Outputs.Length + 3]; // older saves had fewer slots
                        const int BeforeSpodumene = 66;             // the outputs before spodumene was added; saves of then have no anhydrite slot
                        const int BeforeSphalerite = 65;            // the outputs before sphalerite was added
                        const int BeforeVanadium = 64;              // the outputs before vanadiferous magnetite was added
                        const int BeforeEuropaSalts = 61;           // the outputs before sodium sulphate, Glauber's salt and bischofite were added
                        const int BeforeDirtyOre = 60;              // the outputs before Dirty Ore (iron-nickel metal) was added
                        const int BeforeSilica = 59;                // the outputs before silicon ore (ground silica) was added
                        const int BeforeIceItems = 57;              // the outputs before methane clathrate and ammonia hydrate were added; the gypsum credit and the sulphur slot sat right after them
                        const int BeforeNative = 49;                // the outputs before native sulphur became an item of its own (it used to go to the sulphur slot, which waits for 50 mol)
                        const int BeforeMore = 39;                  // the outputs before pyrrhotite and the other later minerals were added
                        const int BeforeCompounds = 24;             // the outputs before the compound minerals were added; the gypsum credit and the sulphur slot sat right after them
                        const int BeforeAlunite = 22;               // the outputs before alunite and coal were added; the gypsum credit and the sulphur slot sat right after them
                        const int BeforeFluorite = 21;              // the outputs before fluorite was added; the gypsum credit sat right after them
                        if (kv.Value.Length == BeforeSpodumene + 2) { System.Array.Copy(kv.Value, padded, BeforeSpodumene); padded[Outputs.Length] = kv.Value[BeforeSpodumene]; padded[Outputs.Length + 1] = kv.Value[BeforeSpodumene + 1]; }
                        else if (kv.Value.Length == BeforeSphalerite + 2) { System.Array.Copy(kv.Value, padded, BeforeSphalerite); padded[Outputs.Length] = kv.Value[BeforeSphalerite]; padded[Outputs.Length + 1] = kv.Value[BeforeSphalerite + 1]; }
                        else if (kv.Value.Length == BeforeVanadium + 2) { System.Array.Copy(kv.Value, padded, BeforeVanadium); padded[Outputs.Length] = kv.Value[BeforeVanadium]; padded[Outputs.Length + 1] = kv.Value[BeforeVanadium + 1]; }
                        else if (kv.Value.Length == BeforeEuropaSalts + 2) { System.Array.Copy(kv.Value, padded, BeforeEuropaSalts); padded[Outputs.Length] = kv.Value[BeforeEuropaSalts]; padded[Outputs.Length + 1] = kv.Value[BeforeEuropaSalts + 1]; }
                        else if (kv.Value.Length == BeforeDirtyOre + 2) { System.Array.Copy(kv.Value, padded, BeforeDirtyOre); padded[Outputs.Length] = kv.Value[BeforeDirtyOre]; padded[Outputs.Length + 1] = kv.Value[BeforeDirtyOre + 1]; }
                        else if (kv.Value.Length == BeforeSilica + 2) { System.Array.Copy(kv.Value, padded, BeforeSilica); padded[Outputs.Length] = kv.Value[BeforeSilica]; padded[Outputs.Length + 1] = kv.Value[BeforeSilica + 1]; }
                        else if (kv.Value.Length == BeforeIceItems + 2) { System.Array.Copy(kv.Value, padded, BeforeIceItems); padded[Outputs.Length] = kv.Value[BeforeIceItems]; padded[Outputs.Length + 1] = kv.Value[BeforeIceItems + 1]; }
                        else if (kv.Value.Length == BeforeNative + 2)
                        {
                            System.Array.Copy(kv.Value, padded, BeforeNative);
                            // The sulphur slot held native sulphur and recovered kit sulphur together; all of it becomes native sulphur items, 100 g (3.119 mol) each, so nothing is locked below the old 50 mol.
                            padded[BeforeNative] = kv.Value[BeforeNative + 1] / MolSulphurPerItem;
                            padded[Outputs.Length] = kv.Value[BeforeNative];
                        }
                        else if (kv.Value.Length == BeforeMore + 2) { System.Array.Copy(kv.Value, padded, BeforeMore); padded[Outputs.Length] = kv.Value[BeforeMore]; padded[Outputs.Length + 1] = kv.Value[BeforeMore + 1]; }
                        else if (kv.Value.Length == BeforeCompounds + 2) { System.Array.Copy(kv.Value, padded, BeforeCompounds); padded[Outputs.Length] = kv.Value[BeforeCompounds]; padded[Outputs.Length + 1] = kv.Value[BeforeCompounds + 1]; }
                        else if (kv.Value.Length == BeforeFluorite + 1) { System.Array.Copy(kv.Value, padded, BeforeFluorite); padded[Outputs.Length] = kv.Value[BeforeFluorite]; }
                        else if (kv.Value.Length == BeforeAlunite + 2) { System.Array.Copy(kv.Value, padded, BeforeAlunite); padded[Outputs.Length] = kv.Value[BeforeAlunite]; padded[Outputs.Length + 1] = kv.Value[BeforeAlunite + 1]; } // alunite and coal were added after the fluorite
                        else System.Array.Copy(kv.Value, padded, System.Math.Min(kv.Value.Length, padded.Length));
                        Totals[kv.Key] = padded;
                    }
            }
        }

        /// <summary>Sulphur recovered from marscrete kits, in moles (the last slot); it leaves as ice items once a whole item (PrecastTuning.SulphurIceMoles) has built up.</summary>
        public static int SulphurSlot => Outputs.Length + 1;
        /// <summary>The rock species for elemental sulphur, and the moles in one 100 g item of it (100 g / 32.06 g per mole).</summary>
        public const string NativeSulphur = "nativeSulphur";
        public const float MolSulphurPerItem = 3.119f;

        public struct KitBack { public float Sand, Gravel, Sulphur; }
        private static Dictionary<string, KitBack> _kitBack;

        /// <summary>What a cast kit returns when crushed: the aggregate of its recipe in full, and a marscrete kit's sulphur in full. Cement and plaster are chemically bound and
        /// are lost. Read from the Precast Plant's recipes: the first variant that makes the kit.</summary>
        public static bool TryKitBack(string kit, out KitBack back)
        {
            if (_kitBack == null)
            {
                _kitBack = new Dictionary<string, KitBack>();
                foreach (var r in PrecastRecipes.All)
                    foreach (var v in r.Variants)
                    {
                        if (string.IsNullOrEmpty(v.Kit) || _kitBack.ContainsKey(v.Kit)) continue;
                        var b = new KitBack();
                        foreach (var ing in v.Ingredients)
                        {
                            if (ing.Key == ContentRegistry.SandName) b.Sand += ing.Value;
                            else if (ing.Key == ContentRegistry.GravelName) b.Gravel += ing.Value;
                            else if (ing.Key == PrecastRecipes.Sulphur) b.Sulphur += ing.Value;
                        }
                        _kitBack[v.Kit] = b;
                    }
            }
            back = default;
            return kit != null && _kitBack.TryGetValue(kit, out back);
        }

        private static DynamicThing _sulphurIce; private static bool _sulphurIceSearched;
        /// <summary>The solid sulphur item (GasCore's generated ice of sulphur), found by name the way the Precast Plant recognises it.</summary>
        public static DynamicThing SulphurIcePrefab()
        {
            if (_sulphurIceSearched) return _sulphurIce;
            try
            {
                foreach (var t in Prefab.AllPrefabs)
                {
                    if (t == null || !IceSpecies.IsSulphurIce(t)) continue;
                    for (var ty = t.GetType(); ty != null; ty = ty.BaseType) if (ty.Name == "PureIce") { _sulphurIce = t as DynamicThing; break; }
                    if (_sulphurIce != null) break;
                }
                _sulphurIceSearched = true;
                Plugin.Log.LogInfo($"[Regolith] Crusher sulphur return: {(_sulphurIce != null ? "ice item " + _sulphurIce.PrefabName : "NO sulphur ice item found; kits return aggregate only")}.");
            }
            catch (System.Exception e) { _sulphurIceSearched = true; Plugin.Log.LogWarning("[Regolith] Crusher sulphur lookup failed: " + e.Message); }
            return _sulphurIce;
        }

        public static readonly string[] Outputs =
        {
            ContentRegistry.GravelName, ContentRegistry.SandName, ContentRegistry.TailingsName, ContentRegistry.LimestoneName, ContentRegistry.PozzolanName,
            ContentRegistry.GypsumName, ContentRegistry.AnhydriteName, ContentRegistry.EpsomiteName, ContentRegistry.HaliteName, ContentRegistry.PyriteName, ContentRegistry.TroiliteName,
            ContentRegistry.PortlandCementName, ContentRegistry.ClayName,
            ContentRegistry.AnorthiteName, ContentRegistry.IlmeniteName, "ItemCopperOre", "ItemLeadOre", "ItemNickelOre", "ItemSilverOre", "ItemGoldOre", "ItemCobaltOre", ContentRegistry.FluoriteName,
            ContentRegistry.AluniteName, "ItemCoalOre",
            ContentRegistry.ChalcopyriteName, ContentRegistry.BorniteName, ContentRegistry.MalachiteName, ContentRegistry.GalenaName, ContentRegistry.PentlanditeName, ContentRegistry.NiterName, ContentRegistry.AmmoniumSulphateName, ContentRegistry.AmmoniumChlorideName, ContentRegistry.ApatiteName, ContentRegistry.KieseriteName, ContentRegistry.JarositeName, ContentRegistry.MagnetiteName, ContentRegistry.OlivineName, ContentRegistry.AugiteName, ContentRegistry.LithiumCarbonateName, ContentRegistry.OrthopyroxeneName, ContentRegistry.SerpentineName, ContentRegistry.MagnesiteName, ContentRegistry.DolomiteName, ContentRegistry.SylviteName, ContentRegistry.LautariteName, ContentRegistry.SodiumBromideName, ContentRegistry.PyrrhotiteName, ContentRegistry.GreigiteName, ContentRegistry.MarcasiteName, ContentRegistry.SideriteName, ContentRegistry.AlbiteName, ContentRegistry.OrthoclaseName, ContentRegistry.BoraxName, ContentRegistry.NiningeriteName, ContentRegistry.BassaniteName, ContentRegistry.CalciumSulphideName, ContentRegistry.NativeSulphurName, ContentRegistry.MethaneClathrateName, ContentRegistry.AmmoniaHydrateName, "ItemSiliconOre", Mining.Minerals.DirtyOre, ContentRegistry.SodiumSulphateName, ContentRegistry.GlaubersSaltName, ContentRegistry.BischofiteName, ContentRegistry.VanadiferousMagnetiteName, ContentRegistry.SphaleriteName, ContentRegistry.SpodumeneName,
        };
    }

    [HarmonyPatch(typeof(Recycler), "Recycle")]
    internal static class CrusherRecyclePatch
    {
        private static readonly AccessTools.FieldRef<Recycler, DynamicThing> Occupant =
            AccessTools.FieldRefAccess<Recycler, DynamicThing>("_occupant");
        private static readonly AccessTools.FieldRef<Recycler, object> OccupantLock =
            AccessTools.FieldRefAccess<Recycler, object>("_occupantLock");

        private static bool Prefix(Recycler __instance, ref bool __result)
        {
            if (!RockCrusher.Is(__instance)) return true;
            __result = false;

            var occupant = Occupant(__instance);
            if (occupant == null) return false;
            FullStacks.Fed(__instance);

            // The game's recycler works one item at a time: Stackable.Recycle takes one off the stack per call, and leaves an empty
            // husk behind that the next call destroys. So every branch below handles ONE unit per call.
            if (occupant is Stackable husk && husk.Quantity < 1)
            {
                lock (OccupantLock(__instance)) occupant.Recycle();
                __result = true;
                return false;
            }

            if (WorldStones.IsStone(occupant.PrefabHash) && occupant is Stackable stack)
            {
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false; // output backed up: wait
                float units = Yields.StoneItems; // one Stone unit stands for this many 100 g items of rock
                var t = RockCrusher.For(__instance);
                var regions = StackRegions.Fractions(stack); // the stack's own region (or blend of regions) decides its minerals
                // Ice first (DESIGN-NOTES-ICE-IN-GROUND.md): the stack's ice share leaves as ice items, and only the rest of the rock is crushed as below.
                var layers = new List<KeyValuePair<float, Profiles.Layer>>();
                var solid = new List<float>();
                float solidSum = 0f;
                var iceMoles = IceSpecies.Crusher.For(__instance);
                foreach (var region in regions)
                {
                    var layer = Profiles.ProfileStore.LayerForTag(region.Key);
                    // the rock's free silica comes off first, as quartz lumps and a little sand (Minerals.Silica)
                    float silica = 0f;
                    layer?.Rock?.TryGetValue(Minerals.Silica, out silica);
                    t[System.Array.IndexOf(RockCrusher.Outputs, "ItemSiliconOre")] += units * region.Value * silica * Minerals.SilicaOreFromRock;
                    t[1] += units * region.Value * silica * (1f - Minerals.SilicaOreFromRock);
                    float rest = 1f - IceSpecies.Fraction(layer?.Rock) - silica;
                    IceSpecies.Add(iceMoles, layer?.Rock, region.Value, units);
                    layers.Add(new KeyValuePair<float, Profiles.Layer>(region.Value, layer));
                    solid.Add(rest);
                    solidSum += region.Value * rest;
                }
                t[0] += units * Yields.CoarseGravel * solidSum;
                t[1] += units * Yields.CoarseSand * solidSum;
                // The mineral fraction of what is left is split by the world's rock composition; minerals with no item yet become tailings.
                float minerals = units * Yields.CoarseMinerals * solidSum;
                float used = 0f;
                foreach (var item in Minerals.Items.Values)
                {
                    int slot = System.Array.IndexOf(RockCrusher.Outputs, item);
                    if (slot < 0) continue;
                    float share = 0f;
                    for (int r = 0; r < layers.Count; r++) share += layers[r].Key * solid[r] * units * Yields.CoarseMinerals * Minerals.ShareOf(item, layers[r].Value);
                    t[slot] += share * Minerals.ItemsPer(item);
                    used += share;
                }
                t[2] += minerals - used;
                Plugin.Debug($"Crusher {__instance.ReferenceId}: crushed {units} Stone; totals gravel {t[0]:0.00} sand {t[1]:0.00} tailings {t[2]:0.00}");
                lock (OccupantLock(__instance)) occupant.Recycle();
                __result = true;
            }
            else if (occupant.PrefabHash == Animator.StringToHash(ContentRegistry.SandName) && occupant is Stackable sand)
            {
                // Fine milling: the item decides the mode, so sand grinds to pozzolan and Stone is crushed.
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false;
                float grains = 1f;
                var t = RockCrusher.For(__instance);
                t[4] += grains * Yields.FinePozzolan;
                t[2] += grains * (1f - Yields.FinePozzolan); // any share that is not pozzolan is waste
                Plugin.Debug($"Crusher {__instance.ReferenceId}: milled {grains} sand; pozzolan total {t[4]:0.00}");
                lock (OccupantLock(__instance)) occupant.Recycle();
                __result = true;
            }
            else if (occupant.PrefabHash == Animator.StringToHash("ItemSiliconOre") && occupant is Stackable quartz)
            {
                // Silicon Ore is quartz (SiO2), as the other vanilla ores are oxides here: grinding it gives sand, mass for mass.
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false;
                RockCrusher.For(__instance)[1] += 1f;
                Plugin.Debug($"Crusher {__instance.ReferenceId}: ground 1 Silicon Ore to sand ({quartz.Quantity} left in the stack).");
                lock (OccupantLock(__instance)) occupant.Recycle();
                __result = true;
            }
            else if ((occupant.PrefabHash == Animator.StringToHash(ContentRegistry.GypsumName) || occupant.PrefabHash == Animator.StringToHash(ContentRegistry.AnhydriteName)) && occupant is Stackable gypsum
                     && RockCrusher.GypsumCap - RockCrusher.Gypsum(__instance) >= 1f)
            {
                // Gypsum fed in is kept as the additive for cement, up to a cap. From a bigger stack the machine takes what fits and
                // the rest leaves unchanged.
                int qty = (int)gypsum.Quantity;
                int take = Mathf.Min(qty, Mathf.FloorToInt(RockCrusher.GypsumCap - RockCrusher.Gypsum(__instance)));
                RockCrusher.For(__instance)[RockCrusher.Outputs.Length] += take;
                if (occupant.PrefabHash == Animator.StringToHash(ContentRegistry.AnhydriteName)) RockCrusher.For(__instance)[RockCrusher.AnhydriteSlot] += take;
                Plugin.Debug($"Crusher {__instance.ReferenceId}: took {take} of {qty} gypsum as cement additive, now {RockCrusher.Gypsum(__instance):0.##}.");
                if (take >= qty)
                {
                    OnServer.Destroy(occupant); // the whole stack is taken in one go (not through Recycle, which is one item per call)
                    __result = true;
                }
                else
                {
                    gypsum.SetQuantity(qty - take);
                    if (__instance.ExportSlot != null && __instance.ExportSlot.Occupant == null)
                    {
                        OnServer.MoveToSlot(occupant, __instance.ExportSlot);
                        __result = true;
                    }
                }
            }
            else if (occupant.PrefabHash == Animator.StringToHash(ContentRegistry.ClinkerName) && occupant is Stackable clinker)
            {
                // Fine milling of clinker with 5% gypsum makes Portland cement (grinding loses no mass). Without enough gypsum the
                // clinker is passed through unground; feed gypsum into the crusher first.
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false;
                var t = RockCrusher.For(__instance);
                float needed = 1f / RockCrusher.ClinkerPerGypsum; // per item ground
                if (t[RockCrusher.Outputs.Length] + 1e-4f >= needed)
                {
                    t[RockCrusher.AnhydriteSlot] -= needed * Mathf.Clamp01(t[RockCrusher.AnhydriteSlot] / t[RockCrusher.Outputs.Length]); // both kinds are used in proportion
                    t[RockCrusher.Outputs.Length] -= needed;
                    t[System.Array.IndexOf(RockCrusher.Outputs, ContentRegistry.PortlandCementName)] += 1f + needed;
                    Plugin.Debug($"Crusher {__instance.ReferenceId}: ground 1 clinker with {needed:0.###} gypsum to cement ({clinker.Quantity} left in the stack).");
                    lock (OccupantLock(__instance)) occupant.Recycle();
                    __result = true;
                }
                else if (__instance.ExportSlot != null && __instance.ExportSlot.Occupant == null)
                {
                    Plugin.Debug($"Crusher {__instance.ReferenceId}: {clinker.Quantity} clinker left needs {needed:0.###} gypsum each, has {t[RockCrusher.Outputs.Length]:0.##}; passing it through.");
                    OnServer.MoveToSlot(occupant, __instance.ExportSlot);
                    __result = true;
                }
            }
            else if (PoppyChain.Active && PoppyChain.IsFlower(occupant) && occupant is Stackable flowers && PoppyChain.FlowerCap - PoppyChain.Flowers(__instance) >= 1f)
            {
                // The poppy chain (Mining/PoppyChain.cs): flowers fed in are kept, like the gypsum for cement, and each seed ground afterwards uses one.
                int qty = (int)flowers.Quantity;
                int take = Mathf.Min(qty, Mathf.FloorToInt(PoppyChain.FlowerCap - PoppyChain.Flowers(__instance)));
                PoppyChain.Crusher.For(__instance)[0] += take;
                if (take >= qty)
                {
                    OnServer.Destroy(occupant);
                    __result = true;
                }
                else
                {
                    flowers.SetQuantity(qty - take);
                    if (__instance.ExportSlot != null && __instance.ExportSlot.Occupant == null)
                    {
                        OnServer.MoveToSlot(occupant, __instance.ExportSlot);
                        __result = true;
                    }
                }
            }
            else if (PoppyChain.Active && PoppyChain.IsSeed(occupant) && occupant is Stackable && PoppyChain.Flowers(__instance) >= 1f)
            {
                // One seed with one flower makes two items of poppy straw (the two inputs' mass kept). With no flower held the seeds pass through below.
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false;
                var poppy = PoppyChain.Crusher.For(__instance);
                poppy[0] -= 1f;
                poppy[1] += PoppyChain.StrawPerPair;
                lock (OccupantLock(__instance)) occupant.Recycle();
                __result = true;
            }
            else if (RockCrusher.TryKitBack(occupant.PrefabName, out var kitBack))
            {
                // A cast kit (slab, window, block, ramp, plaster cladding): ground back to what it was made of. One kit per call, off the stack as the other branches do.
                if (RockCrusher.Backlog(__instance) >= RockCrusher.BufferLimit) return false;
                var t = RockCrusher.For(__instance);
                t[System.Array.IndexOf(RockCrusher.Outputs, ContentRegistry.SandName)] += kitBack.Sand;
                t[System.Array.IndexOf(RockCrusher.Outputs, ContentRegistry.GravelName)] += kitBack.Gravel;
                t[RockCrusher.SulphurSlot] += kitBack.Sulphur;
                Plugin.Debug($"Crusher {__instance.ReferenceId}: ground {occupant.PrefabName} to sand {kitBack.Sand:0.##}, gravel {kitBack.Gravel:0.##}, sulphur {kitBack.Sulphur:0.##} mol.");
                if (occupant is Stackable) lock (OccupantLock(__instance)) occupant.Recycle();
                else OnServer.Destroy(occupant);
                __result = true;
            }
            else if (__instance.ExportSlot != null && __instance.ExportSlot.Occupant == null)
            {
                // Not Stone: pass it straight through rather than jamming the machine.
                Plugin.Debug($"Crusher {__instance.ReferenceId}: passing {occupant.PrefabName} through unchanged.");
                OnServer.MoveToSlot(occupant, __instance.ExportSlot);
                __result = true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Recycler), "OnServerExportTick")]
    internal static class CrusherExportPatch
    {
        private static bool Prefix(Recycler __instance)
        {
            if (!RockCrusher.Is(__instance)) return true;
            if (!GameManager.RunSimulation || !FullStacks.MayPutOut(__instance, __instance.OnOff, __instance.Powered)) return false;

            if (__instance.IsNextExportReady)
            {
                EmitOne(__instance);
                if (!__instance.OnOff && __instance.ExportSlot != null && __instance.ExportSlot.Occupant == null) FullStacks.Finished(__instance);
            }
            if (__instance.CanBeginExport) OnServer.Interact(__instance.InteractExport, 1);
            return false;
        }

        /// <summary>Poppy straw, out as a stack of whole items once it has built up.</summary>
        private static bool EmitStraw(Recycler machine)
        {
            var poppy = PoppyChain.Crusher.For(machine);
            if (poppy[1] < 1f - 1e-4f || FullStacks.Holds(machine, PoppyChain.StrawName, poppy[1], RockCrusher.Backlog(machine), RockCrusher.BufferLimit)) return false;
            var prefab = Prefab.Find<Ore>(Animator.StringToHash(PoppyChain.StrawName));
            if (prefab == null) { Plugin.Log.LogError($"[Regolith] Crusher cannot find prefab {PoppyChain.StrawName}."); return false; }
            int qty = Mathf.Min(Mathf.FloorToInt(poppy[1] + 1e-4f), (int)prefab.MaxQuantity);
            var ore = Thing.Create<Ore>(prefab, machine.ExportConnection.Transform);
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            OnServer.MoveToSlot(ore, machine.ExportSlot);
            poppy[1] -= qty;
            Plugin.Debug($"Crusher {machine.ReferenceId}: output {qty} poppy straw.");
            return true;
        }

        /// <summary>One stack per export cycle: the biggest output that has reached a whole item and is not being held for a full stack.</summary>
        private static void EmitOne(Recycler machine)
        {
            var totals = RockCrusher.For(machine);
            int i = -1;
            float best = 0f;
            for (int k = 0; k < RockCrusher.Outputs.Length; k++)
                if (totals[k] >= 1f - 1e-4f && totals[k] > best && !FullStacks.Holds(machine, RockCrusher.Outputs[k], totals[k], RockCrusher.Backlog(machine), RockCrusher.BufferLimit)) { best = totals[k]; i = k; } // biggest backlog first, so minor outputs are not starved
            if (i >= 0)
            {
                int whole = Mathf.FloorToInt(totals[i] + 1e-4f);

                var prefab = Prefab.Find<Ore>(Animator.StringToHash(RockCrusher.Outputs[i]));
                if (prefab == null)
                {
                    Plugin.Log.LogError($"[Regolith] Crusher cannot find prefab {RockCrusher.Outputs[i]}.");
                    return;
                }
                int qty = Mathf.Min(whole, (int)prefab.MaxQuantity);
                var ore = Thing.Create<Ore>(prefab, machine.ExportConnection.Transform);
                ore.ParentSlot = null;
                ore.SetQuantity(qty);
                Mining.Minerals.Fill(ore);
                OnServer.MoveToSlot(ore, machine.ExportSlot);
                totals[i] -= qty;
                Plugin.Debug($"Crusher {machine.ReferenceId}: output {qty} {RockCrusher.Outputs[i]}.");
                return;
            }
            // Ice taken out of icy stone leaves as ice items, 50 mol each, once a whole item has built up.
            if (IceSpecies.Emit(machine, IceSpecies.Crusher.For(machine), machine.ExportConnection.Transform, machine.ExportSlot)) return;
            if (PoppyChain.Active && EmitStraw(machine)) return;
            // Solid sulphur recovered from marscrete kits leaves as ice items, 50 mol each, once a whole item has built up.
            if (totals[RockCrusher.SulphurSlot] + 1e-4f >= PrecastTuning.SulphurIceMoles)
            {
                var ice = RockCrusher.SulphurIcePrefab();
                if (ice == null) return;
                var made = Thing.Create<DynamicThing>(ice, machine.ExportConnection.Transform);
                made.ParentSlot = null;
                if (made is Stackable madeStack) madeStack.SetQuantity(1);
                OnServer.MoveToSlot(made, machine.ExportSlot);
                totals[RockCrusher.SulphurSlot] -= PrecastTuning.SulphurIceMoles;
                Plugin.Debug($"Crusher {machine.ReferenceId}: output 1 sulphur ice ({totals[RockCrusher.SulphurSlot]:0.#} mol left).");
            }
        }
    }

    /// <summary>The Recycler's own tooltip for its window panel ("Recycling (item)" and a reagent list) never reaches the base-class patch below; on the crusher say what it holds and has waiting.</summary>
    [HarmonyPatch(typeof(Recycler), nameof(Recycler.GetPassiveTooltip))]
    internal static class CrusherWindowTooltipPatch
    {
        private static void Postfix(Recycler __instance, ref PassiveTooltip __result)
        {
            if (!RockCrusher.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            if (!((__result.State != null && __result.State.Contains("Recycling")) || (__result.Action != null && __result.Action.Contains(Assets.Scripts.Localization.GetInterface("Contents"))))) return;
            float stock = RockCrusher.Gypsum(__instance);
            string status = Loc.T("RegolithCrusherAdditive", "Cement additive (gypsum or anhydrite) {0:0.#} / {1:0}   Waiting to leave {2:0.#}", stock, RockCrusher.GypsumCap, RockCrusher.Backlog(__instance));
            if (stock < 1f) status += Loc.T("RegolithCrusherClinkerUnground", "\nClinker passing unground: no gypsum or anhydrite");
            string leaving = RegolithText.List(RockCrusher.Outputs, RockCrusher.For(__instance), RockCrusher.Outputs.Length);
            string iceWaiting = IceSpecies.Describe(IceSpecies.Crusher.For(__instance));
            if (iceWaiting.Length > 0) leaving = leaving.Length > 0 ? leaving + ", " + iceWaiting : iceWaiting;
            if (leaving.Length > 0) status += Loc.T("RegolithCrusherWaitingToLeave", "\nWaiting to leave: {0}", leaving);
            status += PoppyChain.TooltipLine(__instance);
            var occupant = __instance.ImportSlot?.Occupant;
            if (occupant != null) status = Loc.T("RegolithCrusherWorkingOn", "Working on {0}\n", occupant.ToTooltip()) + status;
            __result.State = status;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class CrusherTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!RockCrusher.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            float stock = RockCrusher.Gypsum(__instance);
            string status = Loc.T("RegolithCrusherAdditive", "Cement additive (gypsum or anhydrite) {0:0.#} / {1:0}   Waiting to leave {2:0.#}", stock, RockCrusher.GypsumCap, RockCrusher.Backlog(__instance));
            if (stock < 1f) status += Loc.T("RegolithCrusherClinkerUnground", "\nClinker passing unground: no gypsum or anhydrite");
            string leaving = RegolithText.List(RockCrusher.Outputs, RockCrusher.For(__instance), RockCrusher.Outputs.Length);
            string iceWaiting = IceSpecies.Describe(IceSpecies.Crusher.For(__instance));
            if (iceWaiting.Length > 0) leaving = leaving.Length > 0 ? leaving + ", " + iceWaiting : iceWaiting;
            if (leaving.Length > 0) status += Loc.T("RegolithCrusherWaitingToLeave", "\nWaiting to leave: {0}", leaving);
            status += PoppyChain.TooltipLine(__instance);
            __result.State = string.IsNullOrEmpty(__result.State) ? status : __result.State + "\n" + status;
        }
    }
}
