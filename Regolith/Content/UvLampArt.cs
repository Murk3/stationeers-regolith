using System.Linq;
using UnityEngine;
using Assets.Scripts.Objects;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the UV Ozone Lamp (Art/blender/make_uvlamp.py): a reflector trough, wire guard and end caps on the long tube light's footprint. The root mesh is replaced
    /// (the power and data tab is kept from the donor), the Bulb mesh is replaced by the lit tube; nodes, colliders and lights are the donor's. The body is fixed colour (the donor's
    /// is too); the paint colours the Bulb, whose light is set violet in code (Patches/OzonePatches.cs).
    /// </summary>
    internal static class UvLampArt
    {
        public static void Apply(Structure st)
        {
            if (st == null) return;
            if (st.PaintableMaterial == null)
            {
                // The body replacement needs the structure's paint material to tell its slots apart: the Bulb's colour-atlas material is the one the donor paints.
                var bulb = st.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Bulb");
                var white = bulb?.sharedMaterials.FirstOrDefault(m => m != null && m.name == "ColorWhite");
                if (white != null) st.PaintableMaterial = white;
                Plugin.Log.LogInfo($"[Regolith] UV lamp: the donor had no PaintableMaterial; set to {(white != null ? white.name : "nothing (Bulb material not found)")}.");
            }
            var tab = new Bounds(); tab.SetMinMax(new Vector3(-0.04f, -0.255f, -0.036f), new Vector3(0.04f, -0.012f, 0.056f));
            MachineArt.ReplaceMeshes(st, "UvLamp_Body", new[] { tab }, null, null, ("Bulb", "UvLamp_Bulb"));
            // The tube and the light come from the paint colour (the game lights a lamp with its swatch's light colour): start purple, not white.
            var purple = Assets.Scripts.GameManager.GetColorSwatch("ColorPurple");
            if (purple != null && purple.Normal != null) MachineArt.SetDefaultColour(st, purple.Normal);
            else Plugin.Log.LogWarning("[Regolith] UV lamp: no colour swatch called ColorPurple; the tube stays white (the lamp component still sets the light's colour).");
            MachineArt.GhostFromBody(st);   // the placement ghost was still the donor's long light
        }
    }
}
