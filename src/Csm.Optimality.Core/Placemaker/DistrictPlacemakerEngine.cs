using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Determinism;

namespace Csm.Optimality.Core.Placemaker
{
    /// <summary>
    /// Exact integer-centimeter computational geometry utilities for District Placemaker.
    /// Zero floating-point operations: deterministic bit-for-bit across platforms.
    /// </summary>
    public static class PlacemakerGeometry
    {
        public static long SignedArea2Cm2(IReadOnlyList<IntPoint2> polygon)
        {
            if (polygon == null || polygon.Count < 3)
            {
                return 0L;
            }

            long sum = 0L;
            int n = polygon.Count;
            for (int i = 0; i < n; i++)
            {
                IntPoint2 a = polygon[i];
                IntPoint2 b = polygon[(i + 1) % n];
                sum += (a.XCm * b.ZCm) - (b.XCm * a.ZCm);
            }

            return sum;
        }

        public static long ComputePolygonAreaSqm(IReadOnlyList<IntPoint2> polygon)
        {
            long area2 = SignedArea2Cm2(polygon);
            long abs2 = area2 < 0L ? -area2 : area2;
            return abs2 / 20000L;
        }

        public static IntPoint2[] NormalizePolygonCcw(IReadOnlyList<IntPoint2> polygon)
        {
            if (polygon == null || polygon.Count == 0)
            {
                return Array.Empty<IntPoint2>();
            }

            var cleaned = new List<IntPoint2>(polygon.Count);
            for (int i = 0; i < polygon.Count; i++)
            {
                IntPoint2 p = polygon[i];
                if (cleaned.Count == 0 || cleaned[cleaned.Count - 1] != p)
                {
                    cleaned.Add(p);
                }
            }

            if (cleaned.Count > 1 && cleaned[0] == cleaned[cleaned.Count - 1])
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            if (cleaned.Count >= 3 && SignedArea2Cm2(cleaned) < 0L)
            {
                cleaned.Reverse();
            }

            return cleaned.ToArray();
        }

        public static IntPoint2 ComputeCentroid(IReadOnlyList<IntPoint2> polygon)
        {
            if (polygon == null || polygon.Count == 0)
            {
                return default;
            }

            long sx = 0L;
            long sz = 0L;
            for (int i = 0; i < polygon.Count; i++)
            {
                sx += polygon[i].XCm;
                sz += polygon[i].ZCm;
            }

            return new IntPoint2(sx / polygon.Count, sz / polygon.Count);
        }

        public static void ComputeBounds(
            IReadOnlyList<IntPoint2> polygon,
            out long minXCm,
            out long maxXCm,
            out long minZCm,
            out long maxZCm)
        {
            if (polygon == null || polygon.Count == 0)
            {
                minXCm = maxXCm = minZCm = maxZCm = 0L;
                return;
            }

            minXCm = maxXCm = polygon[0].XCm;
            minZCm = maxZCm = polygon[0].ZCm;
            for (int i = 1; i < polygon.Count; i++)
            {
                IntPoint2 p = polygon[i];
                if (p.XCm < minXCm) minXCm = p.XCm;
                if (p.XCm > maxXCm) maxXCm = p.XCm;
                if (p.ZCm < minZCm) minZCm = p.ZCm;
                if (p.ZCm > maxZCm) maxZCm = p.ZCm;
            }
        }

        public static bool IsPointOnSegment(IntPoint2 p, IntPoint2 a, IntPoint2 b)
        {
            long cross = (b.XCm - a.XCm) * (p.ZCm - a.ZCm) - (b.ZCm - a.ZCm) * (p.XCm - a.XCm);
            if (cross != 0L)
            {
                return false;
            }

            long minX = a.XCm < b.XCm ? a.XCm : b.XCm;
            long maxX = a.XCm > b.XCm ? a.XCm : b.XCm;
            long minZ = a.ZCm < b.ZCm ? a.ZCm : b.ZCm;
            long maxZ = a.ZCm > b.ZCm ? a.ZCm : b.ZCm;
            return p.XCm >= minX && p.XCm <= maxX && p.ZCm >= minZ && p.ZCm <= maxZ;
        }

