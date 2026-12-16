using System;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Marscrete is bound with sulphur, which melts at 115 C (per the Lunarcrete article: sulphur concrete softens and degrades with heat). Host only, every two
    /// seconds, the hotter of the two cells either side of a marscrete piece: from 85 C its pressure rating falls, to a quarter at 115 C, and above that the piece slowly gives way
    /// (about a minute and a half). Cement concrete is the choice for a furnace room. Only marscrete pieces carry this component (ContentRegistry).
    /// </summary>
    internal class MarscreteHeat : MonoBehaviour
    {
        public const float SoftenFromKelvin = 358f, MeltKelvin = 388f, MinRatingShare = 0.25f;
        private static readonly Func<Structure, AtmosphericsController> Controller =
            AccessTools.MethodDelegate<Func<Structure, AtmosphericsController>>(AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        private Structure _st; private float _next, _baseRating = -1f;
        public float Hottest { get; private set; }

        private void Update()
        {
            if (_next == 0f) { _next = Time.time + UnityEngine.Random.value * 2f; return; } // start at a random point, so they do not all run on one frame
            if (Time.time < _next) return;
            _next = Time.time + 2f;
            if (Murk.Regolith.Multiplayer.IsClient || !GameManager.RunSimulation) return;
            if (_st == null) _st = GetComponent<Structure>();
            if (_st == null || _st.ReferenceId == 0L || _st.IsBroken || !_st.IsStructureCompleted) return;
            if (_baseRating < 0f) _baseRating = _st.maxPressureDelta;
            try
            {
                float hottest = 0f;
                var c = Controller(_st); if (c == null) return;
                var ahead = _st.ThingTransform.forward * 2f;
                foreach (var face in WallFaces.Spots(_st)) foreach (var spot in new[] { face, face + ahead }) // a 2x2 wall softens from whichever face is hottest
                {
                    var atm = c.SampleGlobalAtmosphere(new WorldGrid(spot));
                    if (atm == null) continue;
                    lock (atm) { if (atm.PressureGassesAndLiquids.ToFloat() > 0.5f) hottest = Mathf.Max(hottest, atm.Temperature.ToFloat()); }
                }
                Hottest = hottest;
                float share = hottest <= SoftenFromKelvin ? 1f : Mathf.Lerp(1f, MinRatingShare, Mathf.InverseLerp(SoftenFromKelvin, MeltKelvin, hottest));
                _st.maxPressureDelta = _baseRating * share;
                if (hottest > MeltKelvin) _st.DamageState.Damage(ChangeDamageType.Increment, Mathf.Max(1f, _st.ThingHealth * 0.025f), DamageUpdateType.Brute);
            }
            catch (Exception e) { Plugin.Debug("Marscrete heat check failed: " + e.Message); }
        }

        public static string Describe(Thing t)
        {
            var h = t != null ? t.GetComponent<MarscreteHeat>() : null;
            if (h == null || h.Hottest <= SoftenFromKelvin) return null;
            return h.Hottest > MeltKelvin ? Loc.T("RegolithMarscreteMelted", "Too hot ({0:0} C): sulphur binder melted, giving way", h.Hottest - 273.15f)
                                           : Loc.T("RegolithMarscreteSoftening", "Hot ({0:0} C): sulphur binder softening, pressure rating falling", h.Hottest - 273.15f);
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class MarscreteHeatTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (__instance == null || __instance.PrefabName == null || !__instance.PrefabName.StartsWith("StructureRegolithMarscrete")) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            var line = MarscreteHeat.Describe(__instance);
            if (line != null) RegolithText.Append(ref __result, line);
        }
    }
}
