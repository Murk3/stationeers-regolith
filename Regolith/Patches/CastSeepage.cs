using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using HarmonyLib;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Cast concrete and marscrete are not airtight (per the Lunarcrete article, it would need an interior coating). Host only, every five seconds, a cast wall
    /// (slab or window wall) lets gas seep from the higher-pressure side to the lower: moles = SeepageTuning.MolPerKPaSecond x pressure difference x time, never more than a quarter
    /// of the difference in one step. The default is low (a one-cell room at 100 kPa loses about 1 % a minute per wall) so it can be ignored for a long while. A plaster cladding
    /// on the wall's face seals it. A proper epoxy coating is a design note, see DESIGN-NOTES-EPOXY.md. Only cast wall pieces carry this component (ContentRegistry).
    /// </summary>
    internal class CastSeepage : MonoBehaviour
    {
        private const float Period = 5f;
        private static readonly Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        private Structure _st; private float _next;
        public bool Sealed { get; private set; }
        public float DeltaKPa { get; private set; }
        public float MolPerMinute { get; private set; }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + Period + UnityEngine.Random.value; // spread so the walls do not all tick together
            if (Murk.Regolith.Multiplayer.IsClient || !GameManager.RunSimulation) return;
            if (_st == null) _st = GetComponent<Structure>();
            if (_st == null || _st.ReferenceId == 0L || _st.IsBroken || !_st.IsStructureCompleted) return;
            try
            {
                var c = Controller(_st); if (c == null) return;
                float worst = 0f, rate = 0f; int pressed = 0, covered = 0;
                // each 2 m face on its own: a 2x2 leaks through four, and each is sealed by its own sheet of cladding
                foreach (var face in WallFaces.Spots(_st)) Seep(c, face, ref worst, ref rate, ref pressed, ref covered);
                DeltaKPa = worst;
                Sealed = pressed > 0 && covered == pressed;
                MolPerMinute = rate;
            }
            catch (Exception e) { Plugin.Debug("Cast seepage check failed: " + e.Message); }
        }

        private void Seep(AtmosphericsController c, Vector3 spotA, ref float worst, ref float rate, ref int pressed, ref int covered)
        {
            Vector3 spotB = spotA + _st.ThingTransform.forward * 2f;
            var a = c.SampleGlobalAtmosphere(new WorldGrid(spotA));
            var b = c.SampleGlobalAtmosphere(new WorldGrid(spotB));
            if (a == null || b == null || ReferenceEquals(a, b)) return;
            float pa, pb;
            lock (a) pa = a.PressureGassesAndLiquids.ToFloat();
            lock (b) pb = b.PressureGassesAndLiquids.ToFloat();
            float delta = Mathf.Abs(pa - pb);
            worst = Mathf.Max(worst, delta);
            if (delta < 0.5f) return; // nothing to leak, so no need to look for cladding (a physics query)
            bool sealedFace = CladdingBackingPatch.HasCladdingOn(_st, spotA);
            pressed++; if (sealedFace) covered++;
            if (!sealedFace) rate += SeepageTuning.MolPerKPaSecond * delta * 60f;
            if (sealedFace || SeepageTuning.MolPerKPaSecond <= 0f) return;

            bool aHigh = pa > pb;
            var hi = aHigh ? a : b; var lo = aHigh ? b : a; Vector3 hiSpot = aHigh ? spotA : spotB;
            float moles;
            lock (hi) moles = Mathf.Min(SeepageTuning.MolPerKPaSecond * delta * Period, IdealGas.Quantity(new PressurekPa(delta * 0.25f), hi.Volume, hi.Temperature).ToFloat());
            if (moles <= 1e-6f) return;

            var clone = c.CloneGlobalAtmosphere(new WorldGrid(hiSpot), 0L);
            if (clone == null) return;
            GasMixture mix;
            lock (clone) mix = clone.Remove(new MoleQuantity(moles), AtmosphereHelper.MatterState.Gas);
            if (!mix.IsValid) return;
            // A room loses or gains gas in its own atmosphere. The planet's air is not drained by a leak, but gas leaking OUT is added to the outside cell, as a
            // vent venting outdoors does: the game then disperses it, and it can be detected outside (trace O2, flammables).
            if (hi.Room != null) AtmosphericEventInstance.CreateRemove(hi, mix);
            if (lo.Room != null) AtmosphericEventInstance.CreateAdd(lo, mix);
            else AtmosphericEventInstance.CloneGlobalAddGasMix(new WorldGrid(aHigh ? spotB : spotA), mix);
        }

        public static string Describe(Thing t)
        {
            var s = t != null ? t.GetComponent<CastSeepage>() : null;
            if (s == null || s.DeltaKPa < 1f) return null;
            return s.Sealed ? Loc.T("RegolithSeepageSealed", "Sealed by plaster cladding")
                            : Loc.T("RegolithSeepageLeaks", "Not airtight: leaking {0:0.##} mol a minute ({1:0} kPa difference)", s.MolPerMinute, s.DeltaKPa);
        }
    }

    internal static class SeepageTuning
    {
        /// <summary>Gas through one cast wall piece, mol per second per kPa of pressure difference. 0 turns seepage off (yields.json structures.leakMolPerKPaSecond).</summary>
        public static float MolPerKPaSecond = 1e-4f;
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class CastSeepageTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (__instance == null || __instance.PrefabName == null || !__instance.PrefabName.StartsWith("StructureRegolith")) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var line = CastSeepage.Describe(__instance);
            if (line != null) RegolithText.Append(ref __result, line);
        }
    }
}
