using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.Logistics;

namespace Csm.Optimality.Core.AntHill
{
    public enum AntHillAgentKind
    {
        FreightTruck = 0,
        Commuter = 1,
        ServiceDispatch = 2
    }

    public enum CommuterTripLeg
    {
        AtHome = 0,
        HomeToWork = 1,
        AtWork = 2,
        WorkToShop = 3,
        Shopping = 4,
        ShopToHome = 5
    }

    public enum ServiceDispatchKind
    {
        Police = 0,
        Fire = 1,
        Medical = 2,
        Maintenance = 3,
        GuestWorkerBus = 4
    }

    /// <summary>
    /// Persistent clickable freight vehicle carrying physical FIFO cargo in escrow
    /// along deterministic road-spline A* paths.
    /// </summary>
    public sealed class FreightTruck
    {
        public int AgentId { get; }
        public string Label { get; set; }
        public int DistributionOfficeLotId { get; }
        public int OriginLotId { get; }
        public string OriginLabel { get; }
        public int DestinationLotId { get; }
        public string DestinationLabel { get; }
        public LogisticsGood Good { get; }
        public long QuantityUnits { get; }
        public long CargoCostMinor { get; }
        public bool IsImportFromCustoms { get; }
        public bool IsExportToCustoms { get; }

        public int StartNodeId { get; }
        public int TargetNodeId { get; }
        public int[] EdgeIds { get; internal set; }
        public int CurrentEdgeCursor { get; internal set; }
        public int EdgeProgressBp { get; internal set; }
        public Vec3F Position { get; internal set; }
        public Vec3F Forward { get; internal set; }

        public float ElapsedTravelSeconds { get; internal set; }
        public float EstimatedTotalSeconds { get; internal set; }
        public int CurrentCongestionBp { get; internal set; }
        public int BottleneckJunctionId { get; internal set; }
        public int BottleneckCongestionBp { get; internal set; }
        public bool IsActive { get; internal set; }

        public bool IsDelayed => CurrentCongestionBp >= 4500 || BottleneckCongestionBp >= 5000;

        public FreightTruck(
            int agentId,
            string label,
            int distributionOfficeLotId,
            int originLotId,
            string originLabel,
            int destinationLotId,
            string destinationLabel,
            LogisticsGood good,
            long quantityUnits,
            long cargoCostMinor,
            bool isImportFromCustoms,
            bool isExportToCustoms,
            int startNodeId,
            int targetNodeId,
            int[] edgeIds,
            float estimatedTotalSeconds,
            int bottleneckJunctionId,
            int bottleneckCongestionBp,
            Vec3F initialPosition,
            Vec3F initialForward)
        {
            AgentId = agentId;
            Label = string.IsNullOrWhiteSpace(label) ? $"Freight #{agentId}" : label;
            DistributionOfficeLotId = distributionOfficeLotId;
            OriginLotId = originLotId;
            OriginLabel = string.IsNullOrWhiteSpace(originLabel) ? $"Lot #{originLotId}" : originLabel;
            DestinationLotId = destinationLotId;
            DestinationLabel = string.IsNullOrWhiteSpace(destinationLabel) ? $"Lot #{destinationLotId}" : destinationLabel;
            Good = good;
            QuantityUnits = Math.Max(0L, quantityUnits);
            CargoCostMinor = Math.Max(0L, cargoCostMinor);
            IsImportFromCustoms = isImportFromCustoms;
            IsExportToCustoms = isExportToCustoms;
            StartNodeId = startNodeId;
            TargetNodeId = targetNodeId;
            EdgeIds = edgeIds ?? Array.Empty<int>();
            EstimatedTotalSeconds = Math.Max(0.5f, estimatedTotalSeconds);
            BottleneckJunctionId = bottleneckJunctionId;
            BottleneckCongestionBp = Math.Clamp(bottleneckCongestionBp, 0, 10000);
            Position = initialPosition;
            Forward = initialForward;
            IsActive = true;
        }
    }

    /// <summary>
    /// Persistent 24-hour citizen commuter bound to real Home -> Work -> Shop -> Home lots
    /// and routed across the live SplineRoadGraph.
    /// </summary>
    public sealed class PersistentCommuter
    {
        public int AgentId { get; }
        public string CitizenName { get; }
        public ResidentialTier Tier { get; }
        public int HomeLotId { get; }
        public string HomeLabel { get; }
        public int HomeNodeId { get; set; }
        public int WorkLotId { get; set; }
        public string WorkLabel { get; set; }
        public int WorkNodeId { get; set; }
        public int ShopLotId { get; set; }
        public string ShopLabel { get; set; }
        public int ShopNodeId { get; set; }

        public int WorkStartMinuteOfDay { get; set; }
        public int WorkEndMinuteOfDay { get; set; }
        public int ShopDurationMinutes { get; set; }
        public int LastDispatchMinuteOfDay { get; internal set; } = -1;

        public CommuterTripLeg CurrentLeg { get; internal set; } = CommuterTripLeg.AtHome;
        public int[] EdgeIds { get; internal set; } = Array.Empty<int>();
        public int CurrentEdgeCursor { get; internal set; }
        public int EdgeProgressBp { get; internal set; }
        public Vec3F Position { get; internal set; }
        public Vec3F Forward { get; internal set; } = new Vec3F(0f, 0f, 1f);

        public float CurrentLegElapsedSeconds { get; internal set; }
        public int LastCompletedTripSeconds { get; internal set; }
        public int CurrentCongestionBp { get; internal set; }
        public int BottleneckJunctionId { get; internal set; } = -1;
        public int BottleneckCongestionBp { get; internal set; }
        public int TripsCompleted { get; internal set; }

        public bool IsInTransit =>
            CurrentLeg == CommuterTripLeg.HomeToWork ||
            CurrentLeg == CommuterTripLeg.WorkToShop ||
            CurrentLeg == CommuterTripLeg.ShopToHome;

        public bool IsDelayed => IsInTransit && (CurrentCongestionBp >= 4500 || BottleneckCongestionBp >= 5000);

