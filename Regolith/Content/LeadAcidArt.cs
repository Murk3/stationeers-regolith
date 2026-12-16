using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The look of the Lead-Acid Battery bank (Art/blender/make_leadacid.py; playbook Art/MACHINE-ART.md, section "Lead-Acid Battery").
    /// Designed from scratch on the Station Battery's class and cells: six flooded cells in jars on a bunded tray inside a light rack, lead
    /// posts joined by copper links, a vent cap on each cell, an isolator panel on the +x end, an acid manifold. Kept from the donor's mesh:
    /// the three connection plates and the switch's bezel. Kept as they are: the switch, and the five charge bars front and rear (the game
    /// switches them by charge state), which stand on two meter housings of ours.
    /// All positions are in the machine's root frame (x right, y up, z forward). Cells: the donor's, 2 x 2 in plan, 2 high; unchanged.
    ///   data          the donor's: (0, 0, -0.33) facing +z, rear
    ///   power out     the donor's: (0.5, 0, -0.33) facing +z, rear
    ///   power in      the donor's: (0.5, 0, 0.82) facing -z, front
    ///   acid          ADDED: PipeLiquid/Input at (0, 0, 0.82) facing -z, front, pipe cell (0, 0, 1.0), beside the power input (PROBE)
    ///   emptying lever on the valve chest above the acid flange: its bar x -0.224..0.061 at y 0.21 on the face z 0.709
    ///   level gauge   a sight glass on the front beside the riser: a column 0.22 tall at (-0.12, 0.495, 0.664), lit and grown by the acid held
    /// Paintable: the six jars, the isolator panel, the valve chest. Fixed: tray and its yellow lip, lids, posts, vent caps, links,
    /// manifold, meter housings, flange, rack, sight-glass frame.
    /// </summary>
    internal static class LeadAcidArt
    {
        public const string LevelName = "RegolithAcidLevel", PortName = "RegolithAcidConnection";
        /// <summary>The acid connection, root space, and the way it faces (from the pipe into the machine).</summary>
        public static readonly Vector3 PortAt = new Vector3(0f, 0f, 0.82f), PortInto = Vector3.back;
        private static readonly Vector3 LevelCentre = new Vector3(-0.12f, 0.495f, 0.664f);
        private const float LevelHeight = 0.22f;

        private static Bounds Box(float x0, float x1, float y0, float y1, float z0, float z1) { var b = new Bounds(); b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1)); return b; }

        public static void Apply(List<Thing> sources, Structure st)
        {
            if (st == null) return;
            MachineArt.ReplaceMeshes(st, "LeadAcid_Body",
                new[] { Box(-0.054f, 0.054f, -0.057f, 0.130f, -0.262f, -0.202f),    // data plate (measured: 0.098 wide, y -0.052..0.125, z -0.257..-0.207)
                        Box(0.446f, 0.554f, -0.057f, 0.130f, -0.262f, -0.202f),     // power-out plate
                        Box(0.446f, 0.554f, -0.057f, 0.130f, 0.702f, 0.762f),       // power-in plate
                        Box(0.763f, 0.786f, 0.578f, 0.664f, 0.435f, 0.553f) },      // the switch's bezel on the +x face
                null, null);
            // Collision: the tray with the cells, the isolator panel, the rack's top.
            MachineArt.SetCollision(st, Box(-0.27f, 0.767f, -0.05f, 0.60f, -0.212f, 0.712f), Box(-0.278f, 0.716f, 0.60f, 0.66f, -0.22f, 0.706f));
            // The acid port. Its cursor target is copied from a real liquid port (the Advanced Furnace's).
            var liquidDonor = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureAdvancedFurnace");
            MachineArt.AddPipeConnection(st, liquidDonor, NetworkType.PipeLiquid, ConnectionRole.Input, PortAt, PortInto, PortName);
            // The emptying lever, on the valve chest above the flange (the chamber's lever: mesh x -0.314..-0.029, y 0.576..0.696, face z 0.215).
            var chamber = sources.FirstOrDefault(q => q != null && q.PrefabName == "StructureEvaporationChamber");
            Murk.Regolith.Patches.EmptyLever.Install(st, chamber, new Vector3(0.09f, -0.426f, 0.494f));
            // The level gauge: a lens in the sight glass, lit while the bank holds acid and as tall as the share it holds.
            MachineArt.AddIndicator(st, LevelName, LevelCentre, new Vector3(0.030f, LevelHeight, 0.008f), "AcidLevel", "ColorYellow");
            var lens = st.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == LevelName);
            if (lens != null) { var bar = lens.gameObject.AddComponent<LeadAcidLevelBar>(); bar.FullHeight = LevelHeight; bar.Foot = LevelCentre.y - LevelHeight * 0.5f; }
            else Plugin.Log.LogWarning($"[Regolith] Acid level gauge not added to {st.PrefabName}: its lens was not made.");
            // Stages (the same boxes as STAGES in Art/blender/review_stages.py). 1: the tray and the rack. 2: + the six jars with their lids,
            // the isolator panel, the valve chest. Finished: + posts, vent caps, links, manifold, meter housings and charge bars, flange,
            // sight glass, connection plates, switch, lever.
            MachineArt.StagesFromBody(st, null,
                new[] { Box(-0.28f, 0.77f, -0.06f, 0.08f, -0.22f, 0.72f), Box(-0.285f, 0.72f, 0.045f, 0.665f, -0.2205f, -0.1875f), Box(-0.285f, 0.72f, 0.045f, 0.665f, 0.6735f, 0.7065f),
                        Box(-0.285f, -0.24f, 0.62f, 0.665f, -0.2205f, 0.7065f) },
                new[] { Box(-0.235f, 0.735f, 0.06f, 0.535f, -0.17f, 0.65f), Box(0.7205f, 0.7675f, 0.045f, 0.705f, 0.05f, 0.61f), Box(-0.245f, 0.125f, 0.07f, 0.35f, 0.635f, 0.714f) });
            MachineArt.GhostFromBody(st);
        }
    }

    /// <summary>Scales the sight glass's column to the acid the bank holds. Empty shows a sliver, so the glass can be found.</summary>
    internal class LeadAcidLevelBar : MonoBehaviour
    {
        public float FullHeight = 0.22f, Foot;
        private Thing _machine;
        private float _shown = -1f;

        private void Start() { _machine = GetComponentInParent<Thing>(); Set(0f); }

        private void Set(float fill)
        {
            float f = Mathf.Max(0.02f, Mathf.Clamp01(fill));
            var s = transform.localScale; s.y = f; transform.localScale = s;
            var p = transform.localPosition; p.y = Foot + FullHeight * f * 0.5f; transform.localPosition = p;
        }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return; // host-only state: a client keeps the rest pose (an empty glass)
            if (_machine == null || _machine.ReferenceId == 0L || !Murk.Regolith.Patches.LeadAcid.Is(_machine)) return;
            float fill = Murk.Regolith.Patches.LeadAcid.Fraction(_machine);
            if (Mathf.Abs(fill - _shown) < 0.002f) return;
            _shown = fill; Set(fill);
        }
    }
}
