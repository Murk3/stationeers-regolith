using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Catalytic Converter, first built as the Claus Converter (prefab ids and file names keep that name; Art/blender/make_claus.py; playbook Art/MACHINE-ART.md, section "Claus Converter"). Designed from scratch like the Kroll Retort and Chlorinator:
    /// only the Advanced Furnace's widgets are kept (console, pressure gauge, front feet with the power and data plates, and its separate bin, door pair, lever, wheels, switch, screen and needle).
    /// A horizontal lagged pressure vessel on two saddles, lying across the machine: gas in by a bonnet on the crown, out by a boot under
    /// the belly, catalyst charged through a hopper on the crown and dumped from the vessel's end.
    /// All positions are in the machine's root frame (x right, y up, z forward). Cells: 3 x 3 in plan, 4 high (y -0.5 to 1.0).
    ///   catalyst in   Chute/Input, MOVED up one metre: cell (1.0, 1.0, 0), +x side, with the bin, its slot and click zone
    ///   chute out     Chute/Output, the donor's, unmoved: cell (-1.0, 0, 0), -x side, with its doors (refused items; the lever opens it)
    ///   gas in        Pipe/Input, MOVED: (0, 1.0, -0.81) facing +z, pipe cell (0, 1.0, -1.0), rear, high
    ///   gas out       Pipe/Output, MOVED: (0, 0, -0.81) facing +z, pipe cell (0, 0, -1.0), rear, low
    ///   power, data   the donor's, unmoved: (-0.5, -0.5, 0.82) and (0.5, -0.5, 0.82), front feet
    ///   liquid        PipeLiquid/Output2 REMOVED (MachineArt.RemoveConnection), as on the Chlorinator. The donor has no second gas output.
    /// Controls: switch, emptying lever, the two pump wheels, screen and pressure gauge are the donor's, where the donor has them. The gauge
    /// is not moved and there is no temperature dial: the machine has no heater. The igniter is removed by the registry for every reactor.
    /// Paintable: vessel lagging and heads, charge hopper, chute housings, dump boot, pedestal, gas pipes with their flanges, bonnet, outlet
    /// boot (and the kept console frame and feet). Fixed: saddles, bands, manway covers, nozzle flanges, bolts, gauge nozzle.
    /// </summary>
    internal static class ClausConverterArt
    {
        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        /// <param name="highPressure">The High-Pressure Catalytic Converter (Art/blender/make_hpconverter.py): the same machine, ports, cells and
        /// collision in a slimmer thick-walled barrel with bolted closures, heavy hoops, a bursting-disc stub and a heavier stand.</param>
        public static void Apply(List<Thing> sources, Structure st, bool highPressure = false)
        {
            if (st == null) return;
            MachineArt.ReplaceMeshes(st, highPressure ? "HighPressureConverter_Body" : "ClausConverter_Body",
                new[] { Box(-0.30f, 0.30f, -0.60f, 0.40f, 0.60f, 0.82f),          // console
                        Box(-0.13f, 0.13f, 0.385f, 0.70f, 0.555f, 0.80f),         // pressure gauge and its stem, where the donor has them
                        Box(-0.62f, 0.62f, -0.62f, -0.36f, 0.55f, 0.85f) },       // front feet, power and data plates
                new[] { Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),             // the igniter's frame
                        Box(-0.13f, 0.13f, 0.595f, 0.70f, 0.575f, 0.60f) }, null);  // one triangle of the donor's door dome that the gauge box takes (0.124 0.600 0.594, 0 0.669 0.581, 0 0.619 0.594): behind the Kroll's cabinet face it is hidden, here it would hang in the air
            MachineArt.Hide(st, "InteriorGlow"); // the donor's glow mesh was inside its drum; here it would hang in the open
            // Ports (see the summary). The furnace drives its bin at run time, so the bin is moved by offset (playbook: "A move on the prefab that the game undoes").
            MachineArt.MoveByOffset = true;
            MachineArt.MoveGroup(st, new Vector3(0f, 1.0f, 0f), "BinSlot1", "BoxColliderTriggerEntry");
            MachineArt.MoveByOffset = false;
            MachineArt.MoveConnection(st, "Chute", "Input", new Vector3(1.0f, 1.0f, 0f), Vector3.left);
            MachineArt.RemoveConnection(st, "PipeLiquid", "Output2");
            MachineArt.MoveConnection(st, "Pipe", "Input", new Vector3(0f, 1.0f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(0f, 0f, -0.81f), Vector3.forward);
            if (st is Assets.Scripts.Objects.Pipes.DeviceInputOutput ports)
            {
                string At(Connection c) => c == null ? "none" : c.Transform == null ? "no transform" : $"{c.ConnectionType}/{c.ConnectionRole} {st.transform.InverseTransformPoint(c.Transform.position):0.00}";
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} device connection fields after the moves: Input {At(ports.InputConnection)}; Input2 {At(ports.InputConnection2)}; Output {At(ports.OutputConnection)}; Output2 {At(ports.OutputConnection2)}.");
            }
            // Collision in the machine's shape: vessel (on the root's own box), pedestal, charge hopper and bin housing, door housing, bonnet, saddles.
            MachineArt.SetCollision(st, Box(-0.49f, 0.53f, 0.10f, 0.82f, -0.30f, 0.42f), Box(-0.30f, 0.30f, -0.60f, 0.42f, highPressure ? 0.30f : 0.37f, 0.70f),
                Box(0.215f, 0.78f, 0.80f, 1.28f, -0.25f, 0.25f), Box(-0.72f, -0.30f, -0.60f, 0.31f, -0.28f, 0.28f),
                Box(-0.16f, 0.16f, 0.80f, 1.15f, -0.10f, 0.22f), Box(-0.33f, 0.37f, -0.60f, 0.20f, -0.24f, 0.36f));
            var cells = st.Bounds; cells.SetMinMax(cells.min, new Vector3(cells.max.x, 1.20f, cells.max.z));
            MachineArt.SetFootprint(st, cells, solid: false); // 4 cells high, as the Chlorinator; the collision above is the solid part
            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). 1: the two saddles. 2: + the vessel. 3: + charge hopper and
            // bin housing, door housing and dump boot, inlet bonnet, outlet boot, pedestal. Finished: + pipes and flanges, manway covers,
            // the gauge's nozzle, console, gauge, power and data feet.
            if (highPressure)
                // 1: the two saddles and the tie beam. 2: + the barrel with its hoops and bolted closures. 3: + hopper and housings, bonnet, boot,
                // bursting-disc stub, pedestal. Finished: + pipes and flanges, gauge nozzle, console, gauge, feet.
                MachineArt.StagesFromBody(st, null,
                    new[] { Box(-0.3125f, -0.168f, -0.61f, 0.35f, -0.19f, 0.295f), Box(0.208f, 0.3525f, -0.61f, 0.35f, -0.19f, 0.295f), Box(-0.25f, 0.29f, -0.61f, -0.49f, -0.01f, 0.11f) },
                    new[] { Box(-0.4695f, 0.4695f, 0.08f, 0.8275f, -0.33f, 0.43f), Box(0.43f, 0.535f, 0.08f, 0.803f, -0.33f, 0.43f), Box(-0.495f, -0.45f, 0.08f, 0.84f, -0.26f, 0.268f) }, // the vessel in three boxes: see the playbook, "a stage box that must miss a neighbour's plate"
                    new[] { Box(0.21f, 0.78f, 0.59f, 1.29f, -0.26f, 0.26f), Box(-0.72f, -0.29f, -0.61f, 0.31f, -0.30f, 0.30f), Box(-0.21f, 0.21f, 0.65f, 1.16f, -0.16f, 0.28f),
                            Box(-0.19f, 0.19f, -0.21f, 0.21f, -0.13f, 0.25f), Box(-0.37f, -0.22f, 0.70f, 1.13f, -0.17f, 0.15f), Box(-0.31f, 0.31f, -0.61f, 0.43f, 0.295f, 0.69f) });
            else
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.335f, -0.15f, -0.61f, 0.33f, -0.33f, 0.365f), Box(0.19f, 0.375f, -0.61f, 0.33f, -0.33f, 0.365f) },
                new[] { Box(-0.4695f, 0.4695f, 0.08f, 0.829f, -0.33f, 0.43f), Box(0.43f, 0.535f, 0.08f, 0.803f, -0.33f, 0.43f), Box(-0.495f, -0.45f, 0.08f, 0.84f, -0.26f, 0.268f) },
                new[] { Box(0.21f, 0.78f, 0.59f, 1.29f, -0.26f, 0.26f), Box(-0.72f, -0.29f, -0.61f, 0.31f, -0.30f, 0.30f), Box(-0.19f, 0.19f, 0.75f, 1.16f, -0.13f, 0.25f),
                        Box(-0.19f, 0.19f, -0.17f, 0.17f, -0.13f, 0.25f), Box(-0.31f, 0.31f, -0.61f, 0.43f, 0.365f, 0.69f), Box(-0.365f, -0.215f, 0.75f, 1.18f, -0.17f, 0.15f) });   // + the relief valve on the crown
            MachineArt.GhostFromBody(st);
        }
    }
}
