using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Placemaker
{
    /// <summary>
    /// Deterministic 2D world point stored in integer centimeters (1 m = 100 cm).
    /// Supports full Meridian 27.6 km maps (+/- 14,000 m = +/- 1,400,000 cm) with zero floating-point drift
    /// and overflow-safe 64-bit cross/dot/area operations.
    /// </summary>
    public readonly struct IntPoint2 : IEquatable<IntPoint2>
    {
        public const long CmPerMeter = 100L;

        public long XCm { get; }
        public long ZCm { get; }

        public IntPoint2(long xCm, long zCm)
        {
            XCm = xCm;
            ZCm = zCm;
        }

        public static IntPoint2 FromMeters(int xMeters, int zMeters)
            => new IntPoint2(xMeters * CmPerMeter, zMeters * CmPerMeter);

        public static IntPoint2 FromMeters(long xMeters, long zMeters)
            => new IntPoint2(xMeters * CmPerMeter, zMeters * CmPerMeter);

        public IntPoint2 Add(IntPoint2 other) => new IntPoint2(XCm + other.XCm, ZCm + other.ZCm);
        public IntPoint2 Sub(IntPoint2 other) => new IntPoint2(XCm - other.XCm, ZCm - other.ZCm);

        public long Cross(IntPoint2 other) => (XCm * other.ZCm) - (ZCm * other.XCm);
        public long Dot(IntPoint2 other) => (XCm * other.XCm) + (ZCm * other.ZCm);

        public long LengthSqCm() => (XCm * XCm) + (ZCm * ZCm);

        public long LengthCm() => IntMath.ISqrt(LengthSqCm());

        public bool Equals(IntPoint2 other) => XCm == other.XCm && ZCm == other.ZCm;
        public override bool Equals(object? obj) => obj is IntPoint2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(XCm, ZCm);
        public static bool operator ==(IntPoint2 left, IntPoint2 right) => left.Equals(right);
        public static bool operator !=(IntPoint2 left, IntPoint2 right) => !left.Equals(right);

        public override string ToString() => $"({XCm / 100L}m, {ZCm / 100L}m)";
    }

    /// <summary>
    /// Integer-only math and fixed-point trig helpers (scale = 10,000 basis points).
    /// Zero floats or doubles used anywhere in Placemaker core geometry or economic ratios.
    /// </summary>
    public static class IntMath
    {
        public const int TrigScale = 10000;

        // Exact rounded sin(deg) * 10000 for 0..90 degrees.
        private static readonly int[] SinTable0To90 = new int[91]
        {
            0, 175, 349, 523, 698, 872, 1045, 1219, 1392, 1564,
            1736, 1908, 2079, 2250, 2419, 2588, 2756, 2924, 3090, 3256,
            3420, 3584, 3746, 3907, 4067, 4226, 4384, 4540, 4695, 4848,
            5000, 5150, 5299, 5446, 5592, 5736, 5878, 6018, 6157, 6293,
            6428, 6561, 6691, 6820, 6947, 7071, 7193, 7314, 7431, 7547,
            7660, 7771, 7880, 7986, 8090, 8192, 8290, 8387, 8480, 8572,
            8660, 8746, 8829, 8910, 8988, 9063, 9135, 9205, 9272, 9336,
            9397, 9455, 9511, 9563, 9613, 9659, 9703, 9744, 9781, 9816,
            9848, 9877, 9903, 9925, 9945, 9962, 9976, 9986, 9994, 9998,
            10000
        };

        public static long ISqrt(long value)
        {
            if (value <= 0L)
            {
                return 0L;
            }

            ulong n = (ulong)value;
            ulong x = n;
            ulong y = (x + 1UL) >> 1;
            while (y < x)
            {
                x = y;
                y = (x + (n / x)) >> 1;
            }

            return (long)x;
        }

        public static int NormalizeDegrees(int degrees)
        {
            int mod = degrees % 360;
            return mod < 0 ? mod + 360 : mod;
        }

        public static int SinBp(int degrees)
        {
            int d = NormalizeDegrees(degrees);
            if (d <= 90) return SinTable0To90[d];
            if (d <= 180) return SinTable0To90[180 - d];
            if (d <= 270) return -SinTable0To90[d - 180];
            return -SinTable0To90[360 - d];
        }

        public static int CosBp(int degrees)
        {
            return SinBp(degrees + 90);
        }

        public static IntPoint2 RotatePoint(IntPoint2 point, int degrees)
        {
            int d = NormalizeDegrees(degrees);
            if (d == 0) return point;
            if (d == 90) return new IntPoint2(-point.ZCm, point.XCm);
            if (d == 180) return new IntPoint2(-point.XCm, -point.ZCm);
            if (d == 270) return new IntPoint2(point.ZCm, -point.XCm);

            long cos = CosBp(d);
            long sin = SinBp(d);
            long rx = ((point.XCm * cos) - (point.ZCm * sin)) / TrigScale;
            long rz = ((point.XCm * sin) + (point.ZCm * cos)) / TrigScale;
            return new IntPoint2(rx, rz);
        }

        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static long Clamp(long value, long min, long max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    /// <summary>
    /// A sampled road frontage segment (straight piece of a real CSM road spline or synthetic block edge).
    /// </summary>
    public readonly struct IntSegment2
    {
        public IntPoint2 Start { get; }
        public IntPoint2 End { get; }
        public int RoadIndex { get; }
        public int RoadWidthM { get; }

        public IntSegment2(IntPoint2 start, IntPoint2 end, int roadIndex = -1, int roadWidthM = 12)
        {
            Start = start;
            End = end;
            RoadIndex = roadIndex;
            RoadWidthM = roadWidthM > 0 ? roadWidthM : 12;
        }

        public long LengthCm => End.Sub(Start).LengthCm();
    }

    public enum PlatterPresetKind
    {
        EuropeanPerimeterBlock = 0,
        AmericanSuburbanGrid = 1,
        EastAsianHighDensity = 2,
        MixedUseAvenue = 3,
        CivicPlazaCore = 4,
        IndustrialPark = 5,
        CustomPlatter = 6
    }

    /// <summary>
    /// Mirrors CSM EA v1.2 EstateType numeric codes without depending on Assembly-CSharp.
    /// </summary>
    public enum ParcelEstateCode : byte
    {
        LowClassResidential = 0,   // EstateType.LC
        MidClassResidential = 1,   // EstateType.MC
        UpperClassResidential = 2, // EstateType.UC
        BasicOffice = 3,           // EstateType.BO
        AdvancedOffice = 4,        // EstateType.AO
        BasicRetail = 5,           // EstateType.BR
        AdvancedRetail = 6,        // EstateType.AR
        BasicIndustrial = 7,       // EstateType.BI
        AdvancedIndustrial = 8,    // EstateType.AI
        CivicLeisure = 17          // EstateType.LEI
    }

    public enum ParcelKind
    {
        BuildableLot = 0,
        CourtyardPlaza = 1,
        AlleyCorridor = 2
    }

    /// <summary>
    /// Basis-point land-use mix weights (total 10,000 bp = 100%).
    /// </summary>
    public readonly struct EstateMixRule
    {
        public int LowResBp { get; }
        public int MidResBp { get; }
        public int HighResBp { get; }
        public int RetailBp { get; }
        public int OfficeBp { get; }
        public int IndustrialBp { get; }

        public EstateMixRule(
            int lowResBp,
            int midResBp,
            int highResBp,
            int retailBp,
            int officeBp,
            int industrialBp)
        {
            LowResBp = Math.Max(0, lowResBp);
            MidResBp = Math.Max(0, midResBp);
            HighResBp = Math.Max(0, highResBp);
            RetailBp = Math.Max(0, retailBp);
            OfficeBp = Math.Max(0, officeBp);
            IndustrialBp = Math.Max(0, industrialBp);
        }

        public int TotalBp => LowResBp + MidResBp + HighResBp + RetailBp + OfficeBp + IndustrialBp;

        public ParcelEstateCode PickEstate(int roll0To9999, bool isCornerOrPrimaryFrontage)
        {
            int total = TotalBp;
            if (total <= 0)
            {
                return ParcelEstateCode.MidClassResidential;
            }

            if (isCornerOrPrimaryFrontage && RetailBp >= 1500 && (roll0To9999 % 100) < 60)
            {
                return HighResBp >= LowResBp ? ParcelEstateCode.AdvancedRetail : ParcelEstateCode.BasicRetail;
            }

            int scaled = (int)(((long)IntMath.Clamp(roll0To9999, 0, 9999) * total) / 10000L);
            int acc = LowResBp;
            if (scaled < acc) return ParcelEstateCode.LowClassResidential;
            acc += MidResBp;
            if (scaled < acc) return ParcelEstateCode.MidClassResidential;
            acc += HighResBp;
            if (scaled < acc) return ParcelEstateCode.UpperClassResidential;
            acc += RetailBp;
            if (scaled < acc) return HighResBp >= LowResBp ? ParcelEstateCode.AdvancedRetail : ParcelEstateCode.BasicRetail;
            acc += OfficeBp;
            if (scaled < acc) return HighResBp >= LowResBp ? ParcelEstateCode.AdvancedOffice : ParcelEstateCode.BasicOffice;
            return IndustrialBp > 0
                ? (OfficeBp >= 1000 ? ParcelEstateCode.AdvancedIndustrial : ParcelEstateCode.BasicIndustrial)
                : ParcelEstateCode.MidClassResidential;
        }
    }

    public sealed class PlatterPreset
    {
        public PlatterPresetKind Kind { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int MinFrontageM { get; set; }
        public int MaxFrontageM { get; set; }
        public int PlotDepthM { get; set; }
        public int AlleyWidthM { get; set; }
        public int CourtyardRatioBp { get; set; }
        public int CornerChamferBp { get; set; }
        public byte MinFloors { get; set; }
        public byte MaxFloors { get; set; }
        public EstateMixRule EstateMix { get; set; }
        public string BuildingStyleTag { get; set; }
        public int ColorPaletteIndex { get; set; }

        public PlatterPreset(
            PlatterPresetKind kind,
            string name,
            string description,
            int minFrontageM,
            int maxFrontageM,
            int plotDepthM,
            int alleyWidthM,
            int courtyardRatioBp,
            int cornerChamferBp,
            byte minFloors,
            byte maxFloors,
            EstateMixRule estateMix,
            string buildingStyleTag,
            int colorPaletteIndex)
        {
            Kind = kind;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Description = description ?? string.Empty;
            MinFrontageM = IntMath.Clamp(minFrontageM, 8, 120);
            MaxFrontageM = IntMath.Clamp(Math.Max(MinFrontageM, maxFrontageM), MinFrontageM, 160);
            PlotDepthM = IntMath.Clamp(plotDepthM, 10, 140);
            AlleyWidthM = IntMath.Clamp(alleyWidthM, 0, 24);
            CourtyardRatioBp = IntMath.Clamp(courtyardRatioBp, 0, 5000);
            CornerChamferBp = IntMath.Clamp(cornerChamferBp, 0, 3000);
            MinFloors = (byte)IntMath.Clamp(minFloors, 1, 60);
            MaxFloors = (byte)IntMath.Clamp(Math.Max(MinFloors, maxFloors), MinFloors, 60);
            EstateMix = estateMix;
            BuildingStyleTag = buildingStyleTag ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
        }

        public PlatterPreset Clone()
        {
            return new PlatterPreset(
                Kind,
                Name,
                Description,
                MinFrontageM,
                MaxFrontageM,
                PlotDepthM,
                AlleyWidthM,
                CourtyardRatioBp,
                CornerChamferBp,
                MinFloors,
                MaxFloors,
                EstateMix,
                BuildingStyleTag,
                ColorPaletteIndex);
        }
    }

    public static class PlatterPresetCatalog
    {
        private static readonly PlatterPreset[] Presets = new PlatterPreset[]
        {
            new PlatterPreset(
                PlatterPresetKind.EuropeanPerimeterBlock,
                "European Perimeter Block",
                "Haussmann & courtyard perimeter urbanism with chamfered corners, mid-rise street walls, and shared green inner courts.",
                minFrontageM: 16,
                maxFrontageM: 24,
                plotDepthM: 22,
                alleyWidthM: 4,
                courtyardRatioBp: 2400,
                cornerChamferBp: 1800,
                minFloors: 4,
                maxFloors: 7,
                estateMix: new EstateMixRule(lowResBp: 0, midResBp: 3500, highResBp: 4000, retailBp: 1800, officeBp: 700, industrialBp: 0),
                buildingStyleTag: "European_Haussmann_Perimeter",
                colorPaletteIndex: 1),
            new PlatterPreset(
                PlatterPresetKind.AmericanSuburbanGrid,
                "American Suburban & 5-over-1",
                "North American streetcar suburb and 5-over-1 brick townhome grid with generous rear yards and mid-block service alleys.",
                minFrontageM: 18,
                maxFrontageM: 28,
                plotDepthM: 28,
                alleyWidthM: 6,
                courtyardRatioBp: 1200,
                cornerChamferBp: 500,
                minFloors: 1,
                maxFloors: 5,
                estateMix: new EstateMixRule(lowResBp: 2000, midResBp: 5500, highResBp: 1000, retailBp: 1500, officeBp: 0, industrialBp: 0),
                buildingStyleTag: "American_5over1_Brick",
                colorPaletteIndex: 0),
            new PlatterPreset(
                PlatterPresetKind.EastAsianHighDensity,
                "East Asian High-Density",
                "Compact transit-oriented towers and mixed-use podium parcels with narrow pedestrian alleys and pocket gardens.",
                minFrontageM: 20,
                maxFrontageM: 32,
                plotDepthM: 26,
                alleyWidthM: 6,
                courtyardRatioBp: 1600,
                cornerChamferBp: 1000,
                minFloors: 8,
                maxFloors: 24,
                estateMix: new EstateMixRule(lowResBp: 500, midResBp: 4500, highResBp: 1500, retailBp: 2000, officeBp: 1500, industrialBp: 0),
                buildingStyleTag: "EastAsian_HighDensity_MixedUse",
                colorPaletteIndex: 2),
            new PlatterPreset(
                PlatterPresetKind.MixedUseAvenue,
                "Mixed-Use Avenue",
                "Walkable main-street corridor pairing corner retail and mid-rise apartments with active pedestrian pass-throughs.",
                minFrontageM: 14,
                maxFrontageM: 22,
                plotDepthM: 24,
                alleyWidthM: 5,
                courtyardRatioBp: 1400,
                cornerChamferBp: 1200,
                minFloors: 3,
                maxFloors: 8,
                estateMix: new EstateMixRule(lowResBp: 1000, midResBp: 3500, highResBp: 1000, retailBp: 3000, officeBp: 1500, industrialBp: 0),
                buildingStyleTag: "American_5over1_Brick",
                colorPaletteIndex: 3),
            new PlatterPreset(
                PlatterPresetKind.CivicPlazaCore,
                "Civic Plaza Core",
                "Monumental central square reserving 35% civic open space framed by upper-class residences, offices, and flagship retail.",
                minFrontageM: 22,
                maxFrontageM: 34,
                plotDepthM: 26,
                alleyWidthM: 6,
                courtyardRatioBp: 3500,
                cornerChamferBp: 2000,
                minFloors: 5,
                maxFloors: 12,
                estateMix: new EstateMixRule(lowResBp: 0, midResBp: 1500, highResBp: 3500, retailBp: 2500, officeBp: 2500, industrialBp: 0),
                buildingStyleTag: "European_Haussmann_Perimeter",
                colorPaletteIndex: 4),
            new PlatterPreset(
                PlatterPresetKind.IndustrialPark,
                "Industrial & Logistics Park",
                "Deep wide-frontage freight parcels separated by truck-grade service alleys for manufacturing and distribution.",
                minFrontageM: 32,
                maxFrontageM: 52,
                plotDepthM: 44,
                alleyWidthM: 10,
                courtyardRatioBp: 800,
                cornerChamferBp: 0,
                minFloors: 1,
                maxFloors: 3,
                estateMix: new EstateMixRule(lowResBp: 0, midResBp: 0, highResBp: 0, retailBp: 500, officeBp: 1500, industrialBp: 8000),
                buildingStyleTag: string.Empty,
                colorPaletteIndex: 5),
            new PlatterPreset(
                PlatterPresetKind.CustomPlatter,
                "Custom Platter",
                "Fully customizable district subdivider with manual frontage, depth, alley, courtyard, height, and style settings.",
                minFrontageM: 18,
                maxFrontageM: 26,
                plotDepthM: 24,
                alleyWidthM: 4,
                courtyardRatioBp: 1500,
                cornerChamferBp: 800,
                minFloors: 2,
                maxFloors: 8,
                estateMix: new EstateMixRule(lowResBp: 1500, midResBp: 4000, highResBp: 1500, retailBp: 2000, officeBp: 1000, industrialBp: 0),
                buildingStyleTag: string.Empty,
                colorPaletteIndex: -1)
        };

        public static IReadOnlyList<PlatterPreset> All => Presets;

        public static PlatterPreset GetDefault(PlatterPresetKind kind)
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                if (Presets[i].Kind == kind)
                {
                    return Presets[i].Clone();
                }
            }

            return Presets[0].Clone();
        }
    }

    public sealed class GeneratedParcel
    {
        public int ParcelIndex { get; }
        public ParcelKind Kind { get; }
        public IReadOnlyList<IntPoint2> Vertices { get; }
        public IntPoint2 FrontageStart { get; }
        public IntPoint2 FrontageEnd { get; }
        public IntPoint2 Centroid { get; }
        public int FrontageM { get; }
        public int DepthM { get; }
        public int AreaSqm { get; }
        public ParcelEstateCode EstateCode { get; }
        public byte MinFloors { get; }
        public byte MaxFloors { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int SourceRoadIndex { get; }
        public int EstimatedResidents { get; }
        public int EstimatedJobs { get; }

        public GeneratedParcel(
            int parcelIndex,
            ParcelKind kind,
            IReadOnlyList<IntPoint2> vertices,
            IntPoint2 frontageStart,
            IntPoint2 frontageEnd,
            IntPoint2 centroid,
            int frontageM,
            int depthM,
            int areaSqm,
            ParcelEstateCode estateCode,
            byte minFloors,
            byte maxFloors,
            string buildingStyleId,
            int colorPaletteIndex,
            int sourceRoadIndex,
            int estimatedResidents,
            int estimatedJobs)
        {
            ParcelIndex = parcelIndex;
            Kind = kind;
            Vertices = vertices ?? throw new ArgumentNullException(nameof(vertices));
            FrontageStart = frontageStart;
            FrontageEnd = frontageEnd;
            Centroid = centroid;
            FrontageM = frontageM;
            DepthM = depthM;
            AreaSqm = areaSqm;
            EstateCode = estateCode;
            MinFloors = minFloors;
            MaxFloors = maxFloors;
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            SourceRoadIndex = sourceRoadIndex;
            EstimatedResidents = estimatedResidents;
            EstimatedJobs = estimatedJobs;
        }
    }

    public sealed class DistrictSubdivisionSummary
    {
        public int TotalParcels { get; }
        public int CourtyardCount { get; }
        public int AlleyCount { get; }
        public int RejectedByTerrainCount { get; }
        public int RejectedByOverlapCount { get; }
        public long TotalBuildableAreaSqm { get; }
        public long TotalOpenSpaceAreaSqm { get; }
        public int GreenSpaceRatioBp { get; }
        public int EstimatedResidents { get; }
        public int EstimatedJobs { get; }

        public DistrictSubdivisionSummary(
            int totalParcels,
            int courtyardCount,
            int alleyCount,
            int rejectedByTerrainCount,
            int rejectedByOverlapCount,
            long totalBuildableAreaSqm,
            long totalOpenSpaceAreaSqm,
            int greenSpaceRatioBp,
            int estimatedResidents,
            int estimatedJobs)
        {
            TotalParcels = totalParcels;
            CourtyardCount = courtyardCount;
            AlleyCount = alleyCount;
            RejectedByTerrainCount = rejectedByTerrainCount;
            RejectedByOverlapCount = rejectedByOverlapCount;
            TotalBuildableAreaSqm = totalBuildableAreaSqm;
            TotalOpenSpaceAreaSqm = totalOpenSpaceAreaSqm;
            GreenSpaceRatioBp = greenSpaceRatioBp;
            EstimatedResidents = estimatedResidents;
            EstimatedJobs = estimatedJobs;
        }
    }

    public sealed class DistrictSubdivisionResult
    {
        public PlatterPresetKind PresetKind { get; }
        public IReadOnlyList<IntPoint2> DistrictPolygon { get; }
        public IReadOnlyList<GeneratedParcel> Parcels { get; }
        public IReadOnlyList<GeneratedParcel> OpenSpaces { get; }
        public DistrictSubdivisionSummary Summary { get; }

        public DistrictSubdivisionResult(
            PlatterPresetKind presetKind,
            IReadOnlyList<IntPoint2> districtPolygon,
            IReadOnlyList<GeneratedParcel> parcels,
            IReadOnlyList<GeneratedParcel> openSpaces,
            DistrictSubdivisionSummary summary)
        {
            PresetKind = presetKind;
            DistrictPolygon = districtPolygon ?? throw new ArgumentNullException(nameof(districtPolygon));
            Parcels = parcels ?? throw new ArgumentNullException(nameof(parcels));
            OpenSpaces = openSpaces ?? throw new ArgumentNullException(nameof(openSpaces));
            Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        }
    }

    /// <summary>
    /// Host-agnostic snapshot of a live CSM lot for PlatterTemplate capture and Batch Style Painting.
    /// </summary>
    public sealed class LiveLotRecord
    {
        public int LotId { get; }
        public IntPoint2 Center { get; }
        public int WidthM { get; }
        public int DepthM { get; }
        public int RotationDeg { get; }
        public ParcelEstateCode EstateCode { get; }
        public byte MinFloors { get; }
        public byte MaxFloors { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int ColorSwatchIndex { get; }

        public LiveLotRecord(
            int lotId,
            IntPoint2 center,
            int widthM,
            int depthM,
            int rotationDeg,
            ParcelEstateCode estateCode,
            byte minFloors,
            byte maxFloors,
            string buildingStyleId,
            int colorPaletteIndex,
            int colorSwatchIndex)
        {
            LotId = lotId;
            Center = center;
            WidthM = Math.Max(8, widthM);
            DepthM = Math.Max(8, depthM);
            RotationDeg = IntMath.NormalizeDegrees(rotationDeg);
            EstateCode = estateCode;
            MinFloors = minFloors;
            MaxFloors = maxFloors;
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            ColorSwatchIndex = colorSwatchIndex;
        }
    }

    public sealed class CapturedLotBlueprint
    {
        public long RelCenterXCm { get; }
        public long RelCenterZCm { get; }
        public int WidthM { get; }
        public int DepthM { get; }
        public int RotationDeg { get; }
        public ParcelEstateCode EstateCode { get; }
        public byte MinFloors { get; }
        public byte MaxFloors { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int ColorSwatchIndex { get; }

        public CapturedLotBlueprint(
            long relCenterXCm,
            long relCenterZCm,
            int widthM,
            int depthM,
            int rotationDeg,
            ParcelEstateCode estateCode,
            byte minFloors,
            byte maxFloors,
            string buildingStyleId,
            int colorPaletteIndex,
            int colorSwatchIndex)
        {
            RelCenterXCm = relCenterXCm;
            RelCenterZCm = relCenterZCm;
            WidthM = Math.Max(8, widthM);
            DepthM = Math.Max(8, depthM);
            RotationDeg = IntMath.NormalizeDegrees(rotationDeg);
            EstateCode = estateCode;
            MinFloors = minFloors;
            MaxFloors = maxFloors;
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            ColorSwatchIndex = colorSwatchIndex;
        }
    }

    public sealed class PlatterTemplate
    {
        public string Id { get; }
        public string Name { get; }
        public int BoundingWidthM { get; }
        public int BoundingDepthM { get; }
        public IReadOnlyList<CapturedLotBlueprint> Lots { get; }

        public PlatterTemplate(
            string id,
            string name,
            int boundingWidthM,
            int boundingDepthM,
            IReadOnlyList<CapturedLotBlueprint> lots)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Template ID required.", nameof(id));
            Id = id.Trim();
            Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
            BoundingWidthM = Math.Max(1, boundingWidthM);
            BoundingDepthM = Math.Max(1, boundingDepthM);
            Lots = lots ?? throw new ArgumentNullException(nameof(lots));
        }
    }

    public sealed class NeighborhoodStyleRule
    {
        public string RuleId { get; }
        public string Name { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int ColorSwatchIndex { get; }
        public byte MinFloors { get; }
        public byte MaxFloors { get; }
        public bool ApplyToLowWealth { get; }
        public bool ApplyToMidWealth { get; }
        public bool ApplyToHighWealth { get; }
        public bool ApplyToResidential { get; }
        public bool ApplyToCommercial { get; }
        public bool ApplyToOffice { get; }
        public bool ApplyToIndustrial { get; }
        public IReadOnlyList<IntPoint2> DistrictPolygon { get; }

        public NeighborhoodStyleRule(
            string ruleId,
            string name,
            string buildingStyleId,
            int colorPaletteIndex,
            int colorSwatchIndex,
            byte minFloors,
            byte maxFloors,
            bool applyToLowWealth,
            bool applyToMidWealth,
            bool applyToHighWealth,
            bool applyToResidential,
            bool applyToCommercial,
            bool applyToOffice,
            bool applyToIndustrial,
            IReadOnlyList<IntPoint2> districtPolygon)
        {
            if (string.IsNullOrWhiteSpace(ruleId)) throw new ArgumentException("Rule ID required.", nameof(ruleId));
            RuleId = ruleId.Trim();
            Name = string.IsNullOrWhiteSpace(name) ? RuleId : name.Trim();
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            ColorSwatchIndex = colorSwatchIndex;
            MinFloors = minFloors;
            MaxFloors = maxFloors;
            ApplyToLowWealth = applyToLowWealth;
            ApplyToMidWealth = applyToMidWealth;
            ApplyToHighWealth = applyToHighWealth;
            ApplyToResidential = applyToResidential;
            ApplyToCommercial = applyToCommercial;
            ApplyToOffice = applyToOffice;
            ApplyToIndustrial = applyToIndustrial;
            DistrictPolygon = districtPolygon ?? throw new ArgumentNullException(nameof(districtPolygon));
        }

        public bool MatchesEstate(ParcelEstateCode estate)
        {
            switch (estate)
            {
                case ParcelEstateCode.LowClassResidential:
                    return ApplyToResidential && ApplyToLowWealth;
                case ParcelEstateCode.MidClassResidential:
                    return ApplyToResidential && ApplyToMidWealth;
                case ParcelEstateCode.UpperClassResidential:
                    return ApplyToResidential && ApplyToHighWealth;
                case ParcelEstateCode.BasicRetail:
                    return ApplyToCommercial && (ApplyToLowWealth || ApplyToMidWealth);
                case ParcelEstateCode.AdvancedRetail:
                    return ApplyToCommercial && (ApplyToMidWealth || ApplyToHighWealth);
                case ParcelEstateCode.BasicOffice:
                    return ApplyToOffice && (ApplyToLowWealth || ApplyToMidWealth);
                case ParcelEstateCode.AdvancedOffice:
                    return ApplyToOffice && (ApplyToMidWealth || ApplyToHighWealth);
                case ParcelEstateCode.BasicIndustrial:
                    return ApplyToIndustrial && (ApplyToLowWealth || ApplyToMidWealth);
                case ParcelEstateCode.AdvancedIndustrial:
                    return ApplyToIndustrial && (ApplyToMidWealth || ApplyToHighWealth);
                default:
                    return false;
            }
        }
    }

    public sealed class LotStyleAssignment
    {
        public int LotId { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int ColorSwatchIndex { get; }
        public byte MinFloors { get; }
        public byte MaxFloors { get; }

        public LotStyleAssignment(
            int lotId,
            string buildingStyleId,
            int colorPaletteIndex,
            int colorSwatchIndex,
            byte minFloors,
            byte maxFloors)
        {
            LotId = lotId;
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            ColorSwatchIndex = colorSwatchIndex;
            MinFloors = minFloors;
            MaxFloors = maxFloors;
        }
    }

    public sealed class SavedDistrictPlan
    {
        public string PlanId { get; }
        public string Name { get; }
        public PlatterPresetKind PresetKind { get; }
        public string BuildingStyleId { get; }
        public int ColorPaletteIndex { get; }
        public int CommittedParcelCount { get; }
        public int CommittedCourtyardCount { get; }
        public int EstimatedResidents { get; }
        public int EstimatedJobs { get; }
        public int GreenSpaceRatioBp { get; }
        public IReadOnlyList<IntPoint2> DistrictPolygon { get; }

        public SavedDistrictPlan(
            string planId,
            string name,
            PlatterPresetKind presetKind,
            string buildingStyleId,
            int colorPaletteIndex,
            int committedParcelCount,
            int committedCourtyardCount,
            int estimatedResidents,
            int estimatedJobs,
            int greenSpaceRatioBp,
            IReadOnlyList<IntPoint2> districtPolygon)
        {
            if (string.IsNullOrWhiteSpace(planId)) throw new ArgumentException("Plan ID required.", nameof(planId));
            PlanId = planId.Trim();
            Name = string.IsNullOrWhiteSpace(name) ? PlanId : name.Trim();
            PresetKind = presetKind;
            BuildingStyleId = buildingStyleId ?? string.Empty;
            ColorPaletteIndex = colorPaletteIndex;
            CommittedParcelCount = Math.Max(0, committedParcelCount);
            CommittedCourtyardCount = Math.Max(0, committedCourtyardCount);
            EstimatedResidents = Math.Max(0, estimatedResidents);
            EstimatedJobs = Math.Max(0, estimatedJobs);
            GreenSpaceRatioBp = IntMath.Clamp(greenSpaceRatioBp, 0, 10000);
            DistrictPolygon = districtPolygon ?? throw new ArgumentNullException(nameof(districtPolygon));
        }
    }

    /// <summary>
    /// Host callback used during subdivision or platter stamping to exclude steep slopes, water, or forbidden terrain.
    /// </summary>
    public delegate bool SiteSuitabilityCheck(IntPoint2 centroid, int footprintRadiusM, out string? rejectionReason);
}
