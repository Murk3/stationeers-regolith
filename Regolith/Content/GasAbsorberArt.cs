using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Gas Absorber (Art/blender/make_absorber.py; playbook Art/MACHINE-ART.md, section "Gas Absorber"; function in
    /// DESIGN-NOTES-ABSORBER.md). A bubble column designed from scratch on the Advanced Furnace's class and cells: only the donor's
    /// widgets are kept (console, pressure gauge, front feet with power and data, the bin, the door pair and the separate controls).
    /// Call Apply on a clone of StructureAdvancedFurnace after the igniter is removed, as the registry does for the other reactors.
    /// All positions are in the machine's root frame (x right, y up, z forward). Cells: 3 x 3 in plan, 5 high (y -0.5 to 1.5).
    ///   gas in       Pipe/Input, MOVED: (0, 0, -0.81) facing +z, pipe cell (0, 0, -1.0): the sparger at the foot           -> InputNetwork
    ///   gas out      Pipe/Output, MOVED: (0, 1.5, -0.81) facing +z, pipe cell (0, 1.5, -1.0): the bonnet on the crown      -> OutputNetwork
    ///   liquid out   PipeLiquid/Output2, the donor's, MOVED: (0.5, 0, -0.81), pipe cell (0.5, 0, -1.0): low, through the pump -> OutputNetwork2
    ///   liquid in    PipeLiquid/Input2, ADDED (MachineArt.AddLiquidInlet): (-0.5, 1.0, -0.81), pipe cell (-0.5, 1.0, -1.0)   -> InputNetwork2
    ///   cooling in   PipeLiquid/Input, ADDED (MachineArt.AddPipeConnection, "RegolithAbsorberCoolIn"): (0, 0.5, -0.81), pipe cell (0, 0.5, -1.0)
    ///   cooling out  PipeLiquid/Output, ADDED ("RegolithAbsorberCoolOut"): (0, 1.0, -0.81), pipe cell (0, 1.0, -1.0). The coil's two ports
    ///                are in no device field: Patches/GasAbsorberPatches.cs finds them in OpenEnds by those names.
    ///   chute in     Chute/Input, MOVED up one metre with the bin: cell (1.0, 1.0, 0): solid reagents
    ///   chute out    Chute/Output, the donor's, unmoved: cell (-1.0, 0, 0): precipitate; the emptying lever opens its doors
    ///   power, data  the donor's, unmoved: (-0.5, -0.5, 0.82) and (0.5, -0.5, 0.82)
    /// Level glass: a lens in the sight glass on the column's front (0, 0.98, 0.399), 0.48 tall, lit while the chamber holds liquid and as
    /// tall as the chamber's liquid share (Atmosphere.LiquidVolumeRatio, a vanilla value) against FullRatio.
    /// Paintable: column, head, bonnet, chute housings and ducts, pedestal, gas pipes and their flanges. Fixed: skirt, body flange, bands,
    /// nozzle flanges, liquid pipes and blue flanges, pump, motor and plinth, sight-glass frame, gauge nozzle.
    /// </summary>
    internal static class GasAbsorberArt
    {
        public const string LevelName = "RegolithAbsorberLevel";
        /// <summary>The cursor-target names of the cooling coil's two ports; the behaviour code finds the connections by them.</summary>
        public const string CoolInName = "RegolithAbsorberCoolIn", CoolOutName = "RegolithAbsorberCoolOut";
        /// <summary>The share of the chamber's volume that liquid fills when the glass reads full. For the behaviour side to tune.</summary>
        public static float FullRatio = 0.5f;
        /// <summary>The Gas Absorber's column: the litres of liquid it holds when the glass reads full (100 %). Its chamber is the Advanced Furnace's 1,000 L, so the rest is gas space.</summary>
        public static float FullLitres = 100f;
        /// <summary>The share of a chamber the column's liquid fills when full: FullLitres over the chamber's volume.</summary>
        public static float ColumnFullRatio(Assets.Scripts.Atmospherics.Atmosphere a)
        {
            float volume = a != null ? a.Volume.ToFloat() : 0f;
            return volume > 1f ? Mathf.Min(1f, FullLitres / volume) : 0.1f;
        }
        private static readonly Vector3 LevelCentre = new Vector3(0f, 0.98f, 0.399f);
        private const float LevelHeight = 0.48f;

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            MachineArt.ReplaceMeshes(st, "GasAbsorber_Body",
                new[] { Box(-0.30f, 0.30f, -0.60f, 0.40f, 0.60f, 0.82f),          // console
                        Box(-0.13f, 0.13f, 0.385f, 0.70f, 0.555f, 0.80f),         // pressure gauge and its stem, where the donor has them
                        Box(-0.62f, 0.62f, -0.62f, -0.36f, 0.55f, 0.85f) },       // front feet, power and data plates
                new[] { Box(-0.23f, -0.095f, 0.19f, 0.335f, 0.735f, 0.80f),       // the igniter's frame
                        Box(-0.13f, 0.13f, 0.595f, 0.70f, 0.575f, 0.60f) }, null); // one triangle of the donor's door dome that the gauge box takes (as the Catalytic Converter)
            MachineArt.Hide(st, "InteriorGlow");
            // Ports. The bin goes up the +x side by offset (the furnace drives it at run time); the pipes go to their cells at the rear.
            MachineArt.MoveByOffset = true;
            MachineArt.MoveGroup(st, new Vector3(0f, 1.0f, 0f), "BinSlot1", "BoxColliderTriggerEntry");
            MachineArt.MoveByOffset = false;
            MachineArt.MoveConnection(st, "Chute", "Input", new Vector3(1.0f, 1.0f, 0f), Vector3.left);
            MachineArt.AddLiquidInlet(st, new Vector3(-0.5f, 1.0f, -0.81f), Vector3.forward);                     // ADDED before the donor's liquid port moves: it copies that port's cursor target
            MachineArt.MoveConnection(st, "Pipe", "Input", new Vector3(0f, 0f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "Pipe", "Output", new Vector3(0f, 1.5f, -0.81f), Vector3.forward);
            MachineArt.MoveConnection(st, "PipeLiquid", "Output2", new Vector3(0.5f, 0f, -0.81f), Vector3.forward);
            // The cooling coil's ports (COIL in the script), after the moves so no move can take them: cursor targets copied from this
            // machine's own liquid port. Optional to connect; no device field holds them.
            MachineArt.AddPipeConnection(st, st, NetworkType.PipeLiquid, ConnectionRole.Input, new Vector3(0f, 0.5f, -0.81f), Vector3.forward, CoolInName);
            MachineArt.AddPipeConnection(st, st, NetworkType.PipeLiquid, ConnectionRole.Output, new Vector3(0f, 1.0f, -0.81f), Vector3.forward, CoolOutName);
            if (st is Assets.Scripts.Objects.Pipes.DeviceInputOutput ports)
            {
                string At(Connection c) => c == null ? "none" : c.Transform == null ? "no transform" : $"{c.ConnectionType}/{c.ConnectionRole} {st.transform.InverseTransformPoint(c.Transform.position):0.00}";
                Plugin.Log.LogInfo($"[Regolith] {st.PrefabName} device connection fields after the moves: Input {At(ports.InputConnection)}; Input2 {At(ports.InputConnection2)}; Output {At(ports.OutputConnection)}; Output2 {At(ports.OutputConnection2)}.");
            }
            // Collision in the machine's shape: column (on the root's own box), pedestal, bin housing and duct, door housing and duct, pump on its plinth, bonnet.
            MachineArt.SetCollision(st, Box(-0.34f, 0.34f, -0.60f, 1.45f, -0.34f, 0.34f), Box(-0.30f, 0.30f, -0.60f, 0.42f, 0.30f, 0.70f),
                Box(0.26f, 0.78f, 0.80f, 1.28f, -0.25f, 0.25f), Box(-0.72f, -0.30f, -0.60f, 0.31f, -0.28f, 0.28f),
                Box(0.40f, 0.62f, -0.60f, 0.13f, -0.30f, 0.12f), Box(-0.16f, 0.16f, 1.40f, 1.68f, -0.16f, 0.16f));
            var cells = st.Bounds; cells.SetMinMax(cells.min, new Vector3(cells.max.x, 1.70f, cells.max.z));
            MachineArt.SetFootprint(st, cells, solid: false); // 5 cells high, as the Kroll Retort; the collision above is the solid part
            // The level glass.
            MachineArt.AddIndicator(st, LevelName, LevelCentre, new Vector3(0.050f, LevelHeight, 0.008f), "AbsorberLiquid", "ColorBlue");
            var lens = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == LevelName);
            if (lens != null) { var bar = lens.gameObject.AddComponent<AbsorberLevelBar>(); bar.FullHeight = LevelHeight; bar.Foot = LevelCentre.y - LevelHeight * 0.5f; }
            else Plugin.Log.LogWarning($"[Regolith] Level glass not added to {st.PrefabName}: its lens was not made.");
            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). 1: the skirt alone, a solid round base.
            // 2: + the column with its body flange and head. 3: + bin housing and duct, door housing and duct with its legs, bonnet, pedestal,
            // pump, motor and plinth. Finished: + every pipe and flange, the sight glass, the gauge's nozzle, console, gauge, power and data feet.
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.38f, 0.38f, -0.61f, -0.375f, -0.38f, 0.38f) },
                new[] { Box(-0.39f, 0.39f, -0.61f, 1.445f, -0.39f, 0.385f) }, // z to 0.385: the sight glass's frame reaches 0.395 and must not come with the column
                new[] { Box(0.25f, 0.78f, 0.68f, 1.30f, -0.26f, 0.26f), Box(-0.72f, -0.29f, -0.61f, 0.31f, -0.30f, 0.30f), Box(-0.20f, 0.20f, 1.33f, 1.70f, -0.20f, 0.20f),
                        Box(-0.31f, 0.31f, -0.61f, 0.43f, 0.115f, 0.69f), Box(0.36f, 0.64f, -0.61f, 0.14f, -0.31f, 0.125f) });
            MachineArt.GhostFromBody(st);
        }
    }

    /// <summary>Scales the sight glass's column to the liquid in the absorber's chamber. Empty shows a sliver, so the glass can be found.</summary>
    internal class AbsorberLevelBar : MonoBehaviour
    {
        public float FullHeight = 0.48f, Foot;
        private Assets.Scripts.Objects.Pipes.DeviceAtmospherics _machine;
        private float _shown = -1f, _next;

        private void Start() { _machine = GetComponentInParent<Assets.Scripts.Objects.Pipes.DeviceAtmospherics>(); Set(0f); }

        private void Set(float fill)
        {
            float f = Mathf.Max(0.02f, Mathf.Clamp01(fill));
            var s = transform.localScale; s.y = f; transform.localScale = s;
            var p = transform.localPosition; p.y = Foot + FullHeight * f * 0.5f; transform.localPosition = p;
        }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.25f;
            // The chamber's atmosphere is the game's own state, which the game sends to clients too (FurnaceBase.OnAtmosphereClient): no host-only guard.
            if (_machine == null || _machine.ReferenceId == 0L || _machine.InternalAtmosphere == null) return;
            float fill = _machine.InternalAtmosphere.LiquidVolumeRatio / Mathf.Max(0.01f, GasAbsorberArt.ColumnFullRatio(_machine.InternalAtmosphere));
            if (float.IsNaN(fill) || Mathf.Abs(fill - _shown) < 0.002f) return;
            _shown = fill; Set(fill);
        }
    }
}
