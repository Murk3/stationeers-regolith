using System.Collections.Generic;
using System.Linq;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Lead-acid battery bank: a clone of the Station Battery that works only when it holds sulphuric acid. It has a liquid port; the acid is
    /// drawn in from the pipe (the same port) until the bank is full, and the emptying lever (or logic Open = 1) pumps it back out of the
    /// same port, so a bank can be drained before it is taken apart. Capacity is a fraction of the Station Battery's, scaled by how full of
    /// acid it is; below a tenth full it does not work at all. The acid held is host-side state, saved in the sidecar; a multiplayer client
    /// sees the donor's capacity (the same limit as the other machines' hidden buffers).
    /// The liquid port is a PipeLiquid connection added to the model; until it is there the bank finds no pipe and never fills.
    /// </summary>
    internal static class LeadAcid
    {
        public static readonly int Hash = Animator.StringToHash(ContentRegistry.LeadAcidBatteryName);
        public static bool Is(Thing t) => t != null && t.PrefabHash == Hash;
        public const string AcidKey = "regolith:liquid_sulphuric_acid";
        /// <summary>Litres one mole of concentrated sulphuric acid takes (98 g, 1.84 g/mL).</summary>
        public const float LitresPerMole = 0.0533f;

        public class State
        {
            [JsonProperty("acid")] public float Acid;   // moles of sulphuric acid in the bank
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();

        public static State For(Thing t)
        {
            lock (States)
            {
                if (!States.TryGetValue(t.ReferenceId, out var s)) States[t.ReferenceId] = s = new State();
                return s;
            }
        }

        public static Dictionary<long, State> Snapshot() { lock (States) return new Dictionary<long, State>(States); }

        public static void Restore(Dictionary<long, State> saved)
        {
            lock (States)
            {
                States.Clear();
                if (saved == null) return;
                foreach (var kv in saved) if (kv.Value != null) States[kv.Key] = kv.Value;
            }
        }

        public static float Fraction(Thing t)
        {
            var s = For(t);
            lock (s) return Mathf.Clamp01(s.Acid / Mathf.Max(0.01f, LeadAcidTuning.AcidMoles));
        }

        public static bool Works(Thing t) => Fraction(t) >= LeadAcidTuning.MinFraction;

        private static string _lastPort = "";

        /// <summary>The atmosphere of the pipe network on the bank's liquid port, or null (no port, no pipe, or the pipe is not on a network).</summary>
        public static Atmosphere Network(Thing t)
        {
            string why;
            Atmosphere atmosphere = null;
            var grid = t as SmallGrid;
            if (grid == null || grid.OpenEnds == null) why = "not a small-grid machine";
            else
            {
                var port = grid.OpenEnds.FirstOrDefault(c => c != null && c.ConnectionType == NetworkType.PipeLiquid);
                if (port == null) why = "no liquid port on the model yet";
                else
                {
                    var pipe = port.GetPipe();
                    if (pipe == null) why = "no pipe on the liquid port";
                    else if (pipe.PipeNetwork == null) why = "the pipe on the liquid port has no network";
                    else { atmosphere = pipe.PipeNetwork.Atmosphere; why = atmosphere == null ? "the network has no atmosphere" : "ok"; }
                }
            }
            if (why != _lastPort) { _lastPort = why; Plugin.Debug($"Lead-acid bank {t.ReferenceId}: liquid port: {why}."); }
            return atmosphere;
        }

        /// <summary>Emptying: up to LeadAcidTuning.FlowMolPerSecond a second goes back out of the port into the pipe. True while acid remains.</summary>
        public static bool DrainStep(Thing t)
        {
            var s = For(t);
            float have; lock (s) have = s.Acid;
            if (have <= 0.01f) { lock (s) s.Acid = 0f; return false; }
            var atmosphere = Network(t);
            if (atmosphere == null) return true; // nothing to pump into yet: keep the lever out and wait
            float free = 0.9f * atmosphere.Volume.ToFloat() - atmosphere.TotalVolumeLiquids.ToFloat();
            float moles = Mathf.Min(have, LeadAcidTuning.FlowMolPerSecond, free / LitresPerMole);
            if (moles > 0.001f)
            {
                GasCoreGas.QueueAdd(atmosphere, AcidKey, moles, 293.15f);
                lock (s) s.Acid = Mathf.Max(0f, s.Acid - moles);
            }
            return true;
        }
    }

    internal static class LeadAcidTuning
    {
        /// <summary>Capacity as a fraction of the Station Battery's (the donor's PowerMaximum), at full acid.</summary>
        public static float CapacityFraction = 1.6666667f; // 6 MJ against the Station Battery's 3.6 MJ
        /// <summary>Moles of sulphuric acid in a full bank (50 mol is about 4.9 kg, or 2.7 litres of acid).</summary>
        public static float AcidMoles = 50f;
        /// <summary>Most acid drawn in, or pumped out, per second.</summary>
        public static float FlowMolPerSecond = 2f;
        /// <summary>Below this fraction of full acid the bank does not work.</summary>
        public static float MinFraction = 0.1f;
    }

    /// <summary>On the bank's prefab: once a second, host side, fills from or empties into the liquid port and sets the capacity from the acid held.</summary>
    internal class LeadAcidBank : MonoBehaviour
    {
        public float DonorMax = 3600000f;   // the Station Battery's PowerMaximum, read when the prefab is made
        private Thing _thing;
        private Battery _battery;
        private float _next;

        private void Start() { _thing = GetComponentInParent<Thing>(); _battery = _thing as Battery; }

        private void Update()
        {
            if (Murk.Regolith.Multiplayer.IsClient) return;
            if (_thing == null || _thing.ReferenceId == 0L || _battery == null || Time.time < _next) return; // the prefab and the placement ghost have no state
            _next = Time.time + 1f;
            var s = LeadAcid.For(_thing);
            if (!RegolithPurge.IsOpen(_thing) && _battery.OnOff) // switched off, a drained bank stays drained
            {
                float space; lock (s) space = LeadAcidTuning.AcidMoles - s.Acid;
                if (space > 0.01f)
                {
                    var atmosphere = LeadAcid.Network(_thing);
                    if (atmosphere != null)
                    {
                        float available = GasCoreGas.Moles(atmosphere, LeadAcid.AcidKey);
                        float take = Mathf.Min(available, space, LeadAcidTuning.FlowMolPerSecond);
                        if (take > 0.001f)
                        {
                            GasCoreGas.QueueRemove(atmosphere, LeadAcid.AcidKey, take, 293.15f);
                            lock (s) s.Acid += take;
                        }
                    }
                }
            }
            float max = DonorMax * LeadAcidTuning.CapacityFraction * LeadAcid.Fraction(_thing);
            _battery.PowerMaximum = max;
            if (_battery.PowerStored > max) _battery.PowerStored = max;
        }
    }

    /// <summary>A bank with no acid does nothing: not operable below the working fraction.</summary>
    [HarmonyPatch]
    internal static class LeadAcidOperablePatch
    {
        private static System.Reflection.MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(Battery), "IsOperable");

        private static bool Prefix(Battery __instance, ref bool __result)
        {
            if (!LeadAcid.Is(__instance) || Murk.Regolith.Multiplayer.IsClient) return true;
            if (!LeadAcid.Works(__instance)) { __result = false; return false; }
            return true;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
    internal static class LeadAcidTooltipPatch
    {
        private static void Postfix(Thing __instance, ref PassiveTooltip __result)
        {
            if (!LeadAcid.Is(__instance)) return;
            if (Murk.Regolith.Multiplayer.ClientTooltip(ref __result)) return;
            float have; var s = LeadAcid.For(__instance); lock (s) have = s.Acid;
            float fraction = LeadAcid.Fraction(__instance);
            var sb = new StringBuilder(Loc.T("RegolithLeadAcidBank", "Lead-acid bank: {0:0.#} / {1:0.#} mol sulphuric acid ({2:0} %).", have, LeadAcidTuning.AcidMoles, fraction * 100f));
            if (RegolithPurge.IsOpen(__instance)) sb.Append(Loc.T("RegolithLeadAcidEmptying", "\nEmptying"));
            else if (!LeadAcid.Works(__instance)) sb.Append(Loc.T("RegolithLeadAcidNoAcid", "\nSulphuric acid required: at least {0:0} % full", LeadAcidTuning.MinFraction * 100f));
            else sb.Append(Loc.T("RegolithLeadAcidCapacity", "\nCapacity {0:0} % of a Station Battery's", LeadAcidTuning.CapacityFraction * 100f * fraction));
            RegolithText.Append(ref __result, sb.ToString());
        }
    }
}
