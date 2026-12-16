using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Electric Kiln's temperature dial (model: Art/blender/make_electrickiln.py). The heater's target was settable only by
    /// logic (TemperatureSetting, RegolithLogic.cs); this is the physical control for the same value (Kiln.State.TargetKelvin).
    ///
    /// The Advanced Furnace uses Button1..4 for its two pressure wheels, so the dial takes Button5, the only free button type. Both of its
    /// click zones (lower, raise) are Button5 interactables: the game tolerates two interactables with one action and finds the clicked one by
    /// its collider, and the two are told apart here by the collider's name. Neither is synced on join; the value itself lives in the kiln
    /// state. Not handled: sending the target to multiplayer clients (their tooltip and knob show their own copy).
    /// </summary>
    internal static class ElectricKilnDial
    {
        public const string DownName = "RegolithTempDown", UpName = "RegolithTempUp";
        public const float Min = 300f, Max = 2300f; // the same limits as the logic write
        public const float Step = 25f, FineStep = 5f;

        public static float Target(Thing kiln)
        {
            var s = Kiln.For(kiln);
            if (s.TargetKelvin > 0f) return s.TargetKelvin;
            return kiln is Assets.Scripts.Objects.Pipes.FurnaceBase furnace ? KilnTuning.DefaultTarget(Kiln.Group(furnace)) : KilnTuning.ElectricTargetKelvin;
        }

        /// <summary>Adds the knob (a child carrying &lt;knobObj&gt;.obj, modelled round its own origin) and the two click zones to the prefab.
        /// <paramref name="pivot"/> is the knob's centre on the dial face, root space; the face looks along +z.</summary>
        public static void Install(Structure st, string knobObj, Vector3 pivot)
        {
            try
            {
                if (st == null) return;
                var folder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Machines");
                var path = Path.Combine(folder, knobObj + ".obj");
                var template = st.Interactables.FirstOrDefault(i => i.Action == InteractableType.Button1 && i.Collider is BoxCollider);
                if (!File.Exists(path) || st.PaintableMaterial == null || template == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Electric Kiln dial not added (knob file {File.Exists(path)}, PaintableMaterial {st.PaintableMaterial != null}, a Button1 box collider to copy {template != null}).");
                    return;
                }
                var knob = new GameObject("RegolithTempKnob");
                knob.transform.SetParent(st.transform, false);
                knob.transform.localPosition = pivot;
                knob.layer = st.gameObject.layer;
                knob.AddComponent<MeshFilter>().sharedMesh = ItemArt.ReadObj(path, knobObj);
                knob.AddComponent<MeshRenderer>().sharedMaterial = st.PaintableMaterial;
                knob.AddComponent<KilnDial>();

                // Seen from the front, game +x is the viewer's LEFT: lower is the left half, raise the right half.
                // Each zone 0.095 wide (they were 0.07, too narrow to hit easily). Together
                // they span x 0.049..0.239 about the dial; the gauge beside it ends at x -0.028 and the console's edge is at 0.25.
                var size = new Vector3(0.095f, 0.19f, 0.12f); // deep, and moved forward below, so the zone stands proud of the console face: the pointer meets it before any collider behind it (the raise zone answered only over part of its box)
                foreach (var (name, dx) in new[] { (DownName, 0.0475f), (UpName, -0.0475f) })
                {
                    // A fresh object with ONE box, layer and tag copied from the button. The zones used to be copies of the whole button object, which carries
                    // whatever else sits on it (other colliders, children); those absorbed the pointer, so the raise zone only answered over part of its box and the
                    // lower zone over more than its own (on every machine with a temperature dial). The field dial and the silo button are made this way.
                    var go = new GameObject(name);
                    go.transform.SetParent(st.transform, false);
                    go.transform.localPosition = pivot + new Vector3(dx, 0f, 0.035f);
                    go.layer = template.Collider.gameObject.layer; go.tag = template.Collider.gameObject.tag;
                    var box = go.AddComponent<BoxCollider>();
                    box.isTrigger = true; box.center = Vector3.zero; box.size = size;
                    st.Interactables.Add(new Interactable
                    {
                        Parent = st, Collider = box, Action = InteractableType.Button5, Bounds = new Bounds(Vector3.zero, size), // in the collider's OWN space (decompiled Interactable.GetSelection): given root-space coordinates, the highlight box hung in the sky
                        StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                    });
                }
                Plugin.Debug($"Electric Kiln dial added: knob at {pivot:0.000}, click zones {size:0.00} either side; copied from '{template.Collider.name}' (its bounds {template.Bounds.center:0.000}/{template.Bounds.size:0.000}, collider local {template.Collider.transform.localPosition:0.000}); interactables now {st.Interactables.Count}.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[Regolith] Electric Kiln dial not added: {e.GetType().Name}: {e.Message}");
            }
        }
    }

    /// <summary>Turns the knob to the kiln's target: from the viewer's lower left (minimum) over the top to the lower right (maximum).
    /// The same rule as dial_dir() in make_electrickiln.py, which places the scale marks.</summary>
    internal class KilnDial : MonoBehaviour
    {
        private Thing _kiln;
        private float _shown = -1f;

        private void Start() { _kiln = GetComponentInParent<Thing>(); }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_kiln == null || _kiln.ReferenceId == 0L) return; // the prefab and the placement ghost have no state
            float target = ElectricKilnDial.Target(_kiln);
            if (Mathf.Approximately(target, _shown)) return;
            _shown = target;
            float a = (135f - 270f * Mathf.InverseLerp(ElectricKilnDial.Min, ElectricKilnDial.Max, target)) * Mathf.Deg2Rad;
            transform.localRotation = Quaternion.FromToRotation(Vector3.up, new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f));
        }
    }

    [HarmonyPatch(typeof(AdvancedFurnace), nameof(AdvancedFurnace.InteractWith))]
    internal static class ElectricKilnDialInteractPatch
    {
        private static bool Prefix(AdvancedFurnace __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (interactable == null || interactable.Action != InteractableType.Button5 || !Kiln.IsElectric(__instance)) return true;
            bool up = interactable.Collider != null && interactable.Collider.name == ElectricKilnDial.UpName;
            float now = ElectricKilnDial.Target(__instance);
            var action = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = (up ? GameStrings.GlobalIncrease : GameStrings.GlobalDecrease).AsString() };
            action.AppendStateMessage(Loc.T("RegolithKilnDialTarget", "Target temperature {0:0} K ({1:0} C)", now, now - 273.15f));

            var labeller = interaction.SourceSlot != null ? interaction.SourceSlot.Get() as Labeller : null;
            if (labeller != null)
            {
                action.ActionMessage = ActionStrings.Set;
                action.AppendStateMessage(GameStrings.DeviceManualInputWindow);
                if (!labeller.OnOff) { __result = action.Fail(GameStrings.DeviceNotOn); return false; }
                if (!labeller.IsOperable) { __result = action.Fail(GameStrings.DeviceNoPower); return false; }
                if (doAction) labeller.Set(__instance, LogicType.TemperatureSetting);
                __result = action.Succeed();
                return false;
            }

            action.AppendStateMessage(GameStrings.HoldForSmallIncrements, Localization.QuantityModifierKey);
            action.AppendStateMessage(GameStrings.UseLabelerToSet);
            if (doAction && GameManager.RunSimulation)
            {
                float step = interaction.AltKey ? ElectricKilnDial.FineStep : ElectricKilnDial.Step;
                var s = Kiln.For(__instance);
                lock (s) s.TargetKelvin = Mathf.Clamp(now + (up ? step : -step), ElectricKilnDial.Min, ElectricKilnDial.Max);
            }
            __result = action.Succeed();
            return false;
        }
    }

    /// <summary>The dial's two zones would otherwise be named "Button5" in the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetContextualName))]
    internal static class ElectricKilnDialNamePatch
    {
        private static void Postfix(Thing __instance, Interactable interactable, ref string __result)
        {
            if (interactable != null && interactable.Action == InteractableType.Button5 && Kiln.IsElectric(__instance)) __result = Loc.T("RegolithKilnDialName", "Temperature");
        }
    }
}