        public PersistentCommuter(
            int agentId,
            string citizenName,
            ResidentialTier tier,
            int homeLotId,
            string homeLabel,
            int homeNodeId,
            int workLotId,
            string workLabel,
            int workNodeId,
            int shopLotId,
            string shopLabel,
            int shopNodeId,
            int workStartMinuteOfDay,
            int workEndMinuteOfDay,
            int shopDurationMinutes,
            Vec3F initialPosition)
        {
            AgentId = agentId;
            CitizenName = string.IsNullOrWhiteSpace(citizenName) ? $"Citizen #{agentId}" : citizenName;
            Tier = tier;
            HomeLotId = homeLotId;
            HomeLabel = string.IsNullOrWhiteSpace(homeLabel) ? $"Home #{homeLotId}" : homeLabel;
            HomeNodeId = homeNodeId;
            WorkLotId = workLotId;
            WorkLabel = string.IsNullOrWhiteSpace(workLabel) ? $"Work #{workLotId}" : workLabel;
            WorkNodeId = workNodeId;
            ShopLotId = shopLotId;
            ShopLabel = string.IsNullOrWhiteSpace(shopLabel) ? $"Shop #{shopLotId}" : shopLabel;
            ShopNodeId = shopNodeId;
            WorkStartMinuteOfDay = Math.Clamp(workStartMinuteOfDay, 60, 1140);
            WorkEndMinuteOfDay = Math.Clamp(workEndMinuteOfDay, WorkStartMinuteOfDay + 120, 1300);
            ShopDurationMinutes = Math.Clamp(shopDurationMinutes, 15, 120);
            Position = initialPosition;
        }
    }

    /// <summary>
    /// Persistent municipal/customs service vehicle (Police, Fire, Medical, Maintenance, Guest-Worker Bus).
    /// </summary>
    public sealed class ServiceDispatch
    {
        public int AgentId { get; }
        public ServiceDispatchKind Kind { get; }
        public string Label { get; set; }
        public int OriginLotId { get; }
        public string OriginLabel { get; }
        public int DestinationLotId { get; }
        public string DestinationLabel { get; }
        public int StartNodeId { get; }
        public int TargetNodeId { get; }

        public bool ReturningToBase { get; internal set; }
        public int[] EdgeIds { get; internal set; }
        public int CurrentEdgeCursor { get; internal set; }
        public int EdgeProgressBp { get; internal set; }
        public Vec3F Position { get; internal set; }
        public Vec3F Forward { get; internal set; }

        public float ElapsedSeconds { get; internal set; }
        public int CurrentCongestionBp { get; internal set; }
        public int BottleneckJunctionId { get; internal set; }
        public int BottleneckCongestionBp { get; internal set; }
        public int DispatchesCompleted { get; internal set; }
        public bool IsActive { get; internal set; } = true;

        public bool IsDelayed => CurrentCongestionBp >= 4500 || BottleneckCongestionBp >= 5000;

        public ServiceDispatch(
            int agentId,
            ServiceDispatchKind kind,
            string label,
            int originLotId,
            string originLabel,
            int destinationLotId,
            string destinationLabel,
            int startNodeId,
            int targetNodeId,
            int[] edgeIds,
            int bottleneckJunctionId,
            int bottleneckCongestionBp,
            Vec3F initialPosition,
            Vec3F initialForward)
        {
            AgentId = agentId;
            Kind = kind;
            Label = string.IsNullOrWhiteSpace(label) ? $"{kind} #{agentId}" : label;
            OriginLotId = originLotId;
            OriginLabel = string.IsNullOrWhiteSpace(originLabel) ? $"Lot #{originLotId}" : originLabel;
            DestinationLotId = destinationLotId;
            DestinationLabel = string.IsNullOrWhiteSpace(destinationLabel) ? $"Lot #{destinationLotId}" : destinationLabel;
            StartNodeId = startNodeId;
            TargetNodeId = targetNodeId;
            EdgeIds = edgeIds ?? Array.Empty<int>();
            BottleneckJunctionId = bottleneckJunctionId;
            BottleneckCongestionBp = Math.Clamp(bottleneckCongestionBp, 0, 10000);
            Position = initialPosition;
            Forward = initialForward;
        }
    }

    public sealed class AgentInspectionReport
    {
        public int AgentId { get; }
        public AntHillAgentKind Kind { get; }
        public string Title { get; }
        public string StatusLine { get; }
        public string OriginSummary { get; }
        public string DestinationSummary { get; }
        public string CargoOrScheduleSummary { get; }
        public string RouteSummary { get; }
        public string BottleneckSummary { get; }
        public Vec3F WorldPosition { get; }
        public int[] ActiveEdgeIds { get; }
        public IReadOnlyList<Vec3F> ActivePathWaypoints { get; }
        public int CurrentCongestionBp { get; }
        public int BottleneckJunctionId { get; }
        public int BottleneckCongestionBp { get; }
        public bool IsDelayed { get; }

        public AgentInspectionReport(
            int agentId,
            AntHillAgentKind kind,
            string title,
            string statusLine,
            string originSummary,
            string destinationSummary,
            string cargoOrScheduleSummary,
            string routeSummary,
            string bottleneckSummary,
            Vec3F worldPosition,
            int[] activeEdgeIds,
            IReadOnlyList<Vec3F> activePathWaypoints,
            int currentCongestionBp,
            int bottleneckJunctionId,
            int bottleneckCongestionBp,
            bool isDelayed)
        {
            AgentId = agentId;
            Kind = kind;
            Title = title;
            StatusLine = statusLine;
            OriginSummary = originSummary;
            DestinationSummary = destinationSummary;
            CargoOrScheduleSummary = cargoOrScheduleSummary;
            RouteSummary = routeSummary;
            BottleneckSummary = bottleneckSummary;
            WorldPosition = worldPosition;
            ActiveEdgeIds = activeEdgeIds ?? Array.Empty<int>();
            ActivePathWaypoints = activePathWaypoints ?? Array.Empty<Vec3F>();
            CurrentCongestionBp = Math.Clamp(currentCongestionBp, 0, 10000);
            BottleneckJunctionId = bottleneckJunctionId;
            BottleneckCongestionBp = Math.Clamp(bottleneckCongestionBp, 0, 10000);
            IsDelayed = isDelayed;
        }
    }