        /// <summary>
        /// Exact integer ray-casting point-in-polygon check (inclusive of boundary).
        /// </summary>
        public static bool PointInPolygon(IntPoint2 pt, IReadOnlyList<IntPoint2> polygon)
        {
            if (polygon == null || polygon.Count < 3)
            {
                return false;
            }

            bool inside = false;
            int n = polygon.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                IntPoint2 a = polygon[i];
                IntPoint2 b = polygon[j];

                if (IsPointOnSegment(pt, a, b))
                {
                    return true;
                }

                bool aAbove = a.ZCm > pt.ZCm;
                bool bAbove = b.ZCm > pt.ZCm;
                if (aAbove != bAbove)
                {
                    // Exact integer test for pt.X < a.X + (b.X - a.X) * (pt.Z - a.Z) / (b.Z - a.Z)
                    long dz = b.ZCm - a.ZCm;
                    long lhs = (pt.XCm - a.XCm) * dz;
                    long rhs = (b.XCm - a.XCm) * (pt.ZCm - a.ZCm);
                    bool crosses = dz > 0L ? (lhs < rhs) : (lhs > rhs);
                    if (crosses)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        /// <summary>
        /// Returns true if two segments properly cross in their open interiors.
        /// </summary>
        public static bool SegmentsProperlyIntersect(IntPoint2 a1, IntPoint2 a2, IntPoint2 b1, IntPoint2 b2)
        {
            long o1 = Orient2D(a1, a2, b1);
            long o2 = Orient2D(a1, a2, b2);
            long o3 = Orient2D(b1, b2, a1);
            long o4 = Orient2D(b1, b2, a2);

            return ((o1 > 0L && o2 < 0L) || (o1 < 0L && o2 > 0L))
                && ((o3 > 0L && o4 < 0L) || (o3 < 0L && o4 > 0L));
        }

        public static long Orient2D(IntPoint2 a, IntPoint2 b, IntPoint2 c)
        {
            return ((b.XCm - a.XCm) * (c.ZCm - a.ZCm)) - ((b.ZCm - a.ZCm) * (c.XCm - a.XCm));
        }

        /// <summary>
        /// Checks whether a candidate convex parcel lies wholly inside an arbitrary (possibly concave) district polygon.
        /// </summary>
        public static bool IsParcelInsideDistrict(IReadOnlyList<IntPoint2> parcel, IReadOnlyList<IntPoint2> district)
        {
            if (parcel == null || parcel.Count < 3 || district == null || district.Count < 3)
            {
                return false;
            }

            if (!PointInPolygon(ComputeCentroid(parcel), district))
            {
                return false;
            }

            int pn = parcel.Count;
            int dn = district.Count;
            for (int i = 0; i < pn; i++)
            {
                IntPoint2 a = parcel[i];
                IntPoint2 b = parcel[(i + 1) % pn];
                if (!PointInPolygon(a, district))
                {
                    return false;
                }

                IntPoint2 mid = new IntPoint2((a.XCm + b.XCm) / 2L, (a.ZCm + b.ZCm) / 2L);
                if (!PointInPolygon(mid, district))
                {
                    return false;
                }

                for (int j = 0; j < dn; j++)
                {
                    IntPoint2 d1 = district[j];
                    IntPoint2 d2 = district[(j + 1) % dn];
                    if (SegmentsProperlyIntersect(a, b, d1, d2))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Exact integer Separating Axis Theorem (SAT) check for two convex polygons.
        /// Returns true iff their open interiors overlap (touching along a shared edge or vertex returns false).
        /// </summary>
        public static bool ConvexPolygonsOverlapInterior(IReadOnlyList<IntPoint2> a, IReadOnlyList<IntPoint2> b)
        {
            if (a == null || b == null || a.Count < 3 || b.Count < 3)
            {
                return false;
            }

            if (HasSeparatingAxis(a, b)) return false;
            if (HasSeparatingAxis(b, a)) return false;
            return true;
        }

        private static bool HasSeparatingAxis(IReadOnlyList<IntPoint2> edgeSource, IReadOnlyList<IntPoint2> other)
        {
            int n = edgeSource.Count;
            for (int i = 0; i < n; i++)
            {
                IntPoint2 p1 = edgeSource[i];
                IntPoint2 p2 = edgeSource[(i + 1) % n];
                long nx = -(p2.ZCm - p1.ZCm);
                long nz = p2.XCm - p1.XCm;
                if (nx == 0L && nz == 0L)
                {
                    continue;
                }

                ProjectPolygon(edgeSource, nx, nz, out long minA, out long maxA);
                ProjectPolygon(other, nx, nz, out long minB, out long maxB);

                if (maxA <= minB || maxB <= minA)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ProjectPolygon(
            IReadOnlyList<IntPoint2> poly,
            long nx,
            long nz,
            out long minProj,
            out long maxProj)
        {
            long first = (poly[0].XCm * nx) + (poly[0].ZCm * nz);
            minProj = first;
            maxProj = first;
            for (int i = 1; i < poly.Count; i++)
            {
                long proj = (poly[i].XCm * nx) + (poly[i].ZCm * nz);
                if (proj < minProj) minProj = proj;
                if (proj > maxProj) maxProj = proj;
            }
        }

        public static IntPoint2[] BuildRectangleAroundCenter(
            IntPoint2 center,
            int widthM,
            int depthM,
            int rotationDeg)
        {
            long halfW = (Math.Max(4, widthM) * IntPoint2.CmPerMeter) / 2L;
            long halfD = (Math.Max(4, depthM) * IntPoint2.CmPerMeter) / 2L;

            IntPoint2[] local = new IntPoint2[4]
            {
                new IntPoint2(-halfW, -halfD),
                new IntPoint2(halfW, -halfD),
                new IntPoint2(halfW, halfD),
                new IntPoint2(-halfW, halfD)
            };

            var world = new IntPoint2[4];
            for (int i = 0; i < 4; i++)
            {
                world[i] = center.Add(IntMath.RotatePoint(local[i], rotationDeg));
            }

            return NormalizePolygonCcw(world);
        }
    }

    /// <summary>
    /// Deterministic zero-dependency procedural engine for whole-district subdivision,
    /// block platter capture/stamping, and batch neighborhood style assignment.
    /// </summary>
    public sealed class DistrictPlacemakerEngine
    {
        private const int MinViableParcelDepthM = 10;
        private const int MinViableParcelAreaSqm = 80;
        private const long RoadSetbackCm = 100L; // 1.0 m sidewalk/curb offset from road edge
        private const long ParcelGapCm = 20L;    // 0.2 m clean parcel separation margin

        public DistrictSubdivisionResult SubdivideDistrict(
            IReadOnlyList<IntPoint2> districtPolygon,
            IReadOnlyList<IntSegment2> roadSegments,
            PlatterPreset preset,
            ulong seed,
            SiteSuitabilityCheck? suitabilityCheck = null)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));

            IntPoint2[] district = PlacemakerGeometry.NormalizePolygonCcw(districtPolygon);
            if (district.Length < 3 || PlacemakerGeometry.ComputePolygonAreaSqm(district) < MinViableParcelAreaSqm)
            {
                return EmptyResult(preset.Kind, district);
            }

            var rng = new SplitMix64(seed == 0UL ? 0x504C4143454D4B52UL : seed);
            var parcels = new List<GeneratedParcel>();
            var openSpaces = new List<GeneratedParcel>();
            var occupiedPolygons = new List<IReadOnlyList<IntPoint2>>();

            int rejectedTerrain = 0;
            int rejectedOverlap = 0;
            int nextParcelId = 0;

            long districtAreaSqm = PlacemakerGeometry.ComputePolygonAreaSqm(district);
            PlacemakerGeometry.ComputeBounds(district, out long minX, out long maxX, out long minZ, out long maxZ);
            IntPoint2 districtCentroid = PlacemakerGeometry.ComputeCentroid(district);

            // Step 1: Reserve central courtyard / civic plaza if requested by preset.
            if (preset.CourtyardRatioBp > 0)
            {
                TryCarveCentralCourtyard(
                    district,
                    districtCentroid,
                    districtAreaSqm,
                    maxX - minX,
                    maxZ - minZ,
                    preset,
                    suitabilityCheck,
                    openSpaces,
                    occupiedPolygons,
                    ref nextParcelId);
            }

            // Step 2: Gather frontage segments (real CSM road splines inside/near district, or synthetic perimeter edges).
            List<FrontageWalkEdge> walkEdges = BuildFrontageWalkEdges(district, roadSegments, minX, maxX, minZ, maxZ);

            // Step 3: Walk each street frontage and slice continuous non-overlapping polygonal parcels + alleys.
            int alleyInterval = preset.AlleyWidthM > 0 ? 4 : 0;
            for (int e = 0; e < walkEdges.Count; e++)
            {
                FrontageWalkEdge edge = walkEdges[e];
                SliceFrontageEdge(
                    edge,
                    district,
                    preset,
                    alleyInterval,
                    suitabilityCheck,
                    ref rng,
                    parcels,
                    openSpaces,
                    occupiedPolygons,
                    ref nextParcelId,
                    ref rejectedTerrain,
                    ref rejectedOverlap);
            }

            // Step 4: Interior infill grid pass for large/deep districts where interior space remains beyond perimeter frontages.
            long spanXM = (maxX - minX) / IntPoint2.CmPerMeter;
            long spanZM = (maxZ - minZ) / IntPoint2.CmPerMeter;
            if (spanXM > (preset.PlotDepthM * 2L) + preset.MinFrontageM && spanZM > (preset.PlotDepthM * 2L) + preset.MinFrontageM)
            {
                FillInteriorBlocks(
                    district,
                    minX,
                    maxX,
                    minZ,
                    maxZ,
                    preset,
                    suitabilityCheck,
                    ref rng,
                    parcels,
                    openSpaces,
                    occupiedPolygons,
                    ref nextParcelId,
                    ref rejectedTerrain,
                    ref rejectedOverlap);
            }

            return BuildResult(
                preset.Kind,
                district,
                parcels,
                openSpaces,
                rejectedTerrain,
                rejectedOverlap);
        }

        public PlatterTemplate CapturePlatterTemplate(
            string id,
            string name,
            IReadOnlyList<IntPoint2> regionPolygon,
            IReadOnlyList<LiveLotRecord> existingLots)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Template ID required.", nameof(id));
            if (existingLots == null) throw new ArgumentNullException(nameof(existingLots));

            IntPoint2[] region = PlacemakerGeometry.NormalizePolygonCcw(regionPolygon);
            var matched = new List<LiveLotRecord>();

            for (int i = 0; i < existingLots.Count; i++)
            {
                LiveLotRecord lot = existingLots[i];
                if (region.Length < 3 || PlacemakerGeometry.PointInPolygon(lot.Center, region))
                {
                    matched.Add(lot);
                }
            }

            if (matched.Count == 0)
            {
                return new PlatterTemplate(id, name, 1, 1, Array.Empty<CapturedLotBlueprint>());
            }

            long sumX = 0L;
            long sumZ = 0L;
            long minX = long.MaxValue;
            long maxX = long.MinValue;
            long minZ = long.MaxValue;
            long maxZ = long.MinValue;

            for (int i = 0; i < matched.Count; i++)
            {
                LiveLotRecord lot = matched[i];
                sumX += lot.Center.XCm;
                sumZ += lot.Center.ZCm;

                long halfW = (lot.WidthM * IntPoint2.CmPerMeter) / 2L;
                long halfD = (lot.DepthM * IntPoint2.CmPerMeter) / 2L;
                if (lot.Center.XCm - halfW < minX) minX = lot.Center.XCm - halfW;
                if (lot.Center.XCm + halfW > maxX) maxX = lot.Center.XCm + halfW;
                if (lot.Center.ZCm - halfD < minZ) minZ = lot.Center.ZCm - halfD;
                if (lot.Center.ZCm + halfD > maxZ) maxZ = lot.Center.ZCm + halfD;
            }

            long originX = sumX / matched.Count;
            long originZ = sumZ / matched.Count;

            // Deterministic ordering by lot ID for canonical template capture.
            matched.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            var blueprints = new List<CapturedLotBlueprint>(matched.Count);
            for (int i = 0; i < matched.Count; i++)
            {
                LiveLotRecord lot = matched[i];
                blueprints.Add(new CapturedLotBlueprint(
                    relCenterXCm: lot.Center.XCm - originX,
                    relCenterZCm: lot.Center.ZCm - originZ,
                    widthM: lot.WidthM,
                    depthM: lot.DepthM,
                    rotationDeg: lot.RotationDeg,
                    estateCode: lot.EstateCode,
                    minFloors: lot.MinFloors,
                    maxFloors: lot.MaxFloors,
                    buildingStyleId: lot.BuildingStyleId,
                    colorPaletteIndex: lot.ColorPaletteIndex,
                    colorSwatchIndex: lot.ColorSwatchIndex));
            }

            int boundW = Math.Max(8, (int)((maxX - minX) / IntPoint2.CmPerMeter));
            int boundD = Math.Max(8, (int)((maxZ - minZ) / IntPoint2.CmPerMeter));
            return new PlatterTemplate(id, name, boundW, boundD, blueprints);
        }

        public DistrictSubdivisionResult StampPlatterTemplate(
            PlatterTemplate template,
            IntPoint2 targetOrigin,
            int rotationDeg,
            SiteSuitabilityCheck? suitabilityCheck = null)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));

            int rot = IntMath.NormalizeDegrees(rotationDeg);
            var parcels = new List<GeneratedParcel>();
            var openSpaces = new List<GeneratedParcel>();
            var occupied = new List<IReadOnlyList<IntPoint2>>();
            int rejectedTerrain = 0;
            int rejectedOverlap = 0;

            IntPoint2[] boundary = PlacemakerGeometry.BuildRectangleAroundCenter(
                targetOrigin,
                template.BoundingWidthM,
                template.BoundingDepthM,
                rot);

            for (int i = 0; i < template.Lots.Count; i++)
            {
                CapturedLotBlueprint bp = template.Lots[i];
                IntPoint2 relRotated = IntMath.RotatePoint(new IntPoint2(bp.RelCenterXCm, bp.RelCenterZCm), rot);
                IntPoint2 worldCenter = targetOrigin.Add(relRotated);
                int lotRot = IntMath.NormalizeDegrees(bp.RotationDeg + rot);

                int radiusM = Math.Max(4, Math.Max(bp.WidthM, bp.DepthM) / 2);
                if (suitabilityCheck != null && !suitabilityCheck(worldCenter, radiusM, out _))
                {
                    rejectedTerrain++;
                    continue;
                }

                IntPoint2[] verts = PlacemakerGeometry.BuildRectangleAroundCenter(worldCenter, bp.WidthM, bp.DepthM, lotRot);
                if (OverlapsAny(verts, occupied))
                {
                    rejectedOverlap++;
                    continue;
                }

                occupied.Add(verts);
                int areaSqm = (int)Math.Max(1L, PlacemakerGeometry.ComputePolygonAreaSqm(verts));
                byte minF = bp.MinFloors > 0 ? bp.MinFloors : (byte)1;
                byte maxF = bp.MaxFloors >= minF ? bp.MaxFloors : minF;
                EstimateOccupancy(bp.EstateCode, areaSqm, minF, maxF, out int residents, out int jobs);

                parcels.Add(new GeneratedParcel(
                    parcelIndex: parcels.Count,
                    kind: ParcelKind.BuildableLot,
                    vertices: verts,
                    frontageStart: verts[0],
                    frontageEnd: verts[1],
                    centroid: worldCenter,
                    frontageM: bp.WidthM,
                    depthM: bp.DepthM,
                    areaSqm: areaSqm,
                    estateCode: bp.EstateCode,
                    minFloors: minF,
                    maxFloors: maxF,
                    buildingStyleId: bp.BuildingStyleId,
                    colorPaletteIndex: bp.ColorPaletteIndex,
                    sourceRoadIndex: -1,
                    estimatedResidents: residents,
                    estimatedJobs: jobs));
            }

            return BuildResult(
                PlatterPresetKind.CustomPlatter,
                boundary,
                parcels,
                openSpaces,
                rejectedTerrain,
                rejectedOverlap);
        }

