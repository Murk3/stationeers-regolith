using System;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;

namespace Murk.Regolith
{
    /// <summary>
    /// Interim multiplayer guard (the proper sync is Phase 5, see MULTIPLAYER.md). Regolith machines keep their state on the host only, so a client cannot show it:
    /// clients get one plain line instead of stale or empty machine text, and the machine visuals that read host state stay at rest. One warning is logged, and
    /// printed to the game console, whenever a world is loaded in a multiplayer session (host or client).
    /// </summary>
    internal static class Multiplayer
    {
        public static string ClientNote => Patches.Loc.T("RegolithMultiplayerClientNote", "Regolith machine state is not shown to clients yet (multiplayer is not supported).");

        public static bool IsClient => NetworkManager.IsClient;
        public static bool IsServer => NetworkManager.IsServer;
        public static bool IsActive => NetworkManager.IsActive;

        private static bool _announced;

        /// <summary>Call when a world has loaded; harmless in single player.</summary>
        public static void Announce()
        {
            _announced = false;
            AnnounceOnce();
        }

        private static void AnnounceOnce()
        {
            if (_announced || !IsActive) return;
            _announced = true;
            string role = IsClient ? "client" : "host";
            string text = IsClient
                ? Patches.Loc.T("RegolithMultiplayerNoticeClient", "Regolith: multiplayer is not supported yet. As a client you will not see Regolith machine state (tooltips, lamps, levers, gauges); the host's machines still work.")
                : Patches.Loc.T("RegolithMultiplayerNoticeHost", "Regolith: multiplayer is not supported yet. Regolith machines run on the host, but clients cannot see their state (tooltips, lamps, levers, gauges).");
            Plugin.Log.LogWarning($"[Regolith] Multiplayer session detected ({role}). {text}");
            try { Assets.Scripts.ConsoleWindow.Print(text, ConsoleColor.Yellow); } catch { /* no console yet */ }
        }

        /// <summary>For a client, replaces our machine text with one line and returns true (the caller then adds nothing of its own).</summary>
        public static bool ClientTooltip(ref PassiveTooltip tip)
        {
            if (!IsClient) return false;
            AnnounceOnce();
            if (string.IsNullOrEmpty(tip.State)) tip.State = ClientNote;
            else if (!tip.State.Contains(ClientNote)) tip.State += "\n" + ClientNote;
            return true;
        }
    }
}
