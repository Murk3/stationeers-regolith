using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Magnetic Separator: a copy of the vanilla Sorter (chute in, two chute outs, power, data). Tailings, sand and gravel go in on the chute; the
    /// weakly magnetic part (ilmenite, iron ore) comes out on the front outlet, the rest on the rear one. Field strength is logic Setting, 10 to 100 %.
    /// Mass never grows: what is taken out of a stream is subtracted from it.
    /// </summary>
    internal static class MagneticSeparator
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.MagneticSeparatorName);
        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;

        public const float BufferLimit = 100f;
        public const float DefaultField = 60f;

        // 0..1 leave on Output (the magnetic side); 2..4 the leftovers on Output2; 5..7 non-magnetic grains dragged to Output by a very strong field.
        public static readonly string[] Outputs =
        {
            ContentRegistry.IlmeniteName, "ItemIronOre",
            ContentRegistry.TailingsName, ContentRegistry.SandName, ContentRegistry.GravelName,
            ContentRegistry.TailingsName, ContentRegistry.SandName, ContentRegistry.GravelName,
        };
        private const int FieldIndex = 8; // the dial setting rides at the end of the array so it is saved with the totals

        private static readonly Dictionary<long, float[]> Totals = new Dictionary<long, float[]>();

        public static float[] For(Thing t)
        {
            lock (Totals)
            {
                if (!Totals.TryGetValue(t.ReferenceId, out var a)) { Totals[t.ReferenceId] = a = new float[FieldIndex + 1]; a[FieldIndex] = DefaultField; }
                return a;
            }
        }

        public static float Field(Thing t) => For(t)[FieldIndex];
        public static void SetField(Thing t, float percent) { if (float.IsNaN(percent) || float.IsInfinity(percent)) return; For(t)[FieldIndex] = Mathf.Clamp(percent, 10f, 100f); }

        public static float Backlog(Thing t) { var a = For(t); float sum = 0f; for (int i = 0; i < FieldIndex; i++) sum += a[i]; return sum; }

        public static Dictionary<long, float[]> Snapshot() { lock (Totals) { var c = new Dictionary<long, float[]>(); foreach (var kv in Totals) c[kv.Key] = (float[])kv.Value.Clone(); return c; } }
        public static void Restore(Dictionary<long, float[]> saved)
        {
            lock (Totals)
            {
                Totals.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null && kv.Value.Length == FieldIndex + 1) Totals[kv.Key] = kv.Value;
            }
        }

        /// <summary>Fractions of one item of a stream that leave on Output: ilmenite, iron ore, and the stream's own grains dragged along.</summary>
        public static (float Ilmenite, float Iron, float Drag) Split(int stream, float field)
        {
            if (field < 40f) return (0f, stream == 2 ? 0.02f : 0f, 0f);
            float ilmenite = stream == 2 ? 0.04f : 0.01f;
            float iron = stream == 2 ? 0.02f : 0f;
            float drag = field > 80f ? (field - 80f) / 20f * 0.20f : 0f; // a very strong field also pulls silicate grains: the product is diluted
            return (ilmenite, iron, drag);
        }

        public static string Describe(float field)
        {
            if (field < 40f) return Loc.T("RegolithMagSepIronOnly", "pulling iron ore only");
            if (field <= 80f) return Loc.T("RegolithMagSepIlmeniteIron", "pulling ilmenite and iron ore");
            return Loc.T("RegolithMagSepSilicates", "pulling ilmenite and iron ore, with silicate grains dragged along");
        }
    }

    [HarmonyPatch(typeof(Sorter), "OnServerExportTick")]
    internal static class MagneticSeparatorExportPatch
    {
        private static bool Prefix(Sorter __instance)
        {
            if (!MagneticSeparator.Is(__instance)) return true;
            if (!FullStacks.MayPutOut(__instance, __instance.OnOff, __instance.Powered)) return false;

            if (__instance.OnOff) TakeInput(__instance);
            if (__instance.IsNextExportReady) EmitFirst(__instance);
            if (__instance.IsNextExport2Ready) EmitSecond(__instance);
            if (!__instance.OnOff)
            {
                if (__instance.CanBeginExport2) OnServer.Interact(__instance.InteractExport2, 1); // the Sorter opens this door only while it is on
                if (__instance.IsNextExportReady && __instance.IsNextExport2Ready && __instance.ExportSlot.Occupant == null && __instance.ExportSlot2.Occupant == null) FullStacks.Finished(__instance);
            }
            if (__instance.CanBeginExport) OnServer.Interact(__instance.InteractExport, 1);
            return false;
        }

        private static int StreamOf(int hash)
        {
            if (hash == Animator.StringToHash(ContentRegistry.TailingsName)) return 2;
            if (hash == Animator.StringToHash(ContentRegistry.SandName)) return 3;
            if (hash == Animator.StringToHash(ContentRegistry.GravelName)) return 4;
            return -1;
        }

        private static void TakeInput(Sorter m)
        {
            var thing = m.ImportingThing;
            if (!m.CanCompleteImport || thing == null || !m.IsNextExport2Ready) return;
            int stream = StreamOf(thing.PrefabHash);
            if (stream < 0 || !(thing is Stackable stack))
            {
                OnServer.MoveToSlot(thing, m.ExportSlot2); // not something it separates: straight through
                return;
            }
            if (MagneticSeparator.Backlog(m) >= MagneticSeparator.BufferLimit) return; // outputs backed up: wait
            FullStacks.Fed(m);
            float n = stack.Quantity;
            var t = MagneticSeparator.For(m);
            var (ilmenite, iron, drag) = MagneticSeparator.Split(stream, MagneticSeparator.Field(m));
            t[0] += n * ilmenite;
            t[1] += n * iron;
            float dragged = n * drag;
            t[stream + 3] += dragged;                                   // its own grains, leaving on the magnetic side
            t[stream] += n - n * ilmenite - n * iron - dragged;          // the rest, on the other side
            OnServer.Destroy(thing);
            Plugin.Debug($"Magnetic Separator {m.ReferenceId}: separated {n:0} {MagneticSeparator.Outputs[stream]} at field {MagneticSeparator.Field(m):0} %.");
        }

        private static void EmitFirst(Sorter m)
        {
            if (m.ExportSlot.Occupant != null) return;
            foreach (int i in new[] { 0, 1, 5, 6, 7 }) if (Emit(m, i, m.ExportSlot, m.ExportConnection)) return;
        }

        private static void EmitSecond(Sorter m)
        {
            if (m.ExportSlot2.Occupant != null) return;
            foreach (int i in new[] { 2, 3, 4 }) if (Emit(m, i, m.ExportSlot2, m.ExportConnection2)) return;
        }

        private static bool Emit(Sorter m, int index, Slot slot, Connection connection)
        {
            var totals = MagneticSeparator.For(m);
            int whole = Mathf.FloorToInt(totals[index] + 1e-4f);
            if (whole < 1 || slot == null || slot.Occupant != null) return false;
            if (FullStacks.Holds(m, MagneticSeparator.Outputs[index], totals[index], MagneticSeparator.Backlog(m), MagneticSeparator.BufferLimit)) return false;
            var prefab = Prefab.Find<Ore>(Animator.StringToHash(MagneticSeparator.Outputs[index]));
            if (prefab == null) { Plugin.Log.LogError($"[Regolith] Magnetic Separator cannot find prefab {MagneticSeparator.Outputs[index]}."); return false; }
            int qty = Mathf.Min(whole, (int)prefab.MaxQuantity);
            var ore = Thing.Create<Ore>(prefab, connection.Transform);
            ore.ParentSlot = null;
            ore.SetQuantity(qty);
            OnServer.MoveToSlot(ore, slot);
            totals[index] -= qty;
            return true;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class MagneticSeparatorTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!MagneticSeparator.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            float field = MagneticSeparator.Field(__instance);
            var a = MagneticSeparator.For(__instance);
            var parts = new List<KeyValuePair<string, float>>();
            for (int i = 0; i < MagneticSeparator.Outputs.Length; i++) parts.Add(new KeyValuePair<string, float>(MagneticSeparator.Outputs[i], a[i]));
            // merge the same item on both sides for the reading
            var merged = new Dictionary<string, float>();
            foreach (var p in parts) { merged.TryGetValue(p.Key, out var v); merged[p.Key] = v + p.Value; }
            string leaving = RegolithText.List(merged);
            string status = Loc.T("RegolithMagSepField", "Field {0:0} %: {1}.", field, MagneticSeparator.Describe(field));
            status += leaving.Length > 0 ? Loc.T("RegolithMagSepWaitingToLeave", "\nWaiting to leave: {0}", leaving) : Loc.T("RegolithMagSepEmpty", "\nEmpty");
            if (MagneticSeparator.Backlog(__instance) >= MagneticSeparator.BufferLimit) status += Loc.T("RegolithMagSepBackedUp", "\nOutputs backed up");
            else if (__instance is Sorter sorter && sorter.OnOff && !sorter.Powered) status += Loc.T("RegolithCommonNoPowerLine", "\nNo power.");
            RegolithText.Append(ref __result, status);
        }
    }
}