        public IReadOnlyList<LotStyleAssignment> EvaluateBatchStyleRule(
            NeighborhoodStyleRule rule,
            IReadOnlyList<LiveLotRecord> existingLots)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (existingLots == null) throw new ArgumentNullException(nameof(existingLots));

            IntPoint2[] district = PlacemakerGeometry.NormalizePolygonCcw(rule.DistrictPolygon);
            var assignments = new List<LotStyleAssignment>();

            for (int i = 0; i < existingLots.Count; i++)
            {
                LiveLotRecord lot = existingLots[i];
                if (!rule.MatchesEstate(lot.EstateCode))
                {
                    continue;
                }

                if (district.Length >= 3 && !PlacemakerGeometry.PointInPolygon(lot.Center, district))
                {
                    continue;
                }

                int swatch = rule.ColorSwatchIndex >= 0
                    ? rule.ColorSwatchIndex
                    : (int)(SplitMix64.Create(0x9E3779B97F4A7C15UL, 0x504C4143454D4B52UL, 0L, lot.LotId).NextUInt64() % 8UL);

                byte minF = rule.MinFloors > 0 ? rule.MinFloors : lot.MinFloors;
                byte maxF = rule.MaxFloors > 0 ? Math.Max(minF, rule.MaxFloors) : Math.Max(minF, lot.MaxFloors);

                assignments.Add(new LotStyleAssignment(
                    lotId: lot.LotId,
                    buildingStyleId: rule.BuildingStyleId,
                    colorPaletteIndex: rule.ColorPaletteIndex,
                    colorSwatchIndex: swatch,
                    minFloors: minF,
                    maxFloors: maxF));
            }

