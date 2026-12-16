using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The Oxygen Candle Burner on the Beacon's body: the model (Art/Structures/OxygenCandle.obj, 0.40 x 0.50 x 0.805 m, z 0 the face it stands on, standing off toward +z, as the
    /// beacon's own mesh does) replaces the beacon's mesh; the beacon's power and data connections go; its one click zone (the on/off switch) becomes the igniter, moved to the top of the burner.
    /// PROBE: none of this has been seen in game; the beacon is an electrical Diode that is also a tracked beacon (Patches/OxygenCandlePatches.cs takes it off that list).
    /// </summary>
    internal static class OxygenCandleArt
    {
        private static string Folder => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Art", "Structures");

        public static void Apply(List<Thing> sources, Structure st)
        {
            try
            {
                if (st is SmallGrid grid)
                    foreach (var c in grid.OpenEnds.ToList()) MachineArt.RemoveConnection(st, c.ConnectionType.ToString(), c.ConnectionRole.ToString());
                // the model in place of the beacon's own (one material, our texture)
                var body = st.GetComponent<MeshFilter>();
                if (body == null) { Plugin.Log.LogWarning("[Regolith] Oxygen candle: the beacon clone has no body mesh on its root."); return; }
                body.sharedMesh = ItemArt.ReadObj(Path.Combine(Folder, "OxygenCandle.obj"), "OxygenCandle");
                var renderer = st.GetComponent<MeshRenderer>();
                ContentRegistry.TintForArt(st.gameObject);
                if (renderer != null && renderer.sharedMaterials.Length > 1) renderer.sharedMaterials = new[] { renderer.sharedMaterials[0] };
                var tex = Path.Combine(Folder, "tex_oxygencandle.png");
                if (File.Exists(tex)) ItemArt.ApplyTexture(st, tex);
                MachineArt.Hide(st, "SwitchOnOff");
                // the igniter: the beacon's own click zone, now Activate, on top of the burner
                var zone = st.Interactables.FirstOrDefault(i => i != null && i.Collider != null && i.Action == InteractableType.OnOff);
                if (zone != null)
                {
                    zone.Action = InteractableType.Activate;
                    zone.Collider.transform.localPosition = new Vector3(0f, 0f, 0.78f);
                    if (zone.Collider is BoxCollider box) { box.center = Vector3.zero; box.size = new Vector3(0.14f, 0.14f, 0.10f); }
                    zone.Bounds = new Bounds(Vector3.zero, new Vector3(0.14f, 0.14f, 0.10f));
                    Plugin.Log.LogInfo($"[Regolith] Oxygen candle burner: igniter zone '{zone.Collider.name}' at (0.00, 0.00, 0.78).");
                }
                else Plugin.Log.LogWarning("[Regolith] Oxygen candle burner: the beacon has no on/off click zone to make the igniter from.");
                // the wreck, drawn in the same frame (no remap), and the placement ghost from the body
                StructureArt.LastMap = v => v;
                StructureArt.AddWreck(st, "OxygenCandle");
                MachineArt.GhostFromBody(st);
                Plugin.Log.LogInfo($"[Regolith] Oxygen candle burner on {st.GetType().Name}: bounds {st.Bounds.center:0.00} size {st.Bounds.size:0.00}; connections {(st is SmallGrid g2 ? g2.OpenEnds.Count : -1)}.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] Oxygen candle art failed: {e.GetType().Name}: {e.Message}"); }
        }
    }
}
