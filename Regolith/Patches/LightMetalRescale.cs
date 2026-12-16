using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// An aluminium ingot is now 25 g (it was 100 g) and a titanium ingot 50 g, so that their bars are about the size of the game's own.
    /// A save made before that holds ingots on the old figure: on its first load every stack, printer and recycler store, kiln buffer and silo is multiplied
    /// once (aluminium by 4, titanium by 2). The sidecar says which figure a save is on. Host side.
    /// </summary>
    internal static class LightMetalRescale
    {
        public const int AluminiumFactor = 4;
        public const int TitaniumFactor = 2;
        public const int SaveMark = 1;

        /// <summary>Set while a save on the old figure is loading and has not been converted yet.</summary>
        public static bool Pending;

        private static float _since = -1f;

        private static Dictionary<int, int> Factors() => new Dictionary<int, int>
        {
            { Animator.StringToHash(ContentRegistry.AluminiumIngotName), AluminiumFactor },
            { Animator.StringToHash(ContentRegistry.TitaniumIngotName), TitaniumFactor },
        };

        public static void Tick()
        {
            if (!Pending) { _since = -1f; return; }
            if (!GameManager.RunSimulation || GameManager.GameState != Assets.Scripts.GridSystem.GameState.Running) { _since = -1f; return; }
            if (_since < 0f) _since = Time.unscaledTime;
            if (Time.unscaledTime - _since < 2f) return; // let the world finish arriving
            Pending = false;
            var factors = Factors();
            int stacks = 0, stores = 0;

            foreach (var thing in OcclusionManager.AllThings.ToList())
                if (thing is Stackable stack && factors.TryGetValue(stack.PrefabHash, out var factor) && Multiply(stack, factor)) stacks++;

            var printers = AutolatheExtras.Snapshot(); // copies: changed, then put back
            foreach (var machine in printers.Values)
                foreach (var item in machine.Keys.ToList())
                    if (factors.TryGetValue(Animator.StringToHash(item), out var factor)) { machine[item] *= factor; stores++; }
            AutolatheExtras.Restore(printers);

            foreach (var state in Kiln.Snapshot().Values)
                lock (state)
                    foreach (var buffer in new[] { state.Charges, state.Pending })
                        foreach (var hash in buffer.Keys.ToList())
                            if (factors.TryGetValue(hash, out var factor)) { buffer[hash] *= factor; stores++; }

            foreach (var silo in Silo.Snapshot().Values)
                if (factors.TryGetValue(silo.Material, out var factor)) { silo.Items *= factor; silo.Request *= factor; stores++; }

            Plugin.Log.LogInfo($"[Regolith] Save from before the lighter aluminium and titanium ingots: {stacks} stacks and {stores} machine stores converted (aluminium x{AluminiumFactor}, titanium x{TitaniumFactor}).");
        }

        private static bool Multiply(Stackable stack, int factor)
        {
            float total = (float)stack.Quantity * factor;
            if (total <= 0f) return false;
            var prefab = Prefab.Find<Stackable>(stack.PrefabHash);
            float max = (float)stack.MaxQuantity;
            stack.SetQuantity(Mathf.RoundToInt(Mathf.Min(total, max)));
            float left = total - max;
            while (left >= 1f && prefab != null)
            {
                var extra = Thing.Create<Stackable>(prefab, stack.ThingTransformPosition + Vector3.up * 0.3f, Quaternion.identity, 0L); // too many for one stack: the rest is set down beside it
                if (extra == null) break;
                float now = Mathf.Min(left, max);
                extra.SetQuantity(Mathf.RoundToInt(now));
                left -= now;
            }
            return true;
        }
    }
}
