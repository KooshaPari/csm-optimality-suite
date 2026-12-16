using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Determinism;

namespace Csm.Optimality.Core.Logistics
{
    public enum NaturalResourceType
    {
        FertileSoil = 0,
        TimberForest = 1,
        CoalSeam = 2,
        IronOre = 3,
        CrudeOil = 4,
        StoneAggregate = 5
    }

    public readonly struct ResourceDepositSample
    {
        public int FertileSoilBp { get; }
        public int TimberForestBp { get; }
        public int CoalSeamBp { get; }
        public int IronOreBp { get; }
        public int CrudeOilBp { get; }
        public int StoneAggregateBp { get; }
        public NaturalResourceType DominantResource { get; }
        public int DominantRichnessBp { get; }

        public ResourceDepositSample(
            int fertileSoilBp,
            int timberForestBp,
            int coalSeamBp,
            int ironOreBp,
            int crudeOilBp,
            int stoneAggregateBp)
        {
            FertileSoilBp = Math.Clamp(fertileSoilBp, 0, 10000);
            TimberForestBp = Math.Clamp(timberForestBp, 0, 10000);
            CoalSeamBp = Math.Clamp(coalSeamBp, 0, 10000);
            IronOreBp = Math.Clamp(ironOreBp, 0, 10000);
            CrudeOilBp = Math.Clamp(crudeOilBp, 0, 10000);
            StoneAggregateBp = Math.Clamp(stoneAggregateBp, 0, 10000);

            NaturalResourceType best = NaturalResourceType.FertileSoil;
            int bestVal = FertileSoilBp;
            if (TimberForestBp > bestVal) { best = NaturalResourceType.TimberForest; bestVal = TimberForestBp; }
            if (CoalSeamBp > bestVal) { best = NaturalResourceType.CoalSeam; bestVal = CoalSeamBp; }
            if (IronOreBp > bestVal) { best = NaturalResourceType.IronOre; bestVal = IronOreBp; }
            if (CrudeOilBp > bestVal) { best = NaturalResourceType.CrudeOil; bestVal = CrudeOilBp; }
            if (StoneAggregateBp > bestVal) { best = NaturalResourceType.StoneAggregate; bestVal = StoneAggregateBp; }

            DominantResource = best;
            DominantRichnessBp = bestVal;
        }

        public int Get(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return FertileSoilBp;
                case NaturalResourceType.TimberForest: return TimberForestBp;
                case NaturalResourceType.CoalSeam: return CoalSeamBp;
                case NaturalResourceType.IronOre: return IronOreBp;
                case NaturalResourceType.CrudeOil: return CrudeOilBp;
                case NaturalResourceType.StoneAggregate: return StoneAggregateBp;
                default: throw new ArgumentOutOfRangeException(nameof(resource));
            }
        }
    }

    public readonly struct ResourceDepositHotspot
    {
        public NaturalResourceType Resource { get; }
        public float WorldX { get; }
        public float WorldZ { get; }
        public float RadiusMeters { get; }
        public int PeakRichnessBp { get; }

        public ResourceDepositHotspot(
            NaturalResourceType resource,
            float worldX,
            float worldZ,
            float radiusMeters,
            int peakRichnessBp)
        {
            Resource = resource;
            WorldX = worldX;
            WorldZ = worldZ;
            RadiusMeters = Math.Max(16f, radiusMeters);
            PeakRichnessBp = Math.Clamp(peakRichnessBp, 0, 10000);
        }
    }

    /// <summary>
    /// Deterministic spatial natural resource deposit map over dynamic MapBounds
    /// (supports vanilla 8.192 km through Meridian 27.648 km maps).
    /// Uses SplitMix64 seed-derived veins modulated by optional terrain height &amp; slope callbacks.
    /// Richness is always returned in integer basis points (0..10_000 bp).
    /// </summary>
    public sealed class ResourceDepositGrid
    {
        public const int ResourceCount = 6;
        public const int DefaultGridResolution = 48;
        private const ulong DomainSalt = 0x5245534F55524345UL; // "RESOURCE"

        private readonly int[,] _cells; // [ResourceCount, Resolution * Resolution]
        private readonly List<ResourceDepositHotspot> _hotspots = new List<ResourceDepositHotspot>();

        public ulong WorldSeed { get; }
        public MapBounds Bounds { get; }
        public int GridResolution { get; }
        public float CellWidthMeters { get; }
        public float CellDepthMeters { get; }

        public ResourceDepositGrid(
            ulong worldSeed,
            MapBounds bounds,
            int gridResolution = DefaultGridResolution,
            Func<float, float, float>? terrainHeightMeters = null,
            Func<float, float, float>? terrainSlopeDegrees = null)
        {
            if (bounds.MaxX <= bounds.MinX)
            {
                throw new ArgumentException("MapBounds MaxX must exceed MinX.", nameof(bounds));
            }

            if (bounds.MaxZ <= bounds.MinZ)
            {
                throw new ArgumentException("MapBounds MaxZ must exceed MinZ.", nameof(bounds));
            }

            WorldSeed = worldSeed;
            Bounds = bounds;
            GridResolution = Math.Clamp(gridResolution, 8, 128);
            CellWidthMeters = (bounds.MaxX - bounds.MinX) / GridResolution;
            CellDepthMeters = (bounds.MaxZ - bounds.MinZ) / GridResolution;
            _cells = new int[ResourceCount, GridResolution * GridResolution];

            GenerateDeposits(terrainHeightMeters, terrainSlopeDegrees);
        }

        public int QueryRichnessBp(NaturalResourceType resource, float x, float z)
        {
            int rIdx = (int)resource;
            if (rIdx < 0 || rIdx >= ResourceCount)
            {
                throw new ArgumentOutOfRangeException(nameof(resource));
            }

            float u = (x - Bounds.MinX) / (Bounds.MaxX - Bounds.MinX);
            float v = (z - Bounds.MinZ) / (Bounds.MaxZ - Bounds.MinZ);
            u = Math.Clamp(u, 0f, 1f);
            v = Math.Clamp(v, 0f, 1f);

            float gx = u * (GridResolution - 1);
            float gz = v * (GridResolution - 1);

            int x0 = Math.Clamp((int)Math.Floor(gx), 0, GridResolution - 1);
            int z0 = Math.Clamp((int)Math.Floor(gz), 0, GridResolution - 1);
            int x1 = Math.Min(GridResolution - 1, x0 + 1);
            int z1 = Math.Min(GridResolution - 1, z0 + 1);

            int fxBp = Math.Clamp((int)Math.Round((gx - x0) * 10000f), 0, 10000);
            int fzBp = Math.Clamp((int)Math.Round((gz - z0) * 10000f), 0, 10000);

            int c00 = _cells[rIdx, (z0 * GridResolution) + x0];
            int c10 = _cells[rIdx, (z0 * GridResolution) + x1];
            int c01 = _cells[rIdx, (z1 * GridResolution) + x0];
            int c11 = _cells[rIdx, (z1 * GridResolution) + x1];

            long top = (c00 * (10000L - fxBp) + c10 * (long)fxBp) / 10000L;
            long bottom = (c01 * (10000L - fxBp) + c11 * (long)fxBp) / 10000L;
            long blended = (top * (10000L - fzBp) + bottom * (long)fzBp) / 10000L;

            return Math.Clamp((int)blended, 0, 10000);
        }

        public ResourceDepositSample QueryAll(float x, float z)
        {
            return new ResourceDepositSample(
                QueryRichnessBp(NaturalResourceType.FertileSoil, x, z),
                QueryRichnessBp(NaturalResourceType.TimberForest, x, z),
                QueryRichnessBp(NaturalResourceType.CoalSeam, x, z),
                QueryRichnessBp(NaturalResourceType.IronOre, x, z),
                QueryRichnessBp(NaturalResourceType.CrudeOil, x, z),
                QueryRichnessBp(NaturalResourceType.StoneAggregate, x, z));
        }

        public NaturalResourceType GetDominantResource(float x, float z, out int richnessBp)
        {
            ResourceDepositSample sample = QueryAll(x, z);
            richnessBp = sample.DominantRichnessBp;
            return sample.DominantResource;
        }

        public IReadOnlyList<ResourceDepositHotspot> GetHotspots(
            NaturalResourceType? filter = null,
            int minRichnessBp = 4500)
        {
            int threshold = Math.Clamp(minRichnessBp, 0, 10000);
            var list = new List<ResourceDepositHotspot>();
            for (int i = 0; i < _hotspots.Count; i++)
            {
                ResourceDepositHotspot h = _hotspots[i];
                if (filter.HasValue && h.Resource != filter.Value)
                {
                    continue;
                }

                if (h.PeakRichnessBp >= threshold)
                {
                    list.Add(h);
                }
            }

            return list;
        }

        public int ComputeAverageRichnessBp(NaturalResourceType resource)
        {
            int rIdx = (int)resource;
            int totalCells = GridResolution * GridResolution;
            long sum = 0L;
            for (int i = 0; i < totalCells; i++)
            {
                sum += _cells[rIdx, i];
            }

            return totalCells > 0 ? (int)(sum / totalCells) : 0;
        }

        public static string GetDisplayName(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return "Fertile Soil (Farms/Grain)";
                case NaturalResourceType.TimberForest: return "Timber Forest";
                case NaturalResourceType.CoalSeam: return "Coal Seam";
                case NaturalResourceType.IronOre: return "Iron Ore Vein";
                case NaturalResourceType.CrudeOil: return "Crude Oil Basin";
                case NaturalResourceType.StoneAggregate: return "Stone Quarry Aggregate";
                default: return resource.ToString();
            }
        }

        private void GenerateDeposits(
            Func<float, float, float>? terrainHeightMeters,
            Func<float, float, float>? terrainSlopeDegrees)
        {
            float width = Bounds.MaxX - Bounds.MinX;
            float depth = Bounds.MaxZ - Bounds.MinZ;
            float mapSpan = Math.Max(width, depth);
            // Scale number of veins proportionally on Meridian 27.6 km maps vs vanilla 8.2 km maps.
            int scaleFactor = Math.Clamp((int)Math.Round(mapSpan / 8192f), 1, 4);

            var veinsByResource = new List<ResourceDepositHotspot>[ResourceCount];
            for (int r = 0; r < ResourceCount; r++)
            {
                NaturalResourceType res = (NaturalResourceType)r;
                var veins = new List<ResourceDepositHotspot>();
                veinsByResource[r] = veins;

                SplitMix64 rng = SplitMix64.Create(WorldSeed, DomainSalt, r, scaleFactor);
                int veinCount = GetBaseVeinCount(res) * scaleFactor;
                float minRadius = mapSpan * (res == NaturalResourceType.FertileSoil || res == NaturalResourceType.TimberForest ? 0.085f : 0.055f);
                float maxRadius = mapSpan * (res == NaturalResourceType.FertileSoil || res == NaturalResourceType.TimberForest ? 0.165f : 0.115f);

                for (int v = 0; v < veinCount; v++)
                {
                    int uxBp = rng.NextInt(700, 9301);
                    int uzBp = rng.NextInt(700, 9301);
                    float wx = Bounds.MinX + (width * (uxBp / 10000f));
                    float wz = Bounds.MinZ + (depth * (uzBp / 10000f));

                    int radMixBp = rng.NextBp();
                    float radius = minRadius + ((maxRadius - minRadius) * (radMixBp / 10000f));
                    int peakBp = rng.NextInt(6400, 9851);

                    var spot = new ResourceDepositHotspot(res, wx, wz, radius, peakBp);
                    veins.Add(spot);
                }
            }

            // Evaluate deterministic terrain + multi-vein richness on the grid.
            for (int gz = 0; gz < GridResolution; gz++)
            {
                float wz = Bounds.MinZ + ((gz + 0.5f) * CellDepthMeters);
                for (int gx = 0; gx < GridResolution; gx++)
                {
                    float wx = Bounds.MinX + ((gx + 0.5f) * CellWidthMeters);
                    float heightM = terrainHeightMeters != null ? SafeCall(terrainHeightMeters, wx, wz, 40f) : 40f;
                    float slopeDeg = terrainSlopeDegrees != null
                        ? SafeCall(terrainSlopeDegrees, wx, wz, EstimateSlope(terrainHeightMeters, wx, wz, CellWidthMeters * 0.5f))
                        : EstimateSlope(terrainHeightMeters, wx, wz, CellWidthMeters * 0.5f);

                    int cellIndex = (gz * GridResolution) + gx;
                    for (int r = 0; r < ResourceCount; r++)
                    {
                        NaturalResourceType res = (NaturalResourceType)r;
                        List<ResourceDepositHotspot> veins = veinsByResource[r];

                        int bestVeinBp = 0;
                        int secondaryBoostBp = 0;
                        for (int i = 0; i < veins.Count; i++)
                        {
                            ResourceDepositHotspot v = veins[i];
                            float dx = wx - v.WorldX;
                            float dz = wz - v.WorldZ;
                            float distSq = (dx * dx) + (dz * dz);
                            float rSq = v.RadiusMeters * v.RadiusMeters;
                            if (distSq >= rSq)
                            {
                                continue;
                            }

                            float norm = 1f - (distSq / rSq);
                            // Smooth cubic-like falloff (norm^2) computed deterministically via integer bp.
                            int normBp = Math.Clamp((int)Math.Round(norm * 10000f), 0, 10000);
                            int smoothBp = (int)((normBp * (long)normBp) / 10000L);
                            int contributionBp = (int)((v.PeakRichnessBp * (long)smoothBp) / 10000L);
                            if (contributionBp > bestVeinBp)
                            {
                                secondaryBoostBp += bestVeinBp / 5;
                                bestVeinBp = contributionBp;
                            }
                            else
                            {
                                secondaryBoostBp += contributionBp / 5;
                            }
                        }

                        // Subtle deterministic micro-variation (+/- 400 bp)
                        SplitMix64 cellRng = SplitMix64.Create(WorldSeed, DomainSalt + (ulong)r, gx, gz);
                        int jitterBp = cellRng.NextInt(-350, 351);

                        int terrainFactorBp = ComputeTerrainSuitabilityBp(res, heightM, slopeDeg);
                        long rawBp = bestVeinBp + Math.Min(1200, secondaryBoostBp);
                        long modulatedBp = (rawBp * terrainFactorBp) / 10000L;
                        if (rawBp > 1200)
                        {
                            modulatedBp += jitterBp;
                        }

                        // Subtle ambient background for FertileSoil / TimberForest / StoneAggregate
                        int ambientFloorBp = res == NaturalResourceType.FertileSoil ? 900
                            : res == NaturalResourceType.TimberForest ? 750
                            : res == NaturalResourceType.StoneAggregate ? 600
                            : 0;
                        int floorScaledBp = (int)((ambientFloorBp * (long)terrainFactorBp) / 10000L);
                        int finalBp = Math.Clamp((int)Math.Max(floorScaledBp, modulatedBp), 0, 10000);

                        _cells[r, cellIndex] = finalBp;
                    }
                }
            }

            // Rebuild realized hotspots using post-terrain richness so overlays accurately reflect playable veins.
            _hotspots.Clear();
            for (int r = 0; r < ResourceCount; r++)
            {
                NaturalResourceType res = (NaturalResourceType)r;
                List<ResourceDepositHotspot> veins = veinsByResource[r];
                for (int i = 0; i < veins.Count; i++)
                {
                    ResourceDepositHotspot v = veins[i];
                    int realizedBp = QueryRichnessBp(res, v.WorldX, v.WorldZ);
                    if (realizedBp >= 2500)
                    {
                        _hotspots.Add(new ResourceDepositHotspot(res, v.WorldX, v.WorldZ, v.RadiusMeters, realizedBp));
                    }
                }
            }
        }

        private static int GetBaseVeinCount(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return 6;
                case NaturalResourceType.TimberForest: return 6;
                case NaturalResourceType.CoalSeam: return 4;
                case NaturalResourceType.IronOre: return 4;
                case NaturalResourceType.CrudeOil: return 3;
                case NaturalResourceType.StoneAggregate: return 5;
                default: return 4;
            }
        }

        private static int ComputeTerrainSuitabilityBp(NaturalResourceType resource, float heightMeters, float slopeDegrees)
        {
            float h = float.IsNaN(heightMeters) || float.IsInfinity(heightMeters) ? 40f : heightMeters;
            float s = float.IsNaN(slopeDegrees) || float.IsInfinity(slopeDegrees) ? 3f : Math.Max(0f, slopeDegrees);

            switch (resource)
            {
                case NaturalResourceType.FertileSoil:
                    // Thrives on gentle valleys & low plains; drops on steep mountains.
                    int slopePenalty = (int)Math.Min(5500, s * 260f);
                    int altPenalty = h > 180f ? (int)Math.Min(3500, (h - 180f) * 18f) : 0;
                    return Math.Clamp(11200 - slopePenalty - altPenalty, 2500, 11500);

                case NaturalResourceType.TimberForest:
                    // Thrives on rolling hills and moderate slopes.
                    int hillBonus = (h >= 30f && h <= 260f) ? 1000 : 0;
                    int extremeSlopePen = s > 28f ? (int)Math.Min(4500, (s - 28f) * 200f) : 0;
                    return Math.Clamp(10000 + hillBonus - extremeSlopePen, 3500, 11500);

                case NaturalResourceType.CoalSeam:
                    // Favors uplands and rocky ridges.
                    int coalBonus = h > 55f ? (int)Math.Min(2200, (h - 55f) * 18f) : 0;
                    int coalSlopeBonus = s > 6f ? (int)Math.Min(1200, (s - 6f) * 90f) : 0;
                    return Math.Clamp(9200 + coalBonus + coalSlopeBonus, 6000, 12000);

                case NaturalResourceType.IronOre:
                    // Favors high ridges and steeper geological formations.
                    int ironBonus = h > 65f ? (int)Math.Min(2400, (h - 65f) * 20f) : 0;
                    int ironSlopeBonus = s > 8f ? (int)Math.Min(1400, (s - 8f) * 100f) : 0;
                    return Math.Clamp(9000 + ironBonus + ironSlopeBonus, 6000, 12000);

                case NaturalResourceType.CrudeOil:
                    // Favors low sedimentary basins and flatlands.
                    int basinBonus = h < 90f ? 1200 : 0;
                    int highPenalty = h > 200f ? (int)Math.Min(3500, (h - 200f) * 15f) : 0;
                    return Math.Clamp(9600 + basinBonus - highPenalty, 5000, 11500);

                case NaturalResourceType.StoneAggregate:
                    // Favors hillsides and quarries.
                    int stoneBonus = (int)Math.Min(2500, (s * 140f) + (Math.Max(0f, h - 40f) * 12f));
                    return Math.Clamp(9200 + stoneBonus, 6500, 12000);

                default:
                    return 10000;
            }
        }

        private static float EstimateSlope(Func<float, float, float>? heightFn, float x, float z, float stepMeters)
        {
            if (heightFn == null || stepMeters <= 0.1f)
            {
                return 3f;
            }

            float hL = SafeCall(heightFn, x - stepMeters, z, 0f);
            float hR = SafeCall(heightFn, x + stepMeters, z, 0f);
            float hD = SafeCall(heightFn, x, z - stepMeters, 0f);
            float hU = SafeCall(heightFn, x, z + stepMeters, 0f);
            float dx = (hR - hL) / (2f * stepMeters);
            float dz = (hU - hD) / (2f * stepMeters);
            float grad = (float)Math.Sqrt((dx * dx) + (dz * dz));
            return (float)(Math.Atan(grad) * (180.0 / Math.PI));
        }

        private static float SafeCall(Func<float, float, float> fn, float x, float z, float fallback)
        {
            try
            {
                float v = fn(x, z);
                return float.IsNaN(v) || float.IsInfinity(v) ? fallback : v;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
