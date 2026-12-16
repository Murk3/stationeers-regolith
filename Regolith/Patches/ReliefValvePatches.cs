using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The converters' relief valve (the High-Pressure Converter and the Claus Converter): it releases over-pressure into the environment, venting into the room.
    /// Above its set pressure the valve lifts and lets the chamber's gas out into the air around the machine until the pressure has fallen to its reseat pressure; liquids stay in. A room takes
    /// the hot gas (toxic gases and all); in the open it is lost to the world. The valve can only pass so much: at most <see cref="MaxShare"/> of the chamber's gas a pass, so a reaction that
    /// pressurises faster than that still takes the converter to its failure pressure (the burst check is unchanged, and the valve opens before it).
    /// CHOSEN VALUES (not sourced): set at 90 % of the failure pressure, reseating at 84 % (a real valve's blowdown is a few to ten per cent under its set pressure), 10 % of the gas a pass.
    /// </summary>
    internal static class ReliefValve
    {
        public const float SetFraction = 0.90f, ResetFraction = 0.84f, MaxShare = 0.10f;
        private static readonly Dictionary<long, bool> Open = new Dictionary<long, bool>();
        private static readonly System.Func<Structure, AtmosphericsController> Controller =
            HarmonyLib.AccessTools.MethodDelegate<System.Func<Structure, AtmosphericsController>>(HarmonyLib.AccessTools.PropertyGetter(typeof(Structure), "AtmosphericsController"));

        public static bool Has(Thing t) => t != null && (t.PrefabHash == Kiln.HighPressureHash || t.PrefabHash == Kiln.ClausHash);
        public static float SetKPa(Thing t) => KilnTuning.BurstFor(t) * SetFraction;
        public static bool IsOpen(long id) { lock (Open) return Open.TryGetValue(id, out var o) && o; }

        /// <summary>Called with the machine's pressure check: lets gas out while the pressure is over the set pressure (or, once open, over the reseat pressure).</summary>
        public static void Vent(FurnaceBase kiln)
        {
            var chamber = kiln.InternalAtmosphere;
            if (chamber == null || !kiln.IsStructureCompleted) return;
            var outside = Controller(kiln)?.SampleGlobalAtmosphere(kiln.WorldGrid);
            float outsideKPa = outside != null ? outside.PressureGassesAndLiquids.ToFloat() : 0f;
            float inside = chamber.PressureGassesAndLiquids.ToFloat();
            float over = inside - outsideKPa, burst = KilnTuning.BurstFor(kiln);
            bool open = IsOpen(kiln.ReferenceId);
            if (!open && over < burst * SetFraction) return;
            if (open && over <= burst * ResetFraction) { lock (Open) Open[kiln.ReferenceId] = false; return; }
            lock (Open) Open[kiln.ReferenceId] = true;
            float target = outsideKPa + burst * ResetFraction;
            float share = Mathf.Clamp(1f - target / Mathf.Max(inside, 1e-3f), 0f, MaxShare);
            if (share <= 1e-4f) return;
            GasMixture mix;
            lock (chamber)
            {
                float gas = chamber.GasMixture.GetTotalMolesGasses.ToFloat();
                if (gas <= 1e-4f) return;
                mix = chamber.Remove(new MoleQuantity(gas * share), AtmosphereHelper.MatterState.Gas);
            }
            if (!mix.IsValid) return;
            bool room = outside != null && !outside.IsGlobalAtmosphere && outside.Mode != AtmosphereHelper.AtmosphereMode.Global;
            if (room) AtmosphericEventInstance.CreateAdd(outside, mix);   // the gas goes into the room, hot; in the open it is simply lost
        }
    }
}
