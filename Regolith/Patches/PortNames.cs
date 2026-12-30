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
                string note = NoteFor(parent.PrefabName, __instance);
                if (note != null) __result.Extended = note + "\n" + __result.Extended;
            }
            catch (System.Exception e) { Plugin.Debug("Port title failed: " + e.Message); }
        }

        private static string TitleFor(string machine, Connection c)
        {
            bool input = c.ConnectionRole == ConnectionRole.Input || c.ConnectionRole == ConnectionRole.Input2;
            bool output = c.ConnectionRole == ConnectionRole.Output || c.ConnectionRole == ConnectionRole.Output2;
            if (c.ConnectionType == NetworkType.Pipe && machine == ContentRegistry.GasAbsorberName)
            {
                if (c.ConnectionRole == ConnectionRole.Input) return Loc.T("RegolithPortGasIn", "Gas Input");
                if (c.ConnectionRole == ConnectionRole.Output) return Loc.T("RegolithPortGasOut", "Gas Output");
            }
            if (c.ConnectionType == NetworkType.PipeLiquid && machine == ContentRegistry.GasAbsorberName)
            {
                // Four liquid ports: the coil's two are added ports found by their cursor-target names (GasAbsorberArt); the other two are the column's.
                string cursor = c.Collider != null ? c.Collider.name : null;
                if (cursor == GasAbsorberArt.CoolInName) return Loc.T("RegolithPortCoilIn", "Cooling Coil Water Input");
                if (cursor == GasAbsorberArt.CoolOutName) return Loc.T("RegolithPortCoilOut", "Cooling Coil Water Output");
                return input ? Loc.T("RegolithPortColumnIn", "Column Liquid Input") : output ? Loc.T("RegolithPortColumnOut", "Column Liquid Output") : null;
            }
            string name = SpecificTitle(machine, c, input, output);
            if (name != null) return name;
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

        /// <summary>One line above the usual tooltip text: what a Gas Absorber port carries and what drives it (the dials move gas only; the column's pumps run whenever the machine is on and powered).</summary>
        private static string NoteFor(string machine, Connection c)
        {
            if (machine != ContentRegistry.GasAbsorberName) return null;
            string cursor = c.Collider != null ? c.Collider.name : null;
            if (c.ConnectionType == NetworkType.Pipe)
                return c.ConnectionRole == ConnectionRole.Input ? Loc.T("RegolithNoteGasIn", "Gas bubbled up through the liquid column. The Input dial sets how many litres of gas a tick it moves in.")
                    : c.ConnectionRole == ConnectionRole.Output ? Loc.T("RegolithNoteGasOut", "What is left of the gas leaves from the crown. The Output dial sets how many litres of gas a tick it moves out. Liquid never leaves here.") : null;
            if (c.ConnectionType != NetworkType.PipeLiquid) return null;
            if (cursor == GasAbsorberArt.CoolInName) return Loc.T("RegolithNoteCoilIn", "Coolant for a coil in the column: water or any other liquid. It never enters the chamber or touches the reaction.");
            if (cursor == GasAbsorberArt.CoolOutName) return Loc.T("RegolithNoteCoilOut", "The warmed cooling water leaves here. It never touched the reaction and is not in the chamber's contents.");
            bool input = c.ConnectionRole == ConnectionRole.Input || c.ConnectionRole == ConnectionRole.Input2;
            return input ? Loc.T("RegolithNoteColumnIn", "Water and liquid reagents, in one pipe. Fills the 100 L liquid column at up to 2 L a second while the machine is on and powered. The dials do not drive it.")
                : Loc.T("RegolithNoteColumnOut", "The products are pumped out of the liquid column here while the machine is on and powered. The dials do not drive it.");
        }

        /// <summary>The machines with two ports of one kind, or an extra port the pedia has to point at: each port is named by what it carries (see the machine's pedia entry).</summary>
        private static string SpecificTitle(string machine, Connection c, bool input, bool output)
        {
            string cursor = c.Collider != null ? c.Collider.name : null;
            bool liquid = c.ConnectionType == NetworkType.PipeLiquid, gas = c.ConnectionType == NetworkType.Pipe;
            if (machine == ContentRegistry.PrecipitationTankName)
            {
                if (liquid) return cursor == PrecipitationTankArt.ReagentInletName ? Loc.T("RegolithPortReagentIn", "Reagent Input")
                    : cursor == PrecipitationTankArt.LiquorOutletName ? Loc.T("RegolithPortMotherLiquorOut", "Mother Liquor Output")
                    : input ? Loc.T("RegolithPortLiquorIn", "Liquor Input") : null;
                if (gas) return cursor == PrecipitationTankArt.GasInletName ? Loc.T("RegolithPortGasIn", "Gas Input")
                    : c.ConnectionRole == ConnectionRole.Output ? Loc.T("RegolithPortVentOut", "Vent Output") : null;
            }
            else if (machine == ContentRegistry.AcidPlantName)
            {
                if (liquid && input) return Loc.T("RegolithPortCoolWaterIn", "Cooling Water Input");
                if (gas && c.ConnectionRole == ConnectionRole.Input) return Loc.T("RegolithPortGasIn", "Gas Input");
                if (gas && c.ConnectionRole == ConnectionRole.Output) return Loc.T("RegolithPortAcidVapourOut", "Acid Vapour Output");
                if (gas && c.ConnectionRole == ConnectionRole.Output2) return Loc.T("RegolithPortSteamOut", "Steam Output");
            }
            else if (machine == ContentRegistry.KrollName)
            {
                if (liquid && input) return Loc.T("RegolithPortTetrachlorideIn", "Tetrachloride Input");
                if (gas && c.ConnectionRole == ConnectionRole.Input) return Loc.T("RegolithPortInertGasIn", "Inert Gas Input");
                if (gas && c.ConnectionRole == ConnectionRole.Output) return Loc.T("RegolithPortChamberGasOut", "Chamber Gas Output");
                if (gas && c.ConnectionRole == ConnectionRole.Output2) return Loc.T("RegolithPortCoolingGasOut", "Cooling Gas Output");
            }
            else if (machine == ContentRegistry.PaddleDryerName || machine == ContentRegistry.PaddleDryerMirroredName)
            {
                if (liquid && input) return Loc.T("RegolithPortHeatLiquidIn", "Heating Liquid Input");
                if (gas) return cursor == PaddleDryerArt.HeatGasName ? Loc.T("RegolithPortHeatGasIn", "Heating Gas Input")
                    : cursor == PaddleDryerArt.VapourName ? Loc.T("RegolithPortVapourOut", "Vapour Output") : null;
            }
            return null;
        }
    }
}