    /// <summary>
    /// Hybrid Ant-Hill Agent Simulation Engine:
    /// - Persistent clickable FreightTrucks carrying FIFO cargo in escrow along A* road splines.
    /// - Persistent 24-hour PersistentCommuters bound to Home -> Work -> Shop -> Home.
    /// - ServiceDispatch vehicles (Police, Fire, Medical, Maintenance, Guest-Worker Bus).
    /// - Zero-float accounting; deterministic routing and spatial click inspection.
    /// </summary>
    public sealed class AntHillAgentEngine
    {
        public const int DefaultMaxCommuters = 160;
        public const int DefaultMaxServiceDispatches = 32;

        private readonly List<FreightTruck> _trucks = new List<FreightTruck>();
        private readonly List<PersistentCommuter> _commuters = new List<PersistentCommuter>();
        private readonly List<ServiceDispatch> _services = new List<ServiceDispatch>();
        private readonly Dictionary<int, PersistentCommuter> _commutersByHomeLot = new Dictionary<int, PersistentCommuter>();

        public int NextAgentId { get; internal set; } = 1;
        public int TotalDeliveriesCompleted { get; internal set; }
        public long TotalCargoUnitsDelivered { get; internal set; }
        public int TotalCommuterTripsCompleted { get; internal set; }
        public int TotalServiceDispatchesCompleted { get; internal set; }

        public IReadOnlyList<FreightTruck> FreightTrucks => _trucks;
        public IReadOnlyList<PersistentCommuter> Commuters => _commuters;
        public IReadOnlyList<ServiceDispatch> ServiceDispatches => _services;

        public int ActiveFreightCount => _trucks.Count;

        public int ActiveCommuterTransitCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _commuters.Count; i++)
                {
                    if (_commuters[i].IsInTransit)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int ActiveServiceDispatchCount => _services.Count;

        public int DelayedTruckCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _trucks.Count; i++)
                {
                    if (_trucks[i].IsDelayed)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public void Clear()
        {
            _trucks.Clear();
            _commuters.Clear();
            _services.Clear();
            _commutersByHomeLot.Clear();
            NextAgentId = 1;
            TotalDeliveriesCompleted = 0;
            TotalCargoUnitsDelivered = 0L;
            TotalCommuterTripsCompleted = 0;
            TotalServiceDispatchesCompleted = 0;
        }

        public long GetInTransitEscrowUnits(LogisticsGood good)
        {
            long sum = 0L;
            for (int i = 0; i < _trucks.Count; i++)
            {
                FreightTruck t = _trucks[i];
                if (t.IsActive && t.Good == good)
                {
                    sum += t.QuantityUnits;
                }
            }

            return sum;
        }

        public DelayedTruckHint? FindMostDelayedTruckForGood(LogisticsGood good)
        {
            FreightTruck? worst = null;
            int worstCongestion = 0;

            for (int i = 0; i < _trucks.Count; i++)
            {
                FreightTruck t = _trucks[i];
                if (!t.IsActive || t.Good != good || !t.IsDelayed)
                {
                    continue;
                }

                int score = Math.Max(t.CurrentCongestionBp, t.BottleneckCongestionBp);
                if (score > worstCongestion)
                {
                    worstCongestion = score;
                    worst = t;
                }
            }

            if (worst == null)
            {
                return null;
            }

            int junction = worst.BottleneckJunctionId >= 0 ? worst.BottleneckJunctionId : worst.TargetNodeId;
            return new DelayedTruckHint(
                worst.AgentId,
                worst.DistributionOfficeLotId,
                junction,
                worstCongestion);
        }

        public FreightTruck? TryDispatchFreight(
            FreightDispatchOrder order,
            SplineRoadGraph graph,
            AnnoWrProductionEngine production)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (production == null) throw new ArgumentNullException(nameof(production));

            if (order.QuantityUnits <= 0L)
            {
                return null;
            }

            if (!production.TryGetFacility(order.OriginLotId, out FacilityNode? origin) || origin == null ||
                !production.TryGetFacility(order.DestinationLotId, out FacilityNode? dest) || dest == null)
            {
                production.AbortDispatch(order);
                return null;
            }

            int startNode = ResolveNodeId(origin, graph);
            int targetNode = ResolveNodeId(dest, graph);
            if (startNode < 0 || targetNode < 0)
            {
                production.AbortDispatch(order);
                return null;
            }

            PathResult path = graph.FindPath(startNode, targetNode);
            if (!path.Found)
            {
                production.AbortDispatch(order);
                return null;
            }

            SampleInitialPose(graph, startNode, path.EdgeIds, out Vec3F pos, out Vec3F fwd, out int congBp);
            int id = NextAgentId++;
            string goodName = LogisticsCatalog.GetSpec(order.Good).DisplayName;
            string tag = order.IsImportFromCustoms
                ? "Customs Import"
                : order.IsExportToCustoms
                    ? "Customs Export"
                    : $"DO #{order.DistributionOfficeLotId}";

            var truck = new FreightTruck(
                agentId: id,
                label: $"Truck #{id} ({goodName}, {tag})",
                distributionOfficeLotId: order.DistributionOfficeLotId,
                originLotId: origin.LotId,
                originLabel: origin.Label,
                destinationLotId: dest.LotId,
                destinationLabel: dest.Label,
                good: order.Good,
                quantityUnits: order.QuantityUnits,
                cargoCostMinor: order.TotalCostMinor,
                isImportFromCustoms: order.IsImportFromCustoms,
                isExportToCustoms: order.IsExportToCustoms,
                startNodeId: startNode,
                targetNodeId: targetNode,
                edgeIds: path.EdgeIds,
                estimatedTotalSeconds: path.EstimatedSeconds,
                bottleneckJunctionId: path.BottleneckJunctionId,
                bottleneckCongestionBp: path.BottleneckCongestionBp,
                initialPosition: pos,
                initialForward: fwd);

            truck.CurrentCongestionBp = congBp;
            _trucks.Add(truck);
            return truck;
        }