            return assignments;
        }

        private readonly struct FrontageWalkEdge
        {
            public IntPoint2 Start { get; }
            public IntPoint2 End { get; }
            public int RoadIndex { get; }
            public long CurbOffsetCm { get; }
            public bool WalkBothSides { get; }

            public FrontageWalkEdge(IntPoint2 start, IntPoint2 end, int roadIndex, long curbOffsetCm, bool walkBothSides)
            {
                Start = start;
                End = end;
                RoadIndex = roadIndex;
                CurbOffsetCm = curbOffsetCm;
                WalkBothSides = walkBothSides;
            }
        }

        private static List<FrontageWalkEdge> BuildFrontageWalkEdges(
            IntPoint2[] district,
            IReadOnlyList<IntSegment2> roadSegments,
            long minX,
            long maxX,
            long minZ,
            long maxZ)
        {
            var edges = new List<FrontageWalkEdge>();
            const long padCm = 2000L; // 20m search pad around district AABB

            if (roadSegments != null && roadSegments.Count > 0)
            {
                for (int i = 0; i < roadSegments.Count; i++)
                {
                    IntSegment2 seg = roadSegments[i];
                    if (seg.LengthCm < 800L)
                    {
                        continue;
                    }

                    long segMinX = Math.Min(seg.Start.XCm, seg.End.XCm);
                    long segMaxX = Math.Max(seg.Start.XCm, seg.End.XCm);
                    long segMinZ = Math.Min(seg.Start.ZCm, seg.End.ZCm);
                    long segMaxZ = Math.Max(seg.Start.ZCm, seg.End.ZCm);

                    if (segMaxX < minX - padCm || segMinX > maxX + padCm || segMaxZ < minZ - padCm || segMinZ > maxZ + padCm)
                    {
                        continue;
                    }

                    long curbOffset = ((seg.RoadWidthM * IntPoint2.CmPerMeter) / 2L) + RoadSetbackCm;
                    edges.Add(new FrontageWalkEdge(seg.Start, seg.End, seg.RoadIndex, curbOffset, walkBothSides: true));
                }
            }

            if (edges.Count == 0)
            {
                // Greenfield fallback: walk CCW district perimeter edges facing inward.
                for (int i = 0; i < district.Length; i++)
                {
                    IntPoint2 a = district[i];
                    IntPoint2 b = district[(i + 1) % district.Length];
                    if (b.Sub(a).LengthCm() >= 800L)
                    {
                        edges.Add(new FrontageWalkEdge(a, b, roadIndex: -1, curbOffsetCm: RoadSetbackCm, walkBothSides: false));
                    }
                }
            }

            return edges;
        }

