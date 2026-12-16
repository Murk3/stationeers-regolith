using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Bulk Hopper and Silo (MACHINES-SILO.md): a bulk store for one powder at a time, on the vanilla Recycler body (chute in, chute out, power, data).
    /// Items go in on the chute and are kept as a count; nothing leaves until it is asked for. Logic Setting = items still to discharge (write N to
    /// send N), Open = empty it, Reagents / Quantity = items held, CompletionRatio = held / capacity, PrefabHash = what it holds (0 when empty).
    /// The first accepted item sets the material; it stays until the store is empty. Tailings and unlisted items are refused.
    /// </summary>
    internal static class Silo
    {
        public static readonly int HopperHash = Animator.StringToHash(ContentRegistry.BulkHopperName);
        public static readonly int SiloHash = Animator.StringToHash(ContentRegistry.SiloName);

        public static bool Is(Thing t) => t != null && (t.PrefabHash == HopperHash || t.PrefabHash == SiloHash);
        public static float Capacity(Thing t) => t.PrefabHash == SiloHash ? SiloTuning.SiloCapacity : SiloTuning.HopperCapacity;

        /// <summary>
        /// What it stores: every bagged material of the mod except the Soil Bag (a silo keeps only a count, so the bag's region of origin would be lost), plus quicklime and clinker
        /// (lumps, taken since the first version). Anything else, a second material, or more than fits is passed on to the outlet. The bagged list is the one in ContentRegistry's item art ("sack").
        /// </summary>
        public static readonly HashSet<int> Accepted = new HashSet<int>(new[]
        {
            ContentRegistry.SandName, ContentRegistry.GravelName, ContentRegistry.TailingsName, ContentRegistry.PortlandCementName, ContentRegistry.PlasterName,
            ContentRegistry.PozzolanName, ContentRegistry.MagnesiaName, ContentRegistry.AluminaName, ContentRegistry.SodaAshName, ContentRegistry.CalciumChlorideAnhydrousName,
            ContentRegistry.SodiumHydroxideName, ContentRegistry.SlakedLimeName, ContentRegistry.BleachingPowderName, ContentRegistry.AluminiumHydroxideName, ContentRegistry.SodiumBicarbonateName,
            ContentRegistry.AmmoniumNitrateName, ContentRegistry.UreaName, ContentRegistry.MonoammoniumPhosphateName, ContentRegistry.DiammoniumPhosphateName,
            ContentRegistry.SodiumNitrateName, ContentRegistry.MonosodiumPhosphateName, ContentRegistry.DisodiumPhosphateName, ContentRegistry.TrisodiumPhosphateName, ContentRegistry.SodiumIodideName, ContentRegistry.SodiumSulphiteName, ContentRegistry.LithiumChlorideName,
            ContentRegistry.QuicklimeName, ContentRegistry.ClinkerName,
        }.Select(Animator.StringToHash));

        public class State
        {
            [JsonProperty("material")] public int Material;   // prefab hash of what it holds, 0 when empty
            [JsonProperty("items")] public float Items;
            [JsonProperty("request")] public float Request;   // items still to be discharged
            [JsonIgnore] public string Refused;               // last item it passed on and why, for the tooltip
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static State For(Thing t) { lock (States) { if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State(); return s; } }
        public static Dictionary<long, State> Snapshot() { lock (States) return new Dictionary<long, State>(States); }
        public static void Restore(Dictionary<long, State> saved) { lock (States) { States.Clear(); if (saved == null) return; foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value; } }

        /// <summary>The store becomes loose stacks in the upper half of the silo or hopper, to fall as the game drops what a structure holds.</summary>
        public static void DropContents(Structure machine)
        {
            var s = For(machine);
            int material, left;
            lock (s)
            {
                material = s.Material; left = Mathf.FloorToInt(s.Items + 1e-3f);
                if (material == 0 || left < 1) return;
                s.Items = 0f; s.Material = 0; s.Request = 0f;
            }
            var prefab = Prefab.Find<Stackable>(material);
            var box = machine.Bounds;
            while (prefab != null && left > 0)
            {
                var local = box.center + new Vector3(Random.Range(-0.5f, 0.5f) * box.extents.x, Random.Range(0.1f, 0.8f) * box.extents.y, Random.Range(-0.5f, 0.5f) * box.extents.z);
                var made = Thing.Create<Stackable>(prefab, machine.ThingTransform.TransformPoint(local), Random.rotation, 0L);
                if (made == null) break;
                int n = Mathf.Min(left, made.MaxQuantity);
                made.SetQuantity(n);
                left -= n;
            }
            if (left > 0) lock (s) { s.Material = material; s.Items = left; } // what could not be made stays counted
        }

        public static string Describe(Thing t)
        {
            var s = For(t);
            float cap = Capacity(t);
            string name = t.PrefabHash == SiloHash ? Loc.T("RegolithSiloName", "Silo") : Loc.T("RegolithHopperName", "Bulk Hopper");
            var sb = new StringBuilder();
            lock (s)
            {
                if (s.Material == 0) sb.Append(Loc.T("RegolithSiloEmpty", "{0}: empty (capacity {1:0} items)", name, cap));
                else sb.Append(Loc.T("RegolithSiloHolds", "{0}: {1}, {2:0.#} / {3:0} items ({4:0} % full, about {5:0.#} kg)", name, RegolithText.NameOf(s.Material), s.Items, cap, s.Items / cap * 100f, s.Items * 100f / 1000f));
                if (s.Request > 0.05f) sb.Append(Loc.T("RegolithSiloDischarging", "\nDischarging: {0:0.#} items still to send.", s.Request));
                if (s.Refused != null) sb.Append(Loc.T("RegolithSiloPassedOn", "\nLast passed on: {0}.", s.Refused));
            }
            if (t is Recycler r && !(r.OnOff && r.Powered)) sb.Append(Loc.T("RegolithSiloNoLogicLine", "\nNot powered: logic control off"));
            return sb.ToString();
        }
    }

    /// <summary>The tool that takes a Silo or Bulk Hopper apart, or clears its wreck, first tips out what it holds.</summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
    internal static class SiloTakeDownPatch
    {
        private static void Prefix(Structure __instance, Attack attack, bool doAction)
        {
            if (!doAction || !Silo.Is(__instance) || !GameManager.RunSimulation) return;
            try
            {
                if (!(attack.SourceItem is Item item)) return;
                BuildState stage = null;
                int i = __instance.CurrentBuildStateIndex;
                if (__instance.IsBroken && __instance.BrokenBuildStates != null && __instance.BrokenBuildStates.Count > 0)
                    stage = __instance.BrokenBuildStates[Mathf.Clamp(Mathf.Abs(i) - 1, 0, __instance.BrokenBuildStates.Count - 1)].BuildState;
                else if (__instance.BuildStates != null && i >= 0 && i < __instance.BuildStates.Count) stage = __instance.BuildStates[i];
                if (stage?.Tool == null || !stage.Tool.ToolExit || !stage.Tool.IsToolExit(item)) return;
                Silo.DropContents(__instance);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Emptying a silo as it was taken down failed: " + e.Message); }
        }
    }

    internal static class SiloTuning
    {
        public static float HopperCapacity = 800f;   // doubled from 400 (they filled up too fast)
        public static float SiloCapacity = 4000f;    // doubled from 2000
    }

    /// <summary>
    /// Items in: what fits of the stored material goes into the count; everything else leaves by the outlet. No power is needed (a silo is just a big tube; power is only for
    /// logic control). The game's own recycle step is never run on a silo.
    /// </summary>
    [HarmonyPatch(typeof(Recycler), "Recycle")]
    internal static class SiloRecyclePatch
    {
        private static bool Prefix(Recycler __instance, ref bool __result)
        {
            if (!Silo.Is(__instance)) return true;
            __result = false;
            return false;   // SiloImportPatch takes items in itself
        }

        /// <summary>Takes the item in the closed bin: into the count, or on to the outlet. If the outlet is busy it waits in the bin and is tried on the next tick.</summary>
        internal static void TakeIn(Recycler machine, DynamicThing occupant)
        {
            if (occupant is Stackable husk && husk.Quantity < 1) { OnServer.Destroy(occupant); return; }
            var s = Silo.For(machine);
            string why = null;
            lock (s)
            {
                float room = Silo.Capacity(machine) - s.Items;
                if (!Silo.Accepted.Contains(occupant.PrefabHash) || !(occupant is Stackable stack))
                    why = Loc.T("RegolithSiloRefuseNotAccepted", "it stores only bagged materials, quicklime and clinker");
                else if (s.Material != 0 && s.Material != occupant.PrefabHash)
                    why = Loc.T("RegolithSiloRefuseHoldsOther", "it holds {0}", RegolithText.NameOf(s.Material));
                else if (room < 1f)
                    why = Loc.T("RegolithSiloRefuseFull", "it is full");
                else
                {
                    int qty = (int)stack.Quantity;
                    int take = Mathf.Min(qty, Mathf.FloorToInt(room));
                    s.Material = occupant.PrefabHash;
                    s.Items += take;
                    s.Refused = null;
                    Plugin.Debug($"{machine.PrefabName} {machine.ReferenceId}: took {take} of {qty} {occupant.PrefabName}, now {s.Items:0.#}.");
                    if (take >= qty) OnServer.Destroy(occupant);
                    else stack.SetQuantity(qty - take);   // the rest stays in the bin and is passed on at the next tick
                    return;
                }
            }
            if (!machine.IsNextExportReady) return;   // the outlet still holds something
            lock (s) s.Refused = occupant.DisplayName + " (" + why + ")";
            Plugin.Debug($"{machine.PrefabName} {machine.ReferenceId}: passed on {occupant.PrefabName} ({why}).");
            OnServer.MoveToSlot(occupant, machine.ExportSlot);
        }
    }

    /// <summary>Items out: only what has been asked for, a stack per export cycle.</summary>
    [HarmonyPatch(typeof(Recycler), "OnServerExportTick")]
    internal static class SiloExportPatch
    {
        private static bool Prefix(Recycler __instance)
        {
            if (!Silo.Is(__instance)) return true;
            if (!GameManager.RunSimulation) return false;   // no power needed to discharge
            if (__instance.IsNextExportReady) EmitOne(__instance);
            if (__instance.CanBeginExport) OnServer.Interact(__instance.InteractExport, 1);
            return false;
        }

        private static void EmitOne(Recycler machine)
        {
            var s = Silo.For(machine);
            int material; int qty;
            lock (s)
            {
                if (s.Material == 0 || s.Request < 0.5f || s.Items < 0.5f) { if (s.Items < 0.5f) { s.Items = 0f; s.Material = 0; s.Request = 0f; } return; }
                var prefab0 = Prefab.Find<Stackable>(s.Material);
                if (prefab0 == null) return;
                qty = Mathf.Min(Mathf.RoundToInt(s.Request), Mathf.RoundToInt(s.Items), (int)prefab0.MaxQuantity);
                if (qty < 1) qty = 1;
                material = s.Material;
            }
            var prefab = Prefab.Find<Stackable>(material);
            var ore = Thing.Create<Stackable>(prefab, machine.ExportConnection.Transform);
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            OnServer.MoveToSlot(ore, machine.ExportSlot);
            lock (s)
            {
                s.Items = Mathf.Max(0f, s.Items - qty);
                s.Request = Mathf.Max(0f, s.Request - qty);
                if (s.Items < 0.5f) { s.Items = 0f; s.Material = 0; s.Request = 0f; }
            }
            Plugin.Debug($"{machine.PrefabName} {machine.ReferenceId}: discharged {qty} {prefab.PrefabName}.");
        }
    }

    /// <summary>The silo's own intake, in place of the Recycler's: pull from the chute, shut the bin on the item, take it in or pass it on, open again. None of it needs power.</summary>
    [HarmonyPatch(typeof(Recycler), "OnServerImportTick")]
    internal static class SiloImportPatch
    {
        private static bool Prefix(Recycler __instance)
        {
            if (!Silo.Is(__instance)) return true;
            if (!__instance.IsStructureCompleted || !GameManager.RunSimulation) return false;
            if (__instance.IsNextImportReady) __instance.TryChuteImport();
            var inBin = __instance.ImportSlot.Occupant;
            if (inBin != null)
            {
                if (__instance.IsImportClosed) SiloRecyclePatch.TakeIn(__instance, inBin);
                else if (__instance.IsImportOpen) OnServer.Interact(__instance.InteractImport, 1);
            }
            else if (__instance.IsImportClosed) OnServer.Interact(__instance.InteractImport, 0);
            return false;
        }
    }

    /// <summary>The Recycler's window panel says "Recycling (item)" and lists its reagents; on a silo it says what the silo holds.</summary>
    [HarmonyPatch(typeof(Recycler), nameof(Recycler.GetPassiveTooltip))]
    internal static class SiloWindowTooltipPatch
    {
        private static void Postfix(Recycler __instance, ref PassiveTooltip __result)
        {
            if (!Silo.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            if ((__result.State != null && __result.State.Contains("Recycling")) || (__result.Action != null && __result.Action.Contains(Assets.Scripts.Localization.GetInterface("Contents"))))
                __result.State = Silo.Describe(__instance);
            else if (__result.State == null || !__result.State.Contains(Silo.Describe(__instance)))
            {
                // Whatever part of the silo is looked at, the tooltip says what it holds (it was missing on the body and some panels).
                string held = Silo.Describe(__instance);
                __result.State = string.IsNullOrEmpty(__result.State) ? held : __result.State + "\n" + held;
            }
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class SiloTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!Silo.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            RegolithText.Append(ref __result, Silo.Describe(__instance));
        }
    }
}
