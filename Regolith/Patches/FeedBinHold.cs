using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// What a Regolith machine does with an input it will not take: it leaves it in the feed bin and opens the bin on it, as the game's own
    /// machines do. Two faults came from doing otherwise: rejected inputs were flung out of the machine's side (they should just sit in the input chute,
    /// which stays open, like other machines), and an item held behind
    /// the shut door when a store was full locked the bin so nothing else could be fed.
    ///
    /// A machine's import tick asks Waiting before it shuts the door: while the refused item is still the one in the bin, and its retry time
    /// has not come, the door stays open. Taking the item out, or putting anything else in, clears it at once. A chute feeding the bin backs
    /// up behind the item, which is the back-pressure the shut door used to give.
    /// Used by the Leach Tank and both kilns; the Precast Plant keeps the same thing in its own state (PrecastPatches.cs).
    /// </summary>
    internal static class FeedBinHold
    {
        private class Entry { public long Id, Until; public string Name, Why; public Func<bool> RetryWhen; }
        private static readonly Dictionary<long, Entry> Held = new Dictionary<long, Entry>();

        /// <param name="retrySeconds">Above 0: tried again after this long (a full store may have room by then). 0: never; it waits to be taken out.</param>
        /// <param name="retryWhen">Instead of a timer: the item is held, with the door open, until this says it can be taken (the store has room again). The door no longer shuts and reopens
        /// every few seconds on an item the machine has enough of, which left no time to take the surplus out (seen with the Electrolyser and cryolite).</param>
        public static void Refuse(Thing machine, Interactable importSwitch, DynamicThing thing, string why, double retrySeconds, Func<bool> retryWhen = null)
        {
            lock (Held)
                Held[machine.ReferenceId] = new Entry
                {
                    Id = thing.ReferenceId, Name = thing.DisplayName, Why = why,
                    Until = retryWhen != null || retrySeconds <= 0 ? long.MaxValue : DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(retrySeconds).Ticks, RetryWhen = retryWhen,
                };
            OnServer.Interact(importSwitch, 0);
        }

        /// <summary>True while a refused item is still in the bin and is not yet due to be tried again: leave the door open.</summary>
        public static bool Waiting(Thing machine, Slot importSlot)
        {
            var inBin = importSlot != null ? importSlot.Get() : null;
            lock (Held)
            {
                if (!Held.TryGetValue(machine.ReferenceId, out var e)) return false;
                if (inBin == null || inBin.ReferenceId != e.Id) { Held.Remove(machine.ReferenceId); return false; }
                if (e.RetryWhen != null)
                {
                    bool can; try { can = e.RetryWhen(); } catch { can = true; }
                    if (!can) return true;
                    Held.Remove(machine.ReferenceId); return false; // there is room now: the next tick shuts the door on it and takes it
                }
                if (DateTime.UtcNow.Ticks < e.Until) return true;
                Held.Remove(machine.ReferenceId); // due: the next tick shuts the door on it and tries again
                return false;
            }
        }

        /// <summary>A tooltip line for the item waiting in the bin, or null.</summary>
        public static string Describe(Thing machine)
        {
            lock (Held)
                return machine != null && Held.TryGetValue(machine.ReferenceId, out var e)
                    ? Loc.T("RegolithFeedBinHeld", "In the feed bin: {0}, not taken ({1})", e.Name, e.Why)
                    : null;
        }
    }
}
