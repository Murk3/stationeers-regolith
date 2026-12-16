using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Paddle Dryer (Art/blender/make_paddledryer.py; playbook Art/MACHINE-ART.md, section "Paddle Dryer"; requirements in
    /// DESIGN-NOTES-PADDLE-DRYER.md; approved concept Art/review/paddle_dryer_concept.md, revision 2; wiring note Art/review/paddle_dryer_wiring.md).
    /// An indirect paddle dryer designed from scratch on the Water Purifier's class and cells (the Belt Filter's donor): a low jacketed trough
    /// on the floor, a feed hopper round the donor's bin, a vapour hood with the console, an outlet box with the game's export doors, the
    /// drive in the bay under that box. Kept from the donor's mesh: its data and power plates, the bin's hazard sill, the switch bezel.
    /// Kept as they are: the screen and the switch; the bin is the donor's, turned (see BIN).
    /// Call Apply on a clone of StructureWaterPurifier. All positions are in the machine's root frame (x right, y up, z forward; seen from
    /// the front +x is on the viewer's LEFT).
    ///
    /// The BUILT hand (leftToRight) is the mirror in x of the donor's natural layout: seen from the front the feed is on the left and the dry product leaves on the right.
    /// Footprint 3 x 1 small cells, x -1.25..0.25, z -0.25..0.25, the donor's three rows (y 0, 0.5, 1.0); the body stands on the floor (y 0) and ends at y 1.16.
    ///   BIN        the donor's bin, TURNED a quarter turn about the vertical through x 0 so its mouth faces the hopper's END, where the
    ///              chute joins: MachineArt.TurnGroup on BinSlot1, Euler(0, 90, 0) on the built hand
    ///              and (0, -90, 0) on the other; its hazard sill in the body mesh turns with it (TurnVanilla). Hand loading is at the end.
    ///   CHUTE IN   Chute/Input, the donor's, MOVED to the hopper's end: (0.35, 0.48, 0) facing -x, chute cell (0.5, 0.5, 0)
    ///   DRY OUT    Chute/Output: the donor's PipeLiquid/Output CONVERTED in place (MachineArt.AddExport, as the Precast Plant on this
    ///              donor), centre of the chute cell (-1.5, 0.5, 0) facing +x; the Advanced Furnace's two door leaves; marker "DryOutlet"
    ///   HEAT LIQUID PipeLiquid/Input, the donor's, MOVED: (-0.5, 0.5, -0.31) facing +z, pipe cell (-0.5, 0.5, -0.5)
    ///   HEAT GAS   Pipe/Input, ADDED (MachineArt.AddPipeConnection, "RegolithDryerHeatGas"): (0, 0.5, -0.31) facing +z, pipe cell (0, 0.5, -0.5)
    ///   VAPOUR OUT Pipe/Output, ADDED ("RegolithDryerVapour"): (-0.5, 1.0, -0.31) facing +z, pipe cell (-0.5, 1.0, -0.5)
    ///   DATA       Data/None (0, 0, -0.36), the donor's, unmoved
    ///   PWR        Power/None, the donor's, MOVED with its plate 1.0 m to -x: (-0.5, 0, -0.36)
    /// Moved 0.98 m to -x: the screen, the on/off switch and the switch's bezel. The element button beside the switch is a drawn part of the
    /// body only (bezel and orange cap at (-0.57, 0.81, 0.22)): its interactable is behaviour code's.
    /// The other hand (leftToRight false; objects PaddleDryerR_*) is the natural one: every x above negated, nothing of the donor moved.
    /// Paintable: jacket, hopper, hood, outlet box; it starts grey. Fixed: everything else.
    /// </summary>
    internal static class PaddleDryerArt
    {
        public const string OutletMarker = "DryOutlet";
        public const string HeatGasName = "RegolithDryerHeatGas";
        public const string VapourName = "RegolithDryerVapour";
        /// <summary>The drive coupling turns at this rate while the machine dries (a visual only): 15 turns a minute, a real paddle shaft's order.</summary>
        public const float ShaftDegreesPerSecond = 90f;
        /// <summary>How far the console (screen, switch, bezel) and the power plate move on the built hand, in x.</summary>
        private const float ConsoleShift = -0.98f, PlateShift = -1.0f;

        /// <summary>Centre of the chute cell the dry product leaves into.</summary>
        public static Vector3 ChuteCell(bool leftToRight = true) => new Vector3(leftToRight ? -1.5f : 1.5f, 0.5f, 0f);

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st, bool leftToRight = true)
        {
            if (st == null) return;
            float s = leftToRight ? -1f : 1f;                       // every x below is written for the natural hand and multiplied by this
            string name = leftToRight ? "PaddleDryer" : "PaddleDryerR";
            Bounds N(float x0, float x1, float y0, float y1, float z0, float z1) => leftToRight ? Box(-x1, -x0, y0, y1, z0, z1) : Box(x0, x1, y0, y1, z0, z1);
            Vector3 P(float x, float y, float z) => new Vector3(s * x, y, z);

            // Body. Kept (KEEP in the script, the donor's own places): the data plate, the power plate, the bin's hazard sill, the switch bezel.
            // On the built hand the power plate and the bezel are then moved (the same boxes).
            Bounds dataPlate = Box(-0.07f, 0.07f, -0.06f, 0.13f, -0.30f, -0.20f), powerPlate = Box(0.43f, 0.57f, -0.06f, 0.13f, -0.30f, -0.20f),
                   binSill = Box(-0.23f, 0.23f, 0.295f, 0.345f, 0.21f, 0.26f), bezel = Box(0.33f, 0.66f, 0.55f, 0.875f, 0.19f, 0.27f);
            if (leftToRight) MachineArt.MoveVanilla = new[] { (powerPlate, new Vector3(PlateShift, 0f, 0f)), (bezel, new Vector3(ConsoleShift, 0f, 0f)) };
            // The bin faces the hopper's end (bin_turn in the script): donor +z goes to +x on the built hand, to -x on the other.
            var binTurn = Quaternion.Euler(0f, leftToRight ? 90f : -90f, 0f);
            MachineArt.TurnVanilla = new[] { (binSill, binTurn, Vector3.zero) };
            MachineArt.ReplaceMeshes(st, name + "_Body", new[] { dataPlate, powerPlate, binSill, bezel }, null, "BuildState02");
            // It starts grey, not the donor's white; still paintable.
            var grey = st.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name == "ColorGray");
            MachineArt.SetDefaultColour(st, grey);

            // The console goes to the hood's front on the built hand: the screen and the switch, with their click zones.
            if (leftToRight)
            {
                MachineArt.MoveGroup(st, new Vector3(ConsoleShift, 0f, 0f), "InfoScreen", "ScreenNoShadow", "Switch", "SwitchOnOff");
                MachineArt.MoveConnection(st, "Power", "None", new Vector3(0.5f + PlateShift, 0f, -0.36f), Vector3.forward);
            }

            // The bin itself, with its slot place, click zones, input trigger and conveyor place (the log line lists what turned).
            MachineArt.TurnGroup(st, binTurn, "BinSlot1");

            // Cells: 3 x 1, on the donor's own three rows. No solid box over them: the collision is set below.
            MachineArt.SetFootprint(st, N(-0.25f, 1.25f, -0.13f, 1.15f, -0.25f, 0.25f), false);

            // Feed: the donor's chute input at the hopper's end, where the turned bin's mouth now is (the donor's own (-0.01, 0.48, 0.35)
            // turned is (0.35, 0.48, 0.01) on the built hand). The bin stays for loading by hand.
            MachineArt.MoveConnection(st, "Chute", "Input", P(-0.35f, 0.48f, 0f), P(1f, 0f, 0f));

            // Dry product out: the Advanced Furnace's two door leaves (DOOR_SHIFT in the script) and a real output. The donor's liquid
            // output, which this machine has no use for, is turned into the Chute/Output in place, so no connection's index changes.
            var furnace = sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureAdvancedFurnace");
            var cell = ChuteCell(leftToRight);
            if (leftToRight)
            {
                // The leaves as the furnace has them face -x: no turn. Open1 is then the back leaf (-z).
                MachineArt.CopyParts(st, furnace, Quaternion.identity, new Vector3(-0.472f, 0.462f, 0f), "Open1", "Open2");
                MachineArt.AddExport(st, new Vector3(-1.12f, 0.42f, 0f), cell, Vector3.right,
                    "RegolithOpen1", new Vector3(-1.221f, 0.5f, -0.243f), 80f, "RegolithOpen2", new Vector3(-1.221f, 0.5f, 0.243f), -80f, "PipeLiquid", "Output");
            }
            else
            {
                MachineArt.CopyParts(st, furnace, Quaternion.Euler(0f, 180f, 0f), new Vector3(0.472f, 0.462f, 0f), "Open1", "Open2");
                MachineArt.AddExport(st, new Vector3(1.12f, 0.42f, 0f), cell, Vector3.left,
                    "RegolithOpen1", new Vector3(1.221f, 0.5f, 0.243f), 80f, "RegolithOpen2", new Vector3(1.221f, 0.5f, -0.243f), -80f, "PipeLiquid", "Output");
            }
            MachineArt.AddMarker(st, OutletMarker, cell);

            // Pipes, all on the back, none on the floor row. The donor's liquid input becomes the liquid heat port on the jacket header;
            // the gas heat port and the vapour outlet are added (cursor targets copied from the Advanced Furnace's gas port).
            MachineArt.MoveConnection(st, "PipeLiquid", "Input", P(0.5f, 0.5f, -0.31f), Vector3.forward);
            MachineArt.AddPipeConnection(st, furnace, NetworkType.Pipe, ConnectionRole.Input, P(0f, 0.5f, -0.31f), Vector3.forward, HeatGasName);
            MachineArt.AddPipeConnection(st, furnace, NetworkType.Pipe, ConnectionRole.Output, P(0.5f, 1.0f, -0.31f), Vector3.forward, VapourName);
            if (st is SmallGrid grid)
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} connections after the art: {string.Join("; ", grid.OpenEnds.Select(c => c == null ? "none" : $"{c.ConnectionType}/{c.ConnectionRole} {(c.Transform != null ? st.transform.InverseTransformPoint(c.Transform.position).ToString("0.00") : "no transform")}"))}.");

            // The turning part: the coupling on the shaft's drive end, in the open bay under the outlet box (COUPLING in the script).
            MachineArt.AddSpinner(st, name + "_Coupling", P(1.045f, 0.19f, 0f), Vector3.right, ShaftDegreesPerSecond);

            // Collision in the machine's shape: trough; hopper; hood; outlet box with the drive bay. The Purifier's own solid colliders are
            // on its body child (see BeltFilterArt): they still fill the donor's two cells (x -0.25..0.75). Not yet seen in game.
            MachineArt.SetCollision(st, N(-0.25f, 1.0f, 0f, 0.33f, -0.21f, 0.21f), N(-0.22f, 0.25f, 0.30f, 1.0f, -0.225f, 0.225f),
                N(0.29f, 0.93f, 0.33f, 1.16f, -0.195f, 0.22f), N(0.985f, 1.275f, 0f, 0.75f, -0.26f, 0.26f));

            // Stages (the same boxes as STAGES in Art/blender/review_stages.py, there in the built hand's x).
            // 1: the two saddles, the drive frame (base plate and four posts), the jacketed trough with its ribs and the feed-end bearing cap.
            // 2: + trough rim and cover, feed hopper, vapour hood, outlet box, jacket header (welded steel sheet).
            // Finished: + flanges, drive (shaft end, coupling, gearbox, motor), terminal trunk, arrow, element button, the plates, bin, doors and console.
            var stage1 = new[]
            {
                N(-0.16f, -0.08f, -0.06f, 0.115f, -0.205f, 0.205f), N(0.71f, 0.79f, -0.06f, 0.115f, -0.205f, 0.205f),
                N(0.98f, 1.255f, -0.06f, 0.025f, -0.255f, 0.255f),
                N(0.99f, 1.02f, -0.005f, 0.2515f, -0.246f, -0.216f), N(0.99f, 1.02f, -0.005f, 0.2515f, 0.216f, 0.246f),
                N(1.216f, 1.246f, -0.005f, 0.2515f, -0.246f, -0.216f), N(1.216f, 1.246f, -0.005f, 0.2515f, 0.216f, 0.246f),
                N(-0.248f, 0.9925f, -0.01f, 0.3005f, -0.20f, 0.20f), N(-0.275f, -0.20f, -0.01f, 0.26f, -0.12f, 0.12f),   // the trough; the bearing cap on its feed end (not the chute frame above it)
            };
            var stage2 = new[]
            {
                N(0.235f, 1.0f, 0.29f, 0.335f, -0.21f, 0.21f), N(-0.23f, 0.26f, 0.25f, 1.005f, -0.235f, 0.235f), N(-0.29f, -0.215f, 0.265f, 0.79f, -0.255f, 0.255f),   // rim and cover; hopper (not the flange on its back: the ring reaches z -0.25); the bin's collar on its end
                N(0.28f, 0.94f, 0.29f, 1.20f, -0.20f, 0.225f),
                N(0.985f, 1.28f, 0.245f, 0.7515f, -0.275f, 0.275f), N(-0.165f, 0.665f, 0.275f, 0.665f, -0.2365f, -0.145f),
            };
            MachineArt.StagesFromBody(st, "BuildState02", stage1, stage2);
            MachineArt.GhostFromBody(st, "BuildState02");
            MachineArt.DescribeColliders(st);   // which colliders the donor still has on its children, and where: read it if the end bin or its chute cell is blocked
        }
    }
}
