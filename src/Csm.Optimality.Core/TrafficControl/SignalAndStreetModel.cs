using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Core.TrafficControl
{
    /// <summary>
    /// Exact 1:1 mirror of CSM's JunctionControl enum values (Burst-safe byte backing).
    /// </summary>
    public enum JunctionControlMode : byte
    {
        Free = 0,
        Stop = 1,
        Light = 2,
        Yield = 3
    }

    /// <summary>
    /// Custom green/red timing bounds and synchronization offset for a signalized junction.
    /// Pure integer seconds, Burst-safe.
    /// </summary>
    public readonly struct SignalTimingBounds
    {
        public int MinGreenSeconds { get; }
        public int MaxGreenSeconds { get; }
        public int YellowSeconds { get; }
        public int AllRedSeconds { get; }
        public int CycleLengthSeconds { get; }
        public int PhaseOffsetSeconds { get; }

        public SignalTimingBounds(
            int minGreenSeconds = 12,
            int maxGreenSeconds = 45,
            int yellowSeconds = 3,
            int allRedSeconds = 1,
            int cycleLengthSeconds = 60,
            int phaseOffsetSeconds = 0)
        {
            MinGreenSeconds = Math.Clamp(minGreenSeconds, 5, 120);
            MaxGreenSeconds = Math.Clamp(maxGreenSeconds, MinGreenSeconds, 240);
            YellowSeconds = Math.Clamp(yellowSeconds, 2, 6);
            AllRedSeconds = Math.Clamp(allRedSeconds, 0, 5);
            int minimumCycle = 2 * (MinGreenSeconds + YellowSeconds + AllRedSeconds);
            CycleLengthSeconds = Math.Max(minimumCycle, Math.Clamp(cycleLengthSeconds, 20, 300));
            int normalizedOffset = phaseOffsetSeconds % CycleLengthSeconds;
            if (normalizedOffset < 0) normalizedOffset += CycleLengthSeconds;
            PhaseOffsetSeconds = normalizedOffset;
        }

        public bool Validate(out string? error)
        {
            if (MinGreenSeconds < 5 || MaxGreenSeconds < MinGreenSeconds)
            {
                error = "Invalid green timing bounds.";
                return false;
            }

            int minimumCycle = 2 * (MinGreenSeconds + YellowSeconds + AllRedSeconds);
            if (CycleLengthSeconds < minimumCycle)
            {
                error = $"CycleLengthSeconds ({CycleLengthSeconds}) must be >= {minimumCycle}.";
                return false;
            }

            if (PhaseOffsetSeconds < 0 || PhaseOffsetSeconds >= CycleLengthSeconds)
            {
                error = "PhaseOffsetSeconds must be in [0, CycleLengthSeconds).";
                return false;
            }

            error = null;
            return true;
        }

        /// <summary>
        /// Deterministic active green state check at simulation second <paramref name="simSecond"/>
        /// for primary corridor axis (axis 0) vs cross street (axis 1).
        /// </summary>
        public bool IsPrimaryAxisGreenAt(long simSecond, int primaryGreenSeconds)
        {
            int clampedGreen = Math.Clamp(primaryGreenSeconds, MinGreenSeconds, Math.Min(MaxGreenSeconds, CycleLengthSeconds - YellowSeconds - AllRedSeconds));
            long shifted = simSecond - PhaseOffsetSeconds;
            long mod = shifted % CycleLengthSeconds;
            if (mod < 0L) mod += CycleLengthSeconds;
            return mod < clampedGreen;
        }

        public SignalTimingBounds WithPhaseOffset(int newOffsetSeconds)
        {
            return new SignalTimingBounds(
                MinGreenSeconds,
                MaxGreenSeconds,
                YellowSeconds,
                AllRedSeconds,
                CycleLengthSeconds,
                newOffsetSeconds);
        }
    }

    public sealed class JunctionOverride
    {
        public long JunctionId { get; }
        public JunctionControlMode ControlMode { get; set; }
        public SignalTimingBounds Timing { get; set; }
        public int PriorityAxisIndex { get; set; }
        public bool TransitSignalPriority { get; set; }

        public JunctionOverride(
            long junctionId,
            JunctionControlMode controlMode,
            SignalTimingBounds? timing = null,
            int priorityAxisIndex = 0,
            bool transitSignalPriority = false)
        {
            JunctionId = junctionId;
            ControlMode = controlMode;
            Timing = timing ?? new SignalTimingBounds();
            PriorityAxisIndex = Math.Clamp(priorityAxisIndex, 0, 3);
            TransitSignalPriority = transitSignalPriority;
        }
    }

    public readonly struct CorridorSegment
    {
        public long FromJunctionId { get; }
        public long ToJunctionId { get; }
        public int DistanceMeters { get; }
        public int TargetSpeedKmh { get; }

        public CorridorSegment(long fromJunctionId, long toJunctionId, int distanceMeters, int targetSpeedKmh)
        {
            FromJunctionId = fromJunctionId;
            ToJunctionId = toJunctionId;
            DistanceMeters = Math.Max(1, distanceMeters);
            TargetSpeedKmh = Math.Clamp(targetSpeedKmh, 10, 140);
        }

        /// <summary>
        /// Computes integer meters between two 2D world positions (float strictly for 2D map geometry).
        /// </summary>
        public static int DistanceMetersFromCoords(Vec2 a, Vec2 b)
        {
            float dx = b.X - a.X;
            float dz = b.Z - a.Z;
            float dist = MathF.Sqrt((dx * dx) + (dz * dz));
            return Math.Max(1, (int)(dist + 0.5f));
        }
    }

    public readonly struct GreenWaveJunctionPlan
    {
        public long JunctionId { get; }
        public int CumulativeDistanceMeters { get; }
        public int IdealTravelTimeSeconds { get; }
        public int PhaseOffsetSeconds { get; }
        public int PrimaryGreenSeconds { get; }

        public GreenWaveJunctionPlan(
            long junctionId,
            int cumulativeDistanceMeters,
            int idealTravelTimeSeconds,
            int phaseOffsetSeconds,
            int primaryGreenSeconds)
        {
            JunctionId = junctionId;
            CumulativeDistanceMeters = cumulativeDistanceMeters;
            IdealTravelTimeSeconds = idealTravelTimeSeconds;
            PhaseOffsetSeconds = phaseOffsetSeconds;
            PrimaryGreenSeconds = primaryGreenSeconds;
        }
    }

    public sealed class GreenWavePlan
    {
        public string CorridorId { get; }
        public int CycleLengthSeconds { get; }
        public int PrimaryGreenSeconds { get; }
        public int BaseOffsetSeconds { get; }
        public int TotalDistanceMeters { get; }
        public int TotalIdealTravelTimeSeconds { get; }
        public int ReverseDirectionSyncBp { get; }
        public IReadOnlyList<GreenWaveJunctionPlan> Junctions { get; }

        public GreenWavePlan(
            string corridorId,
            int cycleLengthSeconds,
            int primaryGreenSeconds,
            int baseOffsetSeconds,
            int totalDistanceMeters,
            int totalIdealTravelTimeSeconds,
            int reverseDirectionSyncBp,
            IReadOnlyList<GreenWaveJunctionPlan> junctions)
        {
            CorridorId = corridorId;
            CycleLengthSeconds = cycleLengthSeconds;
            PrimaryGreenSeconds = primaryGreenSeconds;
            BaseOffsetSeconds = baseOffsetSeconds;
            TotalDistanceMeters = totalDistanceMeters;
            TotalIdealTravelTimeSeconds = totalIdealTravelTimeSeconds;
            ReverseDirectionSyncBp = Math.Clamp(reverseDirectionSyncBp, 0, 10000);
            Junctions = junctions;
        }
    }

    /// <summary>
    /// Computes exact integer arterial Green Wave signal phase offsets from segment distances and
    /// target speeds using millisecond integer accumulation (zero floating-point drift).
    /// </summary>
    public static class GreenWaveCoordinator
    {
        public const int MinCorridorJunctions = 2;
        public const int MaxCorridorJunctions = 12;

        public static GreenWavePlan ComputeCorridorPlan(
            string corridorId,
            IReadOnlyList<CorridorSegment> segments,
            int cycleLengthSeconds,
            int primaryGreenSplitBp = 5500,
            int baseOffsetSeconds = 0)
        {
            if (string.IsNullOrWhiteSpace(corridorId)) throw new ArgumentException("CorridorId required.", nameof(corridorId));
            if (segments == null || segments.Count == 0) throw new ArgumentException("At least one corridor segment is required.", nameof(segments));

            int cycle = Math.Clamp(cycleLengthSeconds, 20, 300);
            int splitBp = Math.Clamp(primaryGreenSplitBp, 2500, 8000);
            int primaryGreen = Math.Max(8, (int)(((long)cycle * splitBp) / 10000L));
            int normalizedBase = baseOffsetSeconds % cycle;
            if (normalizedBase < 0) normalizedBase += cycle;

            var planNodes = new List<GreenWaveJunctionPlan>(segments.Count + 1);
            planNodes.Add(new GreenWaveJunctionPlan(
                junctionId: segments[0].FromJunctionId,
                cumulativeDistanceMeters: 0,
                idealTravelTimeSeconds: 0,
                phaseOffsetSeconds: normalizedBase,
                primaryGreenSeconds: primaryGreen));

            int cumulativeDist = 0;
            long cumulativeMs = 0L;

            for (int i = 0; i < segments.Count; i++)
            {
                CorridorSegment seg = segments[i];
                cumulativeDist += seg.DistanceMeters;

                // Exact integer milliseconds: dist_m / (speed_kmh / 3.6) * 1000 = dist_m * 3600 / speed_kmh
                long segMs = ((long)seg.DistanceMeters * 3600L + (seg.TargetSpeedKmh / 2L)) / seg.TargetSpeedKmh;
                cumulativeMs += segMs;

                int idealSec = (int)((cumulativeMs + 500L) / 1000L);
                int offset = (normalizedBase + idealSec) % cycle;

                planNodes.Add(new GreenWaveJunctionPlan(
                    junctionId: seg.ToJunctionId,
                    cumulativeDistanceMeters: cumulativeDist,
                    idealTravelTimeSeconds: idealSec,
                    phaseOffsetSeconds: offset,
                    primaryGreenSeconds: primaryGreen));
            }

            // Evaluate reverse-direction green band synchronization (how often a reverse vehicle hits green)
            int reverseHits = 0;
            int totalReverseChecks = segments.Count;
            long reverseElapsedMs = 0L;
            int startOffset = planNodes[planNodes.Count - 1].PhaseOffsetSeconds;

            for (int i = segments.Count - 1; i >= 0; i--)
            {
                CorridorSegment seg = segments[i];
                long segMs = ((long)seg.DistanceMeters * 3600L + (seg.TargetSpeedKmh / 2L)) / seg.TargetSpeedKmh;
                reverseElapsedMs += segMs;
                int arrivalSec = startOffset + (int)((reverseElapsedMs + 500L) / 1000L);
                int nodeOffset = planNodes[i].PhaseOffsetSeconds;
                int rel = (arrivalSec - nodeOffset) % cycle;
                if (rel < 0) rel += cycle;
                if (rel < primaryGreen)
                {
                    reverseHits++;
                }
            }

            int reverseSyncBp = totalReverseChecks > 0
                ? (int)(((long)reverseHits * 10000L) / totalReverseChecks)
                : 10000;

            return new GreenWavePlan(
                corridorId: corridorId,
                cycleLengthSeconds: cycle,
                primaryGreenSeconds: primaryGreen,
                baseOffsetSeconds: normalizedBase,
                totalDistanceMeters: cumulativeDist,
                totalIdealTravelTimeSeconds: (int)((cumulativeMs + 500L) / 1000L),
                reverseDirectionSyncBp: reverseSyncBp,
                junctions: planNodes);
        }
    }

    public sealed class RoadSpeedOverride
    {
        public long RoadSegmentId { get; }
        public int BaseSpeedLimitKmh { get; set; }
        public int OverrideSpeedLimitKmh { get; set; }
        public bool HeavyTruckBan { get; set; }
        public bool BusOnlyLane { get; set; }

        public RoadSpeedOverride(
            long roadSegmentId,
            int baseSpeedLimitKmh,
            int overrideSpeedLimitKmh,
            bool heavyTruckBan = false,
            bool busOnlyLane = false)
        {
            RoadSegmentId = roadSegmentId;
            BaseSpeedLimitKmh = Math.Clamp(baseSpeedLimitKmh, 10, 160);
            OverrideSpeedLimitKmh = Math.Clamp(overrideSpeedLimitKmh, 10, 160);
            HeavyTruckBan = heavyTruckBan;
            BusOnlyLane = busOnlyLane;
        }
    }

    public readonly struct TollCollectionResult
    {
        public string GantryId { get; }
        public int EffectivePassengerVolume { get; }
        public int EffectiveFreightVolume { get; }
        public int EffectiveMultiplierBp { get; }
        public long PassengerRevenueMinor { get; }
        public long FreightRevenueMinor { get; }
        public long TotalRevenueMinor { get; }
        public int DemandDiversionBp { get; }

        public TollCollectionResult(
            string gantryId,
            int effectivePassengerVolume,
            int effectiveFreightVolume,
            int effectiveMultiplierBp,
            long passengerRevenueMinor,
            long freightRevenueMinor,
            int demandDiversionBp)
        {
            GantryId = gantryId;
            EffectivePassengerVolume = effectivePassengerVolume;
            EffectiveFreightVolume = effectiveFreightVolume;
            EffectiveMultiplierBp = effectiveMultiplierBp;
            PassengerRevenueMinor = passengerRevenueMinor;
            FreightRevenueMinor = freightRevenueMinor;
            TotalRevenueMinor = passengerRevenueMinor + freightRevenueMinor;
            DemandDiversionBp = demandDiversionBp;
        }
    }

    public sealed class TollGantry
    {
        public string GantryId { get; }
        public long RoadSegmentId { get; }
        public long PassengerTollMinor { get; set; }
        public long FreightTollMinor { get; set; }
        /// <summary>Peak congestion pricing ceiling in bp [10_000, 30_000] (1.0x..3.0x).</summary>
        public int MaxCongestionMultiplierBp { get; set; }
        public bool IsActive { get; set; }

        public TollGantry(
            string gantryId,
            long roadSegmentId,
            long passengerTollMinor,
            long freightTollMinor,
            int maxCongestionMultiplierBp = 15000,
            bool isActive = true)
        {
            GantryId = string.IsNullOrWhiteSpace(gantryId)
                ? throw new ArgumentException("GantryId required.", nameof(gantryId))
                : gantryId;
            RoadSegmentId = roadSegmentId;
            PassengerTollMinor = Math.Max(0L, passengerTollMinor);
            FreightTollMinor = Math.Max(0L, freightTollMinor);
            MaxCongestionMultiplierBp = Math.Clamp(maxCongestionMultiplierBp, 10000, 30000);
            IsActive = isActive;
        }

        /// <summary>
        /// Meters real TrafficNetwork.roadFlows[] scalar into passenger/freight volume and evaluates toll collection.
        /// Zero/negative/NaN flow yields zero toll revenue (no phantom vehicles).
        /// </summary>
        public TollCollectionResult EvaluateMeasuredRoadFlow(float rawRoadFlow, int currentCongestionBp)
        {
            if (!IsActive || float.IsNaN(rawRoadFlow) || float.IsInfinity(rawRoadFlow) || rawRoadFlow <= 0f)
            {
                return new TollCollectionResult(GantryId, 0, 0, 10000, 0L, 0L, 0);
            }

            int totalVehicles = Math.Max(1, (int)Math.Round(rawRoadFlow * 10f));
            int freight = totalVehicles / 6;
            int passenger = totalVehicles - freight;
            return EvaluateTraffic(passenger, freight, currentCongestionBp);
        }

        /// <summary>
        /// Computes exact minor-unit toll revenue (volume * fee) for Budget._.Charge integration,
        /// with optional dynamic congestion pricing and price-elastic volume diversion.
        /// </summary>
        public TollCollectionResult EvaluateTraffic(int passengerVehicles, int freightVehicles, int currentCongestionBp)
        {
            int pVol = Math.Max(0, passengerVehicles);
            int fVol = Math.Max(0, freightVehicles);

            if (!IsActive || (pVol == 0 && fVol == 0))
            {
                return new TollCollectionResult(GantryId, 0, 0, 10000, 0L, 0L, 0);
            }

            int clampedCong = Math.Clamp(currentCongestionBp, 0, 10000);
            int extraCap = MaxCongestionMultiplierBp - 10000;
            // Congestion pricing ramps above 50% congestion
            int effectiveMultBp = clampedCong <= 5000
                ? 10000
                : 10000 + (int)(((long)(clampedCong - 5000) * extraCap) / 5000L);

            long effPassFee = (PassengerTollMinor * effectiveMultBp) / 10000L;
            long effFreightFee = (FreightTollMinor * effectiveMultBp) / 10000L;

            // Mild price elasticity: every 1000 minor units ($10) of passenger toll diverts ~800 bp of discretionary cars (cap 4000 bp)
            int diversionBp = (int)Math.Min(4000L, (effPassFee * 800L) / 1000L);
            int actualPass = (int)(((long)pVol * (10000L - diversionBp)) / 10000L);
            // Freight is less elastic (half diversion rate)
            int freightDiversionBp = diversionBp / 2;
            int actualFreight = (int)(((long)fVol * (10000L - freightDiversionBp)) / 10000L);

            long passRev = (long)actualPass * effPassFee;
            long freightRev = (long)actualFreight * effFreightFee;

            return new TollCollectionResult(
                GantryId,
                actualPass,
                actualFreight,
                effectiveMultBp,
                passRev,
                freightRev,
                diversionBp);
        }
    }

    /// <summary>
    /// Scheduled Corridor Maintenance Speed Cap zone: enforces a temporary speed cap on a corridor
    /// segment via TrafficNetwork.roadSpeedLimits[] / roadDrivingSpeeds[] while repairing road condition daily.
    /// (Renamed from RoadWorksZone to avoid collision with Workshop mod Roadworks.)
    /// </summary>
    public sealed class CorridorMaintenanceCap
    {
        public string ZoneId { get; }
        public long RoadSegmentId { get; }
        public int TargetConditionBp { get; set; }
        public int RepairRateBpPerDay { get; set; }
        public int MaintenanceSpeedCapKmh { get; set; }
        public int LaneCapacityPenaltyBp { get; set; }
        public long DailyMaintenanceCostMinor { get; set; }
        public int RemainingDays { get; set; }
        public bool IsActive { get; set; }

        public CorridorMaintenanceCap(
            string zoneId,
            long roadSegmentId,
            int targetConditionBp = 10000,
            int repairRateBpPerDay = 450,
            int maintenanceSpeedCapKmh = 30,
            int laneCapacityPenaltyBp = 3500,
            long dailyMaintenanceCostMinor = 1_500_00L,
            int remainingDays = 10,
            bool isActive = true)
        {
            ZoneId = string.IsNullOrWhiteSpace(zoneId)
                ? throw new ArgumentException("ZoneId required.", nameof(zoneId))
                : zoneId;
            RoadSegmentId = roadSegmentId;
            TargetConditionBp = Math.Clamp(targetConditionBp, 1000, 10000);
            RepairRateBpPerDay = Math.Clamp(repairRateBpPerDay, 50, 5000);
            MaintenanceSpeedCapKmh = Math.Clamp(maintenanceSpeedCapKmh, 10, 80);
            LaneCapacityPenaltyBp = Math.Clamp(laneCapacityPenaltyBp, 500, 8000);
            DailyMaintenanceCostMinor = Math.Max(0L, dailyMaintenanceCostMinor);
            RemainingDays = Math.Max(0, remainingDays);
            IsActive = isActive && RemainingDays > 0;
        }
    }

    public sealed class CorridorMaintenanceStepResult
    {
        public int ActiveZoneCount { get; }
        public int CompletedZoneCount { get; }
        public long TotalDailyCostMinor { get; }
        public int TotalConditionRepairedBp { get; }

        public CorridorMaintenanceStepResult(
            int activeZoneCount,
            int completedZoneCount,
            long totalDailyCostMinor,
            int totalConditionRepairedBp)
        {
            ActiveZoneCount = activeZoneCount;
            CompletedZoneCount = completedZoneCount;
            TotalDailyCostMinor = totalDailyCostMinor;
            TotalConditionRepairedBp = totalConditionRepairedBp;
        }
    }

    /// <summary>
    /// Central deterministic planner for Mod 5 (Signal &amp; Street Control): Green Wave corridors,
    /// TrafficNetwork speed limits, measured toll gantries, and Corridor Maintenance Speed Cap schedules.
    /// </summary>
    public sealed class TrafficControlPlanner
    {
        private readonly Dictionary<long, JunctionOverride> _junctionOverrides = new Dictionary<long, JunctionOverride>();
        private readonly Dictionary<long, RoadSpeedOverride> _speedOverrides = new Dictionary<long, RoadSpeedOverride>();
        private readonly Dictionary<string, TollGantry> _tollGantries = new Dictionary<string, TollGantry>(StringComparer.Ordinal);
        private readonly Dictionary<string, CorridorMaintenanceCap> _maintenanceCaps = new Dictionary<string, CorridorMaintenanceCap>(StringComparer.Ordinal);

        public IReadOnlyDictionary<long, JunctionOverride> JunctionOverrides => _junctionOverrides;
        public IReadOnlyDictionary<long, RoadSpeedOverride> SpeedOverrides => _speedOverrides;
        public IReadOnlyDictionary<string, TollGantry> TollGantries => _tollGantries;
        public IReadOnlyDictionary<string, CorridorMaintenanceCap> MaintenanceCaps => _maintenanceCaps;

        public void SetJunctionOverride(JunctionOverride junctionOverride)
        {
            if (junctionOverride == null) throw new ArgumentNullException(nameof(junctionOverride));
            _junctionOverrides[junctionOverride.JunctionId] = junctionOverride;
        }

        public bool RemoveJunctionOverride(long junctionId) => _junctionOverrides.Remove(junctionId);

        public void ClearJunctionOverrides() => _junctionOverrides.Clear();

        public void SetRoadSpeedOverride(RoadSpeedOverride speedOverride)
        {
            if (speedOverride == null) throw new ArgumentNullException(nameof(speedOverride));
            _speedOverrides[speedOverride.RoadSegmentId] = speedOverride;
        }

        public bool RemoveRoadSpeedOverride(long roadSegmentId) => _speedOverrides.Remove(roadSegmentId);

        public void AddOrUpdateTollGantry(TollGantry gantry)
        {
            if (gantry == null) throw new ArgumentNullException(nameof(gantry));
            _tollGantries[gantry.GantryId] = gantry;
        }

        public bool RemoveTollGantry(string gantryId) => _tollGantries.Remove(gantryId);

        public void AddOrUpdateMaintenanceCap(CorridorMaintenanceCap cap)
        {
            if (cap == null) throw new ArgumentNullException(nameof(cap));
            _maintenanceCaps[cap.ZoneId] = cap;
        }

        public bool RemoveMaintenanceCap(string zoneId) => _maintenanceCaps.Remove(zoneId);

        /// <summary>
        /// Applies a computed GreenWavePlan onto all junctions along the corridor as synchronized Light overrides.
        /// </summary>
        public void ApplyGreenWavePlan(GreenWavePlan plan, bool transitSignalPriority = false)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));

            for (int i = 0; i < plan.Junctions.Count; i++)
            {
                GreenWaveJunctionPlan jp = plan.Junctions[i];
                int minGreen = Math.Clamp(Math.Min(jp.PrimaryGreenSeconds, 15), 5, 120);
                int maxGreen = Math.Clamp(Math.Max(jp.PrimaryGreenSeconds + 10, minGreen), minGreen, 240);
                var timing = new SignalTimingBounds(
                    minGreenSeconds: minGreen,
                    maxGreenSeconds: maxGreen,
                    yellowSeconds: 3,
                    allRedSeconds: 1,
                    cycleLengthSeconds: plan.CycleLengthSeconds,
                    phaseOffsetSeconds: jp.PhaseOffsetSeconds);

                _junctionOverrides[jp.JunctionId] = new JunctionOverride(
                    junctionId: jp.JunctionId,
                    controlMode: JunctionControlMode.Light,
                    timing: timing,
                    priorityAxisIndex: 0,
                    transitSignalPriority: transitSignalPriority);
            }
        }

        /// <summary>
        /// Computes effective integer road speed limit (km/h) accounting for custom speed overrides,
        /// active Corridor Maintenance Speed Caps, structural RoadConditionBp wear, and weather speed multipliers.
        /// </summary>
        public int ComputeEffectiveSpeedLimitKmh(
            long roadSegmentId,
            int defaultSpeedKmh,
            int roadConditionBp = 10000,
            int weatherSpeedMultiplierBp = 10000)
        {
            int baseSpeed = _speedOverrides.TryGetValue(roadSegmentId, out RoadSpeedOverride? ov) && ov != null
                ? ov.OverrideSpeedLimitKmh
                : Math.Clamp(defaultSpeedKmh, 10, 160);

            // Road condition penalty: below 7000 bp reduces speed linearly down to 60% at 0 condition
            int clampedCond = Math.Clamp(roadConditionBp, 0, 10000);
            int conditionMultBp = clampedCond >= 7000
                ? 10000
                : 6000 + ((clampedCond * 4000) / 7000);

            int weatherMultBp = Math.Clamp(weatherSpeedMultiplierBp, 3500, 11000);

            int effective = (int)(((long)baseSpeed * conditionMultBp * weatherMultBp) / 100_000_000L);

            // Apply active corridor maintenance speed cap on this road segment
            foreach (KeyValuePair<string, CorridorMaintenanceCap> kv in _maintenanceCaps)
            {
                CorridorMaintenanceCap cap = kv.Value;
                if (cap.IsActive && cap.RoadSegmentId == roadSegmentId && cap.MaintenanceSpeedCapKmh < effective)
                {
                    effective = cap.MaintenanceSpeedCapKmh;
                }
            }

            return Math.Clamp(effective, 10, 160);
        }

        /// <summary>
        /// Advances all active Corridor Maintenance Speed Cap zones by one day, repairing road ConditionBp up to
        /// TargetConditionBp and lifting completed speed caps.
        /// </summary>
        public CorridorMaintenanceStepResult StepMaintenanceDay(IDictionary<long, int> roadConditionsBySegment)
        {
            if (roadConditionsBySegment == null) throw new ArgumentNullException(nameof(roadConditionsBySegment));

            var sortedZoneIds = new List<string>(_maintenanceCaps.Keys);
            sortedZoneIds.Sort(StringComparer.Ordinal);

            int activeCount = 0;
            int completedCount = 0;
            long totalCost = 0L;
            int totalRepaired = 0;

            for (int i = 0; i < sortedZoneIds.Count; i++)
            {
                CorridorMaintenanceCap cap = _maintenanceCaps[sortedZoneIds[i]];
                if (!cap.IsActive) continue;

                activeCount++;
                totalCost += cap.DailyMaintenanceCostMinor;

                int currentCond = roadConditionsBySegment.TryGetValue(cap.RoadSegmentId, out int c) ? Math.Clamp(c, 0, 10000) : 5000;
                int nextCond = Math.Min(cap.TargetConditionBp, currentCond + cap.RepairRateBpPerDay);
                int delta = Math.Max(0, nextCond - currentCond);
                roadConditionsBySegment[cap.RoadSegmentId] = nextCond;
                totalRepaired += delta;

                cap.RemainingDays = Math.Max(0, cap.RemainingDays - 1);
                if (nextCond >= cap.TargetConditionBp || cap.RemainingDays == 0)
                {
                    cap.IsActive = false;
                    completedCount++;
                }
            }

            return new CorridorMaintenanceStepResult(activeCount, completedCount, totalCost, totalRepaired);
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);

            var sortedJunctions = new List<long>(_junctionOverrides.Keys);
            sortedJunctions.Sort();
            block.SetInt32("traffic.j.count", sortedJunctions.Count);
            for (int i = 0; i < sortedJunctions.Count; i++)
            {
                JunctionOverride j = _junctionOverrides[sortedJunctions[i]];
                string p = "traffic.j." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(p + "id", j.JunctionId);
                block.SetInt32(p + "mode", (int)j.ControlMode);
                block.SetInt32(p + "min_g", j.Timing.MinGreenSeconds);
                block.SetInt32(p + "max_g", j.Timing.MaxGreenSeconds);
                block.SetInt32(p + "yel", j.Timing.YellowSeconds);
                block.SetInt32(p + "allred", j.Timing.AllRedSeconds);
                block.SetInt32(p + "cycle", j.Timing.CycleLengthSeconds);
                block.SetInt32(p + "offset", j.Timing.PhaseOffsetSeconds);
                block.SetInt32(p + "prio", j.PriorityAxisIndex);
                block.SetBool(p + "tsp", j.TransitSignalPriority);
            }

            var sortedRoads = new List<long>(_speedOverrides.Keys);
            sortedRoads.Sort();
            block.SetInt32("traffic.s.count", sortedRoads.Count);
            for (int i = 0; i < sortedRoads.Count; i++)
            {
                RoadSpeedOverride s = _speedOverrides[sortedRoads[i]];
                string p = "traffic.s." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(p + "id", s.RoadSegmentId);
                block.SetInt32(p + "base", s.BaseSpeedLimitKmh);
                block.SetInt32(p + "over", s.OverrideSpeedLimitKmh);
                block.SetBool(p + "notruck", s.HeavyTruckBan);
                block.SetBool(p + "bus", s.BusOnlyLane);
            }

            var sortedTolls = new List<string>(_tollGantries.Keys);
            sortedTolls.Sort(StringComparer.Ordinal);
            block.SetInt32("traffic.t.count", sortedTolls.Count);
            for (int i = 0; i < sortedTolls.Count; i++)
            {
                TollGantry t = _tollGantries[sortedTolls[i]];
                string p = "traffic.t." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetString(p + "id", t.GantryId);
                block.SetInt64(p + "road", t.RoadSegmentId);
                block.SetInt64(p + "p_fee", t.PassengerTollMinor);
                block.SetInt64(p + "f_fee", t.FreightTollMinor);
                block.SetInt32(p + "max_m", t.MaxCongestionMultiplierBp);
                block.SetBool(p + "active", t.IsActive);
            }

            var sortedZones = new List<string>(_maintenanceCaps.Keys);
            sortedZones.Sort(StringComparer.Ordinal);
            block.SetInt32("traffic.w.count", sortedZones.Count);
            for (int i = 0; i < sortedZones.Count; i++)
            {
                CorridorMaintenanceCap w = _maintenanceCaps[sortedZones[i]];
                string p = "traffic.w." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetString(p + "id", w.ZoneId);
                block.SetInt64(p + "road", w.RoadSegmentId);
                block.SetInt32(p + "target", w.TargetConditionBp);
                block.SetInt32(p + "rate", w.RepairRateBpPerDay);
                block.SetInt32(p + "cap", w.MaintenanceSpeedCapKmh);
                block.SetInt32(p + "pen", w.LaneCapacityPenaltyBp);
                block.SetInt64(p + "cost", w.DailyMaintenanceCostMinor);
                block.SetInt32(p + "days", w.RemainingDays);
                block.SetBool(p + "active", w.IsActive);
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                "traffic.j.count",
                "traffic.s.count",
                "traffic.t.count",
                "traffic.w.count"
            };
            block.ValidateKnownKeys(
                knownExactKeys,
                new string[] { "traffic.j.", "traffic.s.", "traffic.t.", "traffic.w." },
                mode);

            _junctionOverrides.Clear();
            if (block.TryGetInt32("traffic.j.count", out int jCount, mode) && jCount > 0)
            {
                for (int i = 0; i < jCount; i++)
                {
                    string p = "traffic.j." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetInt64(p + "id", out long id, mode)) continue;
                    block.TryGetInt32(p + "mode", out int modeRaw, mode);
                    block.TryGetInt32(p + "min_g", out int minG, mode);
                    block.TryGetInt32(p + "max_g", out int maxG, mode);
                    block.TryGetInt32(p + "yel", out int yel, mode);
                    block.TryGetInt32(p + "allred", out int allRed, mode);
                    block.TryGetInt32(p + "cycle", out int cycle, mode);
                    block.TryGetInt32(p + "offset", out int offset, mode);
                    block.TryGetInt32(p + "prio", out int prio, mode);
                    block.TryGetBool(p + "tsp", out bool tsp, mode);

                    JunctionControlMode jMode = Enum.IsDefined(typeof(JunctionControlMode), (byte)modeRaw)
                        ? (JunctionControlMode)(byte)modeRaw
                        : JunctionControlMode.Free;

                    var timing = new SignalTimingBounds(minG, maxG, yel, allRed, cycle, offset);
                    _junctionOverrides[id] = new JunctionOverride(id, jMode, timing, prio, tsp);
                }
            }

            _speedOverrides.Clear();
            if (block.TryGetInt32("traffic.s.count", out int sCount, mode) && sCount > 0)
            {
                for (int i = 0; i < sCount; i++)
                {
                    string p = "traffic.s." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetInt64(p + "id", out long id, mode)) continue;
                    block.TryGetInt32(p + "base", out int baseSpd, mode);
                    block.TryGetInt32(p + "over", out int overSpd, mode);
                    block.TryGetBool(p + "notruck", out bool noTruck, mode);
                    block.TryGetBool(p + "bus", out bool busOnly, mode);
                    _speedOverrides[id] = new RoadSpeedOverride(id, baseSpd, overSpd, noTruck, busOnly);
                }
            }

            _tollGantries.Clear();
            if (block.TryGetInt32("traffic.t.count", out int tCount, mode) && tCount > 0)
            {
                for (int i = 0; i < tCount; i++)
                {
                    string p = "traffic.t." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetString(p + "id", out string id, mode) || string.IsNullOrWhiteSpace(id)) continue;
                    block.TryGetInt64(p + "road", out long road, mode);
                    block.TryGetInt64(p + "p_fee", out long pFee, mode);
                    block.TryGetInt64(p + "f_fee", out long fFee, mode);
                    block.TryGetInt32(p + "max_m", out int maxM, mode);
                    block.TryGetBool(p + "active", out bool active, mode);
                    _tollGantries[id] = new TollGantry(id, road, pFee, fFee, maxM, active);
                }
            }

            _maintenanceCaps.Clear();
            if (block.TryGetInt32("traffic.w.count", out int wCount, mode) && wCount > 0)
            {
                for (int i = 0; i < wCount; i++)
                {
                    string p = "traffic.w." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetString(p + "id", out string id, mode) || string.IsNullOrWhiteSpace(id)) continue;
                    block.TryGetInt64(p + "road", out long road, mode);
                    block.TryGetInt32(p + "target", out int target, mode);
                    block.TryGetInt32(p + "rate", out int rate, mode);
                    block.TryGetInt32(p + "cap", out int cap, mode);
                    block.TryGetInt32(p + "pen", out int pen, mode);
                    block.TryGetInt64(p + "cost", out long cost, mode);
                    block.TryGetInt32(p + "days", out int days, mode);
                    block.TryGetBool(p + "active", out bool active, mode);
                    _maintenanceCaps[id] = new CorridorMaintenanceCap(id, road, target, rate, cap, pen, cost, days, active);
                }
            }
        }
    }
}
