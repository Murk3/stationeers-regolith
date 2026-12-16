using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// What a pipe port of our machines is called when the player looks at it. The game titles a connection
    /// by its role ("Input", "Output 2"); on our machines a liquid port is "Liquid Input" or "Liquid Output", and the Membrane Cell and Corona Generator name what each gas port carries.
    /// </summary>
    [HarmonyPatch(typeof(Connection), nameof(Connection.Populate))]
    internal static class ConnectionTitlePatch
    {
        private static void Postfix(Connection __instance, ref PassiveTooltip __result)
        {
            try
            {
                var parent = __instance.Parent;
                if (parent == null || parent.PrefabName == null || !parent.PrefabName.StartsWith("StructureRegolith")) return;
                string title = TitleFor(parent.PrefabName, __instance);
                if (title != null) __result.Title = title;
            }
            catch (System.Exception e) { Plugin.Debug("Port title failed: " + e.Message); }
        }

        private static string TitleFor(string machine, Connection c)
        {
            bool input = c.ConnectionRole == ConnectionRole.Input || c.ConnectionRole == ConnectionRole.Input2;
            bool output = c.ConnectionRole == ConnectionRole.Output || c.ConnectionRole == ConnectionRole.Output2;
            if (c.ConnectionType == NetworkType.PipeLiquid)
                return input ? Loc.T("RegolithPortLiquidInput", "Liquid Input") : output ? Loc.T("RegolithPortLiquidOutput", "Liquid Output") : null;
            if (c.ConnectionType != NetworkType.Pipe) return null;
            if (machine == ContentRegistry.MembraneCellName)
            {
                if (c.ConnectionRole == ConnectionRole.Input) return Loc.T("RegolithPortGasUnused", "Gas Input (not used)");
                if (c.Collider != null && c.Collider.name == MembraneCell.HydrogenPort) return Loc.T("RegolithPortHydrogen", "Hydrogen Output");
                if (c.ConnectionRole == ConnectionRole.Output) return Loc.T("RegolithPortChlorine", "Chlorine Output");
            }
            if (machine == ContentRegistry.CoronaGeneratorName)
            {
                if (c.ConnectionRole == ConnectionRole.Input) return Loc.T("RegolithPortOxygenIn", "Oxygen Input");
                if (c.ConnectionRole == ConnectionRole.Output) return Loc.T("RegolithPortOzoneOut", "Ozone Output");
            }
            return null;
        }
    }
}