        public PersistentCommuter RegisterOrUpdateCommuter(
            FacilityNode home,
            FacilityNode work,
            FacilityNode shop,
            SplineRoadGraph graph,
            ulong worldSeed,
            bool useNarrowVanillaDayWindow = false)
        {
            if (home == null) throw new ArgumentNullException(nameof(home));
            if (work == null) throw new ArgumentNullException(nameof(work));
            if (shop == null) throw new ArgumentNullException(nameof(shop));
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            int homeNode = ResolveNodeId(home, graph);
            int workNode = ResolveNodeId(work, graph);
            int shopNode = ResolveNodeId(shop, graph);

            if (_commutersByHomeLot.TryGetValue(home.LotId, out PersistentCommuter? existing) && existing != null)
            {
                existing.HomeNodeId = homeNode;
                existing.WorkLotId = work.LotId;
                existing.WorkLabel = work.Label;
                existing.WorkNodeId = workNode;
                existing.ShopLotId = shop.LotId;
                existing.ShopLabel = shop.Label;
                existing.ShopNodeId = shopNode;
                return existing;
            }

            SplitMix64 rng = SplitMix64.Create(worldSeed, 0x434F4D4D55544552UL, home.LotId, NextAgentId);
            int startMin = useNarrowVanillaDayWindow
                ? rng.NextInt(540, 585) // 09:00..09:45 for vanilla 9..17.15 clock
                : rng.NextInt(420, 540); // 07:00..09:00 for Meridian 24h clock
            int endMin = useNarrowVanillaDayWindow
                ? rng.NextInt(965, 1005) // 16:05..16:45
                : rng.NextInt(990, 1110); // 16:30..18:30
            int shopMins = rng.NextInt(25, 55);

            Vec3F initPos = graph.TryGetNode(homeNode, out RoadNode? hn) && hn != null
                ? hn.Position
                : new Vec3F(home.WorldX, 0f, home.WorldZ);

            int id = NextAgentId++;
            ResidentialTier tier = home.ResidentialTier == ResidentialTier.None
                ? ResidentialTier.LowClass
                : home.ResidentialTier;

            var commuter = new PersistentCommuter(
                agentId: id,
                citizenName: BuildCitizenName(rng, id),
                tier: tier,
                homeLotId: home.LotId,
                homeLabel: home.Label,
                homeNodeId: homeNode,
                workLotId: work.LotId,
                workLabel: work.Label,
                workNodeId: workNode,
                shopLotId: shop.LotId,
                shopLabel: shop.Label,
                shopNodeId: shopNode,
                workStartMinuteOfDay: startMin,
                workEndMinuteOfDay: endMin,
                shopDurationMinutes: shopMins,
                initialPosition: initPos);

            _commuters.Add(commuter);
            _commutersByHomeLot[home.LotId] = commuter;
            return commuter;
        }

        public ServiceDispatch? TryDispatchService(
            ServiceDispatchKind kind,
            string label,
            FacilityNode origin,
            FacilityNode destination,
            SplineRoadGraph graph)
        {
            if (origin == null) throw new ArgumentNullException(nameof(origin));
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            if (_services.Count >= DefaultMaxServiceDispatches)
            {
                return null;
            }

            int startNode = ResolveNodeId(origin, graph);
            int targetNode = ResolveNodeId(destination, graph);
            if (startNode < 0 || targetNode < 0)
            {
                return null;
            }

            PathResult path = graph.FindPath(startNode, targetNode);
            if (!path.Found)
            {
                return null;
            }

            SampleInitialPose(graph, startNode, path.EdgeIds, out Vec3F pos, out Vec3F fwd, out int congBp);
            int id = NextAgentId++;

            var svc = new ServiceDispatch(
                agentId: id,
                kind: kind,
                label: label,
                originLotId: origin.LotId,
                originLabel: origin.Label,
                destinationLotId: destination.LotId,
                destinationLabel: destination.Label,
                startNodeId: startNode,
                targetNodeId: targetNode,
                edgeIds: path.EdgeIds,
                bottleneckJunctionId: path.BottleneckJunctionId,
                bottleneckCongestionBp: path.BottleneckCongestionBp,
                initialPosition: pos,
                initialForward: fwd);

            svc.CurrentCongestionBp = congBp;
            _services.Add(svc);
            return svc;
        }

        /// <summary>
        /// Advances all FreightTrucks, 24h PersistentCommuters, and ServiceDispatches along road splines.
        /// Completed freight deliveries are atomically unloaded into destination FIFO slots.
        /// </summary>
        public IReadOnlyList<FreightTruck> StepFrame(
            float deltaSeconds,
            int minuteOfDay24h,
            SplineRoadGraph graph,
            AnnoWrProductionEngine production)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (production == null) throw new ArgumentNullException(nameof(production));

            float dt = Math.Clamp(deltaSeconds, 0f, 1.0f);
            int minute = ((minuteOfDay24h % 1440) + 1440) % 1440;
            var completedTrucks = new List<FreightTruck>();

            // 1. Step Freight Trucks (FIFO cargo in escrow)
            for (int i = _trucks.Count - 1; i >= 0; i--)
            {
                FreightTruck truck = _trucks[i];
                if (!truck.IsActive)
                {
                    _trucks.RemoveAt(i);
                    continue;
                }

                truck.ElapsedTravelSeconds += dt;
                bool arrived = AdvanceAlongEdges(
                    dt,
                    speedMultiplier: 0.92f,
                    graph,
                    truck.EdgeIds,
                    truck.TargetNodeId,
                    truck.CurrentEdgeCursor,
                    truck.EdgeProgressBp,
                    out int nextCursor,
                    out int nextProgressBp,
                    out Vec3F pos,
                    out Vec3F fwd,
                    out int congBp);

                truck.CurrentEdgeCursor = nextCursor;
                truck.EdgeProgressBp = nextProgressBp;
                truck.Position = pos;
                truck.Forward = fwd;
                truck.CurrentCongestionBp = congBp;

                if (arrived)
                {
                    truck.IsActive = false;
                    production.CompleteDelivery(
                        truck.DistributionOfficeLotId,
                        truck.OriginLotId,
                        truck.DestinationLotId,
                        truck.Good,
                        truck.QuantityUnits,
                        truck.CargoCostMinor,
                        truck.IsExportToCustoms);

                    TotalDeliveriesCompleted++;
                    TotalCargoUnitsDelivered += truck.QuantityUnits;
                    completedTrucks.Add(truck);
                    _trucks.RemoveAt(i);
                }
            }

