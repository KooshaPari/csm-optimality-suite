using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Core.TrafficControl;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class TrafficControlTests
    {
        [Fact]
        public void JunctionControlMode_MatchesCsmEnumValuesExactly()
        {
            Assert.Equal((byte)0, (byte)JunctionControlMode.Free);
            Assert.Equal((byte)1, (byte)JunctionControlMode.Stop);
            Assert.Equal((byte)2, (byte)JunctionControlMode.Light);
            Assert.Equal((byte)3, (byte)JunctionControlMode.Yield);
        }

        [Fact]
        public void GreenWaveCoordinator_ComputesExactIntegerPhaseOffsets_ZeroDriftAcrossArterial()
        {
            // 500m @ 50 km/h = 36s exact; 250m @ 45 km/h = 20s exact; 600m @ 60 km/h = 36s exact
            // Total = 92s, Cycle = 60s -> offsets: 0, 36, 56, 32
            var segments = new CorridorSegment[]
            {
                new CorridorSegment(10L, 20L, distanceMeters: 500, targetSpeedKmh: 50),
                new CorridorSegment(20L, 30L, distanceMeters: 250, targetSpeedKmh: 45),
                new CorridorSegment(30L, 40L, distanceMeters: 600, targetSpeedKmh: 60)
            };

            GreenWavePlan plan = GreenWaveCoordinator.ComputeCorridorPlan(
                corridorId: "main_arterial",
                segments: segments,
                cycleLengthSeconds: 60,
                primaryGreenSplitBp: 5500,
                baseOffsetSeconds: 0);

            Assert.Equal(4, plan.Junctions.Count);
            Assert.Equal(1350, plan.TotalDistanceMeters);
            Assert.Equal(92, plan.TotalIdealTravelTimeSeconds);

            Assert.Equal(0, plan.Junctions[0].PhaseOffsetSeconds);
            Assert.Equal(36, plan.Junctions[1].PhaseOffsetSeconds);
            Assert.Equal(56, plan.Junctions[2].PhaseOffsetSeconds);
            Assert.Equal(32, plan.Junctions[3].PhaseOffsetSeconds);

            // Apply to planner and verify a vehicle departing J10 at t=0 hits GREEN at every single junction!
            var planner = new TrafficControlPlanner();
            planner.ApplyGreenWavePlan(plan, transitSignalPriority: true);

            for (int i = 0; i < plan.Junctions.Count; i++)
            {
                GreenWaveJunctionPlan jp = plan.Junctions[i];
                JunctionOverride ov = planner.JunctionOverrides[jp.JunctionId];
                Assert.Equal(JunctionControlMode.Light, ov.ControlMode);
                Assert.True(ov.TransitSignalPriority);
                Assert.True(ov.Timing.Validate(out _));
                Assert.True(ov.Timing.IsPrimaryAxisGreenAt(jp.IdealTravelTimeSeconds, jp.PrimaryGreenSeconds));
            }

            // 2D geometry helper returns exact integer meters for 3-4-5 triangle (300m, 400m -> 500m)
            Assert.Equal(500, CorridorSegment.DistanceMetersFromCoords(new Vec2(0f, 0f), new Vec2(300f, 400f)));
        }

        [Fact]
        public void TollGantry_ComputesRevenueDynamicCongestionPricingAndDiversion()
        {
            var gantry = new TollGantry(
                gantryId: "bridge_north",
                roadSegmentId: 501L,
                passengerTollMinor: 250L,  // $2.50
                freightTollMinor: 900L,    // $9.00
                maxCongestionMultiplierBp: 20000);

            TollCollectionResult offPeak = gantry.EvaluateTraffic(passengerVehicles: 1000, freightVehicles: 200, currentCongestionBp: 3000);
            TollCollectionResult gridlock = gantry.EvaluateTraffic(passengerVehicles: 1000, freightVehicles: 200, currentCongestionBp: 10000);

            Assert.Equal(10000, offPeak.EffectiveMultiplierBp);
            Assert.Equal(20000, gridlock.EffectiveMultiplierBp);
            Assert.Equal(offPeak.PassengerRevenueMinor + offPeak.FreightRevenueMinor, offPeak.TotalRevenueMinor);
            Assert.True(gridlock.DemandDiversionBp > offPeak.DemandDiversionBp);
            Assert.True(gridlock.TotalRevenueMinor > offPeak.TotalRevenueMinor);
        }

        [Fact]
        public void RoadWorksZone_CapsLocalSpeed_RepairsRoadCondition_AndAutoCompletes()
        {
            var planner = new TrafficControlPlanner();
            planner.SetRoadSpeedOverride(new RoadSpeedOverride(700L, baseSpeedLimitKmh: 60, overrideSpeedLimitKmh: 80));

            // Normal weather, good road -> 80 km/h
            Assert.Equal(80, planner.ComputeEffectiveSpeedLimitKmh(700L, 60, roadConditionBp: 9000, weatherSpeedMultiplierBp: 10000));

            // Add Road Works zone capping speed to 30 km/h and repairing +1000 bp/day toward 9500 bp
            planner.AddOrUpdateRoadWorks(new RoadWorksZone(
                zoneId: "rw_700",
                roadSegmentId: 700L,
                targetConditionBp: 9500,
                repairRateBpPerDay: 1000,
                workZoneSpeedCapKmh: 30,
                dailyMaintenanceCostMinor: 2_000_00L,
                remainingDays: 5));

            Assert.Equal(30, planner.ComputeEffectiveSpeedLimitKmh(700L, 60, roadConditionBp: 7800, weatherSpeedMultiplierBp: 10000));

            var conditions = new Dictionary<long, int> { { 700L, 7800 } };

            RoadWorksStepResult day1 = planner.StepRoadWorksDay(conditions);
            Assert.Equal(1, day1.ActiveZoneCount);
            Assert.Equal(0, day1.CompletedZoneCount);
            Assert.Equal(8800, conditions[700L]);
            Assert.Equal(2_000_00L, day1.TotalDailyCostMinor);

            RoadWorksStepResult day2 = planner.StepRoadWorksDay(conditions);
            Assert.Equal(1, day2.ActiveZoneCount);
            Assert.Equal(1, day2.CompletedZoneCount);
            Assert.Equal(9500, conditions[700L]); // reached target -> auto-completed!
            Assert.False(planner.RoadWorksZones["rw_700"].IsActive);

            // Speed limit restored back to 80 km/h once Road Works completes!
            Assert.Equal(80, planner.ComputeEffectiveSpeedLimitKmh(700L, 60, roadConditionBp: 9500, weatherSpeedMultiplierBp: 10000));
        }

        [Fact]
        public void TrafficControlPlanner_KeyedSaveCodecStrictRoundtrip_AndTamperDetection()
        {
            var planner = new TrafficControlPlanner();
            planner.SetJunctionOverride(new JunctionOverride(101L, JunctionControlMode.Yield, new SignalTimingBounds(10, 40, 3, 1, 60, 15), 1, true));
            planner.SetRoadSpeedOverride(new RoadSpeedOverride(202L, 50, 70, heavyTruckBan: true, busOnlyLane: false));
            planner.AddOrUpdateTollGantry(new TollGantry("g1", 202L, 300L, 1200L, 18000, true));
            planner.AddOrUpdateRoadWorks(new RoadWorksZone("z1", 202L, 9500, 500, 25, 4000, 1000_00L, 4, true));

            byte[] encoded = KeyedSaveCodec.Encode(planner.SaveToBlock());
            string hash = KeyedSaveCodec.ComputeSha256Hex(encoded);

            var restored = new TrafficControlPlanner();
            restored.LoadFromBlock(KeyedSaveCodec.Decode(encoded, SaveReadMode.StrictTagMismatch), SaveReadMode.StrictTagMismatch);

            Assert.Equal(JunctionControlMode.Yield, restored.JunctionOverrides[101L].ControlMode);
            Assert.Equal(15, restored.JunctionOverrides[101L].Timing.PhaseOffsetSeconds);
            Assert.True(restored.SpeedOverrides[202L].HeavyTruckBan);
            Assert.Equal(1200L, restored.TollGantries["g1"].FreightTollMinor);
            Assert.Equal(4, restored.RoadWorksZones["z1"].RemainingDays);
            Assert.Equal(hash, KeyedSaveCodec.ComputeBlockSha256Hex(restored.SaveToBlock()));

            // Defect-injection: tampered payload hash rejected immediately
            byte[] tampered = (byte[])encoded.Clone();
            tampered[tampered.Length - 1] ^= 0x01;
            Assert.Throws<SaveDecodeException>(() => KeyedSaveCodec.Decode(tampered, SaveReadMode.StrictTagMismatch));
        }
    }
}
