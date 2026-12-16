using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The Corona Ozone Generator: oxygen in, ozone out, on the Advanced Furnace body and the gas-reaction engine (group "corona",
    /// Data/Recipes/kiln.json "corona-ozone": 3 O2 -> 2 O3). The electricity is drawn as the heater: 8 kWh a kilogram of ozone, from oxygen (the sourced range is 6.6 to 10 kWh/kg: a patent,
    /// a vendor and a gas company's data sheet), which is 1.38 MJ a mole of ozone. It makes ozone only up to 10 per cent by weight of the gas in it (the sourced range for oxygen-fed units is
    /// 8 to 14 per cent), and only between 250 and 320 K: poor cooling destroys ozone. All the electricity is counted as taken by the reaction; the waste heat of the discharge is not modelled, nor
    /// the cooling water a real one needs, nor the dry, oil-free feed (dew point under -40 C), nor the nitrogen oxides air would make (an air feed would also give only about 1.5 weight per cent
    /// at twice the energy: not modelled; only oxygen reacts). The gas moves as in the Gas Absorber: the input volume setting draws from the inlet, the output setting vents to the outlet.
    /// </summary>
    [HarmonyPatch(typeof(AdvancedFurnace), nameof(AdvancedFurnace.HandleGasInput))]
    internal static class CoronaPlumbingPatch
    {
        private static bool Prefix(AdvancedFurnace __instance)
        {
            if (__instance.PrefabHash != Kiln.CoronaHash) return true;
            if (__instance.OnOff && __instance.Powered && __instance.Error <= 0)
            {
                if (__instance.InputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InputNetwork.Atmosphere, __instance.InternalAtmosphere, new VolumeLitres(__instance.OutputSetting2), AtmosphereHelper.MatterState.Gas, MoleQuantity.Zero);
                if (__instance.OutputNetwork != null)
                    AtmosphereHelper.MoveVolume(__instance.InternalAtmosphere, __instance.OutputNetwork.Atmosphere, new VolumeLitres(__instance.OutputSetting), AtmosphereHelper.MatterState.Gas, MoleQuantity.Zero);
            }
            return false;
        }
    }
}