        private static void TryCarveCentralCourtyard(
            IntPoint2[] district,
            IntPoint2 centroid,
            long districtAreaSqm,
            long spanXCm,
            long spanZCm,
            PlatterPreset preset,
            SiteSuitabilityCheck? suitabilityCheck,
            List<GeneratedParcel> openSpaces,
            List<IReadOnlyList<IntPoint2>> occupied,
            ref int nextParcelId)
        {
            long targetAreaSqm = (districtAreaSqm * preset.CourtyardRatioBp) / 10000L;
            if (targetAreaSqm < 64L)
            {
                return;
            }

            long aspectScaled = spanZCm > 0L ? IntMath.Clamp((spanXCm * 100L) / spanZCm, 50L, 200L) : 100L;
            long targetWidthM = IntMath.ISqrt((targetAreaSqm * aspectScaled) / 100L);
            long targetDepthM = targetWidthM > 0L ? (targetAreaSqm / targetWidthM) : targetWidthM;

            // Leave perimeter margin so road-facing parcels can wrap around the courtyard.
            long maxAllowedW = Math.Max(8L, (spanXCm / IntPoint2.CmPerMeter) - (preset.PlotDepthM * 2L) - 4L);
            long maxAllowedD = Math.Max(8L, (spanZCm / IntPoint2.CmPerMeter) - (preset.PlotDepthM * 2L) - 4L);

            long wM = Math.Min(targetWidthM, maxAllowedW);
            long dM = Math.Min(targetDepthM, maxAllowedD);
            if (wM < 8L || dM < 8L)
            {
                return;
            }

            // Try shrinking slightly if the district is non-convex around the centroid.
            int[] scalesPct = { 100, 80, 60 };
            for (int s = 0; s < scalesPct.Length; s++)
            {
                int cw = Math.Max(8, (int)((wM * scalesPct[s]) / 100L));
                int cd = Math.Max(8, (int)((dM * scalesPct[s]) / 100L));
                IntPoint2[] courtPoly = PlacemakerGeometry.BuildRectangleAroundCenter(centroid, cw, cd, 0);

                if (!PlacemakerGeometry.IsParcelInsideDistrict(courtPoly, district))
                {
                    continue;
                }

                if (suitabilityCheck != null && !suitabilityCheck(centroid, Math.Max(cw, cd) / 2, out _))
                {
                    continue;
                }

                occupied.Add(courtPoly);
                int area = (int)Math.Max(1L, PlacemakerGeometry.ComputePolygonAreaSqm(courtPoly));
                openSpaces.Add(new GeneratedParcel(
                    parcelIndex: nextParcelId++,
                    kind: ParcelKind.CourtyardPlaza,
                    vertices: courtPoly,
                    frontageStart: courtPoly[0],
                    frontageEnd: courtPoly[1],
                    centroid: centroid,
                    frontageM: cw,
                    depthM: cd,
                    areaSqm: area,
                    estateCode: ParcelEstateCode.CivicLeisure,
                    minFloors: 0,
                    maxFloors: 0,
                    buildingStyleId: string.Empty,
                    colorPaletteIndex: -1,
                    sourceRoadIndex: -1,
                    estimatedResidents: 0,
                    estimatedJobs: 0));
                return;
            }
        }

        private static void SliceFrontageEdge(
            FrontageWalkEdge edge,
            IntPoint2[] district,
            PlatterPreset preset,
            int alleyInterval,
            SiteSuitabilityCheck? suitabilityCheck,
            ref SplitMix64 rng,
            List<GeneratedParcel> parcels,
            List<GeneratedParcel> openSpaces,
            List<IReadOnlyList<IntPoint2>> occupied,
            ref int nextParcelId,
            ref int rejectedTerrain,
            ref int rejectedOverlap)
        {
            IntPoint2 delta = edge.End.Sub(edge.Start);
            long lenCm = delta.LengthCm();
            if (lenCm < preset.MinFrontageM * IntPoint2.CmPerMeter)
            {
                return;
            }

            // Unit tangent & inward normal scaled by 10,000 (basis points) for overflow-safe integer math.
            long txBp = (delta.XCm * IntMath.TrigScale) / lenCm;
            long tzBp = (delta.ZCm * IntMath.TrigScale) / lenCm;

            int sideCount = edge.WalkBothSides ? 2 : 1;
            for (int sideIdx = 0; sideIdx < sideCount; sideIdx++)
            {
                long sideSign = sideIdx == 0 ? 1L : -1L;
                // Left normal of CCW edge points inward: (-tz, tx)
                long nxBp = -tzBp * sideSign;
                long nzBp = txBp * sideSign;

                long cursorCm = RoadSetbackCm;
                int parcelsOnEdge = 0;
                long minFrontageCm = preset.MinFrontageM * IntPoint2.CmPerMeter;
                long maxFrontageCm = preset.MaxFrontageM * IntPoint2.CmPerMeter;

                while (cursorCm + minFrontageCm <= lenCm - RoadSetbackCm)
                {
                    // Periodic alley carve-out between parcel clusters
                    if (alleyInterval > 0 && parcelsOnEdge > 0 && (parcelsOnEdge % alleyInterval) == 0)
                    {
                        long alleyWidthCm = preset.AlleyWidthM * IntPoint2.CmPerMeter;
                        if (cursorCm + alleyWidthCm + minFrontageCm <= lenCm - RoadSetbackCm)
                        {
                            TryAddAlleyStrip(
                                edge,
                                cursorCm,
                                alleyWidthCm,
                                preset.PlotDepthM * IntPoint2.CmPerMeter,
                                txBp,
                                tzBp,
                                nxBp,
                                nzBp,
                                district,
                                openSpaces,
                                occupied,
                                ref nextParcelId);
                            cursorCm += alleyWidthCm + ParcelGapCm;
                        }
                    }

                    long remainingCm = (lenCm - RoadSetbackCm) - cursorCm;
                    if (remainingCm < minFrontageCm)
                    {
                        break;
                    }

                    long spanRangeM = Math.Max(0L, (maxFrontageCm - minFrontageCm) / IntPoint2.CmPerMeter);
                    long chosenWidthM = preset.MinFrontageM + (spanRangeM > 0L ? (long)rng.NextInt(0, (int)spanRangeM + 1) : 0L);
                    long widthCm = chosenWidthM * IntPoint2.CmPerMeter;

                    if (widthCm > remainingCm)
                    {
                        widthCm = remainingCm;
                    }
                    else if (remainingCm - widthCm < minFrontageCm && remainingCm <= maxFrontageCm + (minFrontageCm / 2L))
                    {
                        // Absorb narrow leftover sliver cleanly into final parcel.
                        widthCm = remainingCm;
                    }

                    bool isCorner = parcelsOnEdge == 0 || (cursorCm + widthCm + minFrontageCm > lenCm - RoadSetbackCm);

                    bool placed = TryPlaceFrontageParcel(
                        edge,
                        cursorCm,
                        widthCm,
                        txBp,
                        tzBp,
                        nxBp,
                        nzBp,
                        isCorner,
                        district,
                        preset,
                        suitabilityCheck,
                        ref rng,
                        parcels,
                        occupied,
                        ref nextParcelId,
                        ref rejectedTerrain,
                        ref rejectedOverlap);

                    if (placed)
                    {
                        parcelsOnEdge++;
                        cursorCm += widthCm + ParcelGapCm;
                    }
                    else
                    {
                        // Advance smoothly past obstacle / courtyard / road junction
                        cursorCm += Math.Max(400L, minFrontageCm / 2L);
                    }
                }
            }
        }

