using System;
using System.Linq;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Plaster cladding is a render, so it must sit on a cast concrete or marscrete piece: placing it against a metal wall or a frame, or in the open, is
    /// refused with the reason. It stands in the same plane as the wall behind it (or a block's face), parallel to it; only one cladding may take a face.
    /// Cladding left with nothing behind it is wrecked by CladdingWatch.
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CanConstruct))]
    internal static class CladdingBackingPatch
    {
        public static bool IsCladding(Thing t) => t != null && t.PrefabName != null && t.PrefabName.StartsWith("StructureRegolithPlasterCladding");

        private static bool IsCast(Thing t) => t != null && t.PrefabName != null && t.PrefabName.StartsWith("StructureRegolith") && (t.PrefabName.Contains("Concrete") || t.PrefabName.Contains("Marscrete"));

        /// <summary>Is there a cast piece behind a cladding at <paramref name="pos"/> facing <paramref name="normal"/>? Another cladding on the same face is reported through <paramref name="doubled"/>.</summary>
        public static bool HasBacking(Structure self, Vector3 pos, Vector3 normal, out bool doubled)
        {
            doubled = false;
            foreach (var c in Physics.OverlapSphere(pos, 2.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                var other = c.GetComponentInParent<Structure>();
                if (other == null || other == self) continue;
                if (IsCladding(other))
                {
                    if (self.IsCursor && other.ReferenceId != 0L && (other.ThingTransformPosition - pos).sqrMagnitude < 0.01f && Vector3.Dot(other.ThingTransform.forward, normal) > 0.99f) doubled = true; // one per face: a sheet on the other face of the wall faces the other way
                    continue;
                }
                if (!IsCast(other)) continue;
                var d = other.ThingTransformPosition - pos;
                if (other.PrefabName.Contains("Wall"))
                {
                    // a wall in this cell, parallel, within a hand's width of the same plane
                    if (Mathf.Abs(Vector3.Dot(other.ThingTransform.forward, normal)) <= 0.99f) continue;
                    foreach (var face in WallFaces.Spots(other)) // a 2x2 backs a sheet on any of its four faces
                    {
                        var f = face - pos;
                        if (Mathf.Abs(Vector3.Dot(f, normal)) < 0.25f && Vector3.ProjectOnPlane(f, normal).sqrMagnitude < 0.25f) return true;
                    }
                }
                else
                {
                    // a block or foundation next door, across the face: centres about one cell (2 m) apart along the normal
                    float along = Mathf.Abs(Vector3.Dot(d, normal));
                    if (along > 0.5f && along < 3.5f && Vector3.ProjectOnPlane(d, normal).sqrMagnitude < 2.2f) return true;
                }
            }
            return false;
        }

        /// <summary>Is a finished plaster cladding on this cast wall's face at <paramref name="pos"/> (either side)? It seals that face against seepage (CastSeepage).</summary>
        public static bool HasCladdingOn(Structure wall, Vector3 pos)
        {
            Vector3 normal = wall.ThingTransform.forward;
            foreach (var c in Physics.OverlapSphere(pos, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                var other = c.GetComponentInParent<Structure>();
                if (other == null || other == wall || !IsCladding(other) || other.ReferenceId == 0L || !other.IsStructureCompleted || other.IsBroken) continue;
                var d = other.ThingTransformPosition - pos;
                if (Mathf.Abs(Vector3.Dot(other.ThingTransform.forward, normal)) > 0.99f && Mathf.Abs(Vector3.Dot(d, normal)) < 0.3f && Vector3.ProjectOnPlane(d, normal).sqrMagnitude < 0.5f) return true;
            }
            return false;
        }

        [HarmonyPostfix]
        private static void Postfix(Structure __instance, ref CanConstructInfo __result)
        {
            try
            {
                if (!__result.CanConstruct || !IsCladding(__instance)) return;
                bool backed = HasBacking(__instance, __instance.ThingTransformPosition, __instance.ThingTransform.forward, out bool doubled);
                if (doubled) __result = CanConstructInfo.InvalidPlacement(Loc.T("RegolithCladdingDoubled", "This face already has plaster cladding"));
                else if (!backed) __result = CanConstructInfo.InvalidPlacement(Loc.T("RegolithCladdingNeedsBacking", "Plaster cladding needs a concrete or marscrete surface behind it"));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Cladding placement check failed: " + e.Message); }
        }
    }

    /// <summary>On a placed cladding, host only: every couple of seconds, if the cast piece behind it is gone, the cladding is wrecked.
    /// Given a grace period after it appears (loading a save, building) so it is not wrecked before its neighbours exist.</summary>
    internal class CladdingWatch : MonoBehaviour
    {
        private Structure _st;
        private float _next, _born = -1f;

        private void Update()
        {
            if (_next == 0f) { _next = Time.time + UnityEngine.Random.value * 2f; return; } // start at a random point, so they do not all run on one frame
            if (Time.time < _next) return;
            _next = Time.time + 2f;
            if (Murk.Regolith.Multiplayer.IsClient || !Assets.Scripts.GameManager.RunSimulation) return;
            if (_st == null) _st = GetComponent<Structure>();
            if (_st == null || _st.ReferenceId == 0L || _st.IsBroken || !_st.IsStructureCompleted) return;
            if (_born < 0f)
            {
                _born = Time.time;
                bool back = CladdingBackingPatch.HasBacking(_st, _st.ThingTransformPosition, _st.ThingTransform.forward, out _);
                Plugin.Log.LogInfo($"[Regolith] Cladding seen: {_st.PrefabName} {_st.ReferenceId} at {_st.ThingTransformPosition:0.00}, facing {_st.ThingTransform.forward:0.00}, backing {(back ? "found" : "NOT found")}.");
            }
            if (Time.time - _born < 20f) return;
            try
            {
                if (CladdingBackingPatch.HasBacking(_st, _st.ThingTransformPosition, _st.ThingTransform.forward, out _)) return;
                Plugin.Debug($"{_st.PrefabName} {_st.ReferenceId}: nothing behind it any more; it comes away.");
                CastSounds.PlayAt(_st.ThingTransformPosition, burst: true);
                _st.DamageState.Damage(Assets.Scripts.Objects.ChangeDamageType.Increment, _st.ThingHealth + 10f, Assets.Scripts.Objects.DamageUpdateType.Brute);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Cladding watch failed: " + e.Message); }
        }
    }
}
