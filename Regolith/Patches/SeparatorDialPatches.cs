using Assets.Scripts.UI;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Magnetic Separator's Field dial (art: Art/blender/make_separator.py). The physical control for the value logic Setting reads
    /// and writes (MagneticSeparator.Field / SetField, 10 to 100 %). The same pattern as the Electric Kiln's dial: a turning knob and two
    /// Button5 click zones (lower, raise) told apart by their colliders' names. Button5 is also the Trommel's emptying lever on this
    /// body class, which is recognised by its own collider name, so the two do not meet.
    /// The knob follows the host's value; a multiplayer client sees it at rest.
    /// </summary>
    internal static class SeparatorDial
    {
        public const string DownName = "RegolithFieldDown", UpName = "RegolithFieldUp", KnobName = "RegolithFieldKnob";
        public const float Min = 10f, Max = 100f, Step = 5f, FineStep = 1f;

        public static bool IsZone(Interactable i) => i != null && i.Action == InteractableType.Button5 && i.Collider != null && (i.Collider.name == DownName || i.Collider.name == UpName);

        /// <summary>Adds the knob (a child carrying &lt;knobObj&gt;.obj, modelled round its own origin) and the two click zones to the prefab.
        /// <paramref name="pivot"/> is the knob's centre on the dial face, root space; the face looks along +z.</summary>
        public static void Install(Structure st, string knobObj, Vector3 pivot)
        {
            try
            {
                if (st == null) return;
                var folder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Machines");
                var path = Path.Combine(folder, knobObj + ".obj");
                var template = st.Interactables.FirstOrDefault(i => i != null && i.Action == InteractableType.OnOff && i.Collider != null);
                if (!File.Exists(path) || st.PaintableMaterial == null || template == null)
                {
                    Plugin.Log.LogWarning($"[Regolith] Field dial not added to {st.PrefabName} (knob file {File.Exists(path)}, PaintableMaterial {st.PaintableMaterial != null}, an on/off click zone to copy settings from {template != null}).");
                    return;
                }
                var knob = new GameObject(KnobName);
                knob.transform.SetParent(st.transform, false);
                knob.transform.localPosition = pivot;
                knob.layer = st.gameObject.layer;
                knob.AddComponent<MeshFilter>().sharedMesh = ItemArt.ReadObj(path, knobObj);
                knob.AddComponent<MeshRenderer>().sharedMaterial = st.PaintableMaterial;
                knob.AddComponent<SeparatorDialKnob>();

                // Seen from the front, game +x is the viewer's LEFT: lower is the left half, raise the right half (as on the Electric Kiln).
                var size = new Vector3(0.095f, 0.17f, 0.12f); // deep and forward, so the zone stands proud of the panel face
                foreach (var (name, dx) in new[] { (DownName, 0.0475f), (UpName, -0.0475f) })
                {
                    var zone = new GameObject(name);
                    zone.transform.SetParent(st.transform, false);
                    zone.transform.localPosition = pivot + new Vector3(dx, 0f, 0.035f);
                    zone.layer = template.Collider.gameObject.layer; zone.tag = template.Collider.gameObject.tag;
                    var box = zone.AddComponent<BoxCollider>(); box.isTrigger = true; box.center = Vector3.zero; box.size = size;
                    st.Interactables.Add(new Interactable
                    {
                        Parent = st, Collider = box, Action = InteractableType.Button5, Bounds = new Bounds(Vector3.zero, size), // in the collider's own space (playbook row 37)
                        StringKey = "", JoinInProgressSync = false, CanKeyInteract = false, Layer = template.Layer, KeyMap = "",
                    });
                }
                Plugin.Log.LogInfo($"[Regolith] Field dial added to {st.PrefabName}: knob at {pivot:0.000}, click zones {size:0.000} either side; interactables now {st.Interactables.Count}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Field dial not added to {st?.PrefabName}: {e.GetType().Name}: {e.Message}"); }
        }
    }

    /// <summary>Turns the knob to the field setting: from the viewer's lower left (10 %) over the top to the lower right (100 %).
    /// The same rule as dial_dir() in make_separator.py, which places the scale marks.</summary>
    internal class SeparatorDialKnob : MonoBehaviour
    {
        private Thing _machine;
        private float _shown = -1f;

        private void Start() { _machine = GetComponentInParent<Thing>(); }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose
            if (_machine == null || _machine.ReferenceId == 0L) return; // the prefab and the placement ghost have no state
            float field = MagneticSeparator.Field(_machine);
            if (Mathf.Approximately(field, _shown)) return;
            _shown = field;
            float a = (135f - 270f * Mathf.InverseLerp(SeparatorDial.Min, SeparatorDial.Max, field)) * Mathf.Deg2Rad;
            transform.localRotation = Quaternion.FromToRotation(Vector3.up, new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f));
        }
    }

    /// <summary>The click, on the nearest InteractWith at or above Sorter.</summary>
    [HarmonyPatch]
    internal static class SeparatorDialInteractPatch
    {
        private static MethodBase TargetMethod()
        {
            for (var t = typeof(Sorter); t != null; t = t.BaseType)
            {
                var m = t.GetMethod("InteractWith", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (m != null) return m;
            }
            return null;
        }

        private static bool Prefix(Thing __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result)
        {
            if (!SeparatorDial.IsZone(interactable) || !MagneticSeparator.Is(__instance)) return true;
            bool up = interactable.Collider.name == SeparatorDial.UpName;
            float now = MagneticSeparator.Field(__instance);
            var action = new Thing.DelayedActionInstance { Duration = 0f, ActionMessage = (up ? GameStrings.GlobalIncrease : GameStrings.GlobalDecrease).AsString() };
            action.AppendStateMessage(Loc.T("RegolithSepDialField", "Field {0:0} %: {1}", now, MagneticSeparator.Describe(now)));

            var labeller = interaction.SourceSlot != null ? interaction.SourceSlot.Get() as Labeller : null;
            if (labeller != null)
            {
                action.ActionMessage = ActionStrings.Set;
                action.AppendStateMessage(GameStrings.DeviceManualInputWindow);
                if (!labeller.OnOff) { __result = action.Fail(GameStrings.DeviceNotOn); return false; }
                if (!labeller.IsOperable) { __result = action.Fail(GameStrings.DeviceNoPower); return false; }
                if (doAction && labeller.ParentSlot != null && labeller.ParentSlot.Parent.HasAuthority
                    && InputWindow.ShowInputPanel(string.Format(InterfaceStrings.SetThingValue, __instance.DisplayName), now.ToString("0"), __instance, labeller, 32))
                {
                    // the game's own Labeller input takes only an ISetable, which the Sorter this is built on is not
                    var target = __instance;
                    InputWindow.OnSubmit += (string input, string input2) =>
                    {
                        if (!double.TryParse(input, out var percent)) return;
                        if (GameManager.RunSimulation) MagneticSeparator.SetField(target, (float)percent);
                        else new Assets.Scripts.Networking.SetLogicFromClient { LogicId = target.ReferenceId, LogicType = LogicType.Setting, Value = percent }.SendToServer();
                    };
                }
                __result = action.Succeed();
                return false;
            }

            action.AppendStateMessage(GameStrings.HoldForSmallIncrements, Localization.QuantityModifierKey);
            action.AppendStateMessage(GameStrings.UseLabelerToSet);
            if (doAction && GameManager.RunSimulation)
                MagneticSeparator.SetField(__instance, now + (interaction.AltKey ? SeparatorDial.FineStep : SeparatorDial.Step) * (up ? 1f : -1f));
            __result = action.Succeed();
            return false;
        }
    }

    /// <summary>The dial's two zones would otherwise be named "Button5" in the tooltip.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.GetContextualName))]
    internal static class SeparatorDialNamePatch
    {
        private static void Postfix(Interactable interactable, ref string __result)
        {
            if (SeparatorDial.IsZone(interactable)) __result = Loc.T("RegolithSepDialName", "Field strength");
        }
    }
}
