using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Items that form loose (from drying, heat, a freezing melt) usually form one at a time in the same place. They go onto the stack that
    /// formed there last while it has room, instead of each becoming a physics object of its own. Main thread only.
    /// </summary>
    internal static class GroundStacks
    {
        private static readonly Dictionary<(int Hash, int X, int Y, int Z), Stackable> Last = new Dictionary<(int, int, int, int), Stackable>();

        private static (int, int, int, int) Key(int hash, Vector3 at) => (hash, Mathf.RoundToInt(at.x / 4f), Mathf.RoundToInt(at.y / 4f), Mathf.RoundToInt(at.z / 4f));

        /// <summary>Adds up to <paramref name="count"/> items to the stack already lying there. Returns how many it took.</summary>
        public static int TopUp(int hash, Vector3 at, int count)
        {
            if (count <= 0 || !Last.TryGetValue(Key(hash, at), out var heap)) return 0;
            if (heap == null || heap.IsBeingDestroyed || heap.ReferenceId == 0L || heap.PrefabHash != hash || heap.ParentSlot != null || ItemHeat.IsSpent(heap)) return 0;
            var off = heap.ThingTransformPosition - at;
            if (off.x * off.x + off.z * off.z > 9f) return 0;
            int take = Mathf.Min(count, (int)(heap.MaxQuantity - heap.Quantity));
            if (take <= 0) return 0;
            heap.SetQuantity((int)heap.Quantity + take);
            return take;
        }

        public static void Remember(Thing made, int hash, Vector3 at)
        {
            if (!(made is Stackable stack)) return;
            if (Last.Count > 512) Last.Clear();
            Last[Key(hash, at)] = stack;
        }
    }
}