            // 2. Step Persistent 24h Commuters (Home -> Work -> Shop -> Home)
            for (int i = 0; i < _commuters.Count; i++)
            {
                StepCommuter(_commuters[i], dt, minute, graph);
            }

            // 3. Step Service Dispatches (Origin -> Destination -> Return to Base)
            for (int i = _services.Count - 1; i >= 0; i--)
            {
                ServiceDispatch svc = _services[i];
                svc.ElapsedSeconds += dt;
                int goalNode = svc.ReturningToBase ? svc.StartNodeId : svc.TargetNodeId;

                bool arrived = AdvanceAlongEdges(
                    dt,
                    speedMultiplier: svc.Kind == ServiceDispatchKind.GuestWorkerBus ? 0.95f : 1.25f,
                    graph,
                    svc.EdgeIds,
                    goalNode,
                    svc.CurrentEdgeCursor,
                    svc.EdgeProgressBp,
                    out int nextCursor,
                    out int nextProgressBp,
                    out Vec3F pos,
                    out Vec3F fwd,
                    out int congBp);

                svc.CurrentEdgeCursor = nextCursor;
                svc.EdgeProgressBp = nextProgressBp;
                svc.Position = pos;
                svc.Forward = fwd;
                svc.CurrentCongestionBp = congBp;

                if (arrived)
                {
                    if (!svc.ReturningToBase)
                    {
                        svc.ReturningToBase = true;
                        PathResult retPath = graph.FindPath(svc.TargetNodeId, svc.StartNodeId);
                        if (retPath.Found)
                        {
                            svc.EdgeIds = retPath.EdgeIds;
                            svc.CurrentEdgeCursor = 0;
                            svc.EdgeProgressBp = 0;
                            svc.BottleneckJunctionId = retPath.BottleneckJunctionId;
                            svc.BottleneckCongestionBp = retPath.BottleneckCongestionBp;
                            continue;
                        }
                    }

                    svc.IsActive = false;
                    svc.DispatchesCompleted++;
                    TotalServiceDispatchesCompleted++;
                    _services.RemoveAt(i);
                }
            }

