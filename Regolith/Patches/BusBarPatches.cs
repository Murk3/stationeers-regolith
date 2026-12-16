using System;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Molten-Salt Electrolyser's bus bar: a consumable cartridge that plugs into a port on the machine, the way a gas filter does.
    /// Its Quantity (0 to 100) is its condition. It wears while the cell reacts; as it wears the cell wastes more energy (BusBarPenalty), and a worn-out
    /// or missing bar stops the cell. The item is a clone of a gas filter (a Consumable with a quantity) given a slot class no other port takes
    /// (Torpedo), and the machine's slot also names the item's hash, so nothing else fits and it fits nowhere else. A worn bar stays an item and is
    /// recycled like an empty filter (the Recycler returns half of its autolathe recipe). If the slot could not be added, the cell runs without a bar.
    /// </summary>
    internal static class BusBar
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.BusBarName);                      // silver: the bar made from vanilla metals, which starts the loop
        public static readonly int AluminiumHash = Animator.StringToHash(ContentRegistry.BusBarAluminiumName);   // aluminium: made from the cell's own metal (Autolathe extras)
        public static readonly int[] Hashes = { Hash, AluminiumHash };

        /// <summary>Running life in seconds and extra energy at zero condition, per bar: silver is the better conductor.</summary>
        public static (float Life, float Penalty) KindOf(int hash) => hash == AluminiumHash ? (LifeSeconds * 0.75f, Penalty * 1.15f) : (LifeSeconds, Penalty);
        public const Slot.Class SlotClass = Slot.Class.Cartridge; // shown as the item's kind in the Autolathe list; the port also names the two hashes, so only a bar fits it

        public static float LifeSeconds = 7200f, Penalty = 0.35f;

        public static Slot Find(Thing machine)
        {
            if (machine?.Slots == null) return null;
            foreach (var s in machine.Slots) if (s != null && s.Type == SlotClass && s.TakesSpecificItem(Hash) && s.TakesSpecificItem(AluminiumHash) && s.SpecificTypePrefabHashes != null && s.SpecificTypePrefabHashes.Length == Hashes.Length) return s;
            return null;
        }

        /// <summary>Prefab side: add the port. The click zone is a box at <paramref name="at"/> (root space); the socket model sets its place.</summary>
        public static void Install(Structure st, Vector3 at, Vector3 size, Vector3 zoneOffset = default)
        {
            try
            {
                if (st == null) return;
                if (Find(st) != null) { Plugin.Log.LogInfo($"[Regolith] Bus bar port already on {st.PrefabName}."); return; }
                var template = st.Interactables.FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (template == null) { Plugin.Log.LogWarning($"[Regolith] Bus bar port not added to {st.PrefabName}: no on/off click zone to copy settings from."); return; }
                var go = new GameObject("RegolithBusBarPort");
                go.transform.SetParent(st.transform, false);
                go.transform.localPosition = at;
                go.layer = template.Collider.gameObject.layer; go.tag = template.Collider.gameObject.tag;
                var box = go.AddComponent<BoxCollider>(); box.center = zoneOffset; box.size = size;   // zoneOffset: the click zone relative to the slot (the item hangs below its origin)
                box.isTrigger = template.Collider.isTrigger;;
                var slot = new Slot
                {
                    Type = SlotClass, SpecificTypePrefabHashes = (int[])Hashes.Clone(), Location = go.transform, Collider = box, Size = size,
                    IsInteractable = true, IsSwappable = true, StringKey = "BusBar", StringHash = Animator.StringToHash("BusBar"),
                };
                st.Slots.Add(slot);
                slot.Parent = st;
                var action = (InteractableType)Enum.Parse(typeof(InteractableType), "Slot" + st.Slots.Count);
                slot.Action = action;
                var zone = new Interactable
                {
                    Parent = st, Collider = box, Action = action, Bounds = new Bounds(zoneOffset, size), StringKey = "", JoinInProgressSync = false,
                    CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                };
                st.Interactables.Add(zone);
                foreach (var bs in st.BuildStates) if (bs?.Interactables != null && bs.Interactables.Contains(template) && !bs.Interactables.Contains(zone)) bs.Interactables.Add(zone);
                Plugin.Log.LogInfo($"[Regolith] Bus bar port added to {st.PrefabName}: slot {st.Slots.Count - 1} ({action}) at {at:0.00}, click zone {size:0.00}, class {SlotClass}, takes only {ContentRegistry.BusBarName} and {ContentRegistry.BusBarAluminiumName}; interactables now {st.Interactables.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Bus bar port not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Server main thread, each import tick: read the bar, apply the wear the atmosphere tick accrued.</summary>
        public static void Tick(FurnaceBase kiln, Kiln.State state)
        {
            var slot = Find(kiln);
            lock (state)
            {
                state.BusInstalled = slot != null;
                if (slot == null) return;
                var bar = slot.Get<Consumable>();
                state.BusPresent = bar != null && System.Array.IndexOf(Hashes, bar.PrefabHash) >= 0;
                if (!state.BusPresent) { state.BusCondition = 0f; state.BusWearPending = 0f; return; }
                var kind = KindOf(bar.PrefabHash); state.BusLife = kind.Life; state.BusPenalty = kind.Penalty;
                if (state.BusWearPending > 0f)
                {
                    bar.Quantity = Mathf.Max(0f, bar.Quantity - state.BusWearPending);
                    state.BusWearPending = 0f;
                }
                state.BusCondition = Mathf.Clamp01(bar.Quantity / Mathf.Max(1f, bar.MaxQuantity));
            }
        }

        public static string Describe(Kiln.State s)
        {
            lock (s)
            {
                if (!s.BusInstalled) return null;
                if (!s.BusPresent) return Loc.T("RegolithBusBarMissing", "Bus Bar required");
                if (s.BusCondition <= 0f) return Loc.T("RegolithBusBarWornOut", "Bus bar worn out");
                float extra = s.BusPenalty * (1f - s.BusCondition) * 100f;
                return extra >= 1f ? Loc.T("RegolithBusBarConditionExtra", "Bus bar {0:0} % (+{1:0} % energy)", s.BusCondition * 100f, extra)
                                   : Loc.T("RegolithBusBarCondition", "Bus bar {0:0} %.", s.BusCondition * 100f);
            }
        }
    }
}
