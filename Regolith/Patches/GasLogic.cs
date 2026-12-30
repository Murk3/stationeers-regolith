using System;
using System.Collections.Generic;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Content;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// One logic read for any gas or liquid, vanilla or GasCore, at any of a device's five atmospheres, so a chemical does not need a
    /// LogicType of its own. It uses IC10's slot read, which hands the device a slot index and a slot type unchecked:
    ///   ls r0 d0 HASH("regolith:ammonia") 101      the ratio of ammonia at the input pipe
    ///   ls r0 d0 HASH("Oxygen") 100                the ratio of oxygen inside the device
    ///   ls r0 d0 HASH("regolith:sodium_bromide_solution") 110   moles of that brine inside the device (a tank, a furnace)
    ///   lbs r0 HASH("StructureRegolithGasAbsorber") HASH("regolith:ammonia") 103 Average
    /// The slot index is the Animator.StringToHash of the gas's name, which is what HASH("...") gives and how the game hashes every item
    /// and device: the enum name for a vanilla gas ("Oxygen", "LiquidNitrogen"), the GasCore registry key for any other. It must be this and
    /// not GasCore's stable hash: IC10 turns a constant into an int slot index by a plain cast, and a stable hash above 2^31 does not survive that.
    /// The slot type is a plain number, because it is a one-byte enum and cannot carry a hash itself:
    ///   100..104  ratio (the gas's moles over all moles of gases and liquids, as the vanilla Ratio fields)
    ///   110..114  moles
    /// and within each ten: 0 contained, 1 input, 2 input 2, 3 output, 4 output 2.
    /// It answers on every Device that has the atmosphere asked for (a tank, a furnace, a filtration machine, any Regolith machine), and
    /// says "cannot read" for one that has not, as the vanilla Ratio fields do. A gas the device does not hold, or a hash that names no
    /// gas, reads 0. Real slot reads are untouched: only these codes, which no vanilla slot type uses, reach this code.
    /// </summary>
    internal static class GasLogic
    {
        public const int RatioBase = 100, MolesBase = 110;
        public const int Contained = 0, Input = 1, Input2 = 2, Output = 3, Output2 = 4; // the port, the last digit of the code

        // The vanilla gas names Gases.Moles understands; GasCore's registry supplies these and every other gas when it is ready.
        private static readonly string[] Vanilla =
        {
            "CarbonDioxide", "Steam", "Oxygen", "Nitrogen", "Pollutant", "Hydrogen", "Methane", "HydrochloricAcid", "Helium", "Hydrazine",
            "NitrousOxide", "Ozone", "Silanol", "Water", "PollutedWater", "LiquidAlcohol", "LiquidCarbonDioxide", "LiquidHydrazine",
            "LiquidHydrochloricAcid", "LiquidHydrogen", "LiquidMethane", "LiquidNitrogen", "LiquidNitrousOxide", "LiquidOxygen", "LiquidOzone",
            "LiquidPollutant", "LiquidSilanol", "LiquidSodiumChloride",
        };

        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        private static bool _complete;

        public static void Install(Harmony harmony)
        {
            var args = new[] { typeof(LogicSlotType), typeof(int) };
            var can = AccessTools.Method(typeof(Device), "CanLogicRead", args);
            var get = AccessTools.Method(typeof(Device), "GetLogicValue", args);
            if (can == null || get == null)
            {
                Plugin.Log.LogWarning("[Regolith] Gas ratio logic not installed: Device slot reads not found.");
                return;
            }
            harmony.Patch(can, postfix: new HarmonyMethod(typeof(GasLogic).GetMethod(nameof(CanReadPostfix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            harmony.Patch(get, prefix: new HarmonyMethod(typeof(GasLogic).GetMethod(nameof(GetPrefix), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            GasPediaHash.Install(harmony);
            Murk.Regolith.Mining.PoppyChain.InstallPediaHide(harmony);
            Plugin.Log.LogInfo("[Regolith] Gas ratio logic installed (slot read, codes 100 to 104 ratio, 110 to 114 moles).");
        }

        private static bool IsCode(LogicSlotType type)
        {
            int code = (int)type;
            return (code >= RatioBase && code <= RatioBase + 4) || (code >= MolesBase && code <= MolesBase + 4);
        }

        private static void CanReadPostfix(Device __instance, LogicSlotType logicSlotType, ref bool __result)
        {
            if (__result || !IsCode(logicSlotType) || __instance == null || !__instance.IsStructureCompleted) return;
            __result = Supports(__instance, (int)logicSlotType % 10);
        }

        private static bool GetPrefix(Device __instance, LogicSlotType logicSlotType, int slotId, ref double __result)
        {
            if (!IsCode(logicSlotType) || __instance == null) return true; // anything else is the game's
            __result = __instance.IsStructureCompleted ? Read(__instance, (int)logicSlotType, slotId) : 0.0;
            return false;
        }

        /// <summary>Whether this kind of device has the atmosphere at all (not whether a pipe is joined to it now: that reads 0).</summary>
        private static bool Supports(Device device, int port)
        {
            switch (port)
            {
                case Contained: return device.InternalAtmosphere != null;
                case Input: return device is DeviceInput || device is DeviceInputOutput;
                case Input2: case Output2: return device is DeviceInputOutput;
                case Output: return device is DeviceOutput || device is DeviceInputOutput;
                default: return false;
            }
        }

        private static double Read(Device device, int code, int hash)
        {
            var atmosphere = Port(device, code % 10);
            if (atmosphere == null) return 0.0;
            string name = NameOf(hash);
            if (name == null) return 0.0;
            double moles = Gases.Moles(atmosphere, name);
            if (code >= MolesBase) return moles;
            float total = atmosphere.GasMixture.GetTotalMolesGassesAndLiquids.ToFloat();
            return total > 0f ? moles / total : 0.0;
        }

        private static Atmosphere Port(Device device, int port)
        {
            switch (port)
            {
                case Contained: return device.InternalAtmosphere;
                case Input:
                    if (device is DeviceInputOutput io) return io.InputNetwork?.Atmosphere;
                    return (device as DeviceInput)?.ConnectedPipeNetwork?.Atmosphere;
                case Input2: return (device as DeviceInputOutput)?.InputNetwork2?.Atmosphere;
                case Output:
                    if (device is DeviceInputOutput io2) return io2.OutputNetwork?.Atmosphere;
                    return (device as DeviceOutput)?.ConnectedPipeNetwork?.Atmosphere;
                case Output2: return (device as DeviceInputOutput)?.OutputNetwork2?.Atmosphere;
                default: return null;
            }
        }

        /// <summary>The gas name for a hash. The table fills from the vanilla list at once and from GasCore's registry as soon as that is ready.</summary>
        internal static string NameOf(int hash)
        {
            lock (Names)
            {
                if (!_complete)
                {
                    foreach (var name in Vanilla) Names[UnityEngine.Animator.StringToHash(name)] = name;
                    var all = GasCoreGas.AllNames();
                    if (all != null)
                    {
                        foreach (var name in all) Names[UnityEngine.Animator.StringToHash(name)] = name;
                        _complete = true;
                    }
                }
                return Names.TryGetValue(hash, out var found) ? found : null;
            }
        }
    }
}
