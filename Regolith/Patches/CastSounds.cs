using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Sound;
using Assets.Scripts.Util;
using Audio;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Pressure sounds of the cast walls: a cracking noise under stress instead of the vanilla creak, and a bang when a wall gives way (the failure was silent).
    /// The mod's WAV files (Audio/cast_stress_N.wav, cast_burst_N.wav, beside the mod's dll) play THROUGH THE GAME'S OWN SOUND SYSTEM: each is added as a sound of its own,
    /// a copy of the vanilla "CompositeWallStress" / "CompositeWallFail" entry with our clips in place of its. So the channel (mixer, the player's sound volume setting), 3D
    /// spread, distance falloff and pitch variation are the vanilla wall sound's. The clips are made mono (a stereo clip is not placed in space) and scaled to the loudness of the
    /// vanilla clips they replace (RMS), peak capped, when those can be read; the log says what was found. If the game's sound tables cannot be reached, the old direct
    /// playback is the fallback. Only our cast pieces; vanilla walls keep their sounds. Burst: host only in multiplayer.
    /// </summary>
    internal static class CastSounds
    {
        private static bool _loaded, _ready;
        private static readonly int StressHash = Animator.StringToHash("RegolithCastWallStress"), BurstHash = Animator.StringToHash("RegolithCastWallBurst");
        private static List<AudioClip> _stress = new List<AudioClip>(), _burst = new List<AudioClip>();
        private sealed class Wav { public float[] Samples; public int Rate; }

        public static bool IsCast(Thing t) => t != null && t.PrefabName != null && t.PrefabName.StartsWith("StructureRegolith") &&
            (t.PrefabName.Contains("Concrete") || t.PrefabName.Contains("Marscrete") || t.PrefabName.Contains("PlasterCladding"));

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                var folder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "Audio");
                var stressRaw = ReadAll(folder, "cast_stress_"); var burstRaw = ReadAll(folder, "cast_burst_");
                var am = Singleton<AudioManager>.Instance;
                var table = am == null ? null : AccessTools.Field(typeof(AudioManager), "_clipsDataHashLookup")?.GetValue(am) as Dictionary<int, GameAudioClipsData>;
                GameAudioClipsData vStress = null, vFail = null;
                if (table != null) { table.TryGetValue(Animator.StringToHash("CompositeWallStress"), out vStress); table.TryGetValue(Animator.StringToHash("CompositeWallFail"), out vFail); }
                _stress = Match(stressRaw, vStress, "stress"); _burst = Match(burstRaw, vFail, "burst");
                if (table != null && vStress != null && vFail != null && _stress.Count > 0 && _burst.Count > 0)
                {
                    table[StressHash] = Copy(vStress, "RegolithCastWallStress", StressHash, _stress);
                    table[BurstHash] = Copy(vFail, "RegolithCastWallBurst", BurstHash, _burst);
                    _ready = true;
                }
                Plugin.Log.LogInfo($"[Regolith] Cast wall sounds: {_stress.Count} stress, {_burst.Count} burst; through the game's sound system: {_ready}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Cast wall sounds not loaded: " + e.Message); }
        }

        private static GameAudioClipsData Copy(GameAudioClipsData vanilla, string name, int hash, List<AudioClip> clips)
        {
            var copy = (GameAudioClipsData)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(vanilla, null);
            copy.Name = name; copy.NameHash = hash; copy.Clips = new List<AudioClip>(clips);
            return copy;
        }

        private static List<Wav> ReadAll(string folder, string prefix)
        {
            var list = new List<Wav>();
            if (Directory.Exists(folder))
                foreach (var f in Directory.GetFiles(folder, prefix + "*.wav")) { var d = ReadWavMono(f, out int rate); if (d != null) list.Add(new Wav { Samples = d, Rate = rate }); }
            return list;
        }

        /// <summary>Scales each clip to the vanilla clips' loudness (RMS), peak below full scale; builds the AudioClips.</summary>
        private static List<AudioClip> Match(List<Wav> raw, GameAudioClipsData vanilla, string what)
        {
            var clips = new List<AudioClip>();
            double target = RefRms(vanilla, what);
            for (int i = 0; i < raw.Count; i++)
            {
                var s = raw[i].Samples; int rate = raw[i].Rate; double sum = 0; float peak = 0f;
                foreach (var x in s) { sum += x * x; peak = Mathf.Max(peak, Mathf.Abs(x)); }
                double rms = Math.Sqrt(sum / Math.Max(1, s.Length));
                float gain = 1f;
                if (target > 0 && rms > 1e-6) gain = (float)Math.Min(target / rms, 0.98f / Math.Max(peak, 1e-6f));
                if (gain != 1f) for (int k = 0; k < s.Length; k++) s[k] *= gain;
                var clip = AudioClip.Create("RegolithCast_" + what + "_" + i, s.Length, 1, rate, false);
                clip.SetData(s, 0);
                clips.Add(clip);
                Plugin.Log.LogInfo($"[Regolith] Cast wall sound {what} {i + 1}: {s.Length / (float)rate:0.00} s, was RMS {rms:0.000} peak {peak:0.00}, gain x{gain:0.00} (vanilla RMS {(target > 0 ? target.ToString("0.000") : "unknown")}).");
            }
            return clips;
        }

        private static double RefRms(GameAudioClipsData vanilla, string what)
        {
            try
            {
                if (vanilla == null || vanilla.Clips == null) return 0;
                double sum = 0; int n = 0;
                foreach (var c in vanilla.Clips)
                {
                    if (c == null) continue;
                    var data = new float[c.samples * c.channels];
                    if (!c.GetData(data, 0)) { Plugin.Log.LogInfo($"[Regolith] Vanilla {what} clip {c.name} cannot be read ({c.loadState}); loudness not matched."); continue; }
                    double s = 0; foreach (var x in data) s += x * x;
                    double rms = Math.Sqrt(s / Math.Max(1, data.Length));
                    Plugin.Log.LogInfo($"[Regolith] Vanilla {what} clip {c.name}: {c.length:0.00} s, {c.channels} ch, {c.frequency} Hz, RMS {rms:0.000}.");
                    sum += rms; n++;
                }
                return n > 0 ? sum / n : 0;
            }
            catch (Exception e) { Plugin.Log.LogInfo("[Regolith] Vanilla sound loudness not read: " + e.Message); return 0; }
        }

        /// <summary>16-bit PCM WAV of any channel count, mixed down to mono.</summary>
        private static float[] ReadWavMono(string path, out int rate)
        {
            rate = 44100;
            try
            {
                var b = File.ReadAllBytes(path);
                int channels = BitConverter.ToInt16(b, 22); rate = BitConverter.ToInt32(b, 24); int bits = BitConverter.ToInt16(b, 34);
                if (bits != 16 || channels < 1) return null;
                int pos = 12, dataAt = -1, dataLen = 0;
                while (pos + 8 <= b.Length)
                {
                    int len = BitConverter.ToInt32(b, pos + 4);
                    if (b[pos] == 'd' && b[pos + 1] == 'a' && b[pos + 2] == 't' && b[pos + 3] == 'a') { dataAt = pos + 8; dataLen = Math.Min(len, b.Length - dataAt); break; }
                    pos += 8 + len;
                }
                if (dataAt < 0) return null;
                int frames = dataLen / 2 / channels; var mono = new float[frames];
                for (int i = 0; i < frames; i++)
                {
                    float acc = 0f;
                    for (int c = 0; c < channels; c++) acc += BitConverter.ToInt16(b, dataAt + (i * channels + c) * 2) / 32768f;
                    mono[i] = acc / channels;
                }
                return mono;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Plays the stress or burst sound at the wall; false when there is none (the vanilla sound should play).</summary>
        public static bool Play(Thing at, bool burst)
        {
            Load();
            if (at == null) return false;
            if (_ready)
            {
                var am = Singleton<AudioManager>.Instance;
                if (am != null)
                {
                    if (burst) am.PlayAudioClipsData(BurstHash, at.Position);
                    else am.PlayAudioClipsData((IAudioParent)at, StressHash, Vector3.zero);
                    return true;
                }
            }
            var set = burst ? _burst : _stress;
            if (set.Count == 0) return false;
            AudioSource.PlayClipAtPoint(set[UnityEngine.Random.Range(0, set.Count)], at.Position, burst ? 1f : 0.7f);
            return true;
        }

        public static bool PlayAt(Vector3 where, bool burst)
        {
            Load();
            if (_ready) { var am = Singleton<AudioManager>.Instance; if (am != null) { am.PlayAudioClipsData(burst ? BurstHash : StressHash, where); return true; } }
            var set = burst ? _burst : _stress;
            if (set.Count == 0) return false;
            AudioSource.PlayClipAtPoint(set[UnityEngine.Random.Range(0, set.Count)], where, burst ? 1f : 0.7f);
            return true;
        }
    }

    /// <summary>The vanilla stress creak (every 300 ms, one wall at a time per free emitter slot) on one of our walls: ours instead, with the same emitter bookkeeping.</summary>
    [HarmonyPatch(typeof(AtmosphericAudioHandler), "PlayStressedWallSound")]
    internal static class CastStressSoundPatch
    {
        private static bool Prefix(AtmosphericAudioHandler __instance, Wall emittingWall, int stressedEmittersArrayIndex)
        {
            if (!CastSounds.IsCast(emittingWall) || !CastSounds.Play(emittingWall, burst: false)) return true;
            __instance.StressedEmitterSlots[stressedEmittersArrayIndex].UpdateEmitterData(emittingWall, SoundEmitterSlot.EmitterType.Wall);
            return false;
        }
    }

    /// <summary>A wall that gives way under pressure.</summary>
    [HarmonyPatch(typeof(Wall), nameof(Wall.PlayWallFailSound))]
    internal static class CastFailSoundPatch
    {
        private static bool Prefix(Wall wall) => !(CastSounds.IsCast(wall) && CastSounds.Play(wall, burst: true));
    }
}
