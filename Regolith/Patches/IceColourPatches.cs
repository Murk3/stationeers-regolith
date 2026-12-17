using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// GasCore tints a custom liquid's ice with the chemical's icon colour, and some of ours are close to black (caustic soda is #00000F), so the ice read as a black lump.
    /// Our ices, the lump and its inventory picture, take that colour mixed halfway with a pale ice white; the chemicals' own icons are not touched.
    /// GasCore colours the model, then the picture, then the model once more after registering, so the picture step marks the item and both colour steps are covered.
    /// </summary>
    internal static class IceColour
    {
        private const string Factory = "GasCore.Runtime.Gameplay.GameplayGeneratedPrefabFactory";
        private static readonly Color Pale = new Color(0xE8 / 255f, 0xF4 / 255f, 1f, 1f);
        private static readonly Dictionary<string, Color> Ours = new Dictionary<string, Color>();

        // Looked up once. AccessTools.TypeByName searches every class of the game and of every mod, which takes most of a second with a full mod list.
        private static Type _factory;
        private static MethodInfo _applyColor;
        private static Type FactoryType => _factory ?? (_factory = AccessTools.TypeByName(Factory));

        public static MethodBase Method(string name)
        {
            var type = FactoryType;
            var method = type == null ? null : AccessTools.Method(type, name);
            if (method == null) Plugin.Log.LogWarning($"[Regolith] Ice colour: GasCore's {name} was not found; custom ices keep GasCore's own colour.");
            return method;
        }

        private static Color Lighter(Color c)
        {
            var mixed = Color.Lerp(c, Pale, 0.5f);
            mixed.a = c.a;
            return mixed;
        }

        [HarmonyPatch]
        private static class Picture
        {
            private static MethodBase _target;
            private static bool Prepare() => (_target ?? (_target = Method("ApplyThumbnail"))) != null;
            private static MethodBase TargetMethod() => _target;

            private static void Prefix(Thing clone, object entry, ref Color color)
            {
                try
                {
                    if (!(clone is PureIce)) return;
                    var key = Traverse.Create(entry).Property("Definition").Property("Key").GetValue<string>();
                    if (key == null || !key.StartsWith("regolith:", StringComparison.Ordinal)) return;
                    var lighter = Lighter(color);
                    Ours[clone.gameObject.name] = lighter;
                    (_applyColor ?? (_applyColor = AccessTools.Method(FactoryType, "ApplyColor")))?.Invoke(null, new object[] { clone.gameObject, color });   // the prefix below lightens it
                    color = lighter;                                                                                                             // the picture
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Regolith] Ice colour failed: " + e.Message); }
            }
        }

        [HarmonyPatch]
        private static class Model
        {
            private static MethodBase _target;
            private static bool Prepare() => (_target ?? (_target = Method("ApplyColor"))) != null;
            private static MethodBase TargetMethod() => _target;

            private static void Prefix(GameObject gameObject, ref Color color)
            {
                if (gameObject != null && Ours.TryGetValue(gameObject.name, out var lighter)) color = lighter;
            }
        }

        [HarmonyPatch]
        private static class Report
        {
            private static MethodBase _target;
            private static bool Prepare() => (_target ?? (_target = Method("FinalizeRegisteredSolids"))) != null;
            private static MethodBase TargetMethod() => _target;

            private static void Postfix()
            {
                if (Ours.Count > 0) Plugin.Log.LogInfo($"[Regolith] Ice colours lightened: {Ours.Count}.");
                else Plugin.Log.LogWarning("[Regolith] Ice colour: no Regolith ice was found to lighten.");
            }
        }
    }
}
