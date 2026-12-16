using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look and ports of the Corona Ozone Generator (Art/blender/make_coronagenerator.py): a horizontal shell on saddles, cabinet at the -x end.
    /// Built on the Advanced Furnace's class and cells like the Gas Absorber (GasAbsorberArt.cs), 3 x 3 cells in plan and 4 high. Ports, root frame, connections at z -0.81 facing +z:
    ///   oxygen in    Pipe/Input, the donor's, MOVED to (0, 0, -0.81)   (under)
    ///   ozone out    Pipe/Output, the donor's, MOVED to (0, 1.0, -0.81)   (over)
    ///   liquid out   PipeLiquid/Output2, the donor's: REMOVED (no stub: no capped pipes)
    ///   power, data  the donor's, unmoved
    /// See the make_coronagenerator.py header: keep/drop boxes, collision, stages, the glow lens "RegolithCoronaGlow" in the sight port.
    /// </summary>
    internal static class CoronaGeneratorArt
    {
        public const string GlowName = "RegolithCoronaGlow";
        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            MachineArt.ReplaceMeshes(st, "CoronaGenerator_Body",
                new[] { Box(-0.30f, 0.30f, -0.60f, 0.40f, 0.60f, 0.82f),          // console
                        Box(-0.13f, 0.13f, 0.385f, 0.70f, 0.555f, 0.80f),         // pressure gauge and its stem
                        Box(-0.62f, 0.62f, -0.62f, -0.36f, 0.55f, 0.85f) },       // front feet, power and data plates
                new[] { Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),       // the igniter's frame
                        Box(-0.13f, 0.13f, 0.595f, 0.70f, 0.575f, 0.60f) }, null); // the door dome's triangle by the gauge
            MachineArt.Hide(st, "InteriorGlow", "BinSlot1", "Open1", "Open2", "LeverOpen");
            MachineArt.RemoveControl(st, InteractableType.Open, "LeverOpen");
            foreach (var c in st.GetComponentsInChildren<Collider>(true))
                if (c != null && (c.name == "BoxColliderTriggerEntry" || c.name == "ExportSlot")) c.enabled = false;
            MachineArt.MoveConnection(st, "Pipe", "Input", new Vector3(0f, 0f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(0f, 1.0f, -0.81f), Vector3.forward);
            MachineArt.RemoveConnection(st, "PipeLiquid", "Output2");   // no flange and no pipe for it on the model: not left open in mid-air
            MachineArt.SetCollision(st, Box(-0.36f, 0.70f, -0.60f, 0.87f, -0.27f, 0.27f), Box(-0.30f, 0.30f, -0.60f, 0.42f, 0.33f, 0.70f),
                Box(-0.75f, -0.44f, -0.60f, 0.92f, -0.28f, 0.28f), Box(-0.66f, -0.52f, 0.92f, 1.16f, -0.07f, 0.07f), Box(-0.11f, 0.51f, 0.87f, 1.11f, -0.11f, 0.11f));
            var cells = st.Bounds; cells.SetMinMax(cells.min, new Vector3(cells.max.x, 1.25f, cells.max.z));
            MachineArt.SetFootprint(st, cells, solid: false);   // 4 cells high
            // The discharge seen through the round sight port in the +x end cover: violet, lit while the generator is making ozone (host only, as the other lamps).
            MachineArt.AddIndicator(st, GlowName, new Vector3(0.696f, 0.60f, 0.0f), new Vector3(0.008f, 0.105f, 0.105f), "CoronaGlow", "ColorPurple", 2.5f, new Color(0.42f, 0.12f, 0.95f), 1.5f);
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.37f, 0.71f, -0.61f, -0.495f, -0.28f, 0.28f), Box(-0.34f, -0.28f, -0.51f, 0.325f, -0.27f, 0.27f), Box(0.58f, 0.64f, -0.51f, 0.325f, -0.27f, 0.27f),
                        Box(-0.34f, 0.64f, 0.265f, 0.325f, -0.27f, 0.27f), Box(-0.23f, -0.17f, 0.31f, 0.51f, -0.26f, 0.26f), Box(0.33f, 0.39f, 0.31f, 0.51f, -0.26f, 0.26f),
                        Box(-0.76f, -0.43f, -0.61f, 1.17f, -0.31f, 0.31f) },
                new[] { Box(-0.37f, 0.675f, 0.32f, 0.88f, -0.32f, 0.32f) },
                new[] { Box(-0.31f, 0.31f, -0.61f, 0.43f, 0.325f, 0.69f), Box(-0.30f, -0.14f, 0.85f, 1.17f, -0.08f, 0.08f), Box(-0.16f, 0.32f, 0.15f, 0.40f, 0.11f, 0.21f) });
            MachineArt.GhostFromBody(st);
        }
    }
}
