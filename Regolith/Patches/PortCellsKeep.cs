using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The game rebuilds a structure's cell list from its Bounds when it loads the prefabs (Thing.OnPrefabLoad calls CachePrefabBounds, and Structure's version makes a new GridBounds),
    /// which happens after our registration: the port cells added there (MachineArt.EnsurePortCells) were thrown away, so the Silo still did not own the cell its feed port faces and a chute
    /// dropped its items there (chute joined at the port, the silo's ImportChute none). The cells are added again after every rebuild.
    /// </summary>
    [HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
    internal static class PortCellsKeep
    {
        private static readonly HashSet<string> Logged = new HashSet<string>();

        private static void Postfix(Structure __instance)
        {
            if (!(__instance is Device device) || !MachineArt.Ours(device)) return;
            if (MachineArt.AddPortCells(device, out _, out var missing) > 0 && Logged.Add(device.PrefabName))
                Plugin.Log.LogInfo($"[Regolith] Port cells added again after the game rebuilt {device.PrefabName}: {string.Join("; ", missing)}.");
        }
    }
}
