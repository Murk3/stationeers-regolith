using System;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Ozone (source notes: source-check-ozone-2026-12-10.md in the Regolith notes). Three parts:
    ///   - Ozone decays to oxygen everywhere (this file, Ozone.Decay, run from every atmosphere's tick): the only half-life table found gives 3 months at -50 C, 8 days at -25 C, 3 days at 20 C,
    ///     1.5 h at 120 C and 1.5 s at 250 C; the rate here is read from that table (log rate against 1/T between its points). 2 O3 -> 3 O2 gives 142.67 kJ a mole of ozone, as heat. No source puts
    ///     the change at 100 C; at 100 C the table gives a half-life of about 2.7 hours. Not modelled: the catalytic decay on manganese dioxide, platinum, metal walls or
    ///     carbon, which is what destroys ozone fast at room temperature in practice; chlorine and nitric oxide destroying it; water.
    ///   - The UV Ozone Lamp (UvLamp, below): a long tube light that turns the oxygen of the room it stands in into ozone.
    ///   - The Corona Ozone Generator is a machine on the gas-reaction engine (group "corona", Data/Recipes/kiln.json, Patches/CoronaPatches.cs).
    /// </summary>
    internal static class Ozone
    {
        public const string Gas = "Ozone", Oxygen = "Oxygen";
        /// <summary>Molar mass of ozone, grams (real; the game's own gas table says 24).</summary>
        public const float MolarMassG = 47.998f;
        /// <summary>Heat given by 2 O3 -> 3 O2, joules a mole of ozone (formation enthalpy of ozone +142.67 kJ/mol: NIST / JANAF).</summary>
        public const float DecayJoulesPerMole = 142670f;

        // The only half-life table found (Lenntech, a patent, an MKS datasheet): kelvin and half-life in seconds, no catalyst, a sealed clean vessel.
        private static readonly float[] TableK = { 223.15f, 248.15f, 293.15f, 393.15f, 523.15f };
        private static readonly float[] TableHalfLife = { 7.776e6f, 6.912e5f, 2.592e5f, 5400f, 1.5f };
        private static readonly float[] TableInvK = new float[5], TableLnRate = new float[5];

        static Ozone()
        {
            for (int i = 0; i < 5; i++) { TableInvK[i] = 1f / TableK[i]; TableLnRate[i] = Mathf.Log(Mathf.Log(2f) / TableHalfLife[i]); }
        }

        /// <summary>Decay rate a second (first order) at this temperature: straight lines of ln(rate) against 1/T through the table, the end lines carried on past it (below the coldest point: held).</summary>
        public static float RatePerSecond(float kelvin)
        {
            if (kelvin <= TableK[0]) return Mathf.Exp(TableLnRate[0]);
            float inv = 1f / kelvin;
            int i = 0;
            while (i < 3 && kelvin > TableK[i + 1]) i++;
            float t = (inv - TableInvK[i]) / (TableInvK[i + 1] - TableInvK[i]);
            return Mathf.Exp(TableLnRate[i] + t * (TableLnRate[i + 1] - TableLnRate[i]));
        }

        /// <summary>Called from an atmosphere's tick: some of its ozone goes back to oxygen, giving its heat.</summary>
        private static float _lastBurstLog = -10f;

        public static void Decay(Atmosphere a, float dt)
        {
            if (a == null || a.Mode == AtmosphereHelper.AtmosphereMode.Global) return;
            float moles = a.GasMixture.Ozone.Quantity.ToFloat();
            if (moles < 1e-5f) return;
            float kelvin = a.Temperature.ToFloat();
            float gone = moles * (1f - Mathf.Exp(-RatePerSecond(kelvin) * dt));
            if (gone < 1e-9f) return;
            if (gone > 0.5f && Time.unscaledTime - _lastBurstLog > 1f)   // a diagnostic for a report of one ozone ice item going off in a tick: is it this decay or GasCore's reactions?
            {
                _lastBurstLog = Time.unscaledTime;
                Plugin.Log.LogInfo($"[Regolith] Ozone decay burst: {gone:0.##} of {moles:0.##} mol ozone gone this tick at {kelvin:0} K (rate {RatePerSecond(kelvin):0.####} a second, dt {dt:0.##} s), atmosphere {a.PressureGassesAndLiquids.ToFloat():0.#} kPa in {a.Volume.ToFloat():0} L, {a.Mode}.");
            }
            lock (a)
            {
                a.GasMixture.Ozone.Remove(new MoleQuantity(gone));
                a.GasMixture.Oxygen.Add(new MoleQuantity(gone * 1.5f), new MoleEnergy(gone * 1.5f * Gases.HeatPerMole(Oxygen) * kelvin));
                // Added directly, not queued as an atmospheric event: a queued event marks the atmosphere as awaiting, and vents and pumps skip an awaiting pipe network.
                a.GasMixture.AddEnergy(new MoleEnergy(gone * DecayJoulesPerMole));
            }
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.StateChange))]
    internal static class OzoneDecayPatch
    {
        private static void Prefix(Atmosphere __instance)
        {
            if (!GameManager.RunSimulation) return;
            try { Ozone.Decay(__instance, AtmosphericsManager.Instance.TickSpeedSeconds); }
            catch (Exception e) { Plugin.Debug("Ozone decay failed: " + e.Message); }
        }
    }

    /// <summary>
    /// Flames for an ozone explosion. The game sizes a flame by the fuel burned in a cell of open air, and ozone breaking down burns none, so nothing showed. The ozone that goes
    /// is counted the way burned fuel is (a tenth of the moles, at most 1), and a vent or burst that lets gas out of a pipe while it is exploding lights the cell it lets into.
    /// A lit cell behaves as a burning one does: it sparks its neighbours and can set light to what is there.
    /// </summary>
    internal static class OzoneFlames
    {
        // pipes whose ozone exploded in their last combustion step, and the flame size
        private static readonly ConditionalWeakTable<Atmosphere, StrongBox<float>> Blasting = new ConditionalWeakTable<Atmosphere, StrongBox<float>>();

        private static float Moles(Atmosphere a) => a.GasMixture.Ozone.Quantity.ToFloat() + a.GasMixture.LiquidOzone.Quantity.ToFloat();

        public static float Before(Atmosphere a)
        {
            Blasting.Remove(a);
            return Moles(a);
        }

        public static void After(Atmosphere a, float before)
        {
            if (before <= 0f || !a.Inflamed || a.FuelBurnedRatio > 0f) return;   // nothing burned, or a fuel fire that has its own flame
            float gone = before - Moles(a);
            if (gone <= 0.001f) return;
            float size = Mathf.Clamp01(gone / 10f);
            a.FuelBurnedRatio = size;
            if (a.Mode == AtmosphereHelper.AtmosphereMode.Network) Blasting.Add(a, new StrongBox<float>(size));
        }

        /// <summary>Gas has just gone from a pipe into a cell of open air.</summary>
        public static void Vented(Atmosphere pipe, Atmosphere cell)
        {
            if (pipe == null || cell == null || cell.Mode != AtmosphereHelper.AtmosphereMode.World) return;
            if (!pipe.Inflamed || !Blasting.TryGetValue(pipe, out var size)) return;
            cell.Inflamed = true;
            cell.FuelBurnedRatio = Mathf.Max(cell.FuelBurnedRatio, size.Value);
        }
    }

    [HarmonyPatch(typeof(Atmosphere), nameof(Atmosphere.TryCombust))]
    internal static class OzoneFlamePatch
    {
        [HarmonyPriority(Priority.First)]   // ahead of GasCore's prefix, which runs the explosion
        private static void Prefix(Atmosphere __instance, out float __state) => __state = OzoneFlames.Before(__instance);

        private static void Postfix(Atmosphere __instance, float __state) => OzoneFlames.After(__instance, __state);
    }

    // The ways gas leaves a pipe for open air: passive vents and burst pipes mix or equalise; the powered vents push it in.
    [HarmonyPatch(typeof(AtmosphereHelper), nameof(AtmosphereHelper.Mix))]
    internal static class OzoneFlameMixPatch
    {
        private static void Postfix(Atmosphere inputAtmos, Atmosphere outputAtmos)
        {
            OzoneFlames.Vented(inputAtmos, outputAtmos);
            OzoneFlames.Vented(outputAtmos, inputAtmos);
        }
    }

    [HarmonyPatch(typeof(AtmosphereHelper), nameof(AtmosphereHelper.MoveToEqualizeBidirectional))]
    internal static class OzoneFlameEqualisePatch
    {
        private static void Postfix(Atmosphere inputAtmos, Atmosphere outputAtmos)
        {
            OzoneFlames.Vented(inputAtmos, outputAtmos);
            OzoneFlames.Vented(outputAtmos, inputAtmos);
        }
    }

    [HarmonyPatch(typeof(ActiveVent), "PumpGasToWorld")]
    internal static class OzoneFlameActiveVentPatch
    {
        private static void Postfix(Atmosphere worldAtmosphere, Atmosphere pipeAtmosphere, PressurekPa __result)
        {
            if (__result > PressurekPa.Zero) OzoneFlames.Vented(pipeAtmosphere, worldAtmosphere);
        }
    }

    [HarmonyPatch(typeof(PoweredVent), "PumpGasToWorld")]
    internal static class OzoneFlamePoweredVentPatch
    {
        private static void Postfix(Atmosphere worldAtmosphere, Atmosphere targetAtmosphere, PressurekPa __result)
        {
            if (__result > PressurekPa.Zero) OzoneFlames.Vented(targetAtmosphere, worldAtmosphere);
        }
    }

    [HarmonyPatch(typeof(MultiGridAtmospherics), nameof(MultiGridAtmospherics.PumpGasToWorld))]
    internal static class OzoneFlameLargeVentPatch
    {
        private static void Postfix(Atmosphere worldAtmosphere, Atmosphere targetAtmosphere, PressurekPa __result)
        {
            if (__result > PressurekPa.Zero) OzoneFlames.Vented(targetAtmosphere, worldAtmosphere);
        }
    }

    /// <summary>
    /// The UV Ozone Lamp: a copy of the long tube light (a 185 nm mercury lamp in a quartz sleeve). While it is on and powered it turns oxygen of the room it stands in into ozone,
    /// 3 O2 -> 2 O3. Energy: 44 kWh a kilogram of ozone (the best UV figure found: a patent's, dry air at high flow; one maker's table is about 1,000 kWh/kg), which is 7.6 MJ a mole of
    /// ozone, so ozone costs a lot of power: a lamp of 1 kW makes 0.13 mmol a second and 0.47 mol an hour. It stops at 0.3 mol per cent of the room's gas, which is 0.5 weight per
    /// cent of air (the most a UV lamp reaches: vendor and encyclopaedia; the lamp's own 254 nm line breaks ozone down as fast as it is made). All of the electricity is counted as
    /// going into the ozone and the light; the waste heat of the lamp is not modelled (vanilla lamps give none). The lamp's light is a dark violet (a set colour, not the paint's).
    /// </summary>
    internal class UvLamp : MonoBehaviour
    {
        public const float Watts = 1000f;
        public const float KilowattHoursPerKilogram = 44f;
        public static readonly float JoulesPerMole = KilowattHoursPerKilogram * 3.6e6f * Ozone.MolarMassG / 1000f;
        public const float MaxFraction = 0.003f;
        public static readonly Color Violet = new Color(0.42f, 0.12f, 0.95f);
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.UvLampName);

        private Thing _thing; private float _last;
        /// <summary>For the tooltip (host only): ozone made per hour at the last tick, and a word on why not.</summary>
        public static readonly System.Collections.Generic.Dictionary<long, string> Status = new System.Collections.Generic.Dictionary<long, string>();

        private Light[] _lights;
        /// <summary>The lamp's lights are kept violet whatever the game's paint step sets (the swatch route did not always take: the tube showed white).</summary>
        private Renderer[] _bulbs; private readonly System.Collections.Generic.Dictionary<Material, Material> _copyOf = new System.Collections.Generic.Dictionary<Material, Material>();   // the game's emissive material -> our violet copy of it
        private readonly System.Collections.Generic.HashSet<Material> _ours = new System.Collections.Generic.HashSet<Material>();
        private static bool _loggedTube;
        private void LateUpdate()
        {
            if (_lights == null) _lights = GetComponentsInChildren<Light>(true);
            foreach (var l in _lights) if (l != null && l.color != Violet) l.color = Violet;
            TintTube();
        }

        /// <summary>
        /// The lit tube looked white although its light was violet: the swatch's emissive material is bright enough to wash out to white. While the lamp shows an emissive
        /// material, a copy of it (one per lamp, never the shared swatch) with the emission and the base colour violet is put on the tube, at no more than the original brightness, so a painted lamp keeps a violet tube (painting it otherwise painted the glowing part too). Logs the tube's material once.
        /// </summary>
        private void TintTube()
        {
            try
            {
                if (_bulbs == null) _bulbs = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r != null && r.name.IndexOf("Bulb", System.StringComparison.OrdinalIgnoreCase) >= 0);
                foreach (var r in _bulbs)
                {
                    if (r == null) continue;
                    var m = r.sharedMaterial;
                    if (m == null || !m.HasProperty("_EmissionColor")) continue;
                    var original = m.GetColor("_EmissionColor");
                    if (!_loggedTube) { _loggedTube = true; Plugin.Log.LogInfo($"[Regolith] UV lamp tube '{r.name}': material '{m.name}', shader '{m.shader.name}', emission ({original.r:0.##}, {original.g:0.##}, {original.b:0.##}), emission keyword {m.IsKeywordEnabled("_EMISSION")}."); }
                    if (_ours.Contains(m)) continue;                                           // already ours
                    float level = original.maxColorComponent;
                    if (level < 0.01f) continue;                                               // not the lit material
                    if (!_copyOf.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (UV)" };
                        float scale = Mathf.Min(level, 1.2f) / Mathf.Max(Violet.maxColorComponent, 0.01f);
                        copy.SetColor("_EmissionColor", new Color(Violet.r * scale, Violet.g * scale, Violet.b * scale, 1f));
                        if (copy.HasProperty("_Color")) copy.SetColor("_Color", Violet);   // a painted lamp has the paint colour here too (the red tube): the tube is always violet, the paint colours the housing
                        _copyOf[m] = copy; _ours.Add(copy);
                    }
                    r.sharedMaterial = copy;
                }
            }
            catch (Exception e) { Plugin.Debug("UV lamp tube tint failed: " + e.Message); }
        }

        private void Update()
        {
            if (Time.time - _last < 1f) return;
            float dt = _last <= 0f ? 1f : Mathf.Min(5f, Time.time - _last);
            _last = Time.time;
            if (!GameManager.RunSimulation) return;
            if (_thing == null) _thing = GetComponent<Thing>();
            if (_thing == null || _thing.ReferenceId == 0L) return;
            string say = "";
            try { say = Make(dt); }
            catch (Exception e) { Plugin.Debug("UV lamp tick failed: " + e.Message); }
            lock (Status) Status[_thing.ReferenceId] = say;
        }

        private string Make(float dt)
        {
            if (!_thing.OnOff) return "";
            if (!_thing.Powered) return "";
            var room = AtmosphericsController.World?.SampleAir(_thing.WorldGrid);
            if (room == null || room.IsGlobalAtmosphere || room.Mode == AtmosphereHelper.AtmosphereMode.Global)
                return Loc.T("RegolithUvLampOutside", "In the open: no ozone collects");
            float make = Watts * dt / JoulesPerMole;                   // moles of ozone this step, at full power
            lock (room)
            {
                float oxygen = room.GasMixture.Oxygen.Quantity.ToFloat(), ozone = room.GasMixture.Ozone.Quantity.ToFloat(), total = room.GasMixture.GetTotalMolesGassesAndLiquids.ToFloat();
                if (total <= 1e-6f) return "";
                if (oxygen < 0.01f) return Loc.T("RegolithUvLampNoOxygen", "No oxygen here");
                float room_ = MaxFraction * total - ozone;
                if (room_ <= 0f) return Loc.T("RegolithUvLampAtLimit", "At the ozone limit ({0:0.0} % of the air)", MaxFraction * 100f);
                make = Mathf.Min(make, room_, oxygen * 0.9f / 1.5f);
                if (make <= 1e-9f) return "";
                float kelvin = room.Temperature.ToFloat();
                room.GasMixture.Oxygen.Remove(new MoleQuantity(make * 1.5f));
                room.GasMixture.Ozone.Add(new MoleQuantity(make), new MoleEnergy(make * Gases.HeatPerMole(Ozone.Gas) * kelvin));
            }
            return Loc.T("RegolithUvLampMaking", "Making ozone at {0:0.00000} mol/s", make / dt);
        }

        private void OnDestroy() { if (_thing != null) lock (Status) Status.Remove(_thing.ReferenceId); }
    }

    /// <summary>The lamp's light is violet whatever the paint is (the paint colours its housing).</summary>
    [HarmonyPatch(typeof(WallLight), nameof(WallLight.SetLightsCustomColor))]
    internal static class UvLampColourPatch
    {
        private static void Postfix(WallLight __instance)
        {
            if (__instance == null || __instance.PrefabHash != UvLamp.Hash) return;
            foreach (var l in __instance.Lights)
                if (l?.Light != null) l.Light.color = UvLamp.Violet;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class UvLampTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (__instance == null || __instance.PrefabHash != UvLamp.Hash) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            string say; lock (UvLamp.Status) UvLamp.Status.TryGetValue(__instance.ReferenceId, out say);
            RegolithText.Append(ref __result, say);   // what the lamp is doing, nothing more
        }
    }
}