        private static void TryAddAlleyStrip(
            FrontageWalkEdge edge,
            long cursorCm,
            long alleyWidthCm,
            long depthCm,
            long txBp,
            long tzBp,
            long nxBp,
            long nzBp,
            IntPoint2[] district,
            List<GeneratedParcel> openSpaces,
            List<IReadOnlyList<IntPoint2>> occupied,
            ref int nextParcelId)
        {
            IntPoint2[] alleyPoly = BuildOrientedQuad(
                edge.Start,
                cursorCm,
                alleyWidthCm,
                edge.CurbOffsetCm,
                depthCm,
                txBp,
                tzBp,
                nxBp,
                nzBp,
                chamferBp: 0);

            if (!PlacemakerGeometry.IsParcelInsideDistrict(alleyPoly, district))
            {
                return;
            }

            if (OverlapsAny(alleyPoly, occupied))
            {
                return;
            }

            occupied.Add(alleyPoly);
            int areaSqm = (int)Math.Max(1L, PlacemakerGeometry.ComputePolygonAreaSqm(alleyPoly));
            openSpaces.Add(new GeneratedParcel(
                parcelIndex: nextParcelId++,
                kind: ParcelKind.AlleyCorridor,
                vertices: alleyPoly,
                frontageStart: alleyPoly[0],
                frontageEnd: alleyPoly[1],
                centroid: PlacemakerGeometry.ComputeCentroid(alleyPoly),
                frontageM: (int)Math.Max(1L, alleyWidthCm / IntPoint2.CmPerMeter),
                depthM: (int)Math.Max(1L, depthCm / IntPoint2.CmPerMeter),
                areaSqm: areaSqm,
                estateCode: ParcelEstateCode.CivicLeisure,
                minFloors: 0,
                maxFloors: 0,
                buildingStyleId: string.Empty,
                colorPaletteIndex: -1,
                sourceRoadIndex: edge.RoadIndex,
                estimatedResidents: 0,
                estimatedJobs: 0));
        }

        private static bool TryPlaceFrontageParcel(
            FrontageWalkEdge edge,
            long cursorCm,
            long widthCm,
            long txBp,
            long tzBp,
            long nxBp,
            long nzBp,
            bool isCorner,
            IntPoint2[] district,
            PlatterPreset preset,
            SiteSuitabilityCheck? suitabilityCheck,
            ref SplitMix64 rng,
            List<GeneratedParcel> parcels,
            List<IReadOnlyList<IntPoint2>> occupied,
            ref int nextParcelId,
            ref int rejectedTerrain,
            ref int rejectedOverlap)
        {
            int[] depthScalesPct = { 100, 82, 65, 50 };
            bool sawOverlap = false;
            bool sawTerrain = false;

            for (int d = 0; d < depthScalesPct.Length; d++)
            {
                int depthM = (preset.PlotDepthM * depthScalesPct[d]) / 100;
                if (depthM < MinViableParcelDepthM)
                {
                    continue;
                }

                long depthCm = depthM * IntPoint2.CmPerMeter;
                int chamfer = isCorner ? preset.CornerChamferBp : 0;

                IntPoint2[] candidate = BuildOrientedQuad(
                    edge.Start,
                    cursorCm,
                    widthCm,
                    edge.CurbOffsetCm,
                    depthCm,
                    txBp,
                    tzBp,
                    nxBp,
                    nzBp,
                    chamfer);

                if (!PlacemakerGeometry.IsParcelInsideDistrict(candidate, district))
                {
                    continue;
                }

                int areaSqm = (int)PlacemakerGeometry.ComputePolygonAreaSqm(candidate);
                if (areaSqm < MinViableParcelAreaSqm)
                {
                    continue;
                }

                if (OverlapsAny(candidate, occupied))
                {
                    sawOverlap = true;
                    continue;
                }

                IntPoint2 centroid = PlacemakerGeometry.ComputeCentroid(candidate);
                int widthM = (int)Math.Max(1L, widthCm / IntPoint2.CmPerMeter);
                int radiusM = Math.Max(4, Math.Max(widthM, depthM) / 2);

                if (suitabilityCheck != null && !suitabilityCheck(centroid, radiusM, out _))
                {
                    sawTerrain = true;
                    break;
                }

                occupied.Add(candidate);
                int roll = rng.NextInt(0, 10000);
                ParcelEstateCode estate = preset.EstateMix.PickEstate(roll, isCorner);
                EstimateOccupancy(estate, areaSqm, preset.MinFloors, preset.MaxFloors, out int residents, out int jobs);

                parcels.Add(new GeneratedParcel(
                    parcelIndex: nextParcelId++,
                    kind: ParcelKind.BuildableLot,
                    vertices: candidate,
                    frontageStart: candidate[0],
                    frontageEnd: candidate[1],
                    centroid: centroid,
                    frontageM: widthM,
                    depthM: depthM,
                    areaSqm: areaSqm,
                    estateCode: estate,
                    minFloors: preset.MinFloors,
                    maxFloors: preset.MaxFloors,
                    buildingStyleId: preset.BuildingStyleTag,
                    colorPaletteIndex: preset.ColorPaletteIndex,
                    sourceRoadIndex: edge.RoadIndex,
                    estimatedResidents: residents,
                    estimatedJobs: jobs));
                return true;
            }

            if (sawTerrain) rejectedTerrain++;
            else if (sawOverlap) rejectedOverlap++;
            return false;
        }

