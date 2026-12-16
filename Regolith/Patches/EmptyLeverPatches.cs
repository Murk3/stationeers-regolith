using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The emptying lever on the machines whose vanilla body has no Open lever (Rock Crusher, Trommel, Leach Tank, Precast Plant). Emptying
    /// (RegolithPurge) could be asked of them only by a logic write of Open; the two kilns and the Crystalliser have the game's own lever.
    /// The lever is the Evaporation Chamber's Open lever, copied onto the machine; pulling it does what writing Open = 1 does, pulling it
    /// again while the machine is emptying stops it. It stands up while the machine empties and drops back when it is done.
    ///
    /// These bodies have no Open interactable, and adding a real one would bring the vanilla door behaviour of each class with it, so the
    /// click zone is a Button5 (free on all three body classes), recognised here by its collider's name, as the Electric Kiln's dial is.
    /// The lever's position follows the host's state; a multiplayer client sees it at rest.
    /// </summary>
    internal static class EmptyLever
    {
        public const string ZoneName = "RegolithEmptyLeverZone", LeverName = "RegolithLeverOpen";
        private static readonly Vector3 SourcePivot = new Vector3(-0.29f, 0.58f, 0.23f);   // the chamber's LeverOpen object (machine dump)
        private static readonly Vector3 SourceCentre = new Vector3(-0.1715f, 0.636f, 0.233f); // its mesh: x -0.314..-0.029, y 0.576..0.696
        private static readonly Vector3 SourceGrip = new Vector3(-0.0545f, 0.636f, 0.2335f);  // its grip (the striped upright at the free end): x -0.080..-0.029, y 0.576..0.696, z 0.215..0.252
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();

        /// <summary>Prefab side. <paramref name="shift"/> moves the chamber's lever to its place on this machine (root space; the face it
        /// stands on looks along +z, as the chamber's console does).</summary>
        public static void Install(Structure st, Thing chamber, Vector3 shift)
        {
            try
            {
                if (st == null) return;
                var template = st.Interactables.FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (chamber == null || template == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Emptying lever not added to {st.PrefabName} (Evaporation Chamber prefab {chamber != null}, an on/off click zone to copy settings from {template != null}).");
                    return;
                }
                MachineArt.CopyParts(st, chamber, Quaternion.identity, shift, "LeverOpen");
                var lever = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == LeverName);
                if (lever == null) { Plugin.Log.LogWarning($"[Regolith] Emptying lever not added to {st.PrefabName}: the copied lever was not found."); return; }
                lever.gameObject.AddComponent<EmptyLeverMotion>();

                // The click zone is the GRIP (the end that sticks out), not the whole lever, and it rides on the lever.
                // It is placed in the machine's frame first and then made a child of the lever keeping that place, so it does not matter
                // how the copied lever's own axes are turned; from then on it swings with the lever.
                var size = new Vector3(0.09f, 0.15f, 0.07f);
                var zone = new GameObject(ZoneName);
                zone.transform.SetParent(st.transform, false);
                zone.transform.localPosition = SourceGrip + shift;
                zone.transform.localRotation = Quaternion.identity;
                zone.transform.SetParent(lever, true);
                zone.layer = template.Collider.gameObject.layer; zone.tag = template.Collider.gameObject.tag;
                var box = zone.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = Vector3.zero; box.size = size;
                st.Interactables.Add(new Interactable
                {
                    Parent = st, Collider = box, Action = InteractableType.Button5, Bounds = new Bounds(Vector3.zero, size), // in the collider's own space (row 37)
                    StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                });
                Plugin.Log.LogInfo($"[Regolith] Emptying lever added to {st.PrefabName}: pivot {SourcePivot + shift:0.000}, click zone on the grip at {SourceGrip + shift:0.000} size {size:0.00}, riding on the lever (local {zone.transform.localPosition:0.000}, lever scale {lever.localScale:0.00}, lever rotation {lever.localEulerAngles:0}); interactables now {st.Interactables.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Emptying lever not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>The click: patched onto the nearest InteractWith at or above each body class.</summary>
        public static void InstallPatches(Harmony harmony)
        {
            foreach (var type in new[] { typeof(Recycler), typeof(Sorter), typeof(WaterPurifier), typeof(Battery) })
                for (var t = type; t != null; t = t.BaseType)
                {
                    var method = t.GetMethod("InteractWith", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (method == null) continue;
                    if (Patched.Add(method))
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(EmptyLever).GetMethod(nameof(InteractPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                    break;
                }
            Plugin.Log.LogInfo($"[Regolith] Emptying lever clicks installed on {Patched.Count} methods ({string.Join(", ", Patched.Select(m => m.DeclaringType.Name))}).");
        }

        public static bool IsZone(Interactable i) => i != null && i.Action == InteractableType.Button5 && i.Collider != null && i.Collider.name == ZoneName;

        private static bool InteractPrefix(Thing __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!IsZone(interactable) || !RegolithLogic.Emptiable(__instance)) return true;
            bool emptying = RegolithPurge.IsOpen(__instance);
            var action = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = emptying ? Loc.T("RegolithLeverStopEmptying", "Stop emptying") : Loc.T("RegolithLeverEmpty", "Empty") };
            action.AppendStateMessage(emptying ? Loc.T("RegolithLeverEmptying", "Emptying") : Loc.T("RegolithLeverSendsAll", "Empties through the outlet"));
            if (doAction && GameManager.RunSimulation)
            {
                if (emptying) RegolithPurge.Cancel(__instance); else RegolithPurge.Request(__instance);
            }
            __result = action.Succeed();
            return false;
        }
    }

    /// <summary>The zone would otherwise be named "Button5" in the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetContextualName))]
    internal static class EmptyLeverNamePatch
    {
        private static void Postfix(Interactable interactable, ref string __result)
        {
            if (EmptyLever.IsZone(interactable)) __result = Loc.T("RegolithLeverName", "Emptying lever");
        }
    }

    /// <summary>Swings the copied lever out from the face about its pivot (its own origin) while its machine is emptying.</summary>
    internal class EmptyLeverMotion : MonoBehaviour
    {
        // The lever swings out from the face about an upright axis through its pivot, a quarter turn, until it points straight out. (An earlier version
        // tipped 15 degrees in the plane of the face and went the wrong way: +15 about the lever's own z went DOWN, so the copied lever's own axes are turned
        // half round from the machine's.) The turn is made in the MACHINE's frame, not the lever's own, so the direction does not depend on how the copied
        // part happens to be turned: about +y, minus 90 degrees takes the handle end from +x (the viewer's left of the pivot) round to +z (out of the face).
        public float Degrees = -90f;
        private Thing _machine;
        private Quaternion _rest;
        private float _open;

        private void Start() { _machine = GetComponentInParent<Thing>(); _rest = transform.localRotation; }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_machine == null || _machine.ReferenceId == 0L) return;
            float target = RegolithPurge.IsOpen(_machine) ? 1f : 0f;
            if (Mathf.Approximately(_open, target)) return;
            _open = Mathf.MoveTowards(_open, target, Time.deltaTime / 0.35f);
            // The lever is a direct child of the machine's root, so this is the root's frame. The swing out is the only turn: the handle stays upright all the way.
            // (A half roll about the bar, added to match what looked like a hanging handle on the game's own open lever, twisted the handle upside down and was removed.)
            transform.localRotation = Quaternion.AngleAxis(Degrees * _open, Vector3.up) * _rest;
        }
    }
}
