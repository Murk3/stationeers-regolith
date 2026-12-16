using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Assets.Scripts.Atmospherics;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Any GasCore gas by registry key (for example "coal-gas:carbon_monoxide" or "regolith:sulphur_dioxide"). GasCore is a soft
    /// dependency: every call that touches its types sits in the nested Impl class, so this mod loads without it, and a missing
    /// gas is reported once and then ignored.
    /// </summary>
    internal static class GasCoreGas
    {
        private static readonly HashSet<string> Missing = new HashSet<string>();
        private static bool _gasCoreGone;

        public static bool Has(string key)
        {
            if (_gasCoreGone || Missing.Contains(key)) return false;
            try
            {
                int state = Impl.Resolve(key);
                if (state == 0) return false; // registry not ready yet
                if (state < 0)
                {
                    Missing.Add(key);
                    Plugin.Log.LogWarning($"[Regolith] GasCore has no gas '{key}'; recipes that use it will skip it.");
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                _gasCoreGone = true;
                Plugin.Log.LogInfo("[Regolith] GasCore not available (" + e.GetType().Name + "); gases that need it are skipped.");
                return false;
            }
        }

        /// <summary>A mole of a GasCore gas with the given heat, for code that must hand a Mole back to the game. Call only after Has(key).</summary>
        public static Mole CreateMole(string key, MoleQuantity quantity, MoleEnergy energy) => Impl.CreateMole(key, quantity, energy);

        public static void Add(Atmosphere atmosphere, string key, float moles, float kelvin)
        {
            if (!Has(key)) return;
            try { Impl.Add(atmosphere, key, moles, kelvin); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not add {key} through GasCore: {e.Message}"); }
        }

        /// <summary>Remove up to this many moles directly (for code already on the atmosphere thread). Returns what was removed.</summary>
        public static float Remove(Atmosphere atmosphere, string key, float moles)
        {
            if (!Has(key)) return 0f;
            try { return Impl.Remove(atmosphere, key, moles); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not remove {key} through GasCore: {e.Message}"); return 0f; }
        }

        /// <summary>Add gas from any thread by queueing it as an atmosphere event, which the atmosphere thread applies. Direct writes from the main thread are lost.</summary>
        /// <param name="grid">The world cell the gas is released at. Needed when the atmosphere is the shared outdoor or space one (IsGlobalAtmosphere): like the game's own PureIce.Smelt, the gas is then added through CloneGlobalAddGasMix, which makes a local copy of the outdoor air at that cell. Without a grid, nothing is added to a global atmosphere (it is read-only) and a warning is logged.</param>
        public static void QueueAdd(Atmosphere atmosphere, string key, float moles, float kelvin, Assets.Scripts.GridSystem.WorldGrid? grid = null)
        {
            if (!Has(key)) return;
            try { Impl.QueueAdd(atmosphere, key, moles, kelvin, grid); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not queue {key} through GasCore: {e.Message}"); }
        }

        /// <summary>Take gas out from any thread by queueing a remove event (the amounts are the caller's to have checked).</summary>
        public static void QueueRemove(Atmosphere atmosphere, string key, float moles, float kelvin)
        {
            if (!Has(key)) return;
            try { Impl.QueueRemove(atmosphere, key, moles, kelvin); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not queue removing {key} through GasCore: {e.Message}"); }
        }

        /// <summary>Add gas to a bare gas mixture (not an atmosphere): used to build a stream to run through filters.</summary>
        public static void AddToMixture(ref GasMixture mix, string key, float moles, float kelvin)
        {
            if (!Has(key) || moles <= 0f) return;
            try { Impl.AddToMixture(ref mix, key, moles, kelvin); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Regolith] Could not add {key} to a mixture through GasCore: {e.Message}"); }
        }

        /// <summary>The gas's name in the player's language (GasCore's localisation files), or null when GasCore cannot say.</summary>
        public static string DisplayName(string key)
        {
            if (!Has(key)) return null;
            try { return Impl.DisplayName(key); }
            catch (Exception) { return null; }
        }

        /// <summary>Every gas GasCore knows, by the name a player hashes: the vanilla enum name for a vanilla gas, the registry key for any other.
        /// Null when GasCore is missing or its registry is not ready yet.</summary>
        public static List<string> AllNames()
        {
            if (_gasCoreGone) return null;
            try { return Impl.AllNames(); }
            catch (Exception) { return null; }
        }

        private static List<string> _liquids;

        /// <summary>Every liquid GasCore knows, vanilla ones by their enum name and others by registry key (by the definition's matter state). Null when GasCore cannot say yet.</summary>
        public static List<string> LiquidNames()
        {
            if (_gasCoreGone) return null;
            if (_liquids != null) return _liquids;
            try { var found = Impl.LiquidNames(); if (found != null && found.Count > 0) _liquids = found; return found; }
            catch (Exception) { return null; }
        }

        /// <summary>The registry key of the gas with this GasCore stable hash (what its pedia page key is made from), or null.</summary>
        public static string KeyForStableHash(uint stableHash)
        {
            if (_gasCoreGone) return null;
            try { return Impl.KeyForStableHash(stableHash); }
            catch (Exception) { return null; }
        }

        /// <summary>Specific heat of a GasCore gas or liquid, J per mole per kelvin, from its definition; 0 when GasCore cannot say.</summary>
        public static float SpecificHeat(string key)
        {
            if (!Has(key)) return 0f;
            try { return Impl.SpecificHeat(key); }
            catch (Exception) { return 0f; }
        }

        /// <summary>Litres one mole of a GasCore liquid takes (its definition's molar volume); 0 when GasCore cannot say.</summary>
        public static float LitresPerMole(string key)
        {
            if (!Has(key)) return 0f;
            try { return Impl.LitresPerMole(key); }
            catch (Exception) { return 0f; }
        }

        public static float Moles(Atmosphere atmosphere, string key)
        {
            if (!Has(key)) return 0f;
            try { return Impl.Moles(atmosphere, key); }
            catch (Exception) { return 0f; }
        }

        private static class Impl
        {
            private static readonly Dictionary<string, GasCore.Registry.GasRegistryId> Ids = new Dictionary<string, GasCore.Registry.GasRegistryId>();

            /// <summary>1 = found, 0 = registry not ready, -1 = the gas is not registered.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Resolve(string key)
            {
                lock (Ids)
                {
                    if (Ids.ContainsKey(key)) return 1;
                    var registry = GasCore.Runtime.GasCoreApi.Registry;
                    if (registry == null) return 0;
                    if (!registry.TryGetByKey(key, out var entry)) return -1;
                    Ids[key] = entry.Id;
                    return 1;
                }
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static Mole CreateMole(string key, MoleQuantity quantity, MoleEnergy energy) => GasCore.Runtime.GasCoreApi.CreateMole(Ids[key], quantity, energy);

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static float SpecificHeat(string key)
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                return registry != null && registry.TryGetByKey(key, out var entry) ? (float)entry.Definition.Thermo.SpecificHeatJPerMolK : 0f;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static float LitresPerMole(string key)
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                return registry != null && registry.TryGetByKey(key, out var entry) ? (float)entry.Definition.Thermo.MolarVolumeLiquidLPerMol : 0f;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static string KeyForStableHash(uint stableHash)
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                if (registry == null || !registry.TryGetByStableHash(stableHash, out var entry)) return null;
                return entry.IsVanilla ? entry.Definition.Identity.VanillaGasType : entry.Definition.Key;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static List<string> AllNames()
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                if (registry == null) return null;
                var names = new List<string>();
                foreach (var entry in registry.Entries)
                {
                    string name = entry.IsVanilla ? entry.Definition.Identity.VanillaGasType : entry.Definition.Key;
                    if (!string.IsNullOrEmpty(name)) names.Add(name);
                }
                return names;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static List<string> LiquidNames()
            {
                var registry = GasCore.Runtime.GasCoreApi.Registry;
                if (registry == null) return null;
                var names = new List<string>();
                foreach (var entry in registry.Entries)
                {
                    if (entry.Definition.Identity.MatterState.ToString() != "Liquid") continue;
                    string name = entry.IsVanilla ? entry.Definition.Identity.VanillaGasType : entry.Definition.Key;
                    if (!string.IsNullOrEmpty(name)) names.Add(name);
                }
                return names;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static string DisplayName(string key)
            {
                return GasCore.Runtime.GasCoreApi.GetDisplayName(Ids[key]);
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Add(Atmosphere atmosphere, string key, float moles, float kelvin)
            {
                GasCore.Runtime.GasCoreApi.AddMoleAtTemperature(ref atmosphere.GasMixture, Ids[key], new TemperatureKelvin(kelvin), new MoleQuantity(moles));
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void QueueRemove(Atmosphere atmosphere, string key, float moles, float kelvin)
            {
                var mix = new GasMixture(MoleQuantity.Zero);
                GasCore.Runtime.GasCoreApi.AddMoleAtTemperature(ref mix, Ids[key], new TemperatureKelvin(kelvin), new MoleQuantity(moles));
                global::Assets.Scripts.AtmosphericEventInstance.CreateRemove(atmosphere, mix);
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void AddToMixture(ref GasMixture mix, string key, float moles, float kelvin)
            {
                GasCore.Runtime.GasCoreApi.AddMoleAtTemperature(ref mix, Ids[key], new TemperatureKelvin(kelvin), new MoleQuantity(moles));
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static float Remove(Atmosphere atmosphere, string key, float moles)
            {
                return GasCore.Runtime.GasCoreApi.RemoveMole(ref atmosphere.GasMixture, Ids[key], new MoleQuantity(moles)).Quantity.ToFloat();
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void QueueAdd(Atmosphere atmosphere, string key, float moles, float kelvin, Assets.Scripts.GridSystem.WorldGrid? grid)
            {
                var mix = new GasMixture(MoleQuantity.Zero);
                GasCore.Runtime.GasCoreApi.AddMoleAtTemperature(ref mix, Ids[key], new TemperatureKelvin(kelvin), new MoleQuantity(moles));
                if (atmosphere.IsGlobalAtmosphere)
                {
                    if (grid.HasValue) global::Assets.Scripts.AtmosphericEventInstance.CloneGlobalAddGasMix(grid.Value, mix);
                    else Plugin.Log.LogWarning($"[Regolith] Gas {key} released into the global atmosphere without a world cell: not added.");
                    return;
                }
                global::Assets.Scripts.AtmosphericEventInstance.CreateAdd(atmosphere, mix);
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static float Moles(Atmosphere atmosphere, string key)
            {
                return GasCore.Runtime.GasCoreApi.GetMole(in atmosphere.GasMixture, Ids[key]).Quantity.ToFloat();
            }
        }
    }

    /// <summary>Gas access by name for recipes: the vanilla gases directly, anything with a ':' through GasCore.</summary>
    internal static class Gases
    {
        private const float GasConstant = 8.314f;   // J / (mol K); with litres this gives kPa

        /// <summary>
        /// Joules per mole per kelvin of a vanilla gas or liquid, from the game's own table (water and steam 72, oxygen 21.1, carbon dioxide 28.2): what the game divides a mixture's
        /// energy by to get its temperature, so anything added here arrives at the temperature asked for. (Up to 0.1.4 one figure of 35 was used for all of them: steam arrived at about half.)
        /// </summary>
        private static float VanillaHeat(string name)
        {
            if (Enum.TryParse(name, out Chemistry.GasType type)) return (float)Mole.SpecificHeat(type).ToDouble();
            Plugin.Log.LogWarning($"[Regolith] No heat figure for '{name}': it is added cold.");
            return 0f;
        }

        /// <summary>Joules per mole per kelvin of a gas or liquid by recipe name, vanilla or GasCore: the figure <see cref="Add"/> gives it.</summary>
        public static float HeatPerMole(string name) => name.Contains(":") ? GasCoreGas.SpecificHeat(name) : VanillaHeat(name);

        public static float Moles(Atmosphere a, string name)
        {
            switch (name)
            {
                case "CarbonDioxide": return a.GasMixture.CarbonDioxide.Quantity.ToFloat();
                case "Steam": return a.GasMixture.Steam.Quantity.ToFloat();
                case "Oxygen": return a.GasMixture.Oxygen.Quantity.ToFloat();
                case "Nitrogen": return a.GasMixture.Nitrogen.Quantity.ToFloat();
                case "Pollutant": return a.GasMixture.Pollutant.Quantity.ToFloat();
                case "Hydrogen": return a.GasMixture.Hydrogen.Quantity.ToFloat();
                case "Methane": return a.GasMixture.Methane.Quantity.ToFloat();
                case "HydrochloricAcid": return a.GasMixture.HydrochloricAcid.Quantity.ToFloat();
                case "Helium": return a.GasMixture.Helium.Quantity.ToFloat();
                case "Hydrazine": return a.GasMixture.Hydrazine.Quantity.ToFloat();
                case "NitrousOxide": return a.GasMixture.NitrousOxide.Quantity.ToFloat();
                case "Ozone": return a.GasMixture.Ozone.Quantity.ToFloat();
                case "Silanol": return a.GasMixture.Silanol.Quantity.ToFloat();
                case "Water": return a.GasMixture.Water.Quantity.ToFloat();
                case "PollutedWater": return a.GasMixture.PollutedWater.Quantity.ToFloat();
                case "LiquidAlcohol": return a.GasMixture.LiquidAlcohol.Quantity.ToFloat();
                case "LiquidCarbonDioxide": return a.GasMixture.LiquidCarbonDioxide.Quantity.ToFloat();
                case "LiquidHydrazine": return a.GasMixture.LiquidHydrazine.Quantity.ToFloat();
                case "LiquidHydrochloricAcid": return a.GasMixture.LiquidHydrochloricAcid.Quantity.ToFloat();
                case "LiquidHydrogen": return a.GasMixture.LiquidHydrogen.Quantity.ToFloat();
                case "LiquidMethane": return a.GasMixture.LiquidMethane.Quantity.ToFloat();
                case "LiquidNitrogen": return a.GasMixture.LiquidNitrogen.Quantity.ToFloat();
                case "LiquidNitrousOxide": return a.GasMixture.LiquidNitrousOxide.Quantity.ToFloat();
                case "LiquidOxygen": return a.GasMixture.LiquidOxygen.Quantity.ToFloat();
                case "LiquidOzone": return a.GasMixture.LiquidOzone.Quantity.ToFloat();
                case "LiquidPollutant": return a.GasMixture.LiquidPollutant.Quantity.ToFloat();
                case "LiquidSilanol": return a.GasMixture.LiquidSilanol.Quantity.ToFloat();
                case "LiquidSodiumChloride": return a.GasMixture.LiquidSodiumChloride.Quantity.ToFloat();
                default: return name.Contains(":") ? GasCoreGas.Moles(a, name) : 0f;
            }
        }

        /// <summary>A recipe's gas key as the player reads it: the game's own name for a vanilla gas, GasCore's localised name for a modded one, else the key tidied up.</summary>
        public static string Label(string name)
        {
            if (name.Contains(":"))
            {
                string shown = GasCoreGas.DisplayName(name);
                if (!string.IsNullOrEmpty(shown)) return shown;
                return name.Substring(name.IndexOf(':') + 1).Replace('_', ' ');
            }
            try
            {
                if (Enum.TryParse(name, out Chemistry.GasType type))
                {
                    string shown = Assets.Scripts.Localization.GetName(type);
                    if (!string.IsNullOrEmpty(shown) && !shown.StartsWith("<N:")) return shown;
                }
            }
            catch (Exception) { }
            return name;
        }

        public static float PartialKPa(Atmosphere a, string name, float kelvin)
        {
            float volume = a.Volume.ToFloat();
            return volume > 0f ? Moles(a, name) * GasConstant * kelvin / volume : 0f;
        }

        /// <summary>Remove gas (the vanilla gases only; the heat it carried goes with it).</summary>
        public static void Remove(Atmosphere a, string name, float moles)
        {
            if (moles <= 0f) return;
            var q = new MoleQuantity(moles);
            switch (name)
            {
                case "Oxygen": a.GasMixture.Oxygen.Remove(q); break;
                case "CarbonDioxide": a.GasMixture.CarbonDioxide.Remove(q); break;
                case "Steam": a.GasMixture.Steam.Remove(q); break;
                case "Nitrogen": a.GasMixture.Nitrogen.Remove(q); break;
                case "Hydrogen": a.GasMixture.Hydrogen.Remove(q); break;
                case "Methane": a.GasMixture.Methane.Remove(q); break;
                case "HydrochloricAcid": a.GasMixture.HydrochloricAcid.Remove(q); break;
                case "Pollutant": a.GasMixture.Pollutant.Remove(q); break;
                case "Helium": a.GasMixture.Helium.Remove(q); break;
                case "Hydrazine": a.GasMixture.Hydrazine.Remove(q); break;
                case "NitrousOxide": a.GasMixture.NitrousOxide.Remove(q); break;
                case "Ozone": a.GasMixture.Ozone.Remove(q); break;
                case "Silanol": a.GasMixture.Silanol.Remove(q); break;
                case "Water": a.GasMixture.Water.Remove(q); break;
                case "PollutedWater": a.GasMixture.PollutedWater.Remove(q); break;
                case "LiquidAlcohol": a.GasMixture.LiquidAlcohol.Remove(q); break;
                case "LiquidCarbonDioxide": a.GasMixture.LiquidCarbonDioxide.Remove(q); break;
                case "LiquidHydrazine": a.GasMixture.LiquidHydrazine.Remove(q); break;
                case "LiquidHydrochloricAcid": a.GasMixture.LiquidHydrochloricAcid.Remove(q); break;
                case "LiquidHydrogen": a.GasMixture.LiquidHydrogen.Remove(q); break;
                case "LiquidMethane": a.GasMixture.LiquidMethane.Remove(q); break;
                case "LiquidNitrogen": a.GasMixture.LiquidNitrogen.Remove(q); break;
                case "LiquidNitrousOxide": a.GasMixture.LiquidNitrousOxide.Remove(q); break;
                case "LiquidOxygen": a.GasMixture.LiquidOxygen.Remove(q); break;
                case "LiquidOzone": a.GasMixture.LiquidOzone.Remove(q); break;
                case "LiquidPollutant": a.GasMixture.LiquidPollutant.Remove(q); break;
                case "LiquidSilanol": a.GasMixture.LiquidSilanol.Remove(q); break;
                case "LiquidSodiumChloride": a.GasMixture.LiquidSodiumChloride.Remove(q); break;
                default:
                    if (name.Contains(":")) { GasCoreGas.Remove(a, name, moles); break; }
                    Plugin.Log.LogWarning($"[Regolith] Recipe input gas '{name}' cannot be consumed; only vanilla gases and GasCore gases can.");
                    break;
            }
        }

        /// <summary>
        /// Water vapour (the game's Steam) added from any thread as an atmosphere event, like GasCoreGas.QueueAdd: through CloneGlobalAddGasMix at <paramref name="grid"/> when the
        /// atmosphere is the shared outdoor or space one (as the game's own ice melting does), otherwise as an ordinary add. The vapour takes the given temperature (its heat content included).
        /// </summary>
        public static void QueueAddSteam(Atmosphere a, float moles, float kelvin, Assets.Scripts.GridSystem.WorldGrid? grid)
        {
            if (a == null || moles <= 0f) return;
            var mix = new GasMixture(MoleQuantity.Zero);
            mix.Steam.Add(new MoleQuantity(moles), MoleEnergy.Zero);
            mix.AddEnergy(new MoleEnergy(moles * VanillaHeat("Steam") * kelvin));
            if (a.IsGlobalAtmosphere)
            {
                if (grid.HasValue) global::Assets.Scripts.AtmosphericEventInstance.CloneGlobalAddGasMix(grid.Value, mix);
                else Plugin.Log.LogWarning("[Regolith] Steam released into the global atmosphere without a world cell: not added.");
                return;
            }
            global::Assets.Scripts.AtmosphericEventInstance.CreateAdd(a, mix);
        }

        /// <summary>Add gas at the given temperature (its heat content included).</summary>
        public static void Add(Atmosphere a, string name, float moles, float kelvin)
        {
            if (moles <= 0f) return;
            var q = new MoleQuantity(moles);
            switch (name)
            {
                case "CarbonDioxide": a.GasMixture.CarbonDioxide.Add(q, MoleEnergy.Zero); break;
                case "Steam": a.GasMixture.Steam.Add(q, MoleEnergy.Zero); break;
                case "Oxygen": a.GasMixture.Oxygen.Add(q, MoleEnergy.Zero); break;
                case "Nitrogen": a.GasMixture.Nitrogen.Add(q, MoleEnergy.Zero); break;
                case "Pollutant": a.GasMixture.Pollutant.Add(q, MoleEnergy.Zero); break;
                case "Hydrogen": a.GasMixture.Hydrogen.Add(q, MoleEnergy.Zero); break;
                case "Methane": a.GasMixture.Methane.Add(q, MoleEnergy.Zero); break;
                case "HydrochloricAcid": a.GasMixture.HydrochloricAcid.Add(q, MoleEnergy.Zero); break;
                case "Helium": a.GasMixture.Helium.Add(q, MoleEnergy.Zero); break;
                case "Hydrazine": a.GasMixture.Hydrazine.Add(q, MoleEnergy.Zero); break;
                case "NitrousOxide": a.GasMixture.NitrousOxide.Add(q, MoleEnergy.Zero); break;
                case "Ozone": a.GasMixture.Ozone.Add(q, MoleEnergy.Zero); break;
                case "Silanol": a.GasMixture.Silanol.Add(q, MoleEnergy.Zero); break;
                case "Water": a.GasMixture.Water.Add(q, MoleEnergy.Zero); break;
                case "PollutedWater": a.GasMixture.PollutedWater.Add(q, MoleEnergy.Zero); break;
                case "LiquidAlcohol": a.GasMixture.LiquidAlcohol.Add(q, MoleEnergy.Zero); break;
                case "LiquidCarbonDioxide": a.GasMixture.LiquidCarbonDioxide.Add(q, MoleEnergy.Zero); break;
                case "LiquidHydrazine": a.GasMixture.LiquidHydrazine.Add(q, MoleEnergy.Zero); break;
                case "LiquidHydrochloricAcid": a.GasMixture.LiquidHydrochloricAcid.Add(q, MoleEnergy.Zero); break;
                case "LiquidHydrogen": a.GasMixture.LiquidHydrogen.Add(q, MoleEnergy.Zero); break;
                case "LiquidMethane": a.GasMixture.LiquidMethane.Add(q, MoleEnergy.Zero); break;
                case "LiquidNitrogen": a.GasMixture.LiquidNitrogen.Add(q, MoleEnergy.Zero); break;
                case "LiquidNitrousOxide": a.GasMixture.LiquidNitrousOxide.Add(q, MoleEnergy.Zero); break;
                case "LiquidOxygen": a.GasMixture.LiquidOxygen.Add(q, MoleEnergy.Zero); break;
                case "LiquidOzone": a.GasMixture.LiquidOzone.Add(q, MoleEnergy.Zero); break;
                case "LiquidPollutant": a.GasMixture.LiquidPollutant.Add(q, MoleEnergy.Zero); break;
                case "LiquidSilanol": a.GasMixture.LiquidSilanol.Add(q, MoleEnergy.Zero); break;
                case "LiquidSodiumChloride": a.GasMixture.LiquidSodiumChloride.Add(q, MoleEnergy.Zero); break;
                default:
                    if (name.Contains(":")) { GasCoreGas.Add(a, name, moles, kelvin); return; }
                    Plugin.Log.LogWarning($"[Regolith] Unknown gas '{name}' in a recipe; ignored.");
                    return;
            }
            a.GasMixture.AddEnergy(new MoleEnergy(moles * VanillaHeat(name) * kelvin));
        }
    }
}