            return completedTrucks;
        }

        public void RerouteActiveAgents(SplineRoadGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            for (int i = 0; i < _trucks.Count; i++)
            {
                FreightTruck t = _trucks[i];
                if (RerouteFromCurrentEdge(t.EdgeIds, t.CurrentEdgeCursor, t.TargetNodeId, t.Position, graph, out int[]? newEdges, out int newCursor, out int newProg, out int bJunc, out int bCong))
                {
                    t.EdgeIds = newEdges!;
                    t.CurrentEdgeCursor = newCursor;
                    if (newProg >= 0) t.EdgeProgressBp = newProg;
                    t.BottleneckJunctionId = bJunc;
                    t.BottleneckCongestionBp = bCong;
                }
            }

            for (int i = 0; i < _commuters.Count; i++)
            {
                PersistentCommuter c = _commuters[i];
                if (!c.IsInTransit) continue;
                int goal = GetCommuterTargetNode(c);
                if (RerouteFromCurrentEdge(c.EdgeIds, c.CurrentEdgeCursor, goal, c.Position, graph, out int[]? newEdges, out int newCursor, out int newProg, out int bJunc, out int bCong))
                {
                    c.EdgeIds = newEdges!;
                    c.CurrentEdgeCursor = newCursor;
                    if (newProg >= 0) c.EdgeProgressBp = newProg;
                    c.BottleneckJunctionId = bJunc;
                    c.BottleneckCongestionBp = bCong;
                }
            }

            for (int i = 0; i < _services.Count; i++)
            {
                ServiceDispatch s = _services[i];
                int goal = s.ReturningToBase ? s.StartNodeId : s.TargetNodeId;
                if (RerouteFromCurrentEdge(s.EdgeIds, s.CurrentEdgeCursor, goal, s.Position, graph, out int[]? newEdges, out int newCursor, out int newProg, out int bJunc, out int bCong))
                {
                    s.EdgeIds = newEdges!;
                    s.CurrentEdgeCursor = newCursor;
                    if (newProg >= 0) s.EdgeProgressBp = newProg;
                    s.BottleneckJunctionId = bJunc;
                    s.BottleneckCongestionBp = bCong;
                }
            }
        }

        public int PickNearestAgentId(float worldX, float worldZ, float maxRadiusMeters = 35f)
        {
            int bestId = -1;
            float bestDistSq = maxRadiusMeters * maxRadiusMeters;

            for (int i = 0; i < _trucks.Count; i++)
            {
                FreightTruck t = _trucks[i];
                float dx = t.Position.X - worldX;
                float dz = t.Position.Z - worldZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = t.AgentId;
                }
            }

            for (int i = 0; i < _services.Count; i++)
            {
                ServiceDispatch s = _services[i];
                float dx = s.Position.X - worldX;
                float dz = s.Position.Z - worldZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = s.AgentId;
                }
            }

            for (int i = 0; i < _commuters.Count; i++)
            {
                PersistentCommuter c = _commuters[i];
                if (!c.IsInTransit) continue;
                float dx = c.Position.X - worldX;
                float dz = c.Position.Z - worldZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = c.AgentId;
                }
            }

            return bestId;
        }

        public AgentInspectionReport? InspectAgent(int agentId, SplineRoadGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            for (int i = 0; i < _trucks.Count; i++)
            {
                FreightTruck t = _trucks[i];
                if (t.AgentId != agentId) continue;

                string goodName = LogisticsCatalog.GetSpec(t.Good).DisplayName;
                IReadOnlyList<Vec3F> pts = graph.ExtractWaypoints(t.EdgeIds);
                string status = t.IsDelayed
                    ? $"DELAYED in traffic ({t.CurrentCongestionBp / 100}% congestion)"
                    : $"In Transit ({t.CurrentEdgeCursor + 1}/{Math.Max(1, t.EdgeIds.Length)} segments)";

                string bottleneck = t.BottleneckCongestionBp > 0
                    ? $"Junction #{t.BottleneckJunctionId} ({t.BottleneckCongestionBp / 100}% jam)"
                    : "Clear route";

                return new AgentInspectionReport(
                    agentId: t.AgentId,
                    kind: AntHillAgentKind.FreightTruck,
                    title: t.Label,
                    statusLine: status,
                    originSummary: $"Origin: {t.OriginLabel} (Lot #{t.OriginLotId})",
                    destinationSummary: $"Dest: {t.DestinationLabel} (Lot #{t.DestinationLotId})",
                    cargoOrScheduleSummary: $"FIFO Cargo Escrow: {t.QuantityUnits}u {goodName} (Cost ${(t.CargoCostMinor / 100.0):0.00})",
                    routeSummary: $"A* Route: {t.EdgeIds.Length} edges | Elapsed {t.ElapsedTravelSeconds:0.0}s / Est {t.EstimatedTotalSeconds:0.0}s",
                    bottleneckSummary: $"Bottleneck: {bottleneck}",
                    worldPosition: t.Position,
                    activeEdgeIds: t.EdgeIds,
                    activePathWaypoints: pts,
                    currentCongestionBp: t.CurrentCongestionBp,
                    bottleneckJunctionId: t.BottleneckJunctionId,
                    bottleneckCongestionBp: t.BottleneckCongestionBp,
                    isDelayed: t.IsDelayed);
            }

            for (int i = 0; i < _commuters.Count; i++)
            {
                PersistentCommuter c = _commuters[i];
                if (c.AgentId != agentId) continue;

                IReadOnlyList<Vec3F> pts = c.IsInTransit ? graph.ExtractWaypoints(c.EdgeIds) : Array.Empty<Vec3F>();
                string bottleneck = c.BottleneckCongestionBp > 0
                    ? $"Junction #{c.BottleneckJunctionId} ({c.BottleneckCongestionBp / 100}% jam)"
                    : "Free flow";

                return new AgentInspectionReport(
                    agentId: c.AgentId,
                    kind: AntHillAgentKind.Commuter,
                    title: $"{c.CitizenName} ({c.Tier})",
                    statusLine: $"Leg: {c.CurrentLeg} | Trips Done: {c.TripsCompleted}",
                    originSummary: $"Home: {c.HomeLabel} (Lot #{c.HomeLotId})",
                    destinationSummary: $"Work: {c.WorkLabel} -> Shop: {c.ShopLabel}",
                    cargoOrScheduleSummary: $"Shift {FormatMinute(c.WorkStartMinuteOfDay)}-{FormatMinute(c.WorkEndMinuteOfDay)} + {c.ShopDurationMinutes}m errands",
                    routeSummary: c.IsInTransit
                        ? $"A* Route: {c.EdgeIds.Length} edges | Segment {c.CurrentEdgeCursor + 1}/{Math.Max(1, c.EdgeIds.Length)}"
                        : $"Parked at {c.CurrentLeg} (Last commute {c.LastCompletedTripSeconds}s)",
                    bottleneckSummary: $"Bottleneck: {bottleneck}",
                    worldPosition: c.Position,
                    activeEdgeIds: c.IsInTransit ? c.EdgeIds : Array.Empty<int>(),
                    activePathWaypoints: pts,
                    currentCongestionBp: c.CurrentCongestionBp,
                    bottleneckJunctionId: c.BottleneckJunctionId,
                    bottleneckCongestionBp: c.BottleneckCongestionBp,
                    isDelayed: c.IsDelayed);
            }

            for (int i = 0; i < _services.Count; i++)
            {
                ServiceDispatch s = _services[i];
                if (s.AgentId != agentId) continue;

                IReadOnlyList<Vec3F> pts = graph.ExtractWaypoints(s.EdgeIds);
                string bottleneck = s.BottleneckCongestionBp > 0
                    ? $"Junction #{s.BottleneckJunctionId} ({s.BottleneckCongestionBp / 100}% jam)"
                    : "Clear response corridor";

                return new AgentInspectionReport(
                    agentId: s.AgentId,
                    kind: AntHillAgentKind.ServiceDispatch,
                    title: s.Label,
                    statusLine: s.ReturningToBase ? "Returning to Base" : "En Route to Dispatch",
                    originSummary: $"Base: {s.OriginLabel} (Lot #{s.OriginLotId})",
                    destinationSummary: $"Target: {s.DestinationLabel} (Lot #{s.DestinationLotId})",
                    cargoOrScheduleSummary: $"Service Kind: {s.Kind}",
                    routeSummary: $"A* Route: {s.EdgeIds.Length} edges | Elapsed {s.ElapsedSeconds:0.0}s",
                    bottleneckSummary: $"Bottleneck: {bottleneck}",
                    worldPosition: s.Position,
                    activeEdgeIds: s.EdgeIds,
                    activePathWaypoints: pts,
                    currentCongestionBp: s.CurrentCongestionBp,
                    bottleneckJunctionId: s.BottleneckJunctionId,
                    bottleneckCongestionBp: s.BottleneckCongestionBp,
                    isDelayed: s.IsDelayed);
            }

            return null;
        }

        internal void AddRestoredTruck(FreightTruck truck) => _trucks.Add(truck);

        internal void AddRestoredCommuter(PersistentCommuter commuter)
        {
            _commuters.Add(commuter);
            _commutersByHomeLot[commuter.HomeLotId] = commuter;
        }

        internal void AddRestoredService(ServiceDispatch dispatch) => _services.Add(dispatch);

        private void StepCommuter(PersistentCommuter c, float dt, int minuteOfDay, SplineRoadGraph graph)
        {
            // Trigger 24h schedule transitions
            if (c.CurrentLeg == CommuterTripLeg.AtHome &&
                minuteOfDay >= c.WorkStartMinuteOfDay &&
                minuteOfDay < c.WorkEndMinuteOfDay &&
                c.LastDispatchMinuteOfDay != c.WorkStartMinuteOfDay)
            {
                c.LastDispatchMinuteOfDay = c.WorkStartMinuteOfDay;
                StartCommuterLeg(c, CommuterTripLeg.HomeToWork, c.HomeNodeId, c.WorkNodeId, graph);
            }
            else if (c.CurrentLeg == CommuterTripLeg.AtWork &&
                     minuteOfDay >= c.WorkEndMinuteOfDay)
            {
                StartCommuterLeg(c, CommuterTripLeg.WorkToShop, c.WorkNodeId, c.ShopNodeId, graph);
            }
            else if (c.CurrentLeg == CommuterTripLeg.Shopping &&
                     minuteOfDay >= (c.WorkEndMinuteOfDay + c.ShopDurationMinutes))
            {
                StartCommuterLeg(c, CommuterTripLeg.ShopToHome, c.ShopNodeId, c.HomeNodeId, graph);
            }
            else if (c.CurrentLeg == CommuterTripLeg.AtWork && minuteOfDay < c.WorkStartMinuteOfDay)
            {
                // Wrapped past midnight: reset to AtHome cleanly
                c.CurrentLeg = CommuterTripLeg.AtHome;
                c.LastDispatchMinuteOfDay = -1;
            }
            else if (c.CurrentLeg == CommuterTripLeg.Shopping && minuteOfDay < c.WorkStartMinuteOfDay)
            {
                c.CurrentLeg = CommuterTripLeg.AtHome;
                c.LastDispatchMinuteOfDay = -1;
            }

            if (!c.IsInTransit)
            {
                return;
            }

            c.CurrentLegElapsedSeconds += dt;
            int targetNode = GetCommuterTargetNode(c);
            bool arrived = AdvanceAlongEdges(
                dt,
                speedMultiplier: 1.15f,
                graph,
                c.EdgeIds,
                targetNode,
                c.CurrentEdgeCursor,
                c.EdgeProgressBp,
                out int nextCursor,
                out int nextProgressBp,
                out Vec3F pos,
                out Vec3F fwd,
                out int congBp);

            c.CurrentEdgeCursor = nextCursor;
            c.EdgeProgressBp = nextProgressBp;
            c.Position = pos;
            c.Forward = fwd;
            c.CurrentCongestionBp = congBp;

            if (arrived)
            {
                c.LastCompletedTripSeconds = Math.Max(1, (int)Math.Round(c.CurrentLegElapsedSeconds));
                c.CurrentLegElapsedSeconds = 0f;
                c.EdgeIds = Array.Empty<int>();
                c.CurrentEdgeCursor = 0;
                c.EdgeProgressBp = 0;

                if (c.CurrentLeg == CommuterTripLeg.HomeToWork)
                {
                    c.CurrentLeg = CommuterTripLeg.AtWork;
                }
                else if (c.CurrentLeg == CommuterTripLeg.WorkToShop)
                {
                    c.CurrentLeg = CommuterTripLeg.Shopping;
                }
                else
                {
                    c.CurrentLeg = CommuterTripLeg.AtHome;
                    c.LastDispatchMinuteOfDay = -1;
                    c.TripsCompleted++;
                    TotalCommuterTripsCompleted++;
                }
            }
        }

        private static void StartCommuterLeg(
            PersistentCommuter c,
            CommuterTripLeg leg,
            int startNodeId,
            int targetNodeId,
            SplineRoadGraph graph)
        {
            c.CurrentLeg = leg;
            c.CurrentLegElapsedSeconds = 0f;
            c.CurrentEdgeCursor = 0;
            c.EdgeProgressBp = 0;

            PathResult path = graph.FindPath(startNodeId, targetNodeId);
            if (path.Found)
            {
                c.EdgeIds = path.EdgeIds;
                c.BottleneckJunctionId = path.BottleneckJunctionId;
                c.BottleneckCongestionBp = path.BottleneckCongestionBp;
                SampleInitialPose(graph, startNodeId, path.EdgeIds, out Vec3F pos, out Vec3F fwd, out int congBp);
                c.Position = pos;
                c.Forward = fwd;
                c.CurrentCongestionBp = congBp;
            }
            else
            {
                // No road route: remain safely at start node and mark immediate arrival on next step
                c.EdgeIds = Array.Empty<int>();
                c.BottleneckJunctionId = -1;
                c.BottleneckCongestionBp = 0;
            }
        }

        private static int GetCommuterTargetNode(PersistentCommuter c)
        {
            switch (c.CurrentLeg)
            {
                case CommuterTripLeg.HomeToWork: return c.WorkNodeId;
                case CommuterTripLeg.WorkToShop: return c.ShopNodeId;
                case CommuterTripLeg.ShopToHome: return c.HomeNodeId;
                default: return c.HomeNodeId;
            }
        }

        private static bool AdvanceAlongEdges(
            float dt,
            float speedMultiplier,
            SplineRoadGraph graph,
            int[] edgeIds,
            int targetNodeId,
            int currentCursor,
            int currentProgressBp,
            out int nextCursor,
            out int nextProgressBp,
            out Vec3F position,
            out Vec3F forward,
            out int congestionBp)
        {
            nextCursor = currentCursor;
            nextProgressBp = currentProgressBp;
            congestionBp = 0;

            if (edgeIds == null || edgeIds.Length == 0 || currentCursor >= edgeIds.Length)
            {
                if (graph.TryGetNode(targetNodeId, out RoadNode? tn) && tn != null)
                {
                    position = tn.Position;
                    congestionBp = tn.CongestionBp;
                }
                else
                {
                    position = Vec3F.Zero;
                }

                forward = new Vec3F(0f, 0f, 1f);
                return true;
            }

            int cursor = Math.Clamp(currentCursor, 0, edgeIds.Length - 1);
            int progBp = Math.Clamp(currentProgressBp, 0, 10000);
            float remainingDt = dt;
            Vec3F lastPos = Vec3F.Zero;
            Vec3F lastFwd = new Vec3F(0f, 0f, 1f);
            int lastCong = 0;

            while (remainingDt > 0.0001f && cursor < edgeIds.Length)
            {
                if (!graph.TryGetEdge(edgeIds[cursor], out RoadEdge? edge) || edge == null)
                {
                    cursor++;
                    progBp = 0;
                    continue;
                }

                lastCong = edge.CongestionBp;
                if (graph.TryGetNode(edge.ToNodeId, out RoadNode? toNode) && toNode != null)
                {
                    lastCong = Math.Max(lastCong, toNode.CongestionBp);
                }

                float speedMps = Math.Max(1.0f, edge.EffectiveSpeedMps * speedMultiplier);
                float distToMove = speedMps * remainingDt;
                float edgeRemainingMeters = edge.LengthMeters * ((10000 - progBp) / 10000f);

                if (distToMove < edgeRemainingMeters)
                {
                    int deltaBp = Math.Max(1, (int)Math.Round((distToMove / edge.LengthMeters) * 10000f));
                    progBp = Math.Min(9999, progBp + deltaBp);
                    edge.SamplePoseAtBp(progBp, out lastPos, out lastFwd);
                    nextCursor = cursor;
                    nextProgressBp = progBp;
                    position = lastPos;
                    forward = lastFwd;
                    congestionBp = lastCong;
                    return false;
                }

                // Finish current edge and carry leftover time into the next edge
                float timeUsed = edgeRemainingMeters / speedMps;
                remainingDt = Math.Max(0f, remainingDt - timeUsed);
                edge.SamplePoseAtBp(10000, out lastPos, out lastFwd);
                cursor++;
                progBp = 0;
            }

            if (cursor >= edgeIds.Length)
            {
                if (graph.TryGetNode(targetNodeId, out RoadNode? tn) && tn != null)
                {
                    lastPos = tn.Position;
                }

                nextCursor = edgeIds.Length;
                nextProgressBp = 10000;
                position = lastPos;
                forward = lastFwd;
                congestionBp = lastCong;
                return true;
            }

            if (graph.TryGetEdge(edgeIds[cursor], out RoadEdge? curEdge) && curEdge != null)
            {
                curEdge.SamplePoseAtBp(progBp, out lastPos, out lastFwd);
                lastCong = curEdge.CongestionBp;
            }

            nextCursor = cursor;
            nextProgressBp = progBp;
            position = lastPos;
            forward = lastFwd;
            congestionBp = lastCong;
            return false;
        }

        private static void SampleInitialPose(
            SplineRoadGraph graph,
            int startNodeId,
            int[] edgeIds,
            out Vec3F pos,
            out Vec3F fwd,
            out int congBp)
        {
            if (edgeIds != null && edgeIds.Length > 0 &&
                graph.TryGetEdge(edgeIds[0], out RoadEdge? edge) && edge != null)
            {
                edge.SamplePoseAtBp(0, out pos, out fwd);
                congBp = edge.CongestionBp;
                return;
            }

            pos = graph.TryGetNode(startNodeId, out RoadNode? n) && n != null ? n.Position : Vec3F.Zero;
            fwd = new Vec3F(0f, 0f, 1f);
            congBp = n != null ? n.CongestionBp : 0;
        }

        private static int ResolveNodeId(FacilityNode node, SplineRoadGraph graph)
        {
            if (node.RoadNodeId >= 0 && graph.TryGetNode(node.RoadNodeId, out _))
            {
                return node.RoadNodeId;
            }

            int nearest = graph.FindNearestNodeId(node.WorldX, node.WorldZ);
            if (nearest >= 0)
            {
                node.RoadNodeId = nearest;
            }

            return nearest;
        }

        private static bool RerouteFromCurrentEdge(
            int[] oldEdges,
            int oldCursor,
            int targetNodeId,
            Vec3F pos,
            SplineRoadGraph graph,
            out int[]? newEdges,
            out int newCursor,
            out int newProgressBp,
            out int bottleneckJunctionId,
            out int bottleneckCongestionBp)
        {
            newEdges = null;
            newCursor = 0;
            newProgressBp = 0;
            bottleneckJunctionId = -1;
            bottleneckCongestionBp = 0;

            if (oldEdges != null && oldCursor >= 0 && oldCursor < oldEdges.Length &&
                graph.TryGetEdge(oldEdges[oldCursor], out RoadEdge? curEdge) && curEdge != null)
            {
                PathResult tail = graph.FindPath(curEdge.ToNodeId, targetNodeId);
                if (!tail.Found)
                {
                    return false;
                }

                var combined = new int[1 + tail.EdgeIds.Length];
                combined[0] = curEdge.EdgeId;
                Array.Copy(tail.EdgeIds, 0, combined, 1, tail.EdgeIds.Length);
                newEdges = combined;
                newCursor = 0;
                // Keep progress along current edge unchanged by letting caller preserve or reset cleanly;
                // since we keep curEdge as index 0, we preserve exact progress along curEdge if needed,
                // or advance from 0 when cursor advances. Here 0 is safe only if edge restarted; wait:
                // returning -1 signals keep existing progressBp on curEdge!
                newProgressBp = -1;
                bottleneckJunctionId = tail.BottleneckJunctionId;
                bottleneckCongestionBp = Math.Max(curEdge.CongestionBp, tail.BottleneckCongestionBp);
                return true;
            }

            int nearest = graph.FindNearestNodeId(pos.X, pos.Z);
            if (nearest < 0)
            {
                return false;
            }

            PathResult direct = graph.FindPath(nearest, targetNodeId);
            if (!direct.Found)
            {
                return false;
            }

            newEdges = direct.EdgeIds;
            newCursor = 0;
            newProgressBp = 0;
            bottleneckJunctionId = direct.BottleneckJunctionId;
            bottleneckCongestionBp = direct.BottleneckCongestionBp;
            return true;
        }

        private static string BuildCitizenName(SplitMix64 rng, int id)
        {
            string[] first = { "Elena", "Marcus", "Sora", "Viktor", "Nadia", "Tomas", "Claire", "Lukas", "Hana", "Mateo" };
            string[] last = { "Kovac", "Lind", "Sato", "Novak", "Mercer", "Vogel", "Reyes", "Keller", "Bauer", "Morita" };
            int f = rng.NextInt(0, first.Length);
            int l = rng.NextInt(0, last.Length);
            return $"{first[f]} {last[l]} #{id}";
        }

        private static string FormatMinute(int minuteOfDay)
        {
            int h = Math.Clamp(minuteOfDay / 60, 0, 23);
            int m = Math.Clamp(minuteOfDay % 60, 0, 59);
            return $"{h:00}:{m:00}";
        }
    }
}
