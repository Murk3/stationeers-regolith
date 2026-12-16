using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using Murk.Regolith.Patches;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The Nutrient Doser on the one-cell in-line liquid tank (Art/blender/make_nutrientdoser.py; figures from Art/review/nutrient_doser_wiring.md). By default it lies with the pipe along x
    /// through the bottom of the pot and the lid up (the donor stands its pipe upright and runs it through the middle). The body is wholly new; the donor's two pipe ends are turned a quarter round z
    /// to meet it, and the game's turn-while-placing data is worked out again from them.
    /// It is built from its kit alone, so if the donor has more than one build state only the finished one is kept.
    /// </summary>
    internal static class NutrientDoserArt
    {
        public static void Apply(List<Thing> sources, Structure doser, MultiConstructor kit)
        {
            try
            {
                var states = doser.BuildStates;
                int had = states?.Count ?? 0;
                if (had > 1)
                {
                    var finished = states[had - 1];
                    finished.Tool = states[0].Tool;
                    doser.BuildStates = new List<BuildState> { finished };
                    if (finished.LinkedGameObjects != null) foreach (var g in finished.LinkedGameObjects) if (g != null) g.SetActive(true);
                }
                if (doser.BuildStates != null && doser.BuildStates.Count > 0 && doser.BuildStates[0].Tool != null)
                {
                    doser.BuildStates[0].Tool.ToolEntry = kit;
                    doser.BuildStates[0].Tool.EntryQuantity = 1;
                }
                else Plugin.Log.LogWarning("[Regolith] Nutrient Doser: the donor has no kit step to hand the kit to.");
                MachineArt.ReplaceMeshes(doser, "NutrientDoser_Body", null, null, null);   // nothing of the donor's mesh is kept
                LayDown(doser);
                MachineArt.GhostFromBody(doser);
                // the click zone over the lid, a few millimetres proud of the donor's round collider
                NutrientDoser.InstallSlot(doser, sources, new Vector3(0f, 0.185f, 0f), new Vector3(0.33f, 0.14f, 0.33f));
                var ends = (doser as SmallGrid)?.OpenEnds;
                Plugin.Log.LogInfo($"[Regolith] Nutrient Doser: donor had {had} build state(s), the doser has {doser.BuildStates?.Count ?? 0}; pipe ends {(ends == null ? "none" : string.Join(" | ", ends.Where(e => e?.Transform != null).Select(e => $"{doser.transform.InverseTransformPoint(e.Transform.position):0.00} facing {doser.transform.InverseTransformDirection(e.Transform.forward):0}")))}; volume {(doser as Assets.Scripts.Objects.Pipes.Pipe)?.GetVolume.ToFloat() ?? -1f:0.#} L; colliders {string.Join(", ", doser.GetComponentsInChildren<Collider>(true).Select(c => c.GetType().Name + " " + c.name))}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Nutrient Doser art not applied: {e.GetType().Name}: {e.Message}"); }
        }

        /// <summary>Turns everything hung on the donor's root (its two pipe ends) a quarter round z, so the pipe runs along x instead of y, and sets the placement rotation data to match.</summary>
        private static void LayDown(Structure doser)
        {
            var root = doser.transform;
            var turn = Quaternion.Euler(0f, 0f, -90f);   // the donor's up (+y) becomes +x
            foreach (var child in root.Cast<Transform>().ToList())
            {
                child.localPosition = turn * child.localPosition;
                child.localRotation = turn * child.localRotation;
            }
            if (doser is ISmartRotatable rotatable)
            {
                SmartRotate.AutomaticSetup(rotatable);
                Plugin.Log.LogInfo($"[Regolith] Nutrient Doser: placement turning set to {rotatable.GetConnectionType()} [{string.Join(",", rotatable.GetOpenEndsPermutation())}].");
            }
            else Plugin.Log.LogWarning("[Regolith] Nutrient Doser: the donor has no turn-while-placing data.");
        }
    }
}