        private static void FillInteriorBlocks(
            IntPoint2[] district,
            long minX,
            long maxX,
            long minZ,
            long maxZ,
            PlatterPreset preset,
            SiteSuitabilityCheck? suitabilityCheck,
            ref SplitMix64 rng,
            List<GeneratedParcel> parcels,
            List<GeneratedParcel> openSpaces,
            List<IReadOnlyList<IntPoint2>> occupied,
            ref int nextParcelId,
            ref int rejectedTerrain,
            ref int rejectedOverlap)
        {
            long stepXCm = ((preset.MinFrontageM + preset.MaxFrontageM) / 2L) * IntPoint2.CmPerMeter + ParcelGapCm;
            long alleyCm = Math.Max(600L, preset.AlleyWidthM * IntPoint2.CmPerMeter);
            long depthCm = preset.PlotDepthM * IntPoint2.CmPerMeter;
            long rowStepCm = depthCm + alleyCm + ParcelGapCm;

            if (stepXCm < 800L || rowStepCm < 1200L)
            {
                return;
            }

            long startZ = minZ + depthCm + alleyCm;
            long endZ = maxZ - depthCm;
            long startX = minX + depthCm;
            long endX = maxX - depthCm;

            for (long z = startZ; z + depthCm <= endZ; z += rowStepCm)
            {
                for (long x = startX; x + stepXCm <= endX; x += stepXCm)
                {
                    long wCm = stepXCm - ParcelGapCm;
                    var rect = new IntPoint2[4]
                    {
                        new IntPoint2(x, z),
                        new IntPoint2(x + wCm, z),
                        new IntPoint2(x + wCm, z + depthCm),
                        new IntPoint2(x, z + depthCm)
                    };

                    if (!PlacemakerGeometry.IsParcelInsideDistrict(rect, district))
                    {
                        continue;
                    }

                    if (OverlapsAny(rect, occupied))
                    {
                        continue;
                    }

                    IntPoint2 centroid = PlacemakerGeometry.ComputeCentroid(rect);
                    int widthM = (int)(wCm / IntPoint2.CmPerMeter);
                    int radiusM = Math.Max(4, Math.Max(widthM, preset.PlotDepthM) / 2);

                    if (suitabilityCheck != null && !suitabilityCheck(centroid, radiusM, out _))
                    {
                        rejectedTerrain++;
                        continue;
                    }

                    // Occasionally carve a pocket courtyard if courtyard ratio is high and no central court was placed.
                    int areaSqm = (int)Math.Max(1L, PlacemakerGeometry.ComputePolygonAreaSqm(rect));
                    if (openSpaces.Count == 0 && preset.CourtyardRatioBp >= 1000 && rng.NextInt(0, 10000) < preset.CourtyardRatioBp)
                    {
                        occupied.Add(rect);
                        openSpaces.Add(new GeneratedParcel(
                            parcelIndex: nextParcelId++,
                            kind: ParcelKind.CourtyardPlaza,
                            vertices: rect,
                            frontageStart: rect[0],
                            frontageEnd: rect[1],
                            centroid: centroid,
                            frontageM: widthM,
                            depthM: preset.PlotDepthM,
                            areaSqm: areaSqm,
                            estateCode: ParcelEstateCode.CivicLeisure,
                            minFloors: 0,
                            maxFloors: 0,
                            buildingStyleId: string.Empty,
                            colorPaletteIndex: -1,
                            sourceRoadIndex: -1,
                            estimatedResidents: 0,
                            estimatedJobs: 0));
                        continue;
                    }

                    occupied.Add(rect);
                    ParcelEstateCode estate = preset.EstateMix.PickEstate(rng.NextInt(0, 10000), isCornerOrPrimaryFrontage: false);
                    EstimateOccupancy(estate, areaSqm, preset.MinFloors, preset.MaxFloors, out int residents, out int jobs);

                    parcels.Add(new GeneratedParcel(
                        parcelIndex: nextParcelId++,
                        kind: ParcelKind.BuildableLot,
                        vertices: rect,
                        frontageStart: rect[0],
                        frontageEnd: rect[1],
                        centroid: centroid,
                        frontageM: widthM,
                        depthM: preset.PlotDepthM,
                        areaSqm: areaSqm,
                        estateCode: estate,
                        minFloors: preset.MinFloors,
                        maxFloors: preset.MaxFloors,
                        buildingStyleId: preset.BuildingStyleTag,
                        colorPaletteIndex: preset.ColorPaletteIndex,
                        sourceRoadIndex: -1,
                        estimatedResidents: residents,
                        estimatedJobs: jobs));
                }
            }

            // Suppress unused ref warning when interior pass skips overlaps cleanly.
            if (rejectedOverlap < 0)
            {
                rejectedOverlap = 0;
            }
        }

