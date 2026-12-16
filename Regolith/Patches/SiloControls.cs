using System;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Bulk Hopper's and Silo's own controls and indicators (art: Art/blender/make_silo.py; behaviour and state: SiloPatches.cs).
    ///   Discharge button: the Advanced Furnace's push button, copied onto the control panel. One press asks for one stack of what the
    ///     silo holds (State.Request = the item's stack size; it replaces any earlier request, as a logic write of Setting does).
    ///     Its click zone is a Button5, told from the emptying lever's by its collider's name.
    ///   Level bar: a lens on the panel that grows with State.Items / capacity.
    /// Both read or write the host's state; a multiplayer client sees the bar at rest.
    /// </summary>
    internal static class SiloControls
    {
        public const string ButtonZone = "RegolithDischargeZone", BarName = "RegolithLevelBar";
        private static readonly Vector3 SourceButton = new Vector3(-0.16f, 0.26f, 0.77f); // the furnace's ActivateButtonBase (machine dump)

        public static bool IsButton(Interactable i) => i != null && i.Action == InteractableType.Button5 && i.Collider != null && i.Collider.name == ButtonZone;

        /// <summary>Prefab side. <paramref name="at"/> is the button's centre on the panel face (root space; the face looks along +z).</summary>
        public static void InstallButton(Structure st, Thing furnace, Vector3 at)
        {
            try
            {
                if (st == null) return;
                var template = st.Interactables.FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (furnace == null || template == null) { Plugin.Log.LogWarning($"[Regolith] Discharge button not added to {st.PrefabName} (Advanced Furnace prefab {furnace != null}, an on/off click zone to copy settings from {template != null})."); return; }
                MachineArt.CopyParts(st, furnace, Quaternion.identity, at - SourceButton, "ActivateButtonBase", "ActivateButtonRenderer");
                var size = new Vector3(0.12f, 0.12f, 0.06f);
                var zone = new GameObject(ButtonZone);
                zone.transform.SetParent(st.transform, false);
                zone.transform.localPosition = at + new Vector3(0f, 0f, 0.02f);
                zone.layer = template.Collider.gameObject.layer; zone.tag = template.Collider.gameObject.tag;
                var box = zone.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = Vector3.zero; box.size = size;
                st.Interactables.Add(new Interactable
                {
                    Parent = st, Collider = box, Action = InteractableType.Button5, Bounds = new Bounds(Vector3.zero, size), // in the collider's own space (playbook row 37)
                    StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                });
                Plugin.Log.LogInfo($"[Regolith] Discharge button added to {st.PrefabName} at {at:0.000}, click zone {size:0.00}; interactables now {st.Interactables.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Discharge button not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Prefab side: turns the lens MachineArt.AddIndicator made (kind "SiloLevel") into a bar that grows from its foot.</summary>
        public static void InstallLevelBar(Structure st, string lensName, float fullHeight)
        {
            var lens = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == lensName);
            if (lens == null) { Plugin.Log.LogWarning($"[Regolith] Level bar not added to {st.PrefabName}: no lens '{lensName}'."); return; }
            var bar = lens.gameObject.AddComponent<SiloLevelBar>(); bar.FullHeight = fullHeight; bar.Foot = lens.localPosition.y - fullHeight * 0.5f;
        }
    }

    /// <summary>Scales its lens to the silo's fill. Empty shows a sliver, so the bar's place can be seen.</summary>
    internal class SiloLevelBar : MonoBehaviour
    {
        public float FullHeight = 0.5f, Foot;
        private Thing _machine;
        private float _shown = -1f;

        private void Start() { _machine = GetComponentInParent<Thing>(); Set(0f); }

        private void Set(float fill)
        {
            float f = Mathf.Max(0.02f, Mathf.Clamp01(fill));
            var s = transform.localScale; s.y = f; transform.localScale = s;
            var p = transform.localPosition; p.y = Foot + FullHeight * f * 0.5f; transform.localPosition = p;
        }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_machine == null || _machine.ReferenceId == 0L || !Silo.Is(_machine)) return;
            float fill;
            var st = Silo.For(_machine);
            lock (st) fill = st.Items / Mathf.Max(1f, Silo.Capacity(_machine));
            if (Mathf.Abs(fill - _shown) < 0.002f) return;
            _shown = fill; Set(fill);
        }
    }

    /// <summary>The button's click, on the nearest InteractWith at or above Recycler.</summary>
    [HarmonyPatch]
    internal static class SiloButtonInteractPatch
    {
        private static MethodBase TargetMethod()
        {
            for (var t = typeof(Recycler); t != null; t = t.BaseType)
            {
                var m = t.GetMethod("InteractWith", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (m != null) return m;
            }
            return null;
        }

        private static bool Prefix(Thing __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!SiloControls.IsButton(interactable) || !Silo.Is(__instance)) return true;
            var action = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = Loc.T("RegolithSiloDischarge", "Discharge") };
            var s = Silo.For(__instance);
            int material; float items;
            lock (s) { material = s.Material; items = s.Items; }
            var prefab = material != 0 ? Prefab.Find<Stackable>(material) : null;
            if (prefab == null || items < 0.5f) { __result = action.Fail(Loc.T("RegolithSiloNothingToDischarge", "Empty: there is nothing to discharge")); return false; }
            int stack = Mathf.Max(1, (int)prefab.MaxQuantity);
            action.AppendStateMessage(Loc.T("RegolithSiloSendsStack", "Sends one stack ({0}) out of the outlet", Mathf.Min(stack, Mathf.RoundToInt(items))));
            if (doAction && GameManager.RunSimulation) lock (s) s.Request = stack;
            __result = action.Succeed();
            return false;
        }
    }

    /// <summary>The zone would otherwise be named "Button5" in the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetContextualName))]
    internal static class SiloButtonNamePatch
    {
        private static void Postfix(Interactable interactable, ref string __result)
        {
            if (SiloControls.IsButton(interactable)) __result = Loc.T("RegolithSiloButtonName", "Discharge button");
        }
    }
}
