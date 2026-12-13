using System;
using Csm.Optimality.Core.CivicPulse;
using UnityEngine;

namespace Csm.Optimality.Shared
{
    public readonly struct LiveMapInfo
    {
        public MapBounds Bounds { get; }
        public float WidthMeters { get; }
        public float DepthMeters { get; }
        public float MaxHeightMeters { get; }
        public int TileCount { get; }
        public int TerrainsPerRow { get; }
        public float TileSizeMeters { get; }
        public bool IsMeridianScale { get; }

        public LiveMapInfo(
            MapBounds bounds,
            float widthMeters,
            float depthMeters,
            float maxHeightMeters,
            int tileCount,
            int terrainsPerRow,
            float tileSizeMeters)
        {
            Bounds = bounds;
            WidthMeters = widthMeters;
            DepthMeters = depthMeters;
            MaxHeightMeters = maxHeightMeters;
            TileCount = tileCount;
            TerrainsPerRow = terrainsPerRow;
            TileSizeMeters = tileSizeMeters;
            IsMeridianScale = widthMeters > 8200f || depthMeters > 8200f || terrainsPerRow > 16;
        }

        public static LiveMapInfo DefaultVanilla => new LiveMapInfo(
            new MapBounds(-4096f, 4096f, -4096f, 4096f),
            8192f,
            8192f,
            1500f,
            256,
            16,
            512f);
    }

    /// <summary>
    /// Discovers live map bounds dynamically from TerrainManager._.terrainArray (with SG.WORLD_SIZE/HALFWORLD fallback).
    /// Safe for both vanilla 8.192 km (16x16) and Meridian 27.648 km (54x54) maps.
    /// Call from OnCityReady (never OnLoad, where SG.WORLD_SIZE is still 0).
    /// </summary>
    public static class MapBoundsResolver
    {
        public static LiveMapInfo ReadLive()
        {
            try
            {
                TerrainManager? tm = TerrainManager._;
                if (tm != null && tm.terrainArray != null && tm.terrainArray.Length > 0)
                {
                    float minX = float.PositiveInfinity;
                    float maxX = float.NegativeInfinity;
                    float minZ = float.PositiveInfinity;
                    float maxZ = float.NegativeInfinity;
                    float maxY = 0f;
                    float tileSize = SG.TERRAIN_SIZE > 0 ? SG.TERRAIN_SIZE : 512f;
                    int count = 0;

                    for (int i = 0; i < tm.terrainArray.Length; i++)
                    {
                        Terrain? terrain = tm.terrainArray[i];
                        if (terrain == null || terrain.terrainData == null)
                        {
                            continue;
                        }

                        Vector3 pos = terrain.transform.position;
                        Vector3 size = terrain.terrainData.size;
                        if (pos.x < minX) minX = pos.x;
                        if (pos.z < minZ) minZ = pos.z;
                        if (pos.x + size.x > maxX) maxX = pos.x + size.x;
                        if (pos.z + size.z > maxZ) maxZ = pos.z + size.z;
                        if (size.y > maxY) maxY = size.y;
                        if (size.x > 0f) tileSize = size.x;
                        count++;
                    }

                    if (count > 0 && maxX > minX && maxZ > minZ)
                    {
                        int perRow = tm.terrainsPerRow > 0
                            ? tm.terrainsPerRow
                            : Math.Max(1, Mathf.RoundToInt(Mathf.Sqrt(count)));
                        float height = maxY > 0f ? maxY : (SG.HEIGHTMAP_Y_SCALE > 0 ? SG.HEIGHTMAP_Y_SCALE : 1500f);
                        return new LiveMapInfo(
                            new MapBounds(minX, maxX, minZ, maxZ),
                            maxX - minX,
                            maxZ - minZ,
                            height,
                            count,
                            perRow,
                            tileSize);
                    }
                }

                int fallbackPerRow = tm != null && tm.terrainsPerRow > 0 ? tm.terrainsPerRow : 16;
                float fallbackTile = SG.TERRAIN_SIZE > 0 ? SG.TERRAIN_SIZE : 512f;
                float worldSize = SG.WORLD_SIZE > 0 ? SG.WORLD_SIZE : fallbackPerRow * fallbackTile;
                float half = SG.HALFWORLD > 0 ? SG.HALFWORLD : worldSize * 0.5f;
                float maxHeight = SG.HEIGHTMAP_Y_SCALE > 0 ? SG.HEIGHTMAP_Y_SCALE : 1500f;

                return new LiveMapInfo(
                    new MapBounds(-half, half, -half, half),
                    worldSize,
                    worldSize,
                    maxHeight,
                    fallbackPerRow * fallbackPerRow,
                    fallbackPerRow,
                    fallbackTile);
            }
            catch
            {
                return LiveMapInfo.DefaultVanilla;
            }
        }
    }
}
