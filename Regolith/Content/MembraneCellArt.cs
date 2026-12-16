using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look and ports of the Membrane Cell (Art/blender/make_membranecell.py). A filter-press cell stack with chlorine and hydrogen separators on the
    /// Advanced Furnace's class and cells, like the Gas Absorber (GasAbsorberArt.cs). Positions are in the machine's root frame (x right, y up, z forward); pipe connections sit at z -0.81
    /// facing +z, their pipe cells at z -1.0.
    ///   chlorine out   Pipe/Output, the donor's, MOVED: (0.5, 1.5, -0.81)                                       -> OutputNetwork
    ///   hydrogen out   Pipe/Output2, ADDED (MachineArt.AddPipeConnection, "RegolithCellHydrogenOut"): (-0.5, 1.5, -0.81); in no device field: Patches/MembraneCellPatches.cs finds it in OpenEnds
    ///   liquid in      PipeLiquid/Input2, ADDED (MachineArt.AddLiquidInlet): (-0.5, 0.5, -0.81)                 -> InputNetwork2 (brine or hydrochloric acid, spare water in the same pipe)
    ///   liquid out     PipeLiquid/Output2, the donor's, MOVED: (0.5, 0.5, -0.81)                                -> OutputNetwork2 (caustic soda solution, the water left)
    ///   gas in         Pipe/Input, the donor's: REMOVED
    ///   power, data    the donor's, unmoved
    /// </summary>
    internal static class MembraneCellArt
    {
        public const string LevelName = "RegolithMembraneCellLevel";
        private static readonly Vector3 LevelCentre = new Vector3(0.385f, 0.20f, 0.349f);
        private const float LevelHeight = 0.48f;

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            // keep and drop boxes from the header of Art/blender/make_membranecell.py
            MachineArt.ReplaceMeshes(st, "MembraneCell_Body",
                new[] { Box(-0.30f, 0.30f, -0.60f, 0.40f, 0.60f, 0.82f),          // console
                        Box(-0.13f, 0.13f, 0.385f, 0.70f, 0.555f, 0.80f),         // pressure gauge and its stem (not moved)
                        Box(-0.62f, 0.62f, -0.62f, -0.36f, 0.55f, 0.85f) },       // front feet, power and data plates
                new[] { Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),       // the igniter's frame
                        Box(-0.13f, 0.13f, 0.595f, 0.70f, 0.575f, 0.60f) }, null); // one triangle of the donor's door dome that the gauge box takes
            // The machine takes and gives no solids: the bin, the door pair and the emptying lever go, and their click zones with them.
            MachineArt.Hide(st, "InteriorGlow", "BinSlot1", "Open1", "Open2", "LeverOpen");
            MachineArt.RemoveControl(st, InteractableType.Open, "LeverOpen");
            foreach (var c in st.GetComponentsInChildren<Collider>(true))
                if (c != null && (c.name == "BoxColliderTriggerEntry" || c.name == "ExportSlot")) c.enabled = false;
            // Ports (see the header above).
            MachineArt.AddLiquidInlet(st, new Vector3(-0.5f, 0.5f, -0.81f), Vector3.forward);   // before the donor's liquid port moves: it copies that port's cursor target
            MachineArt.RemoveConnection(st, "Pipe", "Input");   // the donor's gas input has no use here
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(0.5f, 1.5f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "PipeLiquid", "Output2", new Vector3(0.5f, 0.5f, -0.81f), Vector3.forward);
            MachineArt.AddPipeConnection(st, st, NetworkType.Pipe, ConnectionRole.Output, new Vector3(-0.5f, 1.5f, -0.81f), Vector3.forward, Murk.Regolith.Patches.MembraneCell.HydrogenPort);
            if (st is DeviceInputOutput ports)
            {
                string At(Connection c) => c == null ? "none" : c.Transform == null ? "no transform" : $"{c.ConnectionType}/{c.ConnectionRole} {st.transform.InverseTransformPoint(c.Transform.position):0.00}";
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} device connection fields after the moves: Input {At(ports.InputConnection)}; Input2 {At(ports.InputConnection2)}; Output {At(ports.OutputConnection)}; Output2 {At(ports.OutputConnection2)}.");
            }
            // Collision: skid and stack (the root's own box), pedestal, chlorine drum, hydrogen drum, rectifier, rear manifolds.
            MachineArt.SetCollision(st, Box(-0.60f, 0.60f, -0.60f, 0.645f, -0.37f, 0.33f), Box(-0.30f, 0.30f, -0.60f, 0.42f, 0.33f, 0.70f),
                Box(0.33f, 0.67f, 0.63f, 1.70f, -0.21f, 0.13f), Box(-0.67f, -0.33f, 0.63f, 1.70f, -0.21f, 0.13f),
                Box(-0.75f, -0.60f, -0.60f, -0.24f, -0.16f, 0.16f), Box(-0.57f, 0.57f, -0.28f, 0.57f, -0.51f, -0.37f));
            var cells = st.Bounds; cells.SetMinMax(cells.min, new Vector3(cells.max.x, 1.70f, cells.max.z));
            MachineArt.SetFootprint(st, cells, solid: false);   // 5 cells high, as the absorber
            // The level glass, as the absorber's (its liquid share of the chamber).
            MachineArt.AddIndicator(st, LevelName, LevelCentre, new Vector3(0.050f, LevelHeight, 0.008f), "AbsorberLiquid", "ColorBlue");
            var lens = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == LevelName);
            if (lens != null) { var bar = lens.gameObject.AddComponent<AbsorberLevelBar>(); bar.FullHeight = LevelHeight; bar.Foot = -0.04f; }
            else Plugin.Log.LogWarning($"[Regolith] Level glass not added to {st.PrefabName}: its lens was not made.");
            // Stages: 1 the skid; 2 + end plates, stack of frames, tie rods; 3 + both drums on their platforms, rectifier and bus bars, pedestal; finished: everything.
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.63f, 0.63f, -0.61f, -0.447f, -0.30f, 0.19f), Box(0.455f, 0.60f, -0.46f, 0.645f, -0.37f, 0.33f), Box(-0.60f, -0.455f, -0.46f, 0.645f, -0.37f, 0.33f), Box(-0.75f, -0.605f, -0.61f, -0.24f, -0.17f, 0.17f) },   // skid, both end plates, rectifier cabinet (a thinner stage 1 was too thin)
                new[] { Box(-0.60f, 0.60f, -0.46f, 0.645f, -0.37f, 0.33f) },
                new[] { Box(0.32f, 0.68f, 0.62f, 1.71f, -0.22f, 0.14f), Box(-0.68f, -0.32f, 0.62f, 1.71f, -0.22f, 0.14f), Box(-0.75f, -0.60f, -0.61f, 0.35f, -0.17f, 0.17f),
                        Box(-0.67f, 0.65f, -0.425f, -0.385f, -0.06f, 0.06f), Box(0.605f, 0.645f, -0.43f, 0.31f, -0.06f, 0.06f), Box(-0.31f, 0.31f, -0.61f, 0.43f, 0.195f, 0.69f) });
            MachineArt.GhostFromBody(st);
        }
    }
}
