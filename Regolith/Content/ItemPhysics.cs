using System.Collections.Generic;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Makes loose material (Sand, Gravel, Tailings) behave like loose material: smaller than an ore chunk, and it
    /// slumps where it lands instead of rolling downhill. The game resets item scale to 1 whenever an item leaves
    /// a slot and rewrites angular drag every physics tick, so a prefab-only change would not last; the patches
    /// below reapply it.
    /// </summary>
    internal static class ItemPhysics
    {
        internal struct Look
        {
            public float Scale;        // world size relative to an ore chunk
            public float Drag;         // linear drag on the rigid body
            public float AngularDrag;  // floor for angular drag, applied every tick
        }

        private static readonly Dictionary<int, Look> ByHash = new Dictionary<int, Look>();
        private static PhysicMaterial _grippy;

        public static bool TryGet(int prefabHash, out Look look) => ByHash.TryGetValue(prefabHash, out look);

        /// <summary>Apply to a prefab clone (inactive, so no Awake has run yet) and remember it for the patches.</summary>
        public static void Setup(Thing thing, Look look)
        {
            ByHash[thing.PrefabHash] = look;

            var t = thing.gameObject.transform;
            t.localScale = Vector3.one * look.Scale;

            var body = thing.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.mass = Mathf.Max(0.01f, body.mass * look.Scale * look.Scale * look.Scale);
                body.drag = look.Drag;
                body.angularDrag = look.AngularDrag;
            }

            if (_grippy == null)
            {
                _grippy = new PhysicMaterial("regolith_grippy")
                {
                    dynamicFriction = 1.0f,
                    staticFriction = 1.2f,
                    bounciness = 0f,
                    frictionCombine = PhysicMaterialCombine.Maximum,
                    bounceCombine = PhysicMaterialCombine.Minimum,
                };
            }
            foreach (var c in thing.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) c.sharedMaterial = _grippy;
        }
    }

    /// <summary>The game sets scale back to 1 when an item is dropped or leaves a slot; put ours back.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.OnChildExitInventory))]
    internal static class ItemExitInventoryPatch
    {
        private static void Postfix(DynamicThing previousChild)
        {
            if (previousChild != null && ItemPhysics.TryGet(previousChild.PrefabHash, out var look))
                previousChild.ThingTransform.localScale = Vector3.one * look.Scale;
        }
    }

    /// <summary>
    /// The green highlight box under the cursor is drawn from Thing.Bounds at a fixed size: the game does not apply the item's scale to it
    /// (decompiled Thing.GetSelection). So when anything resizes an item after it is made (the Stack Scale mod, by stack size) the box no
    /// longer fits: on a small stack of Stone it was far off. For our items the box follows the item's present scale relative to its prefab's.
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetSelection), new System.Type[0])]
    internal static class ItemHighlightScalePatch
    {
        private static void Postfix(Thing __instance, SelectionInstance __result)
        {
            if (__result == null || !(__instance is DynamicThing item) || item.ParentSlot != null) return;
            var name = __instance.PrefabName;
            if (name == null || !(name.StartsWith("ItemRegolith") || name.StartsWith("ItemKitRegolith"))) return;
            var src = __instance.SourcePrefab;
            if (src == null || __instance.ThingTransform == null) return;
            float was = src.transform.localScale.x;
            if (was <= 0f) return;
            float ratio = __instance.ThingTransform.localScale.x / was;
            if (Mathf.Abs(ratio - 1f) < 0.01f) return;
            var b = __result.Bounds;
            __result.Bounds = new Bounds(b.center * ratio, b.size * ratio);
        }
    }

    /// <summary>
    /// Angular drag is rewritten from atmosphere density every physics tick (0.2 in vacuum), which lets round items
    /// roll for ever. OnThreadUpdate computes the value, so raise it there for our items.
    /// </summary>
    [HarmonyPatch(typeof(DynamicThing), nameof(DynamicThing.OnThreadUpdate))]
    internal static class ItemAngularDragPatch
    {
        private static readonly AccessTools.FieldRef<DynamicThing, float> AngularDrag =
            AccessTools.FieldRefAccess<DynamicThing, float>("_angularDrag");

        private static void Postfix(DynamicThing __instance)
        {
            if (ItemPhysics.TryGet(__instance.PrefabHash, out var look) && AngularDrag(__instance) < look.AngularDrag)
                AngularDrag(__instance) = look.AngularDrag;
        }
    }
}
