using Assets.Scripts.Atmospherics;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Ozone is toxic to breathe: harmful from 0.000507 kPa of partial pressure (5 ppm at one atmosphere, the level given in the ozone source notes).
    /// The GasCore data patch for it did nothing: GasCore applies a gas's toxicity only to NON-vanilla gases (its lung patch skips vanilla ones, and its toxin total adds
    /// custom ones only), and ozone is one of the game's own gases, which the game does not count as a toxin (its toxin total is methane, pollutant, hydrazine, hydrochloric acid, silanol, polluted
    /// water). So here the game's own toxin pressure (Atmosphere.PartialPressureHumanToxins, which the lungs and the HUD toxin warning both read) gets the ozone added, scaled so that the
    /// 0.000507 kPa level counts as the game's fixed 1 kPa damage and warning threshold (Entity.ToxicPartialPressureForDamage). Damage then follows the game's own lung rule (0.2 a tick for each
    /// kPa over the threshold, capped), so 10 times that level hurts ten times as fast. Humans only (the Zrilian figure is not changed).
    /// </summary>
    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.PartialPressureHumanToxins), MethodType.Getter)]
    internal static class OzoneToxicityPatch
    {
        public const float ToxicKPa = 0.000507f;
        private const float Scale = 1f / ToxicKPa;

        private static void Postfix(Atmosphere __instance, ref PressurekPa __result)
        {
            try
            {
                var a = __instance;
                if (a == null) return;
                if (a.IsCachable && !AtmosphereHelper.CanWriteAccess) return;   // the game's cached copy was made through this getter, so it already has the ozone in it
                float moles = a.GasMixture.Ozone.Quantity.ToFloat();
                if (moles <= 1e-9f) return;
                float kPa = IdealGas.Pressure(a.GasMixture.Ozone.Quantity, a.GasMixture.Temperature, a.GetGasVolume()).ToFloat();
                if (kPa > 0f) __result += new PressurekPa(kPa * Scale);
            }
            catch { /* a failed read adds nothing */ }
        }
    }
}
