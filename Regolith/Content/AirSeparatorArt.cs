using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Trace Gas Capture, second design (Art/blender/make_airseparator.py; playbook Art/MACHINE-ART.md; wiring note Art/review/trace_gas_capture_wiring.md): one ribbed dome on a louvred plinth, built on the Filtration machine's class.
    /// Kept from the donor's mesh: its front fascia (console and filter pockets), cut to a window in the dome's front cheek, and its data and power plates, moved back 0.5 m. Kept unchanged: screen, sliding panel, switch, buttons, slots.
    /// Call Apply on a clone of StructureFiltration. Positions are in the machine's root frame (x right, y up, z forward).
    /// The body stands on the floor (machine origin y 0) and is 1.46 m tall at the mouth.
    ///   intake mouth     the whole +x end: centre (0.70, 0.76, -0.2475), facing +x; closed round the fan, a full grille in front
    ///   filtered outlet  the donor's Pipe/Output, MOVED: (-0.82, 0, 0) facing +x, pipe cell (-1.0, 0, 0), the floor row: green tab
    ///   waste outlet     the donor's Pipe/Waste, MOVED: (-0.82, 0, -0.5) facing +x, pipe cell (-1.0, 0, -0.5), the floor row: orange tab
    ///   power, data      the donor's, MOVED back 0.5 with their plates: (0.5, 0, -0.86) and (0, 0, -0.86), cells (0.5, 0, -1.0) and (0, 0, -1.0)
    ///   gas input        REMOVED (MachineArt.RemoveConnection), as in the first design
    /// Cells: 3 x 2 small cells, x -0.75..0.75, z -0.75..0.25, rows y 0 to 1.5 (no cells given back).
    /// Paintable: the hood, both cheeks, the face panel, the flanges, and what paints of the kept fascia. Fixed: everything else.
    /// </summary>
    internal static class AirSeparatorArt
    {
        /// <summary>Centre of the intake mouth and the way it faces, root space.</summary>
        public static readonly Vector3 MouthCentre = new Vector3(0.70f, 0.76f, -0.2475f);
        public static readonly Vector3 MouthFacing = Vector3.right;
        /// <summary>The fan's pivot, root space; it turns about x.</summary>
        public static readonly Vector3 FanPivot = new Vector3(0.655f, 0.76f, -0.2475f);

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            // Body. Kept (FASCIA, PLATES in the script): the donor's front fascia, cut away left of, above and right of the window in the front cheek (x -0.185..0.685, to y 0.885), and the two plates with the sides of their blocks, moved back 0.5 to the
            // plinth's back face. The rest of the donor's mesh goes, with its three pipe sockets.
            var plates = new[] { Box(-0.07f, 0.07f, -0.06f, 0.13f, -0.30f, -0.20f), Box(0.43f, 0.57f, -0.06f, 0.13f, -0.30f, -0.20f) };
            var back = new Vector3(0f, 0f, -0.5f);
            MachineArt.MoveVanilla = new[] { (plates[0], back), (plates[1], back) };
            MachineArt.CutVanilla = new[] { Box(-0.40f, -0.185f, 0f, 1.2f, 0f, 0.40f), Box(-0.40f, 0.90f, 0.885f, 1.2f, 0f, 0.40f), Box(0.685f, 0.90f, 0f, 1.2f, 0f, 0.40f) };
            MachineArt.ReplaceMeshes(st, "AirSeparator_Body", new[] { Box(-0.23f, 0.73f, 0.13f, 0.945f, 0.09f, 0.30f), plates[0], plates[1] }, null, null);
            // The donor's two small cowl fans are separate objects; they would now turn unseen inside the hood.
            MachineArt.Hide(st, "Fan1", "Fan2");

            // Connections. The gas input goes. Both outlets move to the -x end of the plinth, side by side on the floor row; data and power move back with their plates.
            MachineArt.RemoveConnection(st, "Pipe", "Input");
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(-0.82f, 0f, 0f), Vector3.right);
            MachineArt.MoveConnection(st, "Pipe", "Waste", new Vector3(-0.82f, 0f, -0.5f), Vector3.right);
            MachineArt.MoveConnection(st, "Data", "None", new Vector3(0f, 0f, -0.86f), Vector3.forward);
            MachineArt.MoveConnection(st, "Power", "None", new Vector3(0.5f, 0f, -0.86f), Vector3.forward);
            if (st is SmallGrid grid)
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} connections after the art: {string.Join("; ", System.Linq.Enumerable.Select(grid.OpenEnds, c => c == null ? "none" : $"{c.ConnectionType}/{c.ConnectionRole} {(c.Transform != null ? st.transform.InverseTransformPoint(c.Transform.position).ToString("0.00") : "no transform")}"))}.");

            // The fan: the vanilla Powered Vent Large turns its fan by script at 360 degrees a second while on and powered; so does this.
            MachineArt.AddSpinner(st, "AirSeparator_Fan", FanPivot, Vector3.right, 360f);

            // Collision in the machine's shape: the plinth, then the quarter drum in three steps down from the mouth, and the tail.
            MachineArt.SetCollision(st, Box(-0.75f, 0.75f, 0f, 0.14f, -0.708f, 0.25f), Box(0.20f, 0.74f, 0.14f, 1.44f, -0.70f, 0.205f), Box(-0.25f, 0.20f, 0.14f, 1.28f, -0.70f, 0.205f),
                Box(-0.60f, -0.25f, 0.14f, 0.95f, -0.70f, 0.205f), Box(-0.72f, -0.50f, 0.14f, 0.40f, -0.70f, 0.205f));
            // Cells: one box, no cells given back (this design fills its box).
            MachineArt.SetFootprint(st, Box(-0.75f, 0.75f, -0.13f, 1.45f, -0.75f, 0.25f), solid: false);

            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). 1: the plinth. 2: + the hood (shell, ribs, both cheeks,
            // face panel and throat, the window's recess) and the tail block. Finished: + grille, the fascia in its window with its
            // frame, the cheeks' rims, flanges, tabs, plates, and the fan and controls.
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.752f, 0.752f, -0.06f, 0.1405f, -0.716f, 0.262f) },
                new[] { Box(-0.63f, 0.7005f, 0.139f, 1.46f, -0.7005f, 0.2055f), Box(-0.7205f, -0.49f, 0.13f, 0.405f, -0.7005f, 0.2055f) });
            MachineArt.GhostFromBody(st);
        }
    }
}
