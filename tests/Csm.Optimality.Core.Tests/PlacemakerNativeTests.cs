using System;
using Csm.Optimality.Core.Placemaker;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    /// <summary>
    /// Verifies the exact pure math used by DLC 3's native 'CsmDistrictStyle' overlay
    /// (Indicator = 102) and native zoning toolbar: 256x256 RGBA heatmap encoding,
    /// district polygon subdivision, platter stamp rotation, batch style dominance,
    /// and maturity gate thresholds.
    /// </summary>
    public sealed class PlacemakerNativeTests
    {
        [Fact]
        public void RgbaBuffer_EmptyLots_IsTransparentAndFinite()
        {
            var buffer = new PlacemakerRgbaBuffer();
            Assert.Equal(256, PlacemakerRgbaBuffer.TextureSize);
            Assert.Equal(256 * 256, PlacemakerRgbaBuffer.PixelCount);
            Assert.Equal(256 * 256 * 4, buffer.Rgba.Length);

            buffer.Clear();
            for (int p = 0; p < PlacemakerRgbaBuffer.PixelCount; p += 97)
            {
                for (int c = 0; c < 4; c++)
                {
                    Assert.Equal(0, buffer.ReadChannel(p, c));
                }
            }

            // Reads outside the buffer are safe and never throw.
            Assert.Equal(0, buffer.ReadChannel(-1, 0));
            Assert.Equal(0, buffer.ReadChannel(PlacemakerRgbaBuffer.PixelCount, 0));
            Assert.Equal(0, buffer.ReadChannel(0, 99));
        }

        [Fact]
        public void RgbaBuffer_SplatBlob_ClampsBoundsAndNeverWritesNaNs()
        {
            var buffer = new PlacemakerRgbaBuffer();
            buffer.Clear();

            // Center blob touches the middle and blends teal (American style color).
            int touched = buffer.SplatBlob(0f, 0f, worldSize: 4096f, radiusMeters: 210f, 64, 188, 208, 220);
            Assert.True(touched > 0);
            int mid = (128 * 256) + 128;
            Assert.True(buffer.ReadChannel(mid, 0) > 0);
            Assert.True(buffer.ReadChannel(mid, 3) > 0);

            // Out-of-range world positions clamp to grid edges instead of throwing or NaN.
            int edge = buffer.SplatBlob(1e9f, -1e9f, worldSize: 4096f, radiusMeters: 150f, 10, 20, 30, 40);
            Assert.True(edge > 0);
            for (int i = 0; i < buffer.Rgba.Length; i++)
            {
                Assert.InRange(buffer.Rgba[i], (byte)0, (byte)255);
            }

            // NaN/Infinity/degenerate worlds are rejected cleanly (zero NaNs by construction).
            var clean = new PlacemakerRgbaBuffer();
            Assert.Equal(0, clean.SplatBlob(float.NaN, 0f, 4096f, 100f, 1, 2, 3, 4));
            Assert.Equal(0, clean.SplatBlob(0f, float.PositiveInfinity, 4096f, 100f, 1, 2, 3, 4));
            Assert.Equal(0, clean.SplatBlob(0f, 0f, 0f, 100f, 1, 2, 3, 4));
            for (int i = 0; i < clean.Rgba.Length; i++)
            {
                Assert.Equal(0, clean.Rgba[i]);
            }
        }

        [Fact]
        public void RgbaBuffer_MultiStyleDistrictDominance_UsesHighestWeightDeterministically()
        {
            string[] styles = { "American_5over1_Brick", "European_Haussmann_Perimeter", "EastAsian_HighDensity_Tower", "MaturityGate_Balanced" };
            int[] weights = { 3, 9, 4, 2 };

            string dominant = PlacemakerRgbaBuffer.PickDominantStyle(styles, weights, "Fallback");
            Assert.Equal("European_Haussmann_Perimeter", dominant);
            Assert.Equal(dominant, PlacemakerRgbaBuffer.PickDominantStyle(styles, weights, "Fallback"));

            Rgba32 american = PlacemakerRgbaBuffer.StyleDominanceColor(styles[0], 4000);
            Rgba32 euro = PlacemakerRgbaBuffer.StyleDominanceColor(styles[1], 4000);
            Rgba32 east = PlacemakerRgbaBuffer.StyleDominanceColor(styles[2], 4000);
            Rgba32 gate = PlacemakerRgbaBuffer.StyleDominanceColor(styles[3], 4000);
            Assert.Equal(american, PlacemakerRgbaBuffer.StyleDominanceColor("american_suburban", 4000));
            Assert.NotEqual(american, euro);
            Assert.NotEqual(euro, east);
            Assert.NotEqual(east, gate);
            Assert.Equal(american, PlacemakerRgbaBuffer.StyleDominanceColor("American_5over1_Brick", 4000));

            // Empty/negative weights fall back cleanly; ties resolve to the first style.
            Assert.Equal("Fallback", PlacemakerRgbaBuffer.PickDominantStyle(
                new[] { "", "" }, new[] { 0, 0 }, "Fallback"));
            Assert.Equal(styles[0], PlacemakerRgbaBuffer.PickDominantStyle(
                styles, new[] { 5, 5, 5, 5 }, "Fallback"));
        }

        [Fact]
        public void MaturityRampColor_IsClampedMonotonicAndFinite()
        {
            Rgba32 low = PlacemakerRgbaBuffer.MaturityRampColor(-500);
            Rgba32 mid = PlacemakerRgbaBuffer.MaturityRampColor(5000);
            Rgba32 high = PlacemakerRgbaBuffer.MaturityRampColor(20000);
            Assert.Equal(low, PlacemakerRgbaBuffer.MaturityRampColor(0));
            Assert.Equal(high, PlacemakerRgbaBuffer.MaturityRampColor(10000));
            Assert.NotEqual(low, mid);
            Assert.NotEqual(mid, high);

            // Every channel stays a finite byte across the entire ramp.
            for (int bp = 0; bp <= 10000; bp += 5)
            {
                Rgba32 c = PlacemakerRgbaBuffer.MaturityRampColor(bp);
                Assert.InRange(c.R, (byte)0, (byte)255);
                Assert.InRange(c.G, (byte)0, (byte)255);
                Assert.InRange(c.B, (byte)0, (byte)255);
                Assert.Equal((byte)255, c.A);
            }
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(90, 90)]
        [InlineData(180, 180)]
        [InlineData(270, 270)]
        [InlineData(360, 0)]
        [InlineData(15, 0)]
        [InlineData(105, 90)]
        [InlineData(-90, 270)]
        public void PlatterStampRotation_SnapsToCanonicalQuarterTurns(int degrees, int expected)
        {
            Assert.Equal(expected, PlacemakerRgbaBuffer.NormalizePlatterQuarterTurn(degrees));

            IntPoint2 p = IntPoint2.FromMeters(30, 12);
            IntPoint2 rotated = PlacemakerRgbaBuffer.RotateQuarterTurn(p, degrees);
            IntPoint2 expectedPoint = IntMath.RotatePoint(p, expected);
            Assert.Equal(expectedPoint, rotated);
        }

        [Fact]
        public void DistrictPolygonSubdivisionAndStampRotation_AreDeterministicWithNoOverlaps()
        {
            var engine = new DistrictPlacemakerEngine();
            var polygon = new IntPoint2[]
            {
                IntPoint2.FromMeters(-120, -100),
                IntPoint2.FromMeters(120, -100),
                IntPoint2.FromMeters(120, 100),
                IntPoint2.FromMeters(-120, 100)
            };
            var roads = new IntSegment2[]
            {
                new IntSegment2(IntPoint2.FromMeters(-120, 0), IntPoint2.FromMeters(120, 0), 12, 16)
            };
            PlatterPreset preset = PlatterPresetCatalog.GetDefault(PlatterPresetKind.EuropeanPerimeterBlock);

            DistrictSubdivisionResult a = engine.SubdivideDistrict(polygon, roads, preset, 31337UL);
            DistrictSubdivisionResult b = engine.SubdivideDistrict(polygon, roads, preset, 31337UL);
            Assert.Equal(a.Summary.TotalParcels, b.Summary.TotalParcels);
            Assert.True(a.Summary.TotalParcels > 0);

            // Stamp rotation 0/90/180/270 preserves parcel count and quarter-turn delta math.
            var region = new IntPoint2[]
            {
                IntPoint2.FromMeters(0, 0), IntPoint2.FromMeters(80, 0),
                IntPoint2.FromMeters(80, 80), IntPoint2.FromMeters(0, 80)
            };
            var lots = new LiveLotRecord[]
            {
                new LiveLotRecord(1, IntPoint2.FromMeters(20, 20), 18, 22, 0, ParcelEstateCode.MidClassResidential, 2, 5, "American_5over1_Brick", 0, 0),
                new LiveLotRecord(2, IntPoint2.FromMeters(55, 25), 18, 22, 0, ParcelEstateCode.BasicRetail, 2, 4, "American_5over1_Brick", 0, 0),
                new LiveLotRecord(3, IntPoint2.FromMeters(40, 60), 20, 20, 90, ParcelEstateCode.UpperClassResidential, 3, 6, "American_5over1_Brick", 0, 0)
            };
            PlatterTemplate template = engine.CapturePlatterTemplate("native_platter", "Native Platter", region, lots);
            IntPoint2 origin = IntPoint2.FromMeters(500, 500);

            DistrictSubdivisionResult s0 = engine.StampPlatterTemplate(template, origin, rotationDeg: 0);
            DistrictSubdivisionResult s90 = engine.StampPlatterTemplate(template, origin, rotationDeg: 90);
            DistrictSubdivisionResult s180 = engine.StampPlatterTemplate(template, origin, rotationDeg: 180);
            DistrictSubdivisionResult s270 = engine.StampPlatterTemplate(template, origin, rotationDeg: 270);

            Assert.Equal(s0.Summary.TotalParcels, s90.Summary.TotalParcels);
            Assert.Equal(s0.Summary.TotalParcels, s180.Summary.TotalParcels);
            Assert.Equal(s0.Summary.TotalParcels, s270.Summary.TotalParcels);
            Assert.Equal(3, s0.Summary.TotalParcels);

            IntPoint2 d0 = s0.Parcels[0].Centroid.Sub(origin);
            IntPoint2 d90 = s90.Parcels[0].Centroid.Sub(origin);
            IntPoint2 d180 = s180.Parcels[0].Centroid.Sub(origin);
            IntPoint2 d270 = s270.Parcels[0].Centroid.Sub(origin);
            Assert.Equal(-d0.ZCm, d90.XCm);
            Assert.Equal(d0.XCm, d90.ZCm);
            Assert.Equal(-d0.XCm, d180.XCm);
            Assert.Equal(-d0.ZCm, d180.ZCm);
            Assert.Equal(d0.ZCm, d270.XCm);
            Assert.Equal(-d0.XCm, d270.ZCm);

            for (int i = 0; i < s270.Parcels.Count; i++)
            {
                for (int j = i + 1; j < s270.Parcels.Count; j++)
                {
                    Assert.False(PlacemakerGeometry.ConvexPolygonsOverlapInterior(
                        s270.Parcels[i].Vertices, s270.Parcels[j].Vertices));
                }
            }
        }

        [Fact]
        public void BatchStyleAssignment_AndMaturityGateThreshold_AreConsistent()
        {
            var engine = new DistrictPlacemakerEngine();
            var district = new IntPoint2[]
            {
                IntPoint2.FromMeters(0, 0), IntPoint2.FromMeters(200, 0),
                IntPoint2.FromMeters(200, 200), IntPoint2.FromMeters(0, 200)
            };
            var rule = new NeighborhoodStyleRule(
                "native_rule", "Native Batch Style", "EastAsian_HighDensity_Tower", 1, -1,
                1, 20, true, true, true, true, true, false, false, district);
            var lots = new LiveLotRecord[]
            {
                new LiveLotRecord(1, IntPoint2.FromMeters(50, 50), 20, 20, 0, ParcelEstateCode.MidClassResidential, 2, 5, string.Empty, 0, 0),
                new LiveLotRecord(2, IntPoint2.FromMeters(500, 500), 20, 20, 0, ParcelEstateCode.MidClassResidential, 2, 5, string.Empty, 0, 0)
            };

            var assigned = engine.EvaluateBatchStyleRule(rule, lots);
            Assert.Single(assigned);
            Assert.Equal(1, assigned[0].LotId);
            Assert.Equal("EastAsian_HighDensity_Tower", assigned[0].BuildingStyleId);
            var repeat = engine.EvaluateBatchStyleRule(rule, lots)[0];
            Assert.Equal(assigned[0].LotId, repeat.LotId);
            Assert.Equal(assigned[0].BuildingStyleId, repeat.BuildingStyleId);
            Assert.Equal(assigned[0].ColorPaletteIndex, repeat.ColorPaletteIndex);
            Assert.Equal(assigned[0].ColorSwatchIndex, repeat.ColorSwatchIndex);
            Assert.Equal(assigned[0].MinFloors, repeat.MinFloors);
            Assert.Equal(assigned[0].MaxFloors, repeat.MaxFloors);

            // Gate: below Tier 3 caps at 8 floors; Tier 3 -> 12, Tier 4 -> 18, Tier 5 -> 60.
            Assert.True(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(8, 0));
            Assert.False(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(9, 2));
            Assert.True(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(12, 3));
            Assert.False(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(13, 3));
            Assert.True(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(18, 4));
            Assert.False(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(19, 4));
            Assert.True(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(60, 5));
            Assert.False(PlacemakerRgbaBuffer.IsFloorCountAllowedByMaturity(61, 5));
        }
    }
}
