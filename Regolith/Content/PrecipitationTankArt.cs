using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Precipitation Tank (Art/blender/make_precipitationtank.py; playbook Art/MACHINE-ART.md, section "Precipitation Tank";
    /// requirements in DESIGN-NOTES-PRECIPITATION-TANK.md; wiring note Art/review/precipitation_tank_wiring.md). A heated, stirred vessel
    /// designed from scratch on the Evaporation Chamber's class and cells. Kept from the donor's mesh: its control box, and its power and
    /// data plates, which go from the front feet to the back. Kept as they are: switch, wheel, gauge needle, screen and Open lever.
    /// Call Apply on a clone of StructureEvaporationChamber. All positions are in the machine's root frame (x right, y up, z forward).
    /// Footprint: the donor's own, 2 x 2 small cells (x -0.75..0.25, z -0.75..0.25) and three rows (y 0, 0.5, 1.0). The body runs from
    /// y -0.5 to y 1.49 (the first build's levels, less its plinth), so the machine is placed one step above the floor row.
    ///   A   liquor in    PipeLiquid/Input, the donor's, MOVED: (-0.5, 1.0, -0.81) facing +z, pipe cell (-0.5, 1.0, -1.0)
    ///   B   reagent in   PipeLiquid/Input2, ADDED (MachineArt.AddPipeConnection): (0, 1.0, -0.81), pipe cell (0, 1.0, -1.0). No device field holds it
    ///   OUT liquor out   PipeLiquid/Output2, ADDED: (-0.5, 0, -0.81), pipe cell (-0.5, 0, -1.0). No device field holds it
    ///   GAS gas in       Pipe/Input, ADDED: (-0.81, 0, 0) facing +x, pipe cell (-1.0, 0, 0): the -x side, low, front cell. No device field holds it
    ///   VENT gas out     Pipe/Output, the donor's, MOVED: (-0.5, 1.31, -0.5) facing down, pipe cell (-0.5, 1.5, -0.5)
    ///   PWR power        Power/Input, the donor's, MOVED: (-0.5, 0.5, -0.84) facing +z, cable cell (-0.5, 0.5, -1.0)
    ///   DATA data        Data/None, the donor's, MOVED: (0, 0.5, -0.84) facing +z, cable cell (0, 0.5, -1.0)
    ///   SOLIDS chute out Chute/Output: the donor's heat input (Pipe/Input2) CONVERTED in place (MachineArt.AddExport), at the centre of the
    ///                    chute cell (0.5, 0, -0.5) facing -x; the Advanced Furnace's two door leaves; marker "SaltOutlet" at that centre
    /// Paintable: shell, cover, cowl, motor, vent nozzle; it starts grey, not the donor's orange. Fixed: everything else.
    /// </summary>
    internal static class PrecipitationTankArt
    {
        public const string ReagentInletName = "RegolithPrecipitationReagentInlet";
        public const string LiquorOutletName = "RegolithPrecipitationLiquorOutlet";
        public const string GasInletName = "RegolithPrecipitationGasInlet";
        public const string OutletMarker = "SaltOutlet";
        /// <summary>Centre of the chute cell the filter cake leaves into.</summary>
        public static readonly Vector3 ChuteCell = new Vector3(0.5f, 0f, -0.5f);

        // The donor's two plates: the plate, its marks and socket, on the block that carries it (PLATES and plate_box in the script).
        private static readonly float[] PlateX = { 0f, -0.5f };                  // data, power
        private const float PlateUp = 0.5f;                                      // to the cell row y 0.5
        private static readonly Vector3 Stage = new Vector3(0f, 8f, 0f);         // where MoveVanilla parks them until TurnPlates has turned them

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            // Body. Kept: the control box (a box x -0.523..0.024, y 0.535..1.147 that runs from the vessel's axis to its face at z 0.244) and
            // the two plates. The donor's jacket has our shell's radius, so what of it lies inside the control box's keep box is dropped.
            // +-0.056, not +-0.048: the donor's power plate is x -0.547..-0.449, off its cell's centre; the tighter box dropped the triangles
            // that reach x -0.449 and left a wedge of the plate's face (seen in game as flicker at the power plate).
            var plates = PlateX.Select(cx => Box(cx - 0.056f, cx + 0.056f, -0.049f, 0.122f, 0.129f, 0.260f)).ToArray();
            MachineArt.MoveVanilla = plates.Select(b => (b, Stage)).ToArray();
            MachineArt.DropVanillaCylinders = new[] { (-0.25f, -0.25f, 0.415f, 0.50f, 1.20f) };
            MachineArt.ReplaceMeshes(st, "PrecipitationTank_Body", new[] { Box(-0.555f, 0.050f, 0.52f, 1.17f, -0.26f, 0.27f), plates[0], plates[1] }, null, "BuildState02");
            TurnPlates(st);
            // It starts grey, not the donor's orange; still paintable. The donor's wheel wears the game's grey paint.
            var grey = st.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name == "ColorGray");
            MachineArt.SetDefaultColour(st, grey);

            // Solids: the Advanced Furnace's two door leaves, turned half round to face +x (DOOR_SHIFT in the script), and a real output.
            // The heat input (Pipe/Input2) is converted in place into the Chute/Output, so no other connection's index changes.
            MachineArt.CopyParts(st, sources.FirstOrDefault(p => p != null && p.PrefabName == "StructureAdvancedFurnace"), Quaternion.Euler(0f, 180f, 0f), new Vector3(-0.528f, -0.038f, -0.5f), "Open1", "Open2");
            MachineArt.AddExport(st, new Vector3(0.12f, -0.08f, -0.5f), ChuteCell, Vector3.left,
                "RegolithOpen1", new Vector3(0.221f, 0f, -0.257f), 80f, "RegolithOpen2", new Vector3(0.221f, 0f, -0.743f), -80f, "Pipe", "Input2");
            MachineArt.AddMarker(st, OutletMarker, ChuteCell);

            // Pipes. The two added liquid ports copy the donor's own liquid port's cursor target (this machine is its own template), so
            // they are added before that port moves. Then the donor's liquid input, gas output, power and data go to their cells.
            MachineArt.AddPipeConnection(st, st, NetworkType.PipeLiquid, ConnectionRole.Input2, new Vector3(0f, 1.0f, -0.81f), Vector3.forward, ReagentInletName);
            MachineArt.AddPipeConnection(st, st, NetworkType.PipeLiquid, ConnectionRole.Output2, new Vector3(-0.5f, 0f, -0.81f), Vector3.forward, LiquorOutletName);
            // Gas in (low side): a copy of the donor's own gas port's cursor target (the vent's), added before the vent moves.
            // The only Pipe/Input in the list: the liquor inlet is PipeLiquid/Input, and the donor's Pipe/Input2 is the chute by now.
            MachineArt.AddPipeConnection(st, st, NetworkType.Pipe, ConnectionRole.Input, new Vector3(-0.81f, 0f, 0f), Vector3.right, GasInletName);
            MachineArt.MoveConnection(st, "PipeLiquid", "Input", new Vector3(-0.5f, 1.0f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(-0.5f, 1.31f, -0.5f), Vector3.down);
            MachineArt.MoveConnection(st, "Power", "Input", new Vector3(-0.5f, PlateUp, -0.84f), Vector3.forward);
            MachineArt.MoveConnection(st, "Data", "None", new Vector3(0f, PlateUp, -0.84f), Vector3.forward);
            if (st is SmallGrid grid)
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} connections after the art: {string.Join("; ", grid.OpenEnds.Select(c => c == null ? "none" : $"{c.ConnectionType}/{c.ConnectionRole} {(c.Transform != null ? st.transform.InverseTransformPoint(c.Transform.position).ToString("0.00") : "no transform")}"))}.");

            // Collision in the machine's shape: vessel and skirt down to the floor (on the root's own box), control box, filter box, drive, terminal box.
            MachineArt.SetCollision(st, Box(-0.65f, 0.15f, -0.50f, 1.21f, -0.65f, 0.15f),
                Box(-0.523f, 0.024f, 0.535f, 1.147f, 0.10f, 0.25f), Box(0.0f, 0.27f, -0.27f, 0.27f, -0.76f, -0.24f),
                Box(-0.40f, -0.10f, 1.21f, 1.49f, -0.40f, -0.10f), Box(-0.60f, 0.10f, 0.44f, 0.635f, -0.70f, -0.60f));
            // Cells: the donor's own (three rows from y 0). The row above (y 1.5) is NOT claimed: the vent's pipe goes there.

            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). The donor has two before the finished one; a third is
            // inserted for the cable step: kit, steel sheet, cable, electronic parts.
            // 1: the skirt. 2: + the vessel to its upper ring (open: no cover or drive) with the heater band, and the filter box with its
            // door frame. 3 (cable): + the wiring: the heater's terminal box and its conduit, the power and data terminal box on the back
            // and the two plates on it. Finished: + cover, drive, vent, pipes and flanges (the gas inlet's too) and the control box.
            MachineArt.InsertBuildState(st, "b");
            MachineArt.StagesFromBody(st, "BuildState02",
                new[] { Box(-0.62f, 0.12f, -0.51f, 0.101f, -0.62f, 0.12f) },
                new[] { Box(-0.685f, 0.185f, -0.51f, 1.171f, -0.685f, 0.185f), Box(-0.26f, 0.28f, -0.36f, 0.40f, -0.78f, -0.10f) },
                new[] { Box(-0.75f, -0.63f, 0.29f, 0.48f, -0.34f, -0.16f), Box(-0.72f, -0.68f, -0.51f, 0.31f, -0.27f, -0.23f), Box(-0.61f, 0.11f, 0.43f, 0.645f, -0.71f, -0.39f),
                        Box(-0.06f, 0.06f, 0.44f, 0.63f, -0.77f, -0.62f), Box(-0.56f, -0.44f, 0.44f, 0.63f, -0.77f, -0.62f) });
            MachineArt.GhostFromBody(st, "BuildState02");
        }

        /// <summary>
        /// MachineArt.MoveVanilla can shift kept triangles but not turn them, and the plates must face the other way: from the front (+z) to
        /// the back (-z). So ReplaceMeshes parks them at Stage, and this turns each half round about the vertical line through its own
        /// centre, lifts it to the row y 0.5 and sets its face on the footprint's back face: (x, y, z) -> (2cx - x, y + 0.5, -z - 0.5),
        /// face z 0.250 -> -0.750. Done on the body mesh and on any build state's draw mesh that holds the parked triangles.
        /// </summary>
        private static void TurnPlates(Structure st)
        {
            try
            {
                var meshes = new List<Mesh>();
                var body = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "BuildState02");
                if (body != null && body.sharedMesh != null) meshes.Add(body.sharedMesh);
                var field = typeof(BuildState).GetField("initialDrawData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null && st.BuildStates != null)
                    foreach (var bs in st.BuildStates)
                    {
                        var dd = bs == null ? null : field.GetValue(bs);
                        var mesh = dd?.GetType().GetField("mesh", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(dd) as Mesh;
                        if (mesh != null && !meshes.Contains(mesh)) meshes.Add(mesh);
                    }
                int turned = 0, done = 0;
                foreach (var mesh in meshes)
                {
                    if (!mesh.isReadable || mesh.bounds.max.y < Stage.y * 0.5f) continue;   // only a mesh ReplaceMeshes built holds parked triangles
                    var v = mesh.vertices; var n = mesh.normals; int here = 0;
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (v[i].y < Stage.y * 0.5f) continue;
                        var p = v[i] - Stage;
                        float cx = PlateX.OrderBy(x => Mathf.Abs(x - p.x)).First();
                        v[i] = new Vector3(2f * cx - p.x, p.y + PlateUp, -p.z - 0.5f);
                        if (i < n.Length) n[i] = new Vector3(-n[i].x, n[i].y, -n[i].z);
                        here++;
                    }
                    mesh.vertices = v; if (n.Length == v.Length) mesh.normals = n;
                    mesh.RecalculateBounds(); turned += here; done++;
                }
                if (turned == 0) Plugin.Log.LogWarning($"[Regolith] {st.PrefabName}: no parked plate triangles found in {meshes.Count} meshes; the power and data plates are missing from the back.");
                else Plugin.Log.LogInfo($"[Regolith] {st.PrefabName}: power and data plates turned to the back: {turned} vertices in {done} of {meshes.Count} meshes.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Regolith] {st?.PrefabName}: plates not turned: {e.GetType().Name}: {e.Message}"); }
        }
    }
}
