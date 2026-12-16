using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using Murk.Regolith.Profiles;
using TerrainSystem;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Mining charges remove voxels by setting density directly (Explosion.Explode with mineTerrain), so they never reach
    /// Tool.OnMinedVoxel and the rock simply vanished. This measures the density a blast removed from non-heap voxels and
    /// drops loose Stone at the blast, at the same rate a tool gets (deepStoneFraction below the surface, the
    /// StoneInSurfaceSoil setting in the surface layer). Soil and heap voxels give nothing.
    /// </summary>
    [HarmonyPatch(typeof(Explosion), nameof(Explosion.Explode))]
    internal static class ExplosionStonePatch
    {
        private static float _carry;

        private static void Prefix(Vector3 pos, float radius, bool mineTerrain, out Dictionary<Vector3Int, float> __state)
        {
            __state = null;
            if (!mineTerrain || !Settings.StoneFromMining.Value || !GameManager.RunSimulation) return;
            try
            {
                var centre = Vector3Int.FloorToInt(pos);
                int n = Mathf.Max(1, (int)radius);
                __state = new Dictionary<Vector3Int, float>();
                for (int x = -n; x <= n; x++)
                for (int y = -n; y <= n; y++)
                for (int z = -n; z <= n; z++)
                {
                    if (new Vector3Int(x, y, z).magnitude > n) continue;
                    var v = new Vector3Int(centre.x + x, centre.y + y, centre.z + z);
                    __state[v] = VoxelTerrain.GetDensityWorldSpace(v);
                }
            }
            catch (System.Exception e) { Plugin.Debug("Explosion stone (before) failed: " + e.Message); __state = null; }
        }

        private static void Postfix(Vector3 pos, Dictionary<Vector3Int, float> __state)
        {
            if (__state == null) return;
            try
            {
                float stone = 0f;
                foreach (var kv in __state)
                {
                    float removed = kv.Value - VoxelTerrain.GetDensityWorldSpace(kv.Key);
                    if (removed <= 0f) continue;
                    var p = new Vector3(kv.Key.x, kv.Key.y, kv.Key.z);
                    if (Spoil.TryGet(p, out _)) continue;
                    stone += removed * (Drops.IsSurface(p, out _) ? Settings.SurfaceStonePercent.Value / 100f : Yields.DeepStoneFraction);
                }
                _carry += stone;
                int whole = Mathf.FloorToInt(_carry);
                _carry -= whole;
                Plugin.Debug($"Blast at {pos}: {stone:0.##} stone, {whole} dropped");
                if (whole < 1 || ContentRegistry.StoneHash == 0) return;

                ContentRegistry.ApplyWorldColour();
                var tag = ProfileStore.TagAt(pos);
                int guard = 0;
                while (whole > 0 && guard++ < 200)
                {
                    var at = pos + Random.insideUnitSphere * 0.3f;
                    var ore = Thing.Create<Ore>(ContentRegistry.StoneHash, at, Random.rotation, 0L);
                    if (ore == null) return;
                    int q = Mathf.Clamp(whole, 1, ore.MaxQuantity);
                    ore.SetQuantity(q);
                    StackRegions.Set(ore, tag);
                    whole -= q;
                }
            }
            catch (System.Exception e) { Plugin.Debug("Explosion stone failed: " + e.Message); }
        }
    }
}
