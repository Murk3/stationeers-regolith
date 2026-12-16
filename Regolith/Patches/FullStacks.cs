using System.Collections.Concurrent;
using System.Diagnostics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Outputs of the Rock Crusher, the Trommel and the Magnetic Separator build up to a full stack before they leave: handed out as they are made
    /// they come out as a pile of small stacks, each a physics object. A part stack leaves once nothing has gone in for a few seconds, or when the
    /// machine's buffer is full and input would otherwise stop.
    /// </summary>
    internal static class FullStacks
    {
        private const double FlushAfterSeconds = 5.0;
        private static readonly ConcurrentDictionary<long, long> LastFed = new ConcurrentDictionary<long, long>(); // by machine ReferenceId

        public static void Fed(Thing machine) => LastFed[machine.ReferenceId] = Stopwatch.GetTimestamp();

        // Machines that were running when they were switched off, and may still have output inside.
        private static readonly ConcurrentDictionary<long, bool> WasRunning = new ConcurrentDictionary<long, bool>();

        /// <summary>
        /// Whether the machine may put output out this tick: while it is on and powered, and after it is switched off until it has put out what it
        /// had made (automation that switches it off when the input runs dry would otherwise leave held stacks inside). Not after a power cut.
        /// </summary>
        public static bool MayPutOut(Thing machine, bool on, bool powered)
        {
            if (!on) return WasRunning.ContainsKey(machine.ReferenceId);
            if (powered) WasRunning[machine.ReferenceId] = true;
            else WasRunning.TryRemove(machine.ReferenceId, out _);
            return powered;
        }

        public static void Finished(Thing machine) => WasRunning.TryRemove(machine.ReferenceId, out _);

        /// <summary>True if this output should stay in the machine for now.</summary>
        public static bool Holds(Thing machine, string output, float waiting, float backlog, float bufferLimit)
        {
            if (!machine.OnOff) return false; // switched off: everything it has made goes out
            if (backlog >= bufferLimit) return false;
            var prefab = Prefab.Find<Ore>(Animator.StringToHash(output));
            if (prefab == null || waiting + 1e-4f >= (int)prefab.MaxQuantity) return false;
            if (!LastFed.TryGetValue(machine.ReferenceId, out long at)) return false;
            return Stopwatch.GetTimestamp() - at < FlushAfterSeconds * Stopwatch.Frequency;
        }

        // The slow machines (Kiln, Crystalliser, Leach Tank, Precipitation Tank, Belt Filter, Paddle Dryer, Precast Plant): a product leaves as a
        // full stack, or 30 seconds after its first whole item was ready.
        private const double ReadySeconds = 30.0;
        private static readonly ConcurrentDictionary<(long Machine, int Product), long> Ready = new ConcurrentDictionary<(long, int), long>();

        /// <summary>True if this product should stay in the machine for now. Ask for every waiting product, part items too: that is what starts and clears its clock.</summary>
        public static bool Waits(Thing machine, int product, float waiting)
        {
            var key = (machine.ReferenceId, product);
            if (waiting + 1e-4f < 1f) { Ready.TryRemove(key, out _); return false; }
            long now = Stopwatch.GetTimestamp();
            long since = Ready.GetOrAdd(key, now);
            var prefab = Prefab.Find<DynamicThing>(product);
            int full = prefab is Stackable stack ? (int)stack.MaxQuantity : prefab is Ingot bar ? (int)bar.MaxQuantity : 1;
            if (waiting + 1e-4f >= full) return false;
            return now - since < ReadySeconds * Stopwatch.Frequency;
        }

        public static void Sent(Thing machine, int product) => Ready.TryRemove((machine.ReferenceId, product), out _);

        /// <summary>How near this product is to leaving, 0 to 1: the fuller of its stack and its 30 seconds. 0 until a whole item is ready. Read-only, for logic.</summary>
        public static float Progress(Thing machine, int product, float waiting)
        {
            if (waiting + 1e-4f < 1f) return 0f;
            var prefab = Prefab.Find<DynamicThing>(product);
            int full = prefab is Stackable stack ? (int)stack.MaxQuantity : prefab is Ingot bar ? (int)bar.MaxQuantity : 1;
            float done = waiting / full;
            if (Ready.TryGetValue((machine.ReferenceId, product), out long since))
                done = Mathf.Max(done, (float)((Stopwatch.GetTimestamp() - since) / (ReadySeconds * Stopwatch.Frequency)));
            return Mathf.Clamp01(done);
        }
    }
}
