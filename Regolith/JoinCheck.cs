using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using Assets.Scripts.Networking;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Murk.Regolith.Patches;

namespace Murk.Regolith
{
    /// <summary>
    /// Multiplayer join check (MULTIPLAYER.md, part A). Regolith registers with LaunchPadBooster's mod networking, the same way GasCore does:
    /// - it is required on both sides, and the version must be exactly the same;
    /// - each side sends the settings fixed at start-up (the base game chemistry switches and a fingerprint of the world profiles) and compares
    ///   what it receives with its own; any difference refuses the join and names it.
    /// Nothing else is shared or compared. In single player the registration does nothing.
    /// </summary>
    internal static class JoinCheck
    {
        private const string ModName = "com.murk.regolith";
        private const int Format = 1;

        internal static void Register(string version)
        {
            try { RegisterWithBooster(version); }
            catch (Exception e)
            {
                // LaunchPadBooster comes with StationeersLaunchPad, which GasCore already needs; if it is somehow missing, single player still works.
                Plugin.Log.LogWarning("[Regolith] Multiplayer join check not registered (LaunchPadBooster unavailable): " + e.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterWithBooster(string version)
        {
            var mod = new Mod(ModName, version);
            var networking = mod.Networking;
            networking.Required = true;
            networking.VersionValidator = VersionValidators.Exact(mod);
            networking.JoinValidator = new Validator();
            Plugin.Log.LogInfo($"[Regolith] Multiplayer join check registered: version {version}, {JoinSettings().Count} chemistry switches (the world profiles fingerprint is worked out at the first join).");
        }

        /// <summary>The settings that must be the same on both sides, in a fixed order.</summary>
        private static List<KeyValuePair<string, bool>> JoinSettings() => new List<KeyValuePair<string, bool>>
        {
            new KeyValuePair<string, bool>("CorrectBurning", VanillaChemistry.Burning.Value),
            new KeyValuePair<string, bool>("CorrectHydrazine", VanillaChemistry.Hydrazine.Value),
            new KeyValuePair<string, bool>("CorrectStartingFuelMix", VanillaChemistry.StartingMix.Value),
            new KeyValuePair<string, bool>("SaltBoils", VanillaChemistry.SaltBoils.Value),
            new KeyValuePair<string, bool>("AlcoholEvaporates", VanillaChemistry.AlcoholEvaporates.Value),
            new KeyValuePair<string, bool>("RealCombustionHeat", VanillaChemistry.RealHeat.Value),
            new KeyValuePair<string, bool>("RealMoltenSalt", VanillaChemistry.RealMoltenSalt.Value),
        };

        private static string OnOff(bool on) => on ? "on" : "off";

        /// <summary>The words for a difference, or empty when nothing differs. <paramref name="mine"/> is this side's data and <paramref name="theirs"/> the other side's.</summary>
        internal static string Describe(List<KeyValuePair<string, bool>> mine, string myProfiles, List<KeyValuePair<string, bool>> theirs, string theirProfiles, bool iAmServer)
        {
            var text = new StringBuilder();
            for (int i = 0; i < mine.Count && i < theirs.Count; i++)
            {
                if (mine[i].Key != theirs[i].Key || mine[i].Value == theirs[i].Value) continue;
                bool server = iAmServer ? mine[i].Value : theirs[i].Value, client = iAmServer ? theirs[i].Value : mine[i].Value;
                text.Append($"{mine[i].Key}: {OnOff(server)} for the server, {OnOff(client)} for the client. ");
            }
            if (mine.Count != theirs.Count)
                text.Append("The two sides have a different list of base chemistry switches. ");
            if (myProfiles != theirProfiles)
                text.Append("The world profiles differ (a Regolith profile file is not the same on both sides). ");
            if (text.Length == 0) return "";
            text.Append("Set the client's Regolith config (BepInEx/config/com.murk.regolith.cfg) and installed mods to match the server's, then restart the game.");
            return text.ToString();
        }

        private sealed class Validator : IJoinValidator
        {
            public void SerializeJoinValidate(RocketBinaryWriter writer)
            {
                writer.WriteInt32(Format);
                var settings = JoinSettings();
                writer.WriteInt32(settings.Count);
                foreach (var s in settings) { writer.WriteString(s.Key); writer.WriteBoolean(s.Value); }
                writer.WriteString(Profiles.ProfileStore.Fingerprint);
            }

            public bool ProcessJoinValidate(RocketBinaryReader reader, out string error)
            {
                error = "";
                List<KeyValuePair<string, bool>> theirs;
                string theirProfiles;
                try
                {
                    if (reader.ReadInt32() != Format)
                    {
                        error = "The other side sent its Regolith join data in a different format. Both sides need the same Regolith version.";
                        return false;
                    }
                    int count = reader.ReadInt32();
                    if (count < 0 || count > 256) throw new InvalidOperationException("bad count");
                    theirs = new List<KeyValuePair<string, bool>>(count);
                    for (int i = 0; i < count; i++) { string name = reader.ReadString(); theirs.Add(new KeyValuePair<string, bool>(name, reader.ReadBoolean())); }
                    theirProfiles = reader.ReadString();
                }
                catch (Exception e)
                {
                    error = "The other side's Regolith join data could not be read (" + e.Message + "). Both sides need the same Regolith version.";
                    return false;
                }

                string difference = Describe(JoinSettings(), Profiles.ProfileStore.Fingerprint, theirs, theirProfiles, Multiplayer.IsServer);
                if (difference.Length == 0) return true;
                error = difference;
                Plugin.Log.LogWarning("[Regolith] Join refused: " + difference);
                return false;
            }
        }
    }
}
