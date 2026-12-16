using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.Logistics
{
    /// <summary>
    /// Six physical outside-connection Point-of-Interest modes linking the city to external trade and commuter networks.
    /// </summary>
    public enum OutsideConnectionMode
    {
        HighwayCustoms = 0,
        PedBikeBorderGate = 1,
        ShorelineHarbor = 2,
        HeavyRailPortal = 3,
        SubwayBorderPortal = 4,
        AirspaceCargoGateway = 5
    }

    public enum OutsideTripCategory
    {
        Freight = 0,
        Commuter = 1,
        ShipSchedule = 2,
        AirSchedule = 3
    }

    public enum OutsideCommuteMode
    {
        None = 0,
        Car = 1,
        Walker = 2,
        Bike = 3,
        Train = 4,
        Ship = 5,
        Air = 6
    }

    public sealed class OutsideModeProfile
    {
        public OutsideConnectionMode Mode { get; }
        public bool SupportsFreight { get; }
        public bool SupportsCar { get; }
        public bool SupportsWalker { get; }
        public bool SupportsBike { get; }
        public bool SupportsTrain { get; }
        public bool SupportsShipSchedule { get; }
        public bool SupportsAirSchedule { get; }
        public bool SupportsGuestWorkers { get; }
        public long DefaultDailyFreightCapacityUnits { get; }
        public int DefaultDailyPassengerCapacity { get; }
        public int DefaultTariffRateBp { get; }
        public int DefaultScheduleIntervalMinutes { get; }
        public OutsideCommuteMode DefaultCommuteMode { get; }
        public string DefaultFreightTag { get; }

        public OutsideModeProfile(
            OutsideConnectionMode mode,
            bool supportsFreight,
            bool supportsCar,
            bool supportsWalker,
            bool supportsBike,
            bool supportsTrain,
            bool supportsShipSchedule,
            bool supportsAirSchedule,
            bool supportsGuestWorkers,
            long defaultDailyFreightCapacityUnits,
            int defaultDailyPassengerCapacity,
            int defaultTariffRateBp,
            int defaultScheduleIntervalMinutes,
            OutsideCommuteMode defaultCommuteMode,
            string defaultFreightTag)
        {
            Mode = mode;
            SupportsFreight = supportsFreight;
            SupportsCar = supportsCar;
            SupportsWalker = supportsWalker;
            SupportsBike = supportsBike;
            SupportsTrain = supportsTrain;
            SupportsShipSchedule = supportsShipSchedule;
            SupportsAirSchedule = supportsAirSchedule;
            SupportsGuestWorkers = supportsGuestWorkers;
            DefaultDailyFreightCapacityUnits = defaultDailyFreightCapacityUnits;
            DefaultDailyPassengerCapacity = defaultDailyPassengerCapacity;
            DefaultTariffRateBp = defaultTariffRateBp;
            DefaultScheduleIntervalMinutes = defaultScheduleIntervalMinutes;
            DefaultCommuteMode = defaultCommuteMode;
            DefaultFreightTag = defaultFreightTag;
        }

        public bool SupportsCommuteMode(OutsideCommuteMode commuteMode)
        {
            switch (commuteMode)
            {
                case OutsideCommuteMode.Car:
                    return SupportsCar;
                case OutsideCommuteMode.Walker:
                    return SupportsWalker;
                case OutsideCommuteMode.Bike:
                    return SupportsBike;
                case OutsideCommuteMode.Train:
                    return SupportsTrain;
                case OutsideCommuteMode.Ship:
                    return SupportsShipSchedule;
                case OutsideCommuteMode.Air:
                    return SupportsAirSchedule;
                default:
                    return false;
            }
        }
    }

    public static class OutsideConnectionCatalog
    {
        public const int ModeCount = 6;

        private static readonly OutsideModeProfile[] Profiles = BuildProfiles();

        private static OutsideModeProfile[] BuildProfiles()
        {
            var arr = new OutsideModeProfile[ModeCount];
            arr[(int)OutsideConnectionMode.HighwayCustoms] = new OutsideModeProfile(
                OutsideConnectionMode.HighwayCustoms,
                supportsFreight: true,
                supportsCar: true,
                supportsWalker: false,
                supportsBike: false,
                supportsTrain: false,
                supportsShipSchedule: false,
                supportsAirSchedule: false,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 1200L,
                defaultDailyPassengerCapacity: 2400,
                defaultTariffRateBp: 500,
                defaultScheduleIntervalMinutes: 0,
                defaultCommuteMode: OutsideCommuteMode.Car,
                defaultFreightTag: OutsideConnectionsEngine.TagFreightTruck);

            arr[(int)OutsideConnectionMode.PedBikeBorderGate] = new OutsideModeProfile(
                OutsideConnectionMode.PedBikeBorderGate,
                supportsFreight: false,
                supportsCar: false,
                supportsWalker: true,
                supportsBike: true,
                supportsTrain: false,
                supportsShipSchedule: false,
                supportsAirSchedule: false,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 0L,
                defaultDailyPassengerCapacity: 1600,
                defaultTariffRateBp: 0,
                defaultScheduleIntervalMinutes: 0,
                defaultCommuteMode: OutsideCommuteMode.Walker,
                defaultFreightTag: string.Empty);

            arr[(int)OutsideConnectionMode.ShorelineHarbor] = new OutsideModeProfile(
                OutsideConnectionMode.ShorelineHarbor,
                supportsFreight: true,
                supportsCar: false,
                supportsWalker: true,
                supportsBike: false,
                supportsTrain: false,
                supportsShipSchedule: true,
                supportsAirSchedule: false,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 4000L,
                defaultDailyPassengerCapacity: 1200,
                defaultTariffRateBp: 400,
                defaultScheduleIntervalMinutes: 180,
                defaultCommuteMode: OutsideCommuteMode.Ship,
                defaultFreightTag: OutsideConnectionsEngine.TagScheduleShip);

            arr[(int)OutsideConnectionMode.HeavyRailPortal] = new OutsideModeProfile(
                OutsideConnectionMode.HeavyRailPortal,
                supportsFreight: true,
                supportsCar: false,
                supportsWalker: false,
                supportsBike: false,
                supportsTrain: true,
                supportsShipSchedule: false,
                supportsAirSchedule: false,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 3200L,
                defaultDailyPassengerCapacity: 3000,
                defaultTariffRateBp: 350,
                defaultScheduleIntervalMinutes: 60,
                defaultCommuteMode: OutsideCommuteMode.Train,
                defaultFreightTag: OutsideConnectionsEngine.TagFreightRail);

            arr[(int)OutsideConnectionMode.SubwayBorderPortal] = new OutsideModeProfile(
                OutsideConnectionMode.SubwayBorderPortal,
                supportsFreight: false,
                supportsCar: false,
                supportsWalker: false,
                supportsBike: false,
                supportsTrain: true,
                supportsShipSchedule: false,
                supportsAirSchedule: false,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 0L,
                defaultDailyPassengerCapacity: 6000,
                defaultTariffRateBp: 0,
                defaultScheduleIntervalMinutes: 10,
                defaultCommuteMode: OutsideCommuteMode.Train,
                defaultFreightTag: string.Empty);

            arr[(int)OutsideConnectionMode.AirspaceCargoGateway] = new OutsideModeProfile(
                OutsideConnectionMode.AirspaceCargoGateway,
                supportsFreight: true,
                supportsCar: false,
                supportsWalker: false,
                supportsBike: false,
                supportsTrain: false,
                supportsShipSchedule: false,
                supportsAirSchedule: true,
                supportsGuestWorkers: true,
                defaultDailyFreightCapacityUnits: 800L,
                defaultDailyPassengerCapacity: 1500,
                defaultTariffRateBp: 650,
                defaultScheduleIntervalMinutes: 120,
                defaultCommuteMode: OutsideCommuteMode.Air,
                defaultFreightTag: OutsideConnectionsEngine.TagScheduleAir);

            return arr;
        }

        public static OutsideModeProfile GetProfile(OutsideConnectionMode mode)
        {
            int idx = (int)mode;
            if (idx < 0 || idx >= ModeCount)
            {
                throw new ArgumentOutOfRangeException(nameof(mode));
            }

            return Profiles[idx];
        }

        public static string GetCommuteTag(OutsideCommuteMode commuteMode)
        {
            switch (commuteMode)
            {
                case OutsideCommuteMode.Car:
                    return OutsideConnectionsEngine.TagCommuteCar;
                case OutsideCommuteMode.Walker:
                    return OutsideConnectionsEngine.TagCommuteWalker;
                case OutsideCommuteMode.Bike:
                    return OutsideConnectionsEngine.TagCommuteBike;
                case OutsideCommuteMode.Train:
                    return OutsideConnectionsEngine.TagCommuteTrain;
                case OutsideCommuteMode.Ship:
                    return OutsideConnectionsEngine.TagScheduleShip;
                case OutsideCommuteMode.Air:
                    return OutsideConnectionsEngine.TagScheduleAir;
                default:
                    return string.Empty;
            }
        }
    }

    public sealed class OutsideConnectionPoi
    {
        private readonly long[] _importedUnitsByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _exportedUnitsByGood = new long[LogisticsCatalog.GoodCount];

        public int PoiId { get; }
        public string Label { get; set; }
        public OutsideConnectionMode Mode { get; }
        public float BorderX { get; set; }
        public float BorderZ { get; set; }
        public int RoadNodeId { get; set; } = -1;
        public long DailyFreightCapacityUnits { get; set; }
        public int DailyPassengerCapacity { get; set; }
        public int TariffRateBp { get; set; }
        public int GuestWorkerQuota { get; set; }
        public int ActiveGuestWorkers { get; internal set; }
        public bool IsEnabled { get; set; } = true;

        public long DailyFreightUsedUnits { get; internal set; }
        public int DailyPassengerUsed { get; internal set; }

        public long CumulativeImportGrossSpendMinor { get; internal set; }
        public long CumulativeTariffRevenueMinor { get; internal set; }
        public long CumulativeExportRevenueMinor { get; internal set; }
        public int LastScheduleSlotIndex { get; internal set; } = -1;

        public long RemainingDailyFreightCapacity => IsEnabled
            ? Math.Max(0L, DailyFreightCapacityUnits - DailyFreightUsedUnits)
            : 0L;

        public int RemainingDailyPassengerCapacity => IsEnabled
            ? Math.Max(0, DailyPassengerCapacity - DailyPassengerUsed)
            : 0;

        public long TotalImportedUnits
        {
            get
            {
                long sum = 0L;
                for (int i = 0; i < _importedUnitsByGood.Length; i++)
                {
                    sum += _importedUnitsByGood[i];
                }

                return sum;
            }
        }

        public long TotalExportedUnits
        {
            get
            {
                long sum = 0L;
                for (int i = 0; i < _exportedUnitsByGood.Length; i++)
                {
                    sum += _exportedUnitsByGood[i];
                }

                return sum;
            }
        }

        public OutsideConnectionPoi(
            int poiId,
            string label,
            OutsideConnectionMode mode,
            float borderX,
            float borderZ,
            long? dailyFreightCapacityUnits = null,
            int? dailyPassengerCapacity = null,
            int? tariffRateBp = null,
            int guestWorkerQuota = 0,
            bool isEnabled = true,
            int roadNodeId = -1)
        {
            if (poiId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(poiId), "POI id must be positive.");
            }

            OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(mode);

            PoiId = poiId;
            Label = string.IsNullOrWhiteSpace(label) ? $"{mode} #{poiId}" : label;
            Mode = mode;
            BorderX = borderX;
            BorderZ = borderZ;
            RoadNodeId = roadNodeId;
            DailyFreightCapacityUnits = profile.SupportsFreight
                ? Math.Max(0L, dailyFreightCapacityUnits ?? profile.DefaultDailyFreightCapacityUnits)
                : 0L;
            DailyPassengerCapacity = Math.Max(0, dailyPassengerCapacity ?? profile.DefaultDailyPassengerCapacity);
            TariffRateBp = Math.Clamp(tariffRateBp ?? profile.DefaultTariffRateBp, 0, 10000);
            GuestWorkerQuota = Math.Max(0, guestWorkerQuota);
            IsEnabled = isEnabled;
        }

        public long GetImportedUnits(LogisticsGood good)
        {
            return _importedUnitsByGood[(int)good];
        }

        public long GetExportedUnits(LogisticsGood good)
        {
            return _exportedUnitsByGood[(int)good];
        }

        internal void AddImportedUnits(LogisticsGood good, long units)
        {
            _importedUnitsByGood[(int)good] += units;
        }

        internal void AddExportedUnits(LogisticsGood good, long units)
        {
            _exportedUnitsByGood[(int)good] += units;
        }

        internal void SetRestoredGoodFlow(LogisticsGood good, long importedUnits, long exportedUnits)
        {
            _importedUnitsByGood[(int)good] = Math.Max(0L, importedUnits);
            _exportedUnitsByGood[(int)good] = Math.Max(0L, exportedUnits);
        }
    }

    public sealed class OutsideTripDescriptor
    {
        public long TripId { get; }
        public int PoiId { get; }
        public OutsideConnectionMode PoiMode { get; }
        public int AgentType { get; }
        public OutsideTripCategory Category { get; }
        public OutsideCommuteMode CommuteMode { get; }
        public string CommuteTag { get; }
        public LogisticsGood? Good { get; }
        public long CargoUnits { get; }
        public int PassengerCount { get; }
        public bool IsImport { get; }
        public bool IsExport { get; }
        public bool IsGuestWorker { get; }
        public int TargetLotId { get; }
        public float OriginX { get; }
        public float OriginZ { get; }
        public float TargetX { get; }
        public float TargetZ { get; }
        public int ScheduledMinuteOfDay { get; }
        public long GrossCargoValueMinor { get; }
        public long TariffRevenueMinor { get; }
        public long CreatedTick { get; }

        public OutsideTripDescriptor(
            long tripId,
            int poiId,
            OutsideConnectionMode poiMode,
            int agentType,
            OutsideTripCategory category,
            OutsideCommuteMode commuteMode,
            string commuteTag,
            LogisticsGood? good,
            long cargoUnits,
            int passengerCount,
            bool isImport,
            bool isExport,
            bool isGuestWorker,
            int targetLotId,
            float originX,
            float originZ,
            float targetX,
            float targetZ,
            int scheduledMinuteOfDay,
            long grossCargoValueMinor,
            long tariffRevenueMinor,
            long createdTick)
        {
            TripId = tripId;
            PoiId = poiId;
            PoiMode = poiMode;
            AgentType = agentType;
            Category = category;
            CommuteMode = commuteMode;
            CommuteTag = commuteTag ?? string.Empty;
            Good = good;
            CargoUnits = Math.Max(0L, cargoUnits);
            PassengerCount = Math.Max(0, passengerCount);
            IsImport = isImport;
            IsExport = isExport;
            IsGuestWorker = isGuestWorker;
            TargetLotId = targetLotId;
            OriginX = originX;
            OriginZ = originZ;
            TargetX = targetX;
            TargetZ = targetZ;
            ScheduledMinuteOfDay = scheduledMinuteOfDay;
            GrossCargoValueMinor = Math.Max(0L, grossCargoValueMinor);
            TariffRevenueMinor = Math.Max(0L, tariffRevenueMinor);
            CreatedTick = createdTick;
        }
    }

    public sealed class OutsideFlowOutcome
    {
        public bool Accepted { get; }
        public int PoiId { get; }
        public long AcceptedUnits { get; }
        public long RejectedUnits { get; }
        public int AcceptedPassengers { get; }
        public int RejectedPassengers { get; }
        public long GrossValueMinor { get; }
        public long TariffRevenueMinor { get; }
        public long LandedCostMinor { get; }
        public string RejectionReason { get; }
        public OutsideTripDescriptor? SpawnedTrip { get; }

        public OutsideFlowOutcome(
            bool accepted,
            int poiId,
            long acceptedUnits,
            long rejectedUnits,
            int acceptedPassengers,
            int rejectedPassengers,
            long grossValueMinor,
            long tariffRevenueMinor,
            long landedCostMinor,
            string rejectionReason,
            OutsideTripDescriptor? spawnedTrip)
        {
            Accepted = accepted;
            PoiId = poiId;
            AcceptedUnits = acceptedUnits;
            RejectedUnits = rejectedUnits;
            AcceptedPassengers = acceptedPassengers;
            RejectedPassengers = rejectedPassengers;
            GrossValueMinor = grossValueMinor;
            TariffRevenueMinor = tariffRevenueMinor;
            LandedCostMinor = landedCostMinor;
            RejectionReason = rejectionReason ?? string.Empty;
            SpawnedTrip = spawnedTrip;
        }

        public static OutsideFlowOutcome Rejected(int poiId, long units, int passengers, string reason)
        {
            return new OutsideFlowOutcome(
                false,
                poiId,
                0L,
                Math.Max(0L, units),
                0,
                Math.Max(0, passengers),
                0L,
                0L,
                0L,
                reason,
                null);
        }
    }

    public sealed class GuestWorkerAllocationResult
    {
        public int InitialLaborDeficit { get; }
        public int TotalActiveGuestWorkers { get; }
        public int RemainingLaborDeficit { get; }
        public long GrossMonthlyWagesMinor { get; }
        public long RemittanceOutflowMinor { get; }
        public long PayrollTaxRevenueMinor { get; }
        public IReadOnlyDictionary<int, int> AssignedByPoi { get; }
        public IReadOnlyList<OutsideTripDescriptor> SpawnedTrips { get; }

        public GuestWorkerAllocationResult(
            int initialLaborDeficit,
            int totalActiveGuestWorkers,
            int remainingLaborDeficit,
            long grossMonthlyWagesMinor,
            long remittanceOutflowMinor,
            long payrollTaxRevenueMinor,
            IReadOnlyDictionary<int, int> assignedByPoi,
            IReadOnlyList<OutsideTripDescriptor> spawnedTrips)
        {
            InitialLaborDeficit = initialLaborDeficit;
            TotalActiveGuestWorkers = totalActiveGuestWorkers;
            RemainingLaborDeficit = remainingLaborDeficit;
            GrossMonthlyWagesMinor = grossMonthlyWagesMinor;
            RemittanceOutflowMinor = remittanceOutflowMinor;
            PayrollTaxRevenueMinor = payrollTaxRevenueMinor;
            AssignedByPoi = assignedByPoi;
            SpawnedTrips = spawnedTrips;
        }
    }

    /// <summary>
    /// Models 6-mode physical outside connection POIs, tariffed commodity flows, foreign guest-worker quotas,
    /// deterministic spawned freight/commuter/ship/air trip descriptors, conserved accounting, and KeyedSaveCodec persistence.
    /// </summary>
    public sealed class OutsideConnectionsEngine
    {
        public const int FreightAgentType = 10;
        public const int CommuterAgentType = 1;
        public const int ShipScheduleAgentType = 11;
        public const int AirScheduleAgentType = 12;

        public const string TagCommuteCar = "Commute.Car";
        public const string TagCommuteWalker = "Commute.Walker";
        public const string TagCommuteBike = "Commute.Bike";
        public const string TagCommuteTrain = "Commute.Train";
        public const string TagFreightTruck = "Freight.Truck";
        public const string TagFreightRail = "Freight.Rail";
        public const string TagScheduleShip = "Schedule.Ship";
        public const string TagScheduleAir = "Schedule.Air";

        private static readonly HashSet<string> KnownExactKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "oc.tick",
            "oc.day",
            "oc.next_trip_id",
            "oc.completed_trips",
            "oc.imp_spend",
            "oc.tariff_rev",
            "oc.exp_rev",
            "oc.gw_wages",
            "oc.gw_remit",
            "oc.gw_tax",
            "oc.active_gw",
            "oc.poi_count",
            "oc.trp_count"
        };

        private static readonly string[] KnownPrefixes =
        {
            "oc.g.",
            "oc.poi.",
            "oc.trp."
        };

        private readonly SortedDictionary<int, OutsideConnectionPoi> _pois = new SortedDictionary<int, OutsideConnectionPoi>();
        private readonly List<OutsideTripDescriptor> _activeTrips = new List<OutsideTripDescriptor>();
        private readonly long[] _totalImportedByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _deliveredImportByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _escrowImportByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _totalExportedByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _completedExportByGood = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _escrowExportByGood = new long[LogisticsCatalog.GoodCount];

        public long TickIndex { get; private set; }
        public long CurrentDayIndex { get; private set; }
        public long NextTripId { get; private set; } = 1L;
        public long CompletedTripsCount { get; private set; }

        public long CumulativeImportGrossSpendMinor { get; private set; }
        public long CumulativeTariffRevenueMinor { get; private set; }
        public long CumulativeExportRevenueMinor { get; private set; }
        public long CumulativeGuestWorkerWagesMinor { get; private set; }
        public long CumulativeGuestWorkerRemittanceMinor { get; private set; }
        public long CumulativeGuestWorkerTaxMinor { get; private set; }
        public int TotalActiveGuestWorkers { get; private set; }

        public IReadOnlyDictionary<int, OutsideConnectionPoi> Pois => _pois;
        public IReadOnlyList<OutsideTripDescriptor> ActiveTrips => _activeTrips;

        public void Clear()
        {
            _pois.Clear();
            _activeTrips.Clear();
            Array.Clear(_totalImportedByGood, 0, _totalImportedByGood.Length);
            Array.Clear(_deliveredImportByGood, 0, _deliveredImportByGood.Length);
            Array.Clear(_escrowImportByGood, 0, _escrowImportByGood.Length);
            Array.Clear(_totalExportedByGood, 0, _totalExportedByGood.Length);
            Array.Clear(_completedExportByGood, 0, _completedExportByGood.Length);
            Array.Clear(_escrowExportByGood, 0, _escrowExportByGood.Length);
            TickIndex = 0L;
            CurrentDayIndex = 0L;
            NextTripId = 1L;
            CompletedTripsCount = 0L;
            CumulativeImportGrossSpendMinor = 0L;
            CumulativeTariffRevenueMinor = 0L;
            CumulativeExportRevenueMinor = 0L;
            CumulativeGuestWorkerWagesMinor = 0L;
            CumulativeGuestWorkerRemittanceMinor = 0L;
            CumulativeGuestWorkerTaxMinor = 0L;
            TotalActiveGuestWorkers = 0;
        }

        public OutsideConnectionPoi RegisterOrUpdatePoi(OutsideConnectionPoi poi)
        {
            if (poi == null)
            {
                throw new ArgumentNullException(nameof(poi));
            }

            _pois[poi.PoiId] = poi;
            RecomputeActiveGuestWorkersTotal();
            return poi;
        }

        public bool TryGetPoi(int poiId, out OutsideConnectionPoi? poi)
        {
            return _pois.TryGetValue(poiId, out poi);
        }

        public bool SetPoiEnabled(int poiId, bool enabled)
        {
            if (!_pois.TryGetValue(poiId, out OutsideConnectionPoi? poi))
            {
                return false;
            }

            poi.IsEnabled = enabled;
            if (!enabled)
            {
                poi.ActiveGuestWorkers = 0;
            }

            RecomputeActiveGuestWorkersTotal();
            return true;
        }

        public void BeginNewDay()
        {
            CurrentDayIndex++;
            foreach (OutsideConnectionPoi poi in _pois.Values)
            {
                poi.DailyFreightUsedUnits = 0L;
                poi.DailyPassengerUsed = 0;
                poi.LastScheduleSlotIndex = -1;
            }
        }

        public long GetTotalImportedUnits(LogisticsGood good) => _totalImportedByGood[(int)good];
        public long GetDeliveredImportUnits(LogisticsGood good) => _deliveredImportByGood[(int)good];
        public long GetEscrowImportUnits(LogisticsGood good) => _escrowImportByGood[(int)good];
        public long GetTotalExportedUnits(LogisticsGood good) => _totalExportedByGood[(int)good];
        public long GetCompletedExportUnits(LogisticsGood good) => _completedExportByGood[(int)good];
        public long GetEscrowExportUnits(LogisticsGood good) => _escrowExportByGood[(int)good];

        public long GetNetExternalInflowUnits(LogisticsGood good)
        {
            int idx = (int)good;
            return _totalImportedByGood[idx] - _totalExportedByGood[idx];
        }

        public OutsideFlowOutcome RequestImport(
            int poiId,
            LogisticsGood good,
            long requestedUnits,
            int targetLotId,
            float targetX,
            float targetZ,
            long? unitPriceMinorOverride = null,
            int minuteOfDay = -1)
        {
            if (requestedUnits <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, 0, "Requested units must be positive.");
            }

            if (!_pois.TryGetValue(poiId, out OutsideConnectionPoi? poi))
            {
                return OutsideFlowOutcome.Rejected(poiId, requestedUnits, 0, "Unknown POI.");
            }

            if (!poi.IsEnabled)
            {
                return OutsideFlowOutcome.Rejected(poiId, requestedUnits, 0, "POI is disabled.");
            }

            OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(poi.Mode);
            if (!profile.SupportsFreight || poi.DailyFreightCapacityUnits <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, requestedUnits, 0, $"POI mode {poi.Mode} does not carry freight.");
            }

            long remaining = poi.RemainingDailyFreightCapacity;
            if (remaining <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, requestedUnits, 0, "Daily freight capacity exhausted.");
            }

            long accepted = Math.Min(requestedUnits, remaining);
            long rejected = requestedUnits - accepted;
            long unitPrice = Math.Max(1L, unitPriceMinorOverride ?? LogisticsCatalog.GetSpec(good).BaseUnitPriceMinor);
            long grossMinor = accepted * unitPrice;
            long tariffMinor = (grossMinor * poi.TariffRateBp) / 10000L;
            long landedMinor = grossMinor + tariffMinor;

            poi.DailyFreightUsedUnits += accepted;
            poi.AddImportedUnits(good, accepted);
            poi.CumulativeImportGrossSpendMinor += grossMinor;
            poi.CumulativeTariffRevenueMinor += tariffMinor;

            int gIdx = (int)good;
            _totalImportedByGood[gIdx] += accepted;
            _escrowImportByGood[gIdx] += accepted;
            CumulativeImportGrossSpendMinor += grossMinor;
            CumulativeTariffRevenueMinor += tariffMinor;

            OutsideTripCategory cat = ResolveFreightCategory(poi.Mode);
            OutsideCommuteMode cMode = ResolveFreightCommuteMode(poi.Mode);
            int scheduledMinute = ResolveScheduledMinute(profile, minuteOfDay);

            var trip = new OutsideTripDescriptor(
                NextTripId++,
                poi.PoiId,
                poi.Mode,
                FreightAgentType,
                cat,
                cMode,
                profile.DefaultFreightTag,
                good,
                accepted,
                0,
                isImport: true,
                isExport: false,
                isGuestWorker: false,
                targetLotId,
                poi.BorderX,
                poi.BorderZ,
                targetX,
                targetZ,
                scheduledMinute,
                grossMinor,
                tariffMinor,
                TickIndex);

            _activeTrips.Add(trip);

            return new OutsideFlowOutcome(
                true,
                poi.PoiId,
                accepted,
                rejected,
                0,
                0,
                grossMinor,
                tariffMinor,
                landedMinor,
                rejected > 0L ? "Partially capped by daily freight capacity." : string.Empty,
                trip);
        }

        public OutsideFlowOutcome RequestExport(
            int poiId,
            LogisticsGood good,
            long availableUnits,
            int sourceLotId,
            float sourceX,
            float sourceZ,
            long? unitPriceMinorOverride = null,
            int minuteOfDay = -1)
        {
            if (availableUnits <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, 0, "Available export units must be positive.");
            }

            if (!_pois.TryGetValue(poiId, out OutsideConnectionPoi? poi))
            {
                return OutsideFlowOutcome.Rejected(poiId, availableUnits, 0, "Unknown POI.");
            }

            if (!poi.IsEnabled)
            {
                return OutsideFlowOutcome.Rejected(poiId, availableUnits, 0, "POI is disabled.");
            }

            OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(poi.Mode);
            if (!profile.SupportsFreight || poi.DailyFreightCapacityUnits <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, availableUnits, 0, $"POI mode {poi.Mode} does not carry freight.");
            }

            long remaining = poi.RemainingDailyFreightCapacity;
            if (remaining <= 0L)
            {
                return OutsideFlowOutcome.Rejected(poiId, availableUnits, 0, "Daily freight capacity exhausted.");
            }

            long accepted = Math.Min(availableUnits, remaining);
            long rejected = availableUnits - accepted;
            long unitPrice = Math.Max(1L, unitPriceMinorOverride ?? LogisticsCatalog.GetSpec(good).BaseUnitPriceMinor);
            long grossMinor = accepted * unitPrice;

            poi.DailyFreightUsedUnits += accepted;
            poi.AddExportedUnits(good, accepted);
            poi.CumulativeExportRevenueMinor += grossMinor;

            int gIdx = (int)good;
            _totalExportedByGood[gIdx] += accepted;
            _escrowExportByGood[gIdx] += accepted;
            CumulativeExportRevenueMinor += grossMinor;

            OutsideTripCategory cat = ResolveFreightCategory(poi.Mode);
            OutsideCommuteMode cMode = ResolveFreightCommuteMode(poi.Mode);
            int scheduledMinute = ResolveScheduledMinute(profile, minuteOfDay);

            var trip = new OutsideTripDescriptor(
                NextTripId++,
                poi.PoiId,
                poi.Mode,
                FreightAgentType,
                cat,
                cMode,
                profile.DefaultFreightTag,
                good,
                accepted,
                0,
                isImport: false,
                isExport: true,
                isGuestWorker: false,
                sourceLotId,
                sourceX,
                sourceZ,
                poi.BorderX,
                poi.BorderZ,
                scheduledMinute,
                grossMinor,
                0L,
                TickIndex);

            _activeTrips.Add(trip);

            return new OutsideFlowOutcome(
                true,
                poi.PoiId,
                accepted,
                rejected,
                0,
                0,
                grossMinor,
                0L,
                grossMinor,
                rejected > 0L ? "Partially capped by daily freight capacity." : string.Empty,
                trip);
        }

        public OutsideFlowOutcome RequestCommuterCrossing(
            int poiId,
            OutsideCommuteMode preferredCommuteMode,
            int passengerCount,
            int targetLotId,
            float targetX,
            float targetZ,
            bool isInbound = true,
            bool isGuestWorker = false,
            int minuteOfDay = -1)
        {
            if (passengerCount <= 0)
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, 0, "Passenger count must be positive.");
            }

            if (!_pois.TryGetValue(poiId, out OutsideConnectionPoi? poi))
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, passengerCount, "Unknown POI.");
            }

            if (!poi.IsEnabled)
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, passengerCount, "POI is disabled.");
            }

            OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(poi.Mode);
            OutsideCommuteMode chosenMode = preferredCommuteMode == OutsideCommuteMode.None
                ? profile.DefaultCommuteMode
                : preferredCommuteMode;

            if (!profile.SupportsCommuteMode(chosenMode))
            {
                return OutsideFlowOutcome.Rejected(
                    poiId,
                    0L,
                    passengerCount,
                    $"POI mode {poi.Mode} does not support commute mode {chosenMode}.");
            }

            int remaining = poi.RemainingDailyPassengerCapacity;
            if (remaining <= 0)
            {
                return OutsideFlowOutcome.Rejected(poiId, 0L, passengerCount, "Daily passenger capacity exhausted.");
            }

            int accepted = Math.Min(passengerCount, remaining);
            int rejected = passengerCount - accepted;
            poi.DailyPassengerUsed += accepted;

            OutsideTripCategory category = chosenMode == OutsideCommuteMode.Ship
                ? OutsideTripCategory.ShipSchedule
                : (chosenMode == OutsideCommuteMode.Air ? OutsideTripCategory.AirSchedule : OutsideTripCategory.Commuter);

            int agentType = chosenMode == OutsideCommuteMode.Ship
                ? ShipScheduleAgentType
                : (chosenMode == OutsideCommuteMode.Air ? AirScheduleAgentType : CommuterAgentType);

            float ox = isInbound ? poi.BorderX : targetX;
            float oz = isInbound ? poi.BorderZ : targetZ;
            float tx = isInbound ? targetX : poi.BorderX;
            float tz = isInbound ? targetZ : poi.BorderZ;
            int scheduledMinute = ResolveScheduledMinute(profile, minuteOfDay);

            var trip = new OutsideTripDescriptor(
                NextTripId++,
                poi.PoiId,
                poi.Mode,
                agentType,
                category,
                chosenMode,
                OutsideConnectionCatalog.GetCommuteTag(chosenMode),
                null,
                0L,
                accepted,
                isImport: isInbound,
                isExport: !isInbound,
                isGuestWorker: isGuestWorker,
                targetLotId,
                ox,
                oz,
                tx,
                tz,
                scheduledMinute,
                0L,
                0L,
                TickIndex);

            _activeTrips.Add(trip);

            return new OutsideFlowOutcome(
                true,
                poi.PoiId,
                0L,
                0L,
                accepted,
                rejected,
                0L,
                0L,
                0L,
                rejected > 0 ? "Partially capped by daily passenger capacity." : string.Empty,
                trip);
        }

        public GuestWorkerAllocationResult AllocateGuestWorkers(
            int laborDeficit,
            long monthlyWageMinor = 2_400_00L,
            int remittanceShareBp = 3500,
            bool dispatchCommuterTrips = false,
            int targetLotId = 0,
            float targetX = 0f,
            float targetZ = 0f)
        {
            int deficit = Math.Max(0, laborDeficit);
            long wage = Math.Max(0L, monthlyWageMinor);
            int remitBp = Math.Clamp(remittanceShareBp, 0, 8000);

            int remaining = deficit;
            int totalAssigned = 0;
            var assignedByPoi = new SortedDictionary<int, int>();
            var spawned = new List<OutsideTripDescriptor>();

            foreach (OutsideConnectionPoi poi in _pois.Values)
            {
                OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(poi.Mode);
                if (!poi.IsEnabled || !profile.SupportsGuestWorkers || poi.GuestWorkerQuota <= 0 || remaining <= 0)
                {
                    poi.ActiveGuestWorkers = 0;
                    continue;
                }

                int assigned = Math.Min(remaining, poi.GuestWorkerQuota);
                poi.ActiveGuestWorkers = assigned;
                remaining -= assigned;
                totalAssigned += assigned;
                assignedByPoi[poi.PoiId] = assigned;

                if (dispatchCommuterTrips && assigned > 0)
                {
                    OutsideFlowOutcome tripOut = RequestCommuterCrossing(
                        poi.PoiId,
                        profile.DefaultCommuteMode,
                        assigned,
                        targetLotId,
                        targetX,
                        targetZ,
                        isInbound: true,
                        isGuestWorker: true);
                    if (tripOut.SpawnedTrip != null)
                    {
                        spawned.Add(tripOut.SpawnedTrip);
                    }
                }
            }

            TotalActiveGuestWorkers = totalAssigned;

            long grossWages = (long)totalAssigned * wage;
            long remittance = (grossWages * remitBp) / 10000L;
            long payrollTax = (grossWages * 1200L) / 10000L;

            CumulativeGuestWorkerWagesMinor += grossWages;
            CumulativeGuestWorkerRemittanceMinor += remittance;
            CumulativeGuestWorkerTaxMinor += payrollTax;

            return new GuestWorkerAllocationResult(
                deficit,
                totalAssigned,
                remaining,
                grossWages,
                remittance,
                payrollTax,
                assignedByPoi,
                spawned);
        }

        public IReadOnlyList<OutsideTripDescriptor> StepScheduledDepartures(int minuteOfDay)
        {
            TickIndex++;
            int clampedMin = ((minuteOfDay % 1440) + 1440) % 1440;
            var spawned = new List<OutsideTripDescriptor>();

            foreach (OutsideConnectionPoi poi in _pois.Values)
            {
                if (!poi.IsEnabled)
                {
                    continue;
                }

                OutsideModeProfile profile = OutsideConnectionCatalog.GetProfile(poi.Mode);
                if (profile.DefaultScheduleIntervalMinutes <= 0)
                {
                    continue;
                }

                int slot = clampedMin / profile.DefaultScheduleIntervalMinutes;
                if (slot == poi.LastScheduleSlotIndex)
                {
                    continue;
                }

                poi.LastScheduleSlotIndex = slot;
                int scheduledMinute = slot * profile.DefaultScheduleIntervalMinutes;

                int paxBatch = Math.Min(poi.RemainingDailyPassengerCapacity, ResolveScheduleBatchPassengers(poi.Mode));
                if (paxBatch <= 0)
                {
                    continue;
                }

                poi.DailyPassengerUsed += paxBatch;

                OutsideTripCategory cat = poi.Mode == OutsideConnectionMode.ShorelineHarbor
                    ? OutsideTripCategory.ShipSchedule
                    : (poi.Mode == OutsideConnectionMode.AirspaceCargoGateway
                        ? OutsideTripCategory.AirSchedule
                        : OutsideTripCategory.Commuter);

                int agentType = poi.Mode == OutsideConnectionMode.ShorelineHarbor
                    ? ShipScheduleAgentType
                    : (poi.Mode == OutsideConnectionMode.AirspaceCargoGateway
                        ? AirScheduleAgentType
                        : CommuterAgentType);

                var trip = new OutsideTripDescriptor(
                    NextTripId++,
                    poi.PoiId,
                    poi.Mode,
                    agentType,
                    cat,
                    profile.DefaultCommuteMode,
                    OutsideConnectionCatalog.GetCommuteTag(profile.DefaultCommuteMode),
                    null,
                    0L,
                    paxBatch,
                    isImport: true,
                    isExport: false,
                    isGuestWorker: false,
                    0,
                    poi.BorderX,
                    poi.BorderZ,
                    0f,
                    0f,
                    scheduledMinute,
                    0L,
                    0L,
                    TickIndex);

                _activeTrips.Add(trip);
                spawned.Add(trip);
            }

            return spawned;
        }

        public bool CompleteTrip(long tripId)
        {
            for (int i = 0; i < _activeTrips.Count; i++)
            {
                OutsideTripDescriptor trip = _activeTrips[i];
                if (trip.TripId != tripId)
                {
                    continue;
                }

                if (trip.Good.HasValue && trip.CargoUnits > 0L)
                {
                    int gIdx = (int)trip.Good.Value;
                    if (trip.IsImport)
                    {
                        _escrowImportByGood[gIdx] -= trip.CargoUnits;
                        _deliveredImportByGood[gIdx] += trip.CargoUnits;
                    }
                    else if (trip.IsExport)
                    {
                        _escrowExportByGood[gIdx] -= trip.CargoUnits;
                        _completedExportByGood[gIdx] += trip.CargoUnits;
                    }
                }

                CompletedTripsCount++;
                _activeTrips.RemoveAt(i);
                return true;
            }

            return false;
        }

        public bool VerifyConservation(out string? failureReason)
        {
            long[] sumPoiImports = new long[LogisticsCatalog.GoodCount];
            long[] sumPoiExports = new long[LogisticsCatalog.GoodCount];
            long sumImpSpend = 0L;
            long sumTariff = 0L;
            long sumExpRev = 0L;
            int sumActiveGw = 0;

            foreach (OutsideConnectionPoi poi in _pois.Values)
            {
                int allowedGw = poi.IsEnabled ? poi.GuestWorkerQuota : 0;
                if (poi.ActiveGuestWorkers < 0 || poi.ActiveGuestWorkers > allowedGw)
                {
                    failureReason = $"POI {poi.PoiId} ActiveGuestWorkers ({poi.ActiveGuestWorkers}) exceeds allowed quota ({allowedGw}).";
                    return false;
                }

                if (poi.DailyFreightUsedUnits < 0L || poi.DailyFreightUsedUnits > poi.DailyFreightCapacityUnits)
                {
                    failureReason = $"POI {poi.PoiId} DailyFreightUsedUnits ({poi.DailyFreightUsedUnits}) exceeds capacity ({poi.DailyFreightCapacityUnits}).";
                    return false;
                }

                if (poi.DailyPassengerUsed < 0 || poi.DailyPassengerUsed > poi.DailyPassengerCapacity)
                {
                    failureReason = $"POI {poi.PoiId} DailyPassengerUsed ({poi.DailyPassengerUsed}) exceeds capacity ({poi.DailyPassengerCapacity}).";
                    return false;
                }

                for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
                {
                    LogisticsGood good = (LogisticsGood)g;
                    sumPoiImports[g] += poi.GetImportedUnits(good);
                    sumPoiExports[g] += poi.GetExportedUnits(good);
                }

                sumImpSpend += poi.CumulativeImportGrossSpendMinor;
                sumTariff += poi.CumulativeTariffRevenueMinor;
                sumExpRev += poi.CumulativeExportRevenueMinor;
                sumActiveGw += poi.ActiveGuestWorkers;
            }

            if (sumImpSpend != CumulativeImportGrossSpendMinor)
            {
                failureReason = $"Import spend mismatch: POI sum {sumImpSpend} != engine {CumulativeImportGrossSpendMinor}.";
                return false;
            }

            if (sumTariff != CumulativeTariffRevenueMinor)
            {
                failureReason = $"Tariff revenue mismatch: POI sum {sumTariff} != engine {CumulativeTariffRevenueMinor}.";
                return false;
            }

            if (sumExpRev != CumulativeExportRevenueMinor)
            {
                failureReason = $"Export revenue mismatch: POI sum {sumExpRev} != engine {CumulativeExportRevenueMinor}.";
                return false;
            }

            if (sumActiveGw != TotalActiveGuestWorkers)
            {
                failureReason = $"Active guest workers mismatch: POI sum {sumActiveGw} != engine {TotalActiveGuestWorkers}.";
                return false;
            }

            long[] tripEscrowImports = new long[LogisticsCatalog.GoodCount];
            long[] tripEscrowExports = new long[LogisticsCatalog.GoodCount];
            for (int i = 0; i < _activeTrips.Count; i++)
            {
                OutsideTripDescriptor t = _activeTrips[i];
                if (t.Good.HasValue && t.CargoUnits > 0L)
                {
                    int g = (int)t.Good.Value;
                    if (t.IsImport)
                    {
                        tripEscrowImports[g] += t.CargoUnits;
                    }
                    else if (t.IsExport)
                    {
                        tripEscrowExports[g] += t.CargoUnits;
                    }
                }
            }

            for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
            {
                if (sumPoiImports[g] != _totalImportedByGood[g])
                {
                    failureReason = $"Imported units mismatch for {(LogisticsGood)g}: POI sum {sumPoiImports[g]} != engine {_totalImportedByGood[g]}.";
                    return false;
                }

                if (sumPoiExports[g] != _totalExportedByGood[g])
                {
                    failureReason = $"Exported units mismatch for {(LogisticsGood)g}: POI sum {sumPoiExports[g]} != engine {_totalExportedByGood[g]}.";
                    return false;
                }

                if (_escrowImportByGood[g] != tripEscrowImports[g])
                {
                    failureReason = $"Import escrow mismatch for {(LogisticsGood)g}: escrow {_escrowImportByGood[g]} != trips {tripEscrowImports[g]}.";
                    return false;
                }

                if (_escrowExportByGood[g] != tripEscrowExports[g])
                {
                    failureReason = $"Export escrow mismatch for {(LogisticsGood)g}: escrow {_escrowExportByGood[g]} != trips {tripEscrowExports[g]}.";
                    return false;
                }

                if (_totalImportedByGood[g] != _deliveredImportByGood[g] + _escrowImportByGood[g])
                {
                    failureReason = $"Import conservation failed for {(LogisticsGood)g}.";
                    return false;
                }

                if (_totalExportedByGood[g] != _completedExportByGood[g] + _escrowExportByGood[g])
                {
                    failureReason = $"Export conservation failed for {(LogisticsGood)g}.";
                    return false;
                }
            }

            failureReason = null;
            return true;
        }

        public bool VerifyConservation()
        {
            return VerifyConservation(out _);
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt64("oc.tick", TickIndex);
            block.SetInt64("oc.day", CurrentDayIndex);
            block.SetInt64("oc.next_trip_id", NextTripId);
            block.SetInt64("oc.completed_trips", CompletedTripsCount);
            block.SetInt64("oc.imp_spend", CumulativeImportGrossSpendMinor);
            block.SetInt64("oc.tariff_rev", CumulativeTariffRevenueMinor);
            block.SetInt64("oc.exp_rev", CumulativeExportRevenueMinor);
            block.SetInt64("oc.gw_wages", CumulativeGuestWorkerWagesMinor);
            block.SetInt64("oc.gw_remit", CumulativeGuestWorkerRemittanceMinor);
            block.SetInt64("oc.gw_tax", CumulativeGuestWorkerTaxMinor);
            block.SetInt32("oc.active_gw", TotalActiveGuestWorkers);

            for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
            {
                string gp = "oc.g." + g.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(gp + "imp", _totalImportedByGood[g]);
                block.SetInt64(gp + "imp_del", _deliveredImportByGood[g]);
                block.SetInt64(gp + "imp_esc", _escrowImportByGood[g]);
                block.SetInt64(gp + "exp", _totalExportedByGood[g]);
                block.SetInt64(gp + "exp_done", _completedExportByGood[g]);
                block.SetInt64(gp + "exp_esc", _escrowExportByGood[g]);
            }

            var orderedPois = new List<OutsideConnectionPoi>(_pois.Values);
            orderedPois.Sort((a, b) => a.PoiId.CompareTo(b.PoiId));
            block.SetInt32("oc.poi_count", orderedPois.Count);

            for (int i = 0; i < orderedPois.Count; i++)
            {
                OutsideConnectionPoi p = orderedPois[i];
                string pp = "oc.poi." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(pp + "id", p.PoiId);
                block.SetString(pp + "lbl", p.Label);
                block.SetInt32(pp + "mode", (int)p.Mode);
                block.SetInt64(pp + "bx_mm", ToMm(p.BorderX));
                block.SetInt64(pp + "bz_mm", ToMm(p.BorderZ));
                block.SetInt32(pp + "rnode", p.RoadNodeId);
                block.SetInt64(pp + "fcap", p.DailyFreightCapacityUnits);
                block.SetInt32(pp + "pcap", p.DailyPassengerCapacity);
                block.SetInt32(pp + "tar_bp", p.TariffRateBp);
                block.SetInt32(pp + "gw_q", p.GuestWorkerQuota);
                block.SetInt32(pp + "gw_act", p.ActiveGuestWorkers);
                block.SetBool(pp + "en", p.IsEnabled);
                block.SetInt64(pp + "fused", p.DailyFreightUsedUnits);
                block.SetInt32(pp + "pused", p.DailyPassengerUsed);
                block.SetInt64(pp + "imp_sp", p.CumulativeImportGrossSpendMinor);
                block.SetInt64(pp + "tar_rev", p.CumulativeTariffRevenueMinor);
                block.SetInt64(pp + "exp_rev", p.CumulativeExportRevenueMinor);
                block.SetInt32(pp + "slot", p.LastScheduleSlotIndex);

                for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
                {
                    LogisticsGood good = (LogisticsGood)g;
                    long imp = p.GetImportedUnits(good);
                    long exp = p.GetExportedUnits(good);
                    if (imp != 0L || exp != 0L)
                    {
                        string pgp = pp + "g" + g.ToString(CultureInfo.InvariantCulture) + ".";
                        block.SetInt64(pgp + "imp", imp);
                        block.SetInt64(pgp + "exp", exp);
                    }
                }
            }

            var orderedTrips = new List<OutsideTripDescriptor>(_activeTrips);
            orderedTrips.Sort((a, b) => a.TripId.CompareTo(b.TripId));
            block.SetInt32("oc.trp_count", orderedTrips.Count);

            for (int i = 0; i < orderedTrips.Count; i++)
            {
                OutsideTripDescriptor t = orderedTrips[i];
                string tp = "oc.trp." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(tp + "id", t.TripId);
                block.SetInt32(tp + "poi", t.PoiId);
                block.SetInt32(tp + "pmode", (int)t.PoiMode);
                block.SetInt32(tp + "atype", t.AgentType);
                block.SetInt32(tp + "cat", (int)t.Category);
                block.SetInt32(tp + "cmode", (int)t.CommuteMode);
                block.SetString(tp + "ctag", t.CommuteTag);
                block.SetInt32(tp + "good", t.Good.HasValue ? (int)t.Good.Value : -1);
                block.SetInt64(tp + "cargo", t.CargoUnits);
                block.SetInt32(tp + "pax", t.PassengerCount);
                block.SetBool(tp + "imp", t.IsImport);
                block.SetBool(tp + "exp", t.IsExport);
                block.SetBool(tp + "gw", t.IsGuestWorker);
                block.SetInt32(tp + "lot", t.TargetLotId);
                block.SetInt64(tp + "ox_mm", ToMm(t.OriginX));
                block.SetInt64(tp + "oz_mm", ToMm(t.OriginZ));
                block.SetInt64(tp + "tx_mm", ToMm(t.TargetX));
                block.SetInt64(tp + "tz_mm", ToMm(t.TargetZ));
                block.SetInt32(tp + "smin", t.ScheduledMinuteOfDay);
                block.SetInt64(tp + "gval", t.GrossCargoValueMinor);
                block.SetInt64(tp + "tar", t.TariffRevenueMinor);
                block.SetInt64(tp + "ctick", t.CreatedTick);
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null)
            {
                throw new ArgumentNullException(nameof(block));
            }

            if (block.TryGetInt32(KeyedSaveBlock.VersionKey, out int ver, mode))
            {
                if (ver != KeyedSaveBlock.CurrentVersion && mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Unsupported {KeyedSaveBlock.VersionKey}={ver}; expected {KeyedSaveBlock.CurrentVersion}.");
                }
            }
            else if (mode == SaveReadMode.StrictTagMismatch)
            {
                throw new SaveDecodeException($"Missing required {KeyedSaveBlock.VersionKey} key.");
            }

            block.ValidateKnownKeys(KnownExactKeys, KnownPrefixes, mode);
            Clear();

            if (block.TryGetInt64("oc.tick", out long tick, mode)) TickIndex = Math.Max(0L, tick);
            if (block.TryGetInt64("oc.day", out long day, mode)) CurrentDayIndex = Math.Max(0L, day);
            if (block.TryGetInt64("oc.next_trip_id", out long nextTid, mode)) NextTripId = Math.Max(1L, nextTid);
            if (block.TryGetInt64("oc.completed_trips", out long compTrips, mode)) CompletedTripsCount = Math.Max(0L, compTrips);
            if (block.TryGetInt64("oc.imp_spend", out long impSpend, mode)) CumulativeImportGrossSpendMinor = Math.Max(0L, impSpend);
            if (block.TryGetInt64("oc.tariff_rev", out long tarRev, mode)) CumulativeTariffRevenueMinor = Math.Max(0L, tarRev);
            if (block.TryGetInt64("oc.exp_rev", out long expRev, mode)) CumulativeExportRevenueMinor = Math.Max(0L, expRev);
            if (block.TryGetInt64("oc.gw_wages", out long gwWages, mode)) CumulativeGuestWorkerWagesMinor = Math.Max(0L, gwWages);
            if (block.TryGetInt64("oc.gw_remit", out long gwRemit, mode)) CumulativeGuestWorkerRemittanceMinor = Math.Max(0L, gwRemit);
            if (block.TryGetInt64("oc.gw_tax", out long gwTax, mode)) CumulativeGuestWorkerTaxMinor = Math.Max(0L, gwTax);
            if (block.TryGetInt32("oc.active_gw", out int activeGw, mode)) TotalActiveGuestWorkers = Math.Max(0, activeGw);

            for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
            {
                string gp = "oc.g." + g.ToString(CultureInfo.InvariantCulture) + ".";
                if (block.TryGetInt64(gp + "imp", out long imp, mode)) _totalImportedByGood[g] = Math.Max(0L, imp);
                if (block.TryGetInt64(gp + "imp_del", out long impDel, mode)) _deliveredImportByGood[g] = Math.Max(0L, impDel);
                if (block.TryGetInt64(gp + "imp_esc", out long impEsc, mode)) _escrowImportByGood[g] = Math.Max(0L, impEsc);
                if (block.TryGetInt64(gp + "exp", out long exp, mode)) _totalExportedByGood[g] = Math.Max(0L, exp);
                if (block.TryGetInt64(gp + "exp_done", out long expDone, mode)) _completedExportByGood[g] = Math.Max(0L, expDone);
                if (block.TryGetInt64(gp + "exp_esc", out long expEsc, mode)) _escrowExportByGood[g] = Math.Max(0L, expEsc);
            }

            int poiCount = block.TryGetInt32("oc.poi_count", out int pc, mode) ? Math.Max(0, pc) : 0;
            for (int i = 0; i < poiCount; i++)
            {
                string pp = "oc.poi." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(pp + "id", out int poiId, mode) || poiId <= 0)
                {
                    continue;
                }

                string lbl = block.TryGetString(pp + "lbl", out string sLbl, mode) ? sLbl : $"POI #{poiId}";
                int modeRaw = block.TryGetInt32(pp + "mode", out int mVal, mode) ? mVal : 0;
                OutsideConnectionMode pMode = (OutsideConnectionMode)Math.Clamp(modeRaw, 0, OutsideConnectionCatalog.ModeCount - 1);
                float bx = block.TryGetInt64(pp + "bx_mm", out long bxMm, mode) ? FromMm(bxMm) : 0f;
                float bz = block.TryGetInt64(pp + "bz_mm", out long bzMm, mode) ? FromMm(bzMm) : 0f;
                int rnode = block.TryGetInt32(pp + "rnode", out int rn, mode) ? rn : -1;
                long fcap = block.TryGetInt64(pp + "fcap", out long fc, mode) ? fc : 0L;
                int pcap = block.TryGetInt32(pp + "pcap", out int pac, mode) ? pac : 0;
                int tarBp = block.TryGetInt32(pp + "tar_bp", out int tb, mode) ? tb : 0;
                int gwQ = block.TryGetInt32(pp + "gw_q", out int gq, mode) ? gq : 0;
                int gwAct = block.TryGetInt32(pp + "gw_act", out int ga, mode) ? ga : 0;
                bool en = !block.TryGetBool(pp + "en", out bool enVal, mode) || enVal;

                var poi = new OutsideConnectionPoi(poiId, lbl, pMode, bx, bz, fcap, pcap, tarBp, gwQ, en, rnode)
                {
                    ActiveGuestWorkers = Math.Max(0, gwAct),
                    DailyFreightUsedUnits = block.TryGetInt64(pp + "fused", out long fu, mode) ? Math.Max(0L, fu) : 0L,
                    DailyPassengerUsed = block.TryGetInt32(pp + "pused", out int pu, mode) ? Math.Max(0, pu) : 0,
                    CumulativeImportGrossSpendMinor = block.TryGetInt64(pp + "imp_sp", out long isp, mode) ? Math.Max(0L, isp) : 0L,
                    CumulativeTariffRevenueMinor = block.TryGetInt64(pp + "tar_rev", out long trv, mode) ? Math.Max(0L, trv) : 0L,
                    CumulativeExportRevenueMinor = block.TryGetInt64(pp + "exp_rev", out long erv, mode) ? Math.Max(0L, erv) : 0L,
                    LastScheduleSlotIndex = block.TryGetInt32(pp + "slot", out int slt, mode) ? slt : -1
                };

                for (int g = 0; g < LogisticsCatalog.GoodCount; g++)
                {
                    string pgp = pp + "g" + g.ToString(CultureInfo.InvariantCulture) + ".";
                    long imp = block.TryGetInt64(pgp + "imp", out long gi, mode) ? Math.Max(0L, gi) : 0L;
                    long exp = block.TryGetInt64(pgp + "exp", out long ge, mode) ? Math.Max(0L, ge) : 0L;
                    if (imp != 0L || exp != 0L)
                    {
                        poi.SetRestoredGoodFlow((LogisticsGood)g, imp, exp);
                    }
                }

                _pois[poi.PoiId] = poi;
            }

            int tripCount = block.TryGetInt32("oc.trp_count", out int tc, mode) ? Math.Max(0, tc) : 0;
            for (int i = 0; i < tripCount; i++)
            {
                string tp = "oc.trp." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt64(tp + "id", out long tid, mode))
                {
                    continue;
                }

                int poiId = block.TryGetInt32(tp + "poi", out int pid, mode) ? pid : 0;
                int pmodeRaw = block.TryGetInt32(tp + "pmode", out int pm, mode) ? pm : 0;
                OutsideConnectionMode pMode = (OutsideConnectionMode)Math.Clamp(pmodeRaw, 0, OutsideConnectionCatalog.ModeCount - 1);
                int atype = block.TryGetInt32(tp + "atype", out int at, mode) ? at : FreightAgentType;
                OutsideTripCategory cat = block.TryGetInt32(tp + "cat", out int ct, mode) ? (OutsideTripCategory)ct : OutsideTripCategory.Freight;
                OutsideCommuteMode cmode = block.TryGetInt32(tp + "cmode", out int cm, mode) ? (OutsideCommuteMode)cm : OutsideCommuteMode.None;
                string ctag = block.TryGetString(tp + "ctag", out string ctg, mode) ? ctg : string.Empty;
                int goodRaw = block.TryGetInt32(tp + "good", out int gr, mode) ? gr : -1;
                LogisticsGood? good = (goodRaw >= 0 && goodRaw < LogisticsCatalog.GoodCount) ? (LogisticsGood)goodRaw : (LogisticsGood?)null;
                long cargo = block.TryGetInt64(tp + "cargo", out long cg, mode) ? cg : 0L;
                int pax = block.TryGetInt32(tp + "pax", out int px, mode) ? px : 0;
                bool isImp = block.TryGetBool(tp + "imp", out bool ii, mode) && ii;
                bool isExp = block.TryGetBool(tp + "exp", out bool ie, mode) && ie;
                bool isGw = block.TryGetBool(tp + "gw", out bool ig, mode) && ig;
                int lot = block.TryGetInt32(tp + "lot", out int lt, mode) ? lt : 0;
                float ox = block.TryGetInt64(tp + "ox_mm", out long oxm, mode) ? FromMm(oxm) : 0f;
                float oz = block.TryGetInt64(tp + "oz_mm", out long ozm, mode) ? FromMm(ozm) : 0f;
                float tx = block.TryGetInt64(tp + "tx_mm", out long txm, mode) ? FromMm(txm) : 0f;
                float tz = block.TryGetInt64(tp + "tz_mm", out long tzm, mode) ? FromMm(tzm) : 0f;
                int smin = block.TryGetInt32(tp + "smin", out int sm, mode) ? sm : -1;
                long gval = block.TryGetInt64(tp + "gval", out long gv, mode) ? gv : 0L;
                long tar = block.TryGetInt64(tp + "tar", out long tr, mode) ? tr : 0L;
                long ctick = block.TryGetInt64(tp + "ctick", out long ck, mode) ? ck : 0L;

                _activeTrips.Add(new OutsideTripDescriptor(
                    tid,
                    poiId,
                    pMode,
                    atype,
                    cat,
                    cmode,
                    ctag,
                    good,
                    cargo,
                    pax,
                    isImp,
                    isExp,
                    isGw,
                    lot,
                    ox,
                    oz,
                    tx,
                    tz,
                    smin,
                    gval,
                    tar,
                    ctick));
            }

            if (mode == SaveReadMode.StrictTagMismatch && !VerifyConservation(out string? reason))
            {
                throw new SaveDecodeException($"OutsideConnectionsEngine conservation failed on load: {reason}");
            }
        }

        private void RecomputeActiveGuestWorkersTotal()
        {
            int sum = 0;
            foreach (OutsideConnectionPoi poi in _pois.Values)
            {
                if (!poi.IsEnabled)
                {
                    poi.ActiveGuestWorkers = 0;
                }
                else if (poi.ActiveGuestWorkers > poi.GuestWorkerQuota)
                {
                    poi.ActiveGuestWorkers = poi.GuestWorkerQuota;
                }

                sum += poi.ActiveGuestWorkers;
            }

            TotalActiveGuestWorkers = sum;
        }

        private static OutsideTripCategory ResolveFreightCategory(OutsideConnectionMode mode)
        {
            switch (mode)
            {
                case OutsideConnectionMode.ShorelineHarbor:
                    return OutsideTripCategory.ShipSchedule;
                case OutsideConnectionMode.AirspaceCargoGateway:
                    return OutsideTripCategory.AirSchedule;
                default:
                    return OutsideTripCategory.Freight;
            }
        }

        private static OutsideCommuteMode ResolveFreightCommuteMode(OutsideConnectionMode mode)
        {
            switch (mode)
            {
                case OutsideConnectionMode.ShorelineHarbor:
                    return OutsideCommuteMode.Ship;
                case OutsideConnectionMode.AirspaceCargoGateway:
                    return OutsideCommuteMode.Air;
                case OutsideConnectionMode.HeavyRailPortal:
                    return OutsideCommuteMode.Train;
                default:
                    return OutsideCommuteMode.None;
            }
        }

        private static int ResolveScheduledMinute(OutsideModeProfile profile, int minuteOfDay)
        {
            if (profile.DefaultScheduleIntervalMinutes <= 0)
            {
                return minuteOfDay >= 0 ? (minuteOfDay % 1440) : -1;
            }

            int m = minuteOfDay >= 0 ? (minuteOfDay % 1440) : 0;
            int interval = profile.DefaultScheduleIntervalMinutes;
            int nextSlot = ((m + interval - 1) / interval) * interval;
            return nextSlot % 1440;
        }

        private static int ResolveScheduleBatchPassengers(OutsideConnectionMode mode)
        {
            switch (mode)
            {
                case OutsideConnectionMode.ShorelineHarbor:
                    return 80;
                case OutsideConnectionMode.AirspaceCargoGateway:
                    return 120;
                case OutsideConnectionMode.HeavyRailPortal:
                    return 160;
                case OutsideConnectionMode.SubwayBorderPortal:
                    return 200;
                default:
                    return 0;
            }
        }

        private static long ToMm(float meters) => (long)MathF.Round(meters * 1000f);
        private static float FromMm(long mm) => mm / 1000f;
    }
}