        private static IntPoint2[] BuildOrientedQuad(
            IntPoint2 edgeStart,
            long alongStartCm,
            long widthCm,
            long offsetCm,
            long depthCm,
            long txBp,
            long tzBp,
            long nxBp,
            long nzBp,
            int chamferBp)
        {
            IntPoint2 OffsetPoint(long alongCm, long inwardCm)
            {
                long x = edgeStart.XCm
                    + ((alongCm * txBp) / IntMath.TrigScale)
                    + ((inwardCm * nxBp) / IntMath.TrigScale);
                long z = edgeStart.ZCm
                    + ((alongCm * tzBp) / IntMath.TrigScale)
                    + ((inwardCm * nzBp) / IntMath.TrigScale);
                return new IntPoint2(x, z);
            }

            IntPoint2 p0 = OffsetPoint(alongStartCm, offsetCm);
            IntPoint2 p1 = OffsetPoint(alongStartCm + widthCm, offsetCm);
            IntPoint2 p2 = OffsetPoint(alongStartCm + widthCm, offsetCm + depthCm);
            IntPoint2 p3 = OffsetPoint(alongStartCm, offsetCm + depthCm);

            if (chamferBp > 0)
            {
                long cutW = (widthCm * chamferBp) / 10000L;
                long cutD = (depthCm * chamferBp) / 10000L;
                long cut = Math.Min(cutW, cutD);
                if (cut >= 100L && cut < widthCm / 2L && cut < depthCm / 2L)
                {
                    // Chamfer front-left corner into a convex 5-gon (classic Haussmann/Barcelona bevel).
                    IntPoint2 c0 = OffsetPoint(alongStartCm + cut, offsetCm);
                    IntPoint2 c4 = OffsetPoint(alongStartCm, offsetCm + cut);
                    return PlacemakerGeometry.NormalizePolygonCcw(new IntPoint2[5] { c0, p1, p2, p3, c4 });
                }
            }

            return PlacemakerGeometry.NormalizePolygonCcw(new IntPoint2[4] { p0, p1, p2, p3 });
        }

        private static bool OverlapsAny(IReadOnlyList<IntPoint2> candidate, List<IReadOnlyList<IntPoint2>> occupied)
        {
            for (int i = 0; i < occupied.Count; i++)
            {
                if (PlacemakerGeometry.ConvexPolygonsOverlapInterior(candidate, occupied[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EstimateOccupancy(
            ParcelEstateCode estate,
            int areaSqm,
            byte minFloors,
            byte maxFloors,
            out int residents,
            out int jobs)
        {
            int avgFloors = Math.Max(1, (minFloors + maxFloors) / 2);
            long floorAreaSqm = (long)areaSqm * avgFloors;

            // Integer-only urbanism occupancy estimates (60% net floor-area utilization).
            long netFloorSqm = (floorAreaSqm * 60L) / 100L;
            residents = 0;
            jobs = 0;

            switch (estate)
            {
                case ParcelEstateCode.LowClassResidential:
                    residents = (int)Math.Max(2L, netFloorSqm / 30L);
                    break;
                case ParcelEstateCode.MidClassResidential:
                    residents = (int)Math.Max(2L, netFloorSqm / 42L);
                    break;
                case ParcelEstateCode.UpperClassResidential:
                    residents = (int)Math.Max(1L, netFloorSqm / 65L);
                    break;
                case ParcelEstateCode.BasicRetail:
                    jobs = (int)Math.Max(2L, netFloorSqm / 40L);
                    break;
                case ParcelEstateCode.AdvancedRetail:
                    jobs = (int)Math.Max(3L, netFloorSqm / 32L);
                    break;
                case ParcelEstateCode.BasicOffice:
                    jobs = (int)Math.Max(4L, netFloorSqm / 26L);
                    break;
                case ParcelEstateCode.AdvancedOffice:
                    jobs = (int)Math.Max(6L, netFloorSqm / 20L);
                    break;
                case ParcelEstateCode.BasicIndustrial:
                    jobs = (int)Math.Max(4L, netFloorSqm / 75L);
                    break;
                case ParcelEstateCode.AdvancedIndustrial:
                    jobs = (int)Math.Max(6L, netFloorSqm / 55L);
                    break;
                default:
                    break;
            }
        }

        private static DistrictSubdivisionResult EmptyResult(PlatterPresetKind kind, IntPoint2[] district)
        {
            return new DistrictSubdivisionResult(
                kind,
                district,
                Array.Empty<GeneratedParcel>(),
                Array.Empty<GeneratedParcel>(),
                new DistrictSubdivisionSummary(0, 0, 0, 0, 0, 0L, 0L, 0, 0, 0));
        }

        private static DistrictSubdivisionResult BuildResult(
            PlatterPresetKind kind,
            IntPoint2[] district,
            List<GeneratedParcel> parcels,
            List<GeneratedParcel> openSpaces,
            int rejectedTerrain,
            int rejectedOverlap)
        {
            long buildableArea = 0L;
            long openArea = 0L;
            int courtyards = 0;
            int alleys = 0;
            int totalRes = 0;
            int totalJobs = 0;

            for (int i = 0; i < parcels.Count; i++)
            {
                buildableArea += parcels[i].AreaSqm;
                totalRes += parcels[i].EstimatedResidents;
                totalJobs += parcels[i].EstimatedJobs;
            }

            for (int i = 0; i < openSpaces.Count; i++)
            {
                openArea += openSpaces[i].AreaSqm;
                if (openSpaces[i].Kind == ParcelKind.CourtyardPlaza) courtyards++;
                else if (openSpaces[i].Kind == ParcelKind.AlleyCorridor) alleys++;
            }

            long totalUsed = buildableArea + openArea;
            int greenBp = totalUsed > 0L
                ? IntMath.Clamp((int)((openArea * 10000L) / totalUsed), 0, 10000)
                : 0;

            var summary = new DistrictSubdivisionSummary(
                totalParcels: parcels.Count,
                courtyardCount: courtyards,
                alleyCount: alleys,
                rejectedByTerrainCount: rejectedTerrain,
                rejectedByOverlapCount: rejectedOverlap,
                totalBuildableAreaSqm: buildableArea,
                totalOpenSpaceAreaSqm: openArea,
                greenSpaceRatioBp: greenBp,
                estimatedResidents: totalRes,
                estimatedJobs: totalJobs);

            return new DistrictSubdivisionResult(kind, district, parcels, openSpaces, summary);
        }
    }
}
