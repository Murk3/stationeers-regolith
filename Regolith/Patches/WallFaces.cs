using Assets.Scripts.Objects;
using Murk.Regolith.Content;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// The 2 m faces a wall covers: one for a 1x1, four for a 2x2, which grows from its first face to the right and upward. Anything that asks
    /// where a wall is (leaks, heat, cladding) asks here, or it sees only the first quarter of a 2x2.
    /// </summary>
    internal static class WallFaces
    {
        private static readonly Vector3[] One = { Vector3.zero };
        public static readonly Vector3[] Four = { new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, 2f, 0f), new Vector3(2f, 2f, 0f) };

        public static bool IsLarge(Structure wall) => wall != null && MetalWalls.LargeHashes.Contains(wall.PrefabHash);

        /// <summary>The world position of each face, as a 1x1 wall standing there would have it.</summary>
        public static Vector3[] Spots(Structure wall)
        {
            var offsets = IsLarge(wall) ? Four : One;
            var spots = new Vector3[offsets.Length];
            var origin = wall.ThingTransformPosition;
            var turn = wall.ThingTransform.rotation;
            for (int i = 0; i < offsets.Length; i++) spots[i] = origin + turn * offsets[i];
            return spots;
        }
    }
}
