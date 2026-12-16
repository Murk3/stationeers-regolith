using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>Strength of the cast pieces, from the "structures" section of yields.json. Read before the prefabs are made.</summary>
    internal static class StructureTuning
    {
        /// <summary>Pressure rating of a fast-set (sodium aluminate) wall or window as a share of the ordinary one: real late strength lost is claimed at 20 to over 50 %.</summary>
        public static float FastSetFactor = 0.75f;

        /// <summary>Pressure difference (kPa) a concrete slab wall holds before it starts to take damage; the game's own wall failure handles the rest. Vanilla for comparison: iron wall 200, composite wall 300, reinforced wall 10,000.</summary>
        public static float ConcreteWallKPa = 150f;
        /// <summary>The same for a marscrete slab wall.</summary>
        public static float MarscreteWallKPa = 170f;

        /// <summary>A window wall holds this fraction of the solid wall's pressure (vanilla: reinforced window 8,000 against reinforced wall 10,000).</summary>
        public static float WindowFactor = 0.8f;
        /// <summary>Plaster cladding: a skin, not a wall: it fails at about 5 kPa.</summary>
        public static float CladdingKPa = 5f;

        public static void Apply(System.Collections.Generic.Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "concreteWallKPa": ConcreteWallKPa = Mathf.Max(1f, kv.Value); break;
                    case "windowWallFactor": WindowFactor = Mathf.Clamp(kv.Value, 0.05f, 1f); break;
                    case "claddingKPa": CladdingKPa = Mathf.Max(0.5f, kv.Value); break;
                    case "leakMolPerKPaSecond": Murk.Regolith.Patches.SeepageTuning.MolPerKPaSecond = Mathf.Max(0f, kv.Value); break;
                    case "leadAcidCapacityFraction": Murk.Regolith.Patches.LeadAcidTuning.CapacityFraction = Mathf.Clamp(kv.Value, 0.01f, 2f); break;
                    case "leadAcidAcidMoles": Murk.Regolith.Patches.LeadAcidTuning.AcidMoles = Mathf.Max(1f, kv.Value); break;
                    case "leadAcidFlowMolPerSecond": Murk.Regolith.Patches.LeadAcidTuning.FlowMolPerSecond = Mathf.Max(0.1f, kv.Value); break;
                    case "marscreteWallKPa": MarscreteWallKPa = Mathf.Max(1f, kv.Value); break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown structures setting '{kv.Key}' ignored."); break;
                }
            }
        }
    }
}
