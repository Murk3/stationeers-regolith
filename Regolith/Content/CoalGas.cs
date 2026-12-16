using System;
using System.Runtime.CompilerServices;
using Assets.Scripts.Atmospherics;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Carbon monoxide from the installed GasCore coal-gas pack. GasCore is a soft dependency: every call that touches
    /// its types sits in the nested Impl class, so this mod still loads and the kiln still works (burning all carbon to
    /// CO2) when GasCore or the pack is missing.
    /// </summary>
    internal static class CoalGas
    {
        public const string Key = "coal-gas:carbon_monoxide";

        private static bool _usable = true;     // false once GasCore or the pack is found to be missing
        private static bool _resolved;          // true once the registry could be asked
        private static bool _loggedState;

        public static bool IsAvailable
        {
            get
            {
                if (!_usable) return false;
                if (!_resolved) TryResolve();
                return _usable && _resolved;
            }
        }

        private static void TryResolve()
        {
            try
            {
                int state = Impl.Resolve();
                if (state == 0) return; // registry not ready yet: ask again later
                _resolved = true;
                _usable = state > 0;
                if (!_loggedState)
                {
                    _loggedState = true;
                    Plugin.Log.LogInfo(_usable
                        ? $"[Regolith] GasCore found carbon monoxide ({Key}); the kiln makes CO when starved of oxygen."
                        : $"[Regolith] GasCore is running but has no '{Key}' gas (coal-gas pack not enabled); the kiln will burn all carbon to CO2.");
                }
            }
            catch (Exception e)
            {
                _usable = false;
                Plugin.Log.LogInfo("[Regolith] GasCore not available (" + e.GetType().Name + "); the kiln will burn all carbon to CO2.");
            }
        }

        /// <summary>Add CO at the given temperature. Falls back to nothing if GasCore fails.</summary>
        public static void Add(Atmosphere atmosphere, float moles, float kelvin)
        {
            if (!IsAvailable) return;
            try { Impl.Add(atmosphere, moles, kelvin); }
            catch (Exception e)
            {
                _usable = false;
                Plugin.Log.LogWarning("[Regolith] Could not add carbon monoxide through GasCore: " + e.Message);
            }
        }

        private static class Impl
        {
            private static GasCore.Registry.GasRegistryId _id;

            /// <summary>1 = found, 0 = registry not ready, -1 = the gas is not registered.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Resolve()
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                if (registry == null) return 0;
                if (!registry.TryGetByKey(Key, out var entry)) return -1;
                _id = entry.Id;
                return 1;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Add(Atmosphere atmosphere, float moles, float kelvin)
            {
                GasCore.Runtime.GasCoreApi.AddMoleAtTemperature(ref atmosphere.GasMixture, _id, new TemperatureKelvin(kelvin), new MoleQuantity(moles));
            }
        }
    }
}
