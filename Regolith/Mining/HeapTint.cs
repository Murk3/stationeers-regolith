using System.Collections.Concurrent;
using System.Collections.Generic;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace Murk.Regolith.Mining
{
    /// <summary>
    /// Per-voxel terrain tint, using the mechanism ore veins use: every terrain vertex has a second colour value (hue, strength)
    /// that a Vein fills from its ore's TerrainColor and the terrain shader applies. This table writes the same two numbers
    /// for vertices on its voxels, so heaps can show a chosen hue without a Vein object.
    /// </summary>
    internal static class HeapTint
    {
        private static readonly ConcurrentDictionary<Vector3Int, Vector2> Tints = new ConcurrentDictionary<Vector3Int, Vector2>();

        // World-space bounds of everything tinted, for a cheap reject of chunks far away.
        private static volatile int _minX = int.MaxValue, _minY = int.MaxValue, _minZ = int.MaxValue;
        private static volatile int _maxX = int.MinValue, _maxY = int.MinValue, _maxZ = int.MinValue;

        public static int Count => Tints.Count;

        public static void Set(Vector3Int voxel, float hue, float strength)
        {
            Tints[voxel] = new Vector2(hue, strength);
            _minX = Mathf.Min(_minX, voxel.x); _minY = Mathf.Min(_minY, voxel.y); _minZ = Mathf.Min(_minZ, voxel.z);
            _maxX = Mathf.Max(_maxX, voxel.x); _maxY = Mathf.Max(_maxY, voxel.y); _maxZ = Mathf.Max(_maxZ, voxel.z);
        }

        public static void Remove(Vector3Int voxel) => Tints.TryRemove(voxel, out _);

        public static bool TryGet(Vector3Int voxel, out Vector2 tint) => Tints.TryGetValue(voxel, out tint);

        public static bool MayTouch(Vector3 worldMin, Vector3 worldMax) =>
            Tints.Count > 0 && worldMax.x >= _minX - 2 && worldMin.x <= _maxX + 2 && worldMax.y >= _minY - 2 && worldMin.y <= _maxY + 2 &&
            worldMax.z >= _minZ - 2 && worldMin.z <= _maxZ + 2;
    }

    /// <summary>After a chunk mesh is generated at full detail, overwrite the vein colour of vertices that sit on tinted voxels.</summary>
    [HarmonyPatch(typeof(MarchingCubes), nameof(MarchingCubes.Generate))]
    internal static class HeapTintMeshPatch
    {
        private static int _chunks;

        private static void Postfix(List<Vector3> verts, List<Vector3> normals, List<Vector2> minableColor,
            int offsetX, int offsetY, int offsetZ, int chunkSize, sbyte desiredDepth)
        {
            if (HeapTint.Count == 0 || desiredDepth != VoxelTerrain.MaxDepth || verts.Count == 0 || minableColor.Count != verts.Count) return;
            if (System.Threading.Interlocked.Increment(ref _chunks) % 100 == 0) Breadcrumb.Mark($"HeapTint mesh patch has run on {_chunks} chunks");
            try
            {
                var chunk = new Vector3(offsetX * chunkSize, offsetY * chunkSize, offsetZ * chunkSize);
                var a = VoxelTerrain.OctreeToWorldSpace(chunk);
                var b = VoxelTerrain.OctreeToWorldSpace(chunk + new Vector3(chunkSize, chunkSize, chunkSize));
                var min = Vector3.Min(a, b);
                var max = Vector3.Max(a, b);
                if (!HeapTint.MayTouch(min, max)) return;

                for (int i = 0; i < verts.Count; i++)
                {
                    // The voxel just under the surface at this vertex, found the way the game samples node types: step back along the normal.
                    var world = VoxelTerrain.OctreeToWorldSpace(chunk + verts[i]) - normals[i] * 0.6f;
                    var voxel = new Vector3Int(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.y), Mathf.RoundToInt(world.z));
                    if (HeapTint.TryGet(voxel, out var tint)) minableColor[i] = tint;
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("[Regolith] Heap tint skipped a chunk: " + e.Message);
            }
        }
    }
}
