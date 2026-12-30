using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Murk.Regolith.Content;
using Objects.Pipes;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// A real solids output for machines whose vanilla body has none (Leach Tank and Precast Plant on the Water Purifier, Crystalliser on the
    /// Evaporation Chamber). The vanilla export (DeviceImportExport) is part of the machine's class and cannot be added to another class,
    /// so this does the same job beside it, with the game's own pieces:
    ///   an export SLOT on the machine (a real slot: logic slot readers see it, and what is in it is saved and synced by the game),
    ///   a Chute/Output CONNECTION (a real open end: chutes connect to it as to any vanilla output),
    ///   two door leaves that swing open while something is in the slot.
    /// A product goes into the slot (Send); the doors open; then it moves into the connected chute, waiting while that is busy, or falls
    /// out onto the ground when there is no chute (Tick). The prefab side is set up by MachineArt.AddExport.
    /// Machines without a port (no model yet) keep the old behaviour: the item appears at the "SaltOutlet" point.
    /// </summary>
    internal static class RegolithExport
    {
        internal static readonly HashSet<RegolithExportPort> Ports = new HashSet<RegolithExportPort>();
        private const float OpenSeconds = 0.6f; // the doors take 0.4 s; the item leaves once they are open

        public static RegolithExportPort PortOf(Thing machine) =>
            machine == null ? null : machine.GetComponentInChildren<RegolithExportPort>(true);

        /// <summary>One stack of <paramref name="prefab"/> out of the machine; returns how many items left (0 = the output is busy, try again).</summary>
        public static int Send(Thing machine, DynamicThing prefab, float have, Dictionary<string, float> regions = null)
        {
            if (machine == null || prefab == null) return 0;
            int max = prefab is Stackable st ? (int)st.MaxQuantity : 1;
            int qty = Mathf.Min(Mathf.FloorToInt(have + 1e-4f), max);
            if (qty < 1) return 0;

            // A machine with the game's own export slot and door and no export port of ours (the kilns, Electrolyser, Chlorinator, Retort, Acid Plant, Rock Crusher,
            // Trommel, Separator, Silo and Hopper): put the item in that slot, as the machine's normal output does, and the vanilla export tick passes it on to the chute or
            // throws it out of the right place. It used to take the "no port" way below and throw everything out of the back (seen when emptying the Electrolyser and the Silo).
            if (PortOf(machine) == null)
            {
                Slot ownSlot = null; Connection ownConnection = null;
                if (machine is Assets.Scripts.Objects.Pipes.DeviceImportExport die) { ownSlot = die.ExportSlot; ownConnection = die.ExportConnection; }
                else if (machine is Assets.Scripts.Objects.Pipes.DeviceInputOutputImportExport dio) { ownSlot = dio.ExportSlot; ownConnection = dio.ExportConnection; }
                if (ownSlot != null && ownConnection != null)
                {
                    if (ownSlot.Occupant != null) return 0; // the last stack is still on its way out
                    var ownItem = Thing.Create<DynamicThing>(prefab, ownConnection.Transform);
                    if (ownItem == null) return 0;
                    ownItem.ParentSlot = null;
                    if (ownItem is Stackable ownStack) { ownStack.SetQuantity(qty); Murk.Regolith.Mining.StackRegions.SetBlend(ownStack, regions); }
                    OnServer.MoveToSlot(ownItem, ownSlot);
                    return qty;
                }
            }

            var port = PortOf(machine);
            var slot = port != null && port.SlotIndex >= 0 && port.SlotIndex < machine.Slots.Count ? machine.Slots[port.SlotIndex] : null;
            if (slot != null)
            {
                if (slot.Get() != null) return 0; // something is still on its way out
                var made = Thing.Create<DynamicThing>(prefab, slot.Location != null ? slot.Location.position : machine.Position, Quaternion.identity, 0L);
                if (made == null) return 0;
                if (made is Stackable s) { s.SetQuantity(qty); Murk.Regolith.Mining.StackRegions.SetBlend(s, regions); }
                OnServer.MoveToSlot(made, slot);
                port.Arrived = Time.time;
                return qty;
            }

            // no port on this machine: the old way
            var drop = Crystalliser.OutletPoint(machine);
            var chute = Crystalliser.FindChute(drop);
            if (chute != null)
            {
                if (chute.TransportSlot == null || chute.TransportSlot.Get() != null) return 0;
            }
            var item = Thing.Create<DynamicThing>(prefab, drop, chute != null ? Quaternion.identity : UnityEngine.Random.rotation, 0L);
            if (item == null) return 0;
            if (item is Stackable stack) { stack.SetQuantity(qty); Murk.Regolith.Mining.StackRegions.SetBlend(stack, regions); }
            if (chute != null) OnServer.MoveToSlot(item, chute.TransportSlot);
            else
            {
                // The same throw as a port gives (Tick): pushed away from the machine with scatter and a tumble, so items do not stack in a tower.
                Vector3 away = drop - machine.Position; away.y = 0f;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : -machine.ThingTransform.forward;
                Vector3 side = Vector3.Cross(Vector3.up, away).normalized;
                OnServer.MoveToWorld(item, drop + side * UnityEngine.Random.Range(-0.08f, 0.08f), UnityEngine.Random.rotation,
                    away * UnityEngine.Random.Range(1.2f, 2.0f) + side * UnityEngine.Random.Range(-0.5f, 0.5f) + Vector3.up * UnityEngine.Random.Range(0.2f, 0.8f), UnityEngine.Random.insideUnitSphere * 4f);
            }
            return qty;
        }

        /// <summary>Main thread, every frame: once a port's doors are open, pass what is in its slot on to the chute, or drop it.</summary>
        public static void Tick()
        {
            if (!GameManager.RunSimulation || Ports.Count == 0) return;
            foreach (var port in Ports.ToArray())
            {
                try
                {
                    var machine = port != null ? port.Machine : null;
                    if (machine == null || machine.ReferenceId == 0L || port.SlotIndex < 0 || port.SlotIndex >= machine.Slots.Count) continue;
                    var slot = machine.Slots[port.SlotIndex];
                    var item = slot.Get();
                    if (item == null) { port.Arrived = -1f; continue; }
                    if (port.Arrived < 0f) port.Arrived = Time.time; // loaded from a save with something in the slot
                    if (Time.time - port.Arrived < OpenSeconds) continue;
                    var chute = port.Chute(machine);
                    if (chute != null)
                    {
                        if (chute.TransportSlot.Get() != null) continue; // chute busy: wait with the doors open, as a vanilla export does
                        if (machine is SmallGrid grid) chute.SetNeighbor(grid);
                        OnServer.MoveToSlot(item, chute.TransportSlot);
                    }
                    else
                    {
                        // No chute: thrown out of the doors, as a vanilla export throws its items. It was set down at one exact point with no
                        // speed and the machine's own rotation, so every item landed square on the last and they built a tower.
                        // Now each leaves from just outside the doors with a push outwards, a little
                        // sideways scatter and a tumble, so it lands somewhere else and hits whatever is standing there.
                        var t = machine.ThingTransform;
                        Vector3 slotLocal = slot.Location != null ? t.InverseTransformPoint(slot.Location.position) : Vector3.zero;
                        Vector3 outLocal = port.DropAt - slotLocal; outLocal.y = 0f;
                        Vector3 outward = outLocal.sqrMagnitude > 1e-4f ? t.TransformDirection(outLocal.normalized) : -t.forward;
                        Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                        Vector3 from = t.TransformPoint(port.DropAt) - outward * 0.15f + side * UnityEngine.Random.Range(-0.08f, 0.08f) + Vector3.up * UnityEngine.Random.Range(-0.05f, 0.05f);
                        Vector3 velocity = outward * UnityEngine.Random.Range(1.2f, 2.0f) + side * UnityEngine.Random.Range(-0.5f, 0.5f) + Vector3.up * UnityEngine.Random.Range(0.2f, 0.8f);
                        OnServer.MoveToWorld(item, from, UnityEngine.Random.rotation, velocity, UnityEngine.Random.insideUnitSphere * 4f);
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[Regolith] Export port tick failed: {e.GetType().Name}: {e.Message}");
                }
            }
        }
    }

    /// <summary>The port on a machine: which slot and connection are its export, and the two door leaves. The leaves are hinged on a vertical
    /// edge (pivot, in the machine's root space) and swing while the slot holds something; that state comes from the slot, which the game
    /// syncs, so the doors also move for multiplayer clients.</summary>
    internal class RegolithExportPort : MonoBehaviour
    {
        public int SlotIndex = -1, ConnectionIndex = -1;
        public Transform LeafA, LeafB;
        public Vector3 PivotA, PivotB, ClosedPosA, ClosedPosB;
        public Vector3 DropAt; // root space: the centre of the chute cell outside the doors
        public Quaternion ClosedRotA = Quaternion.identity, ClosedRotB = Quaternion.identity;
        public float SwingA = 80f, SwingB = -80f;

        [NonSerialized] public float Arrived = -1f;
        private Thing _machine;
        private float _open;

        public Thing Machine => _machine != null ? _machine : (_machine = GetComponentInParent<Thing>());

        public Chute Chute(Thing machine)
        {
            if (!(machine is SmallGrid grid) || ConnectionIndex < 0 || ConnectionIndex >= grid.OpenEnds.Count) return null;
            return grid.OpenEnds[ConnectionIndex].GetChute();
        }

        private void OnEnable() { RegolithExport.Ports.Add(this); }
        private void OnDisable() { RegolithExport.Ports.Remove(this); }

        private void Update()
        {
            var machine = Machine;
            if (machine == null || machine.ReferenceId == 0L || SlotIndex < 0 || SlotIndex >= machine.Slots.Count) return;
            float target = machine.Slots[SlotIndex].Get() != null ? 1f : 0f;
            if (Mathf.Approximately(_open, target)) return;
            _open = Mathf.MoveTowards(_open, target, Time.deltaTime / 0.4f);
            Pose(LeafA, PivotA, ClosedPosA, ClosedRotA, SwingA * _open);
            Pose(LeafB, PivotB, ClosedPosB, ClosedRotB, SwingB * _open);
        }

        private static void Pose(Transform leaf, Vector3 pivot, Vector3 closedPos, Quaternion closedRot, float degrees)
        {
            if (leaf == null) return;
            var turn = Quaternion.AngleAxis(degrees, Vector3.up);
            leaf.localPosition = pivot + turn * (closedPos - pivot);
            leaf.localRotation = turn * closedRot;
        }
    }
}
