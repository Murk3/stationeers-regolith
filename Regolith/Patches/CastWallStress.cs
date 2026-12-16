using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The cracking of a stressed wall stops when the overpressure does. The game sets a wall's Stressed flag (which starts the loop of cracking sounds) only while the
    /// pressure across it is over the wall's whole rating, and never switches it off again: a wall that is merely damaged keeps cracking until it is fully repaired, long after the room is
    /// safe. On our cast walls this checks every second: if the pressure across the wall (the cell it stands in and the cell in front of it, as MarscreteHeat reads the heat) is no longer over
    /// the game's own stress level (80 % of the wall's rating, Thing.StressedRatio), the flag is cleared. While there is still stress the game sets it again each tick, so the cracking
    /// goes on as before whilst damage is being done. Runs on every machine, because each one starts the sound from its own flag.
    /// </summary>
    internal class CastWallStress : MonoBehaviour
    {
        private static readonly Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        private Wall _wall; private float _next;

        private void Update()
        {
            if (_next == 0f) { _next = Time.time + UnityEngine.Random.value * 1f; return; } // start at a random point, so they do not all run on one frame
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            if (_wall == null) _wall = GetComponent<Wall>();
            if (_wall == null || !_wall.Stressed || _wall.ReferenceId == 0L) return;
            try
            {
                var c = Controller(_wall); if (c == null) return;
                float limit = _wall.maxPressureDelta * Thing.StressedRatio, worst = 0f;
                var ahead = _wall.ThingTransform.forward * 2f;
                foreach (var face in WallFaces.Spots(_wall))
                {
                    var a = c.SampleGlobalAtmosphere(new WorldGrid(face));
                    var b = c.SampleGlobalAtmosphere(new WorldGrid(face + ahead));
                    if (a == null || b == null) return;   // cannot tell: leave the flag as the game has it
                    worst = Mathf.Max(worst, Mathf.Abs(a.PressureGassesAndLiquids.ToFloat() - b.PressureGassesAndLiquids.ToFloat()));
                }
                if (limit > 0f && worst <= limit) _wall.Stressed = false;
            }
            catch (Exception e) { Plugin.Debug("Cast wall stress check failed: " + e.Message); }
        }
    }
}
