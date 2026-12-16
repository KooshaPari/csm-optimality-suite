using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Placemaker;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class PlacemakerTests
    {
        [Fact]
        public void PlatterPresetCatalog_HasAll7Presets_AndSubdividesDeterministicallyWithoutOverlap()
        {
            Assert.Equal(7, PlatterPresetCatalog.All.Count);

            var seenKinds = new HashSet<PlatterPresetKind>();
            var engine = new DistrictPlacemakerEngine();

            // 240m x 200m block bisected by a 16m avenue
            var district = new IntPoint2[]
            {
                IntPoint2.FromMeters(-120, -100),
                IntPoint2.FromMeters(120, -100),
                IntPoint2.FromMeters(120, 100),
                IntPoint2.FromMeters(-120, 100)
            };

            var roads = new IntSegment2[]
            {
                new IntSegment2(IntPoint2.FromMeters(-120, 0), IntPoint2.FromMeters(120, 0), roadIndex: 12, roadWidthM: 16),
                new IntSegment2(IntPoint2.FromMeters(0, -100), IntPoint2.FromMeters(0, 100), roadIndex: 13, roadWidthM: 12)
            };

            for (int p = 0; p < PlatterPresetCatalog.All.Count; p++)
            {
                PlatterPreset preset = PlatterPresetCatalog.All[p];
                Assert.True(seenKinds.Add(preset.Kind));
                Assert.False(string.IsNullOrWhiteSpace(preset.Name));

                DistrictSubdivisionResult runA = engine.SubdivideDistrict(district, roads, preset, seed: 424242UL);
                DistrictSubdivisionResult runB = engine.SubdivideDistrict(district, roads, preset, seed: 424242UL);

                Assert.Equal(runA.Summary.TotalParcels, runB.Summary.TotalParcels);
                Assert.Equal(runA.Summary.TotalBuildableAreaSqm, runB.Summary.TotalBuildableAreaSqm);
                Assert.Equal(runA.Summary.GreenSpaceRatioBp, runB.Summary.GreenSpaceRatioBp);
                Assert.True(runA.Summary.TotalParcels > 0, $"Preset {preset.Kind} produced 0 parcels.");

                // Verify every parcel + open space lies inside district and has zero interior overlap with any sibling.
                var allShapes = new List<GeneratedParcel>(runA.Parcels.Count + runA.OpenSpaces.Count);
                allShapes.AddRange(runA.Parcels);
                allShapes.AddRange(runA.OpenSpaces);

                for (int i = 0; i < allShapes.Count; i++)
                {
                    Assert.True(PlacemakerGeometry.IsParcelInsideDistrict(allShapes[i].Vertices, runA.DistrictPolygon));
                    for (int j = i + 1; j < allShapes.Count; j++)
                    {
                        Assert.False(PlacemakerGeometry.ConvexPolygonsOverlapInterior(
                            allShapes[i].Vertices,
                            allShapes[j].Vertices));
                    }
                }
            }
        }

        [Fact]
        public void SubdivideDistrict_RespectsTerrainSuitability_ConcaveDistrict_AndChamferedCorners()
        {
            var engine = new DistrictPlacemakerEngine();
            PlatterPreset euro = PlatterPresetCatalog.GetDefault(PlatterPresetKind.EuropeanPerimeterBlock);

            // Concave L-shaped district (missing +X, +Z quadrant)
            var lShape = new IntPoint2[]
            {
                IntPoint2.FromMeters(0, 0),
                IntPoint2.FromMeters(200, 0),
                IntPoint2.FromMeters(200, 100),
                IntPoint2.FromMeters(100, 100),
                IntPoint2.FromMeters(100, 200),
                IntPoint2.FromMeters(0, 200)
            };

            // Reject any site in X < 40m (simulating riverfront/cliff exclusion)
            bool Suitability(IntPoint2 centroid, int radiusM, out string? reason)
            {
                if (centroid.XCm < 40L * IntPoint2.CmPerMeter)
                {
                    reason = "Steep riverbank";
                    return false;
                }
                reason = null;
                return true;
            }

            DistrictSubdivisionResult res = engine.SubdivideDistrict(
                lShape,
                Array.Empty<IntSegment2>(),
                euro,
                seed: 777UL,
                suitabilityCheck: Suitability);

            Assert.True(res.Summary.TotalParcels > 0);
            Assert.True(res.Summary.RejectedByTerrainCount > 0);

            bool foundChamferedCorner = false;
            for (int i = 0; i < res.Parcels.Count; i++)
            {
                GeneratedParcel parcel = res.Parcels[i];
                Assert.True(parcel.Centroid.XCm >= 40L * IntPoint2.CmPerMeter);
                Assert.True(PlacemakerGeometry.IsParcelInsideDistrict(parcel.Vertices, res.DistrictPolygon));
                // Ensure no parcel spilled into the concave cutout [100..200, 100..200]
                Assert.False(parcel.Centroid.XCm > 100L * IntPoint2.CmPerMeter && parcel.Centroid.ZCm > 100L * IntPoint2.CmPerMeter);
                if (parcel.Vertices.Count == 5)
                {
                    foundChamferedCorner = true;
                }
            }

            Assert.True(foundChamferedCorner);
        }

        [Fact]
        public void CaptureAndStampPlatterTemplate_RotatesCleanlyAndFiltersOutOfRegionLots()
        {
            var engine = new DistrictPlacemakerEngine();

            var captureRegion = new IntPoint2[]
            {
                IntPoint2.FromMeters(0, 0),
                IntPoint2.FromMeters(100, 0),
                IntPoint2.FromMeters(100, 100),
                IntPoint2.FromMeters(0, 100)
            };

            var liveLots = new LiveLotRecord[]
            {
                new LiveLotRecord(1, IntPoint2.FromMeters(25, 25), 20, 24, 0, ParcelEstateCode.MidClassResidential, 3, 6, "European_Haussmann_Perimeter", 1, 2),
                new LiveLotRecord(2, IntPoint2.FromMeters(55, 25), 20, 24, 0, ParcelEstateCode.BasicRetail, 3, 5, "European_Haussmann_Perimeter", 1, 3),
                new LiveLotRecord(3, IntPoint2.FromMeters(40, 65), 24, 24, 90, ParcelEstateCode.UpperClassResidential, 4, 7, "European_Haussmann_Perimeter", 1, 4),
                new LiveLotRecord(99, IntPoint2.FromMeters(250, 250), 30, 30, 0, ParcelEstateCode.BasicIndustrial, 1, 2, string.Empty, 5, 0) // outside region
            };

            PlatterTemplate tpl = engine.CapturePlatterTemplate("eu_block_a", "Paris Corner A", captureRegion, liveLots);
            Assert.Equal(3, tpl.Lots.Count);
            Assert.True(tpl.BoundingWidthM >= 40);
            Assert.True(tpl.BoundingDepthM >= 40);

            IntPoint2 stampOrigin = IntPoint2.FromMeters(500, 500);
            DistrictSubdivisionResult stamped0 = engine.StampPlatterTemplate(tpl, stampOrigin, rotationDeg: 0);
            DistrictSubdivisionResult stamped90 = engine.StampPlatterTemplate(tpl, stampOrigin, rotationDeg: 90);
            DistrictSubdivisionResult stamped45 = engine.StampPlatterTemplate(tpl, stampOrigin, rotationDeg: 45);

            Assert.Equal(3, stamped0.Summary.TotalParcels);
            Assert.Equal(3, stamped90.Summary.TotalParcels);
            Assert.Equal(3, stamped45.Summary.TotalParcels);

            // Verify 90-degree rotation transforms relative offsets cleanly: (rx, rz) -> (-rz, rx)
            IntPoint2 delta0 = stamped0.Parcels[0].Centroid.Sub(stampOrigin);
            IntPoint2 delta90 = stamped90.Parcels[0].Centroid.Sub(stampOrigin);
            Assert.Equal(-delta0.ZCm, delta90.XCm);
            Assert.Equal(delta0.XCm, delta90.ZCm);

            // Verify no stamped lots overlap
            for (int i = 0; i < stamped45.Parcels.Count; i++)
            {
                for (int j = i + 1; j < stamped45.Parcels.Count; j++)
                {
                    Assert.False(PlacemakerGeometry.ConvexPolygonsOverlapInterior(
                        stamped45.Parcels[i].Vertices,
                        stamped45.Parcels[j].Vertices));
                }
            }
        }

        [Fact]
        public void EvaluateBatchStyleRule_MatchesPolygonAndWealthEstateFiltersDeterministically()
        {
            var engine = new DistrictPlacemakerEngine();

            var district = new IntPoint2[]
            {
                IntPoint2.FromMeters(0, 0),
                IntPoint2.FromMeters(200, 0),
                IntPoint2.FromMeters(200, 200),
                IntPoint2.FromMeters(0, 200)
            };

            var rule = new NeighborhoodStyleRule(
                ruleId: "rule_brick_5over1",
                name: "Brick 5-over-1 Corridor",
                buildingStyleId: "American_5over1_Brick",
                colorPaletteIndex: 2,
                colorSwatchIndex: -1, // deterministic per-lot hash
                minFloors: 4,
                maxFloors: 6,
                applyToLowWealth: false,
                applyToMidWealth: true,
                applyToHighWealth: true,
                applyToResidential: true,
                applyToCommercial: true,
                applyToOffice: false,
                applyToIndustrial: false,
                districtPolygon: district);

            var lots = new LiveLotRecord[]
            {
                new LiveLotRecord(10, IntPoint2.FromMeters(50, 50), 20, 24, 0, ParcelEstateCode.MidClassResidential, 1, 3, string.Empty, 0, 0),   // match
                new LiveLotRecord(11, IntPoint2.FromMeters(80, 50), 20, 24, 0, ParcelEstateCode.LowClassResidential, 1, 2, string.Empty, 0, 0),   // excluded: LowWealth=false
                new LiveLotRecord(12, IntPoint2.FromMeters(110, 50), 20, 24, 0, ParcelEstateCode.AdvancedRetail, 2, 4, string.Empty, 0, 0),       // match
                new LiveLotRecord(13, IntPoint2.FromMeters(140, 50), 20, 24, 0, ParcelEstateCode.BasicOffice, 2, 8, string.Empty, 0, 0),          // excluded: Office=false
                new LiveLotRecord(14, IntPoint2.FromMeters(350, 50), 20, 24, 0, ParcelEstateCode.UpperClassResidential, 2, 5, string.Empty, 0, 0) // excluded: outside polygon
            };

            IReadOnlyList<LotStyleAssignment> a1 = engine.EvaluateBatchStyleRule(rule, lots);
            IReadOnlyList<LotStyleAssignment> a2 = engine.EvaluateBatchStyleRule(rule, lots);

            Assert.Equal(2, a1.Count);
            Assert.Equal(10, a1[0].LotId);
            Assert.Equal(12, a1[1].LotId);
            Assert.Equal("American_5over1_Brick", a1[0].BuildingStyleId);
            Assert.Equal(2, a1[0].ColorPaletteIndex);
            Assert.InRange(a1[0].ColorSwatchIndex, 0, 7);
            Assert.Equal(a1[0].ColorSwatchIndex, a2[0].ColorSwatchIndex);
            Assert.Equal((byte)4, a1[0].MinFloors);
            Assert.Equal((byte)6, a1[0].MaxFloors);
        }

        [Fact]
        public void PlacemakerState_KeyedSaveCodecRoundtrip_IsDeterministicAndRejectsCorruptDataInStrictMode()
        {
            var original = new PlacemakerState
            {
                LastMonthIndex = 24,
                TotalCommittedDistricts = 3,
                TotalStyledLots = 42,
                TotalStampedProps = 6
            };

            var poly = new IntPoint2[]
            {
                IntPoint2.FromMeters(-100, -100),
                IntPoint2.FromMeters(100, -100),
                IntPoint2.FromMeters(100, 100),
                IntPoint2.FromMeters(-100, 100)
            };

            original.AddOrReplaceTemplate(new PlatterTemplate(
                "tpl_1",
                "Suburban Grid",
                80,
                60,
                new CapturedLotBlueprint[]
                {
                    new CapturedLotBlueprint(-1500, 0, 18, 26, 0, ParcelEstateCode.MidClassResidential, 2, 4, "American_5over1_Brick", 0, 3)
                }));

            original.AddOrReplaceDistrictPlan(new SavedDistrictPlan(
                "plan_1",
                "Old Town",
                PlatterPresetKind.EuropeanPerimeterBlock,
                "European_Haussmann_Perimeter",
                1,
                28,
                1,
                1850,
                320,
                2400,
                poly));

            original.AddOrReplaceStyleRule(new NeighborhoodStyleRule(
                "rule_1",
                "Old Town Facades",
                "European_Haussmann_Perimeter",
                1,
                -1,
                4,
                7,
                false,
                true,
                true,
                true,
                true,
                true,
                false,
                poly));

            KeyedSaveBlock block = original.SaveToBlock();
            byte[] wire = KeyedSaveCodec.Encode(block);
            string hashBefore = KeyedSaveCodec.ComputeSha256Hex(wire);

            KeyedSaveBlock decoded = KeyedSaveCodec.Decode(wire, SaveReadMode.StrictTagMismatch);
            var restored = new PlacemakerState();
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.Equal(original.LastMonthIndex, restored.LastMonthIndex);
            Assert.Equal(original.TotalCommittedDistricts, restored.TotalCommittedDistricts);
            Assert.Equal(original.TotalStyledLots, restored.TotalStyledLots);
            Assert.Equal(original.TotalStampedProps, restored.TotalStampedProps);
            Assert.Single(restored.SavedTemplates);
            Assert.Single(restored.DistrictPlans);
            Assert.Single(restored.StyleRules);
            Assert.Equal("European_Haussmann_Perimeter", restored.DistrictPlans[0].BuildingStyleId);
            Assert.Equal(hashBefore, KeyedSaveCodec.ComputeBlockSha256Hex(restored.SaveToBlock()));

            // Defect-injection: malformed vertex & invalid preset enum
            block.SetString("pm.plan.0.poly", "bad_vertex");
            var strictTarget = new PlacemakerState();
            Assert.Throws<SaveDecodeException>(() => strictTarget.LoadFromBlock(block, SaveReadMode.StrictTagMismatch));

            block.SetString("pm.plan.0.poly", "0,0;1000,0;1000,1000");
            block.SetInt32("pm.plan.0.preset", 999);
            Assert.Throws<SaveDecodeException>(() => strictTarget.LoadFromBlock(block, SaveReadMode.StrictTagMismatch));

            // Lenient mode recovers cleanly
            var lenientTarget = new PlacemakerState();
            lenientTarget.LoadFromBlock(block, SaveReadMode.LenientProduction);
            Assert.Single(lenientTarget.DistrictPlans);
            Assert.Equal(PlatterPresetKind.CustomPlatter, lenientTarget.DistrictPlans[0].PresetKind);
        }
    }
}
