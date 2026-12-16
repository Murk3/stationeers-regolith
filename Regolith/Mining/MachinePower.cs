namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Base power draw of machines whose clones would otherwise keep their donor's, from the "machinePower" section of yields.json (watts, drawn while switched on).
    /// Read before the prefabs are made. The kiln-engine machines' heaters are in the "kiln" section; the Crystalliser's and Precast Plant's in theirs.
    /// </summary>
    internal static class MachinePower
    {
        public static float SeparatorWatts = 100f;

        public static void Apply(System.Collections.Generic.Dictionary<string, float> values)
        {
            if (values == null) return;
            foreach (var kv in values)
            {
                switch (kv.Key)
                {
                    case "separatorWatts": SeparatorWatts = UnityEngine.Mathf.Max(0f, kv.Value); break;
                    default: Plugin.Log.LogWarning($"[Regolith] yields.json: unknown machinePower setting '{kv.Key}' ignored."); break;
                }
            }
        }
    }
}
