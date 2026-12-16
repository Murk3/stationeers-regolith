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
    /// Every foundation size is now built from the one Block kit, chosen with the mouse wheel. The old one-per-size kits are no longer cast; any left in a save (or taken from the
    /// creative menu) turns into the same number of Block kits, one per cell. Host side; each old kit sees to itself, so nothing searches for them.
    /// </summary>
    internal static class LegacyBlockKits
    {
        private static Dictionary<int, (string Block, int Cells)> _old;

        private static Dictionary<int, (string Block, int Cells)> Old
        {
            get
            {
                if (_old != null) return _old;
                _old = new Dictionary<int, (string, int)>();
                foreach (var marscrete in new[] { false, true })
                    foreach (var (across, along) in ContentRegistry.BlockSizes)
                        _old[Animator.StringToHash(ContentRegistry.BlockKitName(marscrete, across, along))] =
                            (marscrete ? ContentRegistry.MarscreteBlockKitName : ContentRegistry.ConcreteBlockKitName, across * along);
                return _old;
            }
        }

        /// <summary>Called for each prefab at registration; only the old kits get the watcher.</summary>
        public static void Attach(Thing prefab)
        {
            if (prefab is Stackable && prefab.PrefabName != null && Old.ContainsKey(Animator.StringToHash(prefab.PrefabName)) && prefab.GetComponent<LegacyBlockKitWatch>() == null)
                prefab.gameObject.AddComponent<LegacyBlockKitWatch>();
        }

        public static void Check(Stackable kit)
        {
            if (Old.TryGetValue(kit.PrefabHash, out var into)) Convert(kit, into.Block, into.Cells);
        }

        private static void Convert(Stackable kit, string blockName, int cells)
        {
            var prefab = Prefab.Find<Stackable>(Animator.StringToHash(blockName));
            if (prefab == null) return;
            int blocks = Mathf.Max(1, (int)kit.Quantity) * cells;
            var slot = kit.ParentSlot;
            var at = kit.ThingTransformPosition;
            string name = kit.PrefabName;
            OnServer.Destroy(kit);
            for (int left = blocks; left > 0;)
            {
                var made = Thing.Create<Stackable>(prefab, at + Vector3.up * 0.2f, Quaternion.identity, 0L);
                if (made == null) return;
                int stack = Mathf.Min(left, made.MaxQuantity);
                made.SetQuantity(stack);
                left -= stack;
                if (slot != null && slot.Get() == null) OnServer.MoveToSlot(made, slot);
            }
            Plugin.Log.LogInfo($"[Regolith] {name} turned into {blocks} x {blockName}.");
        }
    }

    internal class LegacyBlockKitWatch : MonoBehaviour
    {
        private float _next;
        private void OnEnable() { _next = Time.time + 2f; }
        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 2f;
            if (!GameManager.RunSimulation) return;
            var kit = GetComponent<Stackable>();
            if (kit == null || kit.ReferenceId == 0L || kit.IsBeingDestroyed) return;
            enabled = false;
            LegacyBlockKits.Check(kit);
        }
    }
}
