using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Belt Filter (Art/blender/make_beltfilter.py; playbook Art/MACHINE-ART.md, section "Belt Filter"; requirements in DESIGN-NOTES-PRECIPITATION-TANK.md; wiring note Art/review/belt_filter_wiring.md). An inclined vacuum belt filter on the floor, belt climbing to a cake chute one row up, built on the Water Purifier's class and cells.
    /// Kept from the donor's mesh: its data and power plates, the bin's hazard sill and the switch bezel. Kept unchanged: the bin, the screen and the switch.
    /// Call Apply on a clone of StructureWaterPurifier. Positions are in the machine's root frame (x right, y up, z forward).
    /// Footprint: 4 x 1 small cells (x -0.25..1.75, z -0.25..0.25), the donor's three rows (y 0, 0.5, 1.0). The body stands on the floor (machine origin y 0) and ends at y 1.19 (the hood).
    ///   ITEMS IN   Chute/Input, the donor's, unmoved: (-0.01, 0.48, 0.35) facing -z, chute cell (0, 0.5, 0.5); the donor's bin
    ///   WATER IN   PipeLiquid/Input, the donor's, MOVED: (1.0, 1.0, -0.31) facing +z, pipe cell (1.0, 1.0, -0.5)
    ///   LIQUOR OUT PipeLiquid/Output, the donor's, MOVED: (1.0, 0.5, -0.31) facing +z, pipe cell (1.0, 0.5, -0.5), one row above the floor (a whole flange)
    ///   DATA, PWR  Data/None (0, 0, -0.36) and Power/None (0.5, 0, -0.36), the donor's, unmoved, on their own plates
    ///   CAKE OUT   Chute/Output, ADDED (MachineArt.AddExport, no conversion): the centre of the chute cell (2.0, 0.5, 0), one row above the floor, facing -x; the
    ///              Advanced Furnace's two door leaves; marker "SaltOutlet" at that centre. No device field holds it
    /// Paintable: hopper, casing, hood, cake box, filtrate drum, water boss; it starts grey, not the donor's white. Fixed: everything else.
    /// </summary>
    internal static class BeltFilterArt
    {
        public const string OutletMarker = "SaltOutlet";
        /// <summary>Centre of the chute cell the washed cake leaves into.</summary>
        public static readonly Vector3 ChuteCell = new Vector3(2.0f, 0.5f, 0f);
        /// <summary>The roller shafts' end caps turn at this rate while the machine is on and powered (a visual only): a belt at about 8 cm a second on rollers of radius 0.1.</summary>
        public const float RollerDegreesPerSecond = 45f;

        // Roller axes (A, C, B in the script): feed, bend, discharge. The frame's side strips: rails, feet, posts and hangers lie in z 0.155..0.200 on each side.
        private static readonly Vector2 RollerA = new Vector2(-0.12f, 0.19f), RollerC = new Vector2(0.30f, 0.19f), RollerB = new Vector2(1.36f, 0.82f);

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }
        private static Bounds Strip(float x0, float x1, float y0, float y1, int side) => side < 0 ? Box(x0, x1, y0, y1, -0.2005f, -0.1545f) : Box(x0, x1, y0, y1, 0.1545f, 0.2005f);

        /// <summary>Centre of the chute cell the cake leaves into, for either hand.</summary>
        public static Vector3 ChuteCellOf(bool leftToRight) => leftToRight ? new Vector3(-ChuteCell.x, ChuteCell.y, ChuteCell.z) : ChuteCell;

        /// <param name="leftToRight">The other hand: the whole machine mirrored in x, so seen from the front the feed is on the left and the cake leaves on the right. Objects BeltFilterL_* (make_beltfilter.py with BF_MIRROR=1).
        /// Every x in the summary above is then negated (footprint x -1.75..0.25), except the bin and the data plate, which are on the mirror plane and stay; the power plate and its connection move 1.0 m to -x, the screen, switch and bezel 0.98 m.
        /// Default false: the original hand, unchanged.</param>
        public static void Apply(List<Thing> sources, Structure st, bool leftToRight = false)
        {
            if (st == null) return;
            string name = leftToRight ? "BeltFilterL" : "BeltFilter";
            Bounds M(Bounds b) { if (!leftToRight) return b; var m = new Bounds(); m.SetMinMax(new Vector3(-b.max.x, b.min.y, b.min.z), new Vector3(-b.min.x, b.max.y, b.max.z)); return m; }
            Vector3 P(float x, float y, float z) => new Vector3(leftToRight ? -x : x, y, z);
            var cell = ChuteCellOf(leftToRight);
            // Body. Kept (KEEP in the script): the data and power plates with the sides of their blocks (they stand on the donor's back face at z -0.206; the terminal trunk's face is 2 mm proud of that), the bin's hazard sill, the switch bezel.
            // The rest of the donor's mesh goes, with both liquid stubs.
            Bounds powerPlate = Box(0.43f, 0.57f, -0.06f, 0.13f, -0.30f, -0.20f), bezel = Box(0.33f, 0.66f, 0.55f, 0.875f, 0.19f, 0.27f);
            if (leftToRight) MachineArt.MoveVanilla = new[] { (powerPlate, new Vector3(-1.0f, 0f, 0f)), (bezel, new Vector3(-0.98f, 0f, 0f)) };
            MachineArt.ReplaceMeshes(st, name + "_Body",
                new[] { Box(-0.07f, 0.07f, -0.06f, 0.13f, -0.30f, -0.20f), powerPlate, Box(-0.23f, 0.23f, 0.295f, 0.345f, 0.21f, 0.26f), bezel },
                null, "BuildState02");
            // It starts grey, not the donor's white; still paintable. The donor's bin and screen wear the game's grey paint.
            var grey = st.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name == "ColorGray");
            MachineArt.SetDefaultColour(st, grey);
            if (leftToRight)
            {
                // The other hand: the console goes with the mirrored body (screen, switch and their click zones), and the power connection with its plate.
                MachineArt.MoveGroup(st, new Vector3(-0.98f, 0f, 0f), "InfoScreen", "ScreenNoShadow", "Switch", "SwitchOnOff");
                MachineArt.MoveConnection(st, "Power", "None", new Vector3(-0.5f, 0f, -0.36f), Vector3.forward);
            }

            // Cells: 4 x 1, on the donor's own three rows (the Precast Plant's y range). No solid box over them: the collision is set below.
            MachineArt.SetFootprint(st, M(Box(-0.25f, 1.75f, -0.13f, 1.15f, -0.25f, 0.25f)), false);

            // Cake out: the Advanced Furnace's two door leaves, turned half round to face +x (DOOR_SHIFT in the script), and a real output.
            // The connection is ADDED at the end of the list, so no donor connection's index changes (the import is found by index).
            var furnace = sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureAdvancedFurnace");
            if (leftToRight)
            {
                // The leaves as the furnace has them face -x: no turn. This is the other hand's set-up turned half round (same leaf, same swing).
                MachineArt.CopyParts(st, furnace, Quaternion.identity, new Vector3(-0.972f, 0.462f, 0f), "Open1", "Open2");
                MachineArt.AddExport(st, new Vector3(-1.62f, 0.42f, 0f), cell, Vector3.right,
                    "RegolithOpen1", new Vector3(-1.721f, 0.5f, -0.243f), 80f, "RegolithOpen2", new Vector3(-1.721f, 0.5f, 0.243f), -80f);
            }
            else
            {
                MachineArt.CopyParts(st, furnace, Quaternion.Euler(0f, 180f, 0f), new Vector3(0.972f, 0.462f, 0f), "Open1", "Open2");
                MachineArt.AddExport(st, new Vector3(1.62f, 0.42f, 0f), cell, Vector3.left,
                    "RegolithOpen1", new Vector3(1.721f, 0.5f, 0.243f), 80f, "RegolithOpen2", new Vector3(1.721f, 0.5f, -0.243f), -80f);
            }
            MachineArt.AddMarker(st, OutletMarker, cell);

            // Pipes: both of the donor's liquid ports go to the back, one above the other at x 1.0, on rows 1.0 and 0.5 (none on the floor row). They stay in their device fields.
            MachineArt.MoveConnection(st, "PipeLiquid", "Input", P(1.0f, 1.0f, -0.31f), Vector3.forward);
            MachineArt.MoveConnection(st, "PipeLiquid", "Output", P(1.0f, 0.5f, -0.31f), Vector3.forward);
            if (st is SmallGrid grid)
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} connections after the art: {string.Join("; ", grid.OpenEnds.Select(c => c == null ? "none" : $"{c.ConnectionType}/{c.ConnectionRole} {(c.Transform != null ? st.transform.InverseTransformPoint(c.Transform.position).ToString("0.00") : "no transform")}"))}.");

            // The roller shafts' ends outside the rails turn while the machine runs: the top of each roller moves towards the discharge
            // end (+x), which is a turn about -z. The feed roller (A) shows a cap at both ends, the discharge roller (B) at the front only (the
            // gearbox is on its back end). They are added after the colour change so they wear the same paint material.
            // On the other hand the discharge end is at -x, so the turn is about +z.
            var spin = leftToRight ? Vector3.forward : Vector3.back;
            MachineArt.AddSpinner(st, name + "_RollerCaps", P(RollerA.x, RollerA.y, 0f), spin, RollerDegreesPerSecond);
            MachineArt.AddSpinner(st, name + "_RollerCap", P(RollerB.x, RollerB.y, 0f), spin, RollerDegreesPerSecond);

            // Collision in the machine's shape: the low frame with the drum; the climb in two steps; the hood on the cake box; the hopper;
            // the console. The Purifier's own solid colliders are on its body child, not the root, so SetCollision does not switch them
            // off: they still fill the donor's two cells (the hopper and console end). Not yet seen in game.
            MachineArt.SetCollision(st, new[] { Box(-0.25f, 1.75f, 0f, 0.30f, -0.25f, 0.25f), Box(0.25f, 0.75f, 0.30f, 0.80f, -0.22f, 0.22f), Box(0.75f, 1.25f, 0.30f, 1.10f, -0.22f, 0.22f),
                Box(1.20f, 1.77f, 0.25f, 1.19f, -0.257f, 0.257f), Box(-0.25f, 0.25f, 0.30f, 1.0f, -0.25f, 0.215f), Box(0.305f, 0.675f, 0f, 0.895f, 0.06f, 0.22f) }.Select(M).ToArray());

            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). 1: feet, flat rails, the rails up the climb on their posts,
            // the two cross ties and the cake box's pedestal. 2: + rollers A, C, B on their shafts with hangers and bearing plate, the
            // vacuum box and its drain duct, the filtrate drum, the feed hopper and its lid, the discharge hood and the cake box.
            // Finished: + casing, cloth, pipes and flanges, inlet block, drive, console, terminal trunk, the plates and the arrow.
            var sides = new[] { -1, 1 };
            var stage1 = new List<Bounds>();
            foreach (var s in sides)
                stage1.AddRange(new[] { Strip(-0.23f, -0.17f, -0.06f, 0.205f, s), Strip(-0.245f, 0.345f, 0.185f, 0.2545f, s), Strip(0.26f, 1.37f, 0.18f, 0.90f, s),
                    Strip(0.77f, 0.83f, 0.05f, 0.80f, s), Strip(1.23f, 1.29f, 0.05f, 0.80f, s) });
            stage1.AddRange(new[] { 0.80f, 1.26f }.Select(x => Box(x - 0.035f, x + 0.035f, -0.06f, 0.075f, -0.255f, 0.255f)));
            stage1.Add(Box(1.515f, 1.745f, -0.06f, 0.265f, -0.225f, 0.225f));
            var stage2 = new List<Bounds>();
            foreach (var r in new[] { RollerA, RollerC, RollerB }) stage2.Add(Box(r.x - 0.101f, r.x + 0.101f, r.y - 0.101f, r.y + 0.101f, -0.141f, 0.141f));
            foreach (var r in new[] { RollerA, RollerC }) stage2.Add(Box(r.x - 0.021f, r.x + 0.021f, r.y - 0.021f, r.y + 0.021f, -0.2005f, 0.2005f));
            stage2.Add(Box(RollerB.x - 0.021f, RollerB.x + 0.021f, RollerB.y - 0.021f, RollerB.y + 0.021f, -0.245f, 0.245f));
            foreach (var r in new[] { RollerA, RollerC }) stage2.AddRange(sides.Select(s => Strip(r.x - 0.051f, r.x + 0.051f, 0.10f, 0.20f, s)));
            stage2.AddRange(new[] { Box(1.305f, 1.415f, 0.735f, 0.905f, 0.214f, 0.245f), Box(0.38f, 1.25f, 0.25f, 0.86f, -0.046f, 0.046f), Box(0.855f, 0.945f, 0.095f, 0.63f, -0.195f, -0.095f),
                Box(0.73f, 1.31f, 0.015f, 0.285f, -0.14f, 0.14f), Box(-0.26f, 0.2515f, 0.25f, 0.985f, -0.26f, 0.29f), Box(-0.26f, 0.26f, 0.975f, 1.005f, -0.26f, 0.23f),
                Box(1.195f, 1.7575f, 0.735f, 1.192f, -0.22f, 0.22f), Box(1.485f, 1.78f, 0.225f, 0.775f, -0.275f, 0.275f) });
            MachineArt.StagesFromBody(st, "BuildState02", stage1.Select(M).ToArray(), stage2.Select(M).ToArray());
            MachineArt.GhostFromBody(st, "BuildState02");
        }
    }
}
