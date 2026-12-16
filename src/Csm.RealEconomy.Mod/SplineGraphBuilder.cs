using System;
using System.Collections.Generic;
using System.Reflection;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.Logistics;
using UnityEngine;

namespace Csm.RealEconomy.Mod
{
    /// <summary>
    /// Bridges live Citystate Metropolis road splines (SGModEdit), burst-safe congestion arrays
    /// (TrafficManager.allNodeCongestion &amp; TrafficNetwork.roadFlows), real city lots (LotManager.lots),
    /// Rural Industries detection, and read-only Sun._.hour into our pure SplineRoadGraph + AnnoWrProductionEngine.
    /// </summary>
    internal static class SplineGraphBuilder
    {
        public const int VirtualCustomsLotId = -9001;
        public const int VirtualDistributionOfficeLotId = -9002;
        private const int VirtualEndpointNodeBase = 1_000_000;

        private static readonly LogisticsGood[] Tier1Cycle =
        {
            LogisticsGood.ProcessedFood,
            LogisticsGood.Lumber,
            LogisticsGood.Steel,
            LogisticsGood.Concrete,
            LogisticsGood.Fuel,
            LogisticsGood.Textiles
        };

        private static readonly LogisticsGood[] Tier2Cycle =
        {
            LogisticsGood.ConstructionPrefabs,
            LogisticsGood.ConsumerGoods,
            LogisticsGood.Machinery,
            LogisticsGood.PharmaMedical,
            LogisticsGood.LuxuryCulture
        };

        public static void RebuildRoadGraph(
            SplineRoadGraph graph,
            out int roadCount,
            out int junctionCount)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            graph.Clear();
            roadCount = 0;
            junctionCount = 0;

            int juncSlots = Math.Max(0, SGModEdit.JunctionSlots);
            for (int j = 0; j < juncSlots; j++)
            {
                if (!SGModEdit.TryGetJunction(j, out SGModEdit.Junction junc))
                {
                    continue;
                }

                int nodeId = junc.index >= 0 ? junc.index : j;
                var pos = new Vec3F(junc.center.x, junc.center.y, junc.center.z);
                graph.AddOrUpdateNode(nodeId, nodeId, pos, congestionBp: 0);
                junctionCount++;
            }

            float[]? speedLimits = TrafficNetwork.roadSpeedLimits;
            int roadSlots = Math.Max(0, SGModEdit.RoadSlots);
            int nextVirtualNodeId = VirtualEndpointNodeBase;

            for (int r = 0; r < roadSlots; r++)
            {
                if (!SGModEdit.TryGetRoad(r, out SGModEdit.Road road))
                {
                    continue;
                }

                int roadIdx = road.index >= 0 ? road.index : r;
                Vec3F[] polyline = SampleRoadPolyline(road);
                if (polyline.Length < 2)
                {
                    continue;
                }

                int startNodeId = ResolveOrCreateEndpointNode(
                    graph,
                    road.startJunction,
                    polyline[0],
                    ref nextVirtualNodeId);

                int endNodeId = ResolveOrCreateEndpointNode(
                    graph,
                    road.endJunction,
                    polyline[polyline.Length - 1],
                    ref nextVirtualNodeId);

                if (startNodeId == endNodeId)
                {
                    continue;
                }

                float polyLen = ComputePolylineLength(polyline);
                float lengthM = Math.Max(2f, Math.Max(road.length, polyLen));
                float speedMps = 13.89f; // 50 km/h default
                if (speedLimits != null && roadIdx >= 0 && roadIdx < speedLimits.Length &&
                    !float.IsNaN(speedLimits[roadIdx]) && speedLimits[roadIdx] > 1.0f)
                {
                    speedMps = Mathf.Clamp(speedLimits[roadIdx], 3.0f, 45.0f);
                }

                graph.AddBidirectionalRoad(
                    roadSlotIndex: roadIdx,
                    nodeA: startNodeId,
                    nodeB: endNodeId,
                    lengthMeters: lengthM,
                    speedLimitMps: speedMps,
                    polylineAToB: polyline,
                    congestionBp: 0);

                roadCount++;
            }
        }

        /// <summary>
        /// Samples TrafficManager.allNodeCongestion and TrafficNetwork.roadFlows safely on the main thread.
        /// MUST ONLY be called inside SGModAPI.TrafficUpdated.
        /// </summary>
        public static int SampleCongestionIntoGraph(SplineRoadGraph graph)
        {
            float[]? nodeCongestion = TrafficManager.allNodeCongestion;
            float[]? roadFlows = TrafficNetwork.roadFlows;

            int cityAvgBp = 0;
            if (nodeCongestion != null && nodeCongestion.Length > 0)
            {
                float sum = 0f;
                int count = 0;
                int stride = nodeCongestion.Length > 4096 ? (nodeCongestion.Length / 2048) : 1;
                for (int i = 0; i < nodeCongestion.Length; i += stride)
                {
                    float c = nodeCongestion[i];
                    if (float.IsNaN(c) || float.IsInfinity(c) || c <= 0f)
                    {
                        continue;
                    }

                    float pct = c <= 1.0f ? c * 100f : Mathf.Min(100f, c);
                    sum += pct;
                    count++;
                }

                float avgPct = count > 0 ? (sum / count) : 0f;
                cityAvgBp = Mathf.Clamp(Mathf.RoundToInt(avgPct * 100f), 0, 10000);

                // Update junction nodes mapped in graph
                foreach (RoadNode node in graph.Nodes)
                {
                    int jIdx = node.JunctionIndex;
                    if (jIdx >= 0 && jIdx < nodeCongestion.Length)
                    {
                        float raw = nodeCongestion[jIdx];
                        if (!float.IsNaN(raw) && !float.IsInfinity(raw) && raw >= 0f)
                        {
                            float pct = raw <= 1.0f ? raw * 100f : Mathf.Min(100f, raw);
                            graph.UpdateJunctionCongestion(jIdx, Mathf.Clamp(Mathf.RoundToInt(pct * 100f), 0, 10000));
                        }
                    }
                }
            }

            if (roadFlows != null && roadFlows.Length > 0)
            {
                var updatedSlots = new HashSet<int>();
                foreach (RoadEdge edge in graph.Edges)
                {
                    int slot = edge.RoadSlotIndex;
                    if (slot < 0 || slot >= roadFlows.Length || !updatedSlots.Add(slot))
                    {
                        continue;
                    }

                    float flow = roadFlows[slot];
                    int flowBp = 0;
                    if (!float.IsNaN(flow) && !float.IsInfinity(flow) && flow > 0f)
                    {
                        // Map road flow volume smoothly onto 0..9500 bp congestion
                        flowBp = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(1f, flow / 220f) * 9000f), 0, 9500);
                    }

                    int juncBp = 0;
                    if (graph.TryGetNode(edge.FromNodeId, out RoadNode? fn) && fn != null)
                    {
                        juncBp = Math.Max(juncBp, fn.CongestionBp);
                    }
                    if (graph.TryGetNode(edge.ToNodeId, out RoadNode? tn) && tn != null)
                    {
                        juncBp = Math.Max(juncBp, tn.CongestionBp);
                    }

                    int combinedBp = Math.Max(flowBp, (juncBp * 75) / 100);
                    graph.UpdateRoadCongestion(slot, combinedBp);
                }
            }

            return cityAvgBp;
        }

        public static void SyncCityLotsToFacilities(
            AnnoWrProductionEngine production,
            ResourceDepositGrid deposits,
            SplineRoadGraph graph,
            int defaultImportTariffBp,
            int defaultGuestWorkerQuota,
            out bool ruralIndustriesDetected,
            out int ruralLotCount)
        {
            if (production == null) throw new ArgumentNullException(nameof(production));
            if (deposits == null) throw new ArgumentNullException(nameof(deposits));
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            ruralIndustriesDetected = IsRuralIndustriesAssemblyLoaded();
            ruralLotCount = 0;

            var activeLotIds = new HashSet<int>();
            LotUnit[]? lots = LotManager.lots;
            int limit = lots != null ? lots.Length : 0;
            if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
            {
                limit = LotManager._.nextAvailableIndex;
            }

            bool hasPlayerDo = false;
            bool hasPlayerCustoms = false;
            bool hasWarehouse = false;

            if (lots != null)
            {
                for (int i = 0; i < limit; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null)
                    {
                        continue;
                    }

                    LotData ld = lot.data;
                    if (ld.state != LotState.Built &&
                        ld.state != LotState.Upgrading &&
                        ld.state != LotState.Constructing)
                    {
                        continue;
                    }

                    int lotId = ld.lotIndex >= 0 ? ld.lotIndex : i;
                    activeLotIds.Add(lotId);

                    float wx = ld.center.x;
                    float wz = ld.center.z;
                    int roadNodeId = graph.FindNearestNodeId(wx, wz);

                    ClassifyLot(
                        lot,
                        ld,
                        lotId,
                        deposits,
                        out FacilityRole role,
                        out ResidentialTier resTier,
                        out LogisticsGood primaryGood,
                        out int depositRichnessBp,
                        out bool isRuralFarm,
                        out string label);

                    if (isRuralFarm)
                    {
                        ruralIndustriesDetected = true;
                        ruralLotCount++;
                    }

                    var node = new FacilityNode(lotId, label, role, wx, wz, primaryGood, resTier)
                    {
                        RoadNodeId = roadNodeId,
                        DepositRichnessBp = depositRichnessBp,
                        Workers = Math.Max(0, ld.workers),
                        Jobs = Math.Max(0, ld.jobs),
                        Residents = Math.Max(0, ld.residents),
                        IsRuralFarm = isRuralFarm
                    };

                    FacilityNode saved = production.AddOrUpdateFacility(node);
                    if (saved.Role == FacilityRole.DistributionOffice) hasPlayerDo = true;
                    if (saved.Role == FacilityRole.BorderCustoms) hasPlayerCustoms = true;
                    if (saved.Role == FacilityRole.Warehouse) hasWarehouse = true;
                }
            }

            // Promote one service depot or large industrial lot to Warehouse if none designated yet
            if (!hasWarehouse)
            {
                foreach (FacilityNode f in production.Facilities.Values)
                {
                    if (!f.IsPlayerDesignated && f.Role == FacilityRole.Extractor && f.LotId >= 0 && (f.LotId % 5 == 0))
                    {
                        f.Role = FacilityRole.Warehouse;
                        f.ConfigureDefaultSlots();
                        hasWarehouse = true;
                        break;
                    }
                }
            }

            // Remove demolished lots (except synthetic municipal Border Customs & DO)
            var toRemove = new List<int>();
            foreach (int id in production.Facilities.Keys)
            {
                if (id >= 0 && !activeLotIds.Contains(id))
                {
                    toRemove.Add(id);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                production.RemoveFacility(toRemove[i]);
            }

            // Ensure municipal Border Customs at the outermost road node when roads exist
            if (!hasPlayerCustoms && graph.NodeCount > 0)
            {
                int borderNodeId = graph.FindOutermostBorderNodeId();
                Vec3F bPos = graph.TryGetNode(borderNodeId, out RoadNode? bn) && bn != null ? bn.Position : Vec3F.Zero;
                var customs = new FacilityNode(
                    VirtualCustomsLotId,
                    "Highway Border Customs Gate",
                    FacilityRole.BorderCustoms,
                    bPos.X,
                    bPos.Z,
                    LogisticsGood.ConsumerGoods)
                {
                    RoadNodeId = borderNodeId,
                    ImportTariffBp = defaultImportTariffBp,
                    GuestWorkerVisaQuota = defaultGuestWorkerQuota
                };
                production.AddOrUpdateFacility(customs);
            }

            // Ensure municipal Distribution Office when city has lots & roads
            if (!hasPlayerDo && activeLotIds.Count > 0 && graph.NodeCount > 0)
            {
                int doNodeId = FindCentroidRoadNodeId(production.Facilities.Values, graph);
                Vec3F doPos = graph.TryGetNode(doNodeId, out RoadNode? dn) && dn != null ? dn.Position : Vec3F.Zero;
                var office = new FacilityNode(
                    VirtualDistributionOfficeLotId,
                    "Central Distribution Office",
                    FacilityRole.DistributionOffice,
                    doPos.X,
                    doPos.Z,
                    LogisticsGood.ProcessedFood)
                {
                    RoadNodeId = doNodeId,
                    MaxActiveTrucks = 10,
                    TruckCapacityUnits = 45L
                };
                production.AddOrUpdateFacility(office);
            }
        }

        public static void SyncPersistentCommuters(
            AntHillAgentEngine agents,
            AnnoWrProductionEngine production,
            SplineRoadGraph graph,
            ulong worldSeed,
            bool isMeridian24h,
            int maxCommuters = 48)
        {
            if (graph.NodeCount < 2)
            {
                return;
            }

            var homes = new List<FacilityNode>();
            var works = new List<FacilityNode>();
            var shops = new List<FacilityNode>();

            foreach (FacilityNode f in production.Facilities.Values)
            {
                if (f.Role == FacilityRole.ResidentialConsumer) homes.Add(f);
                else if (f.Role == FacilityRole.Extractor || f.Role == FacilityRole.Refinery || f.Role == FacilityRole.Factory || f.Role == FacilityRole.Warehouse) works.Add(f);
                else if (f.Role == FacilityRole.MarketCommercial) shops.Add(f);
            }

            if (homes.Count == 0) return;
            if (works.Count == 0 && shops.Count > 0) works.AddRange(shops);
            if (shops.Count == 0 && works.Count > 0) shops.AddRange(works);
            if (works.Count == 0 || shops.Count == 0) return;

            homes.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            works.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            shops.Sort((a, b) => a.LotId.CompareTo(b.LotId));

            int target = Math.Min(maxCommuters, homes.Count);
            int stride = Math.Max(1, homes.Count / Math.Max(1, target));

            for (int i = 0, spawned = 0; i < homes.Count && spawned < target; i += stride, spawned++)
            {
                FacilityNode home = homes[i];
                FacilityNode work = works[(i * 7 + 3) % works.Count];
                FacilityNode shop = shops[(i * 5 + 1) % shops.Count];

                agents.RegisterOrUpdateCommuter(
                    home,
                    work,
                    shop,
                    graph,
                    worldSeed,
                    useNarrowVanillaDayWindow: !isMeridian24h);
            }
        }

        /// <summary>
        /// Reads Sun._.hour strictly READ-ONLY (Meridian / Mod 6 own Sun._.hour).
        /// </summary>
        public static void ReadSunClockInfo(out int minuteOfDay24h, out bool isMeridian24h)
        {
            try
            {
                if (Sun._ != null)
                {
                    float hour = Sun._.hour;
                    if (!float.IsNaN(hour) && !float.IsInfinity(hour))
                    {
                        isMeridian24h = Sun._.minHour < 6f || Sun._.maxHour > 19f;
                        int mins = Mathf.RoundToInt(hour * 60f);
                        minuteOfDay24h = ((mins % 1440) + 1440) % 1440;
                        return;
                    }
                }
            }
            catch
            {
                // Ignore if Sun singleton unavailable
            }

            isMeridian24h = false;
            minuteOfDay24h = 570; // 09:30 fallback
        }

        private static void ClassifyLot(
            LotUnit lot,
            LotData ld,
            int lotId,
            ResourceDepositGrid deposits,
            out FacilityRole role,
            out ResidentialTier resTier,
            out LogisticsGood primaryGood,
            out int depositRichnessBp,
            out bool isRuralFarm,
            out string label)
        {
            resTier = ResidentialTier.None;
            isRuralFarm = false;
            depositRichnessBp = 5000;

            if (ld.state == LotState.Constructing)
            {
                role = FacilityRole.ConstructionSite;
                primaryGood = LogisticsGood.ConstructionPrefabs;
                label = $"Construction Site #{lotId}";
                return;
            }

            EstateType est = (EstateType)ld.estate;
            if (est == EstateType.LC || est == EstateType.INF)
            {
                role = FacilityRole.ResidentialConsumer;
                resTier = ResidentialTier.LowClass;
                primaryGood = LogisticsGood.ProcessedFood;
                label = $"LC Residence #{lotId}";
                return;
            }

            if (est == EstateType.MC)
            {
                role = FacilityRole.ResidentialConsumer;
                resTier = ResidentialTier.MidClass;
                primaryGood = LogisticsGood.ConsumerGoods;
                label = $"MC Residence #{lotId}";
                return;
            }

            if (est == EstateType.UC)
            {
                role = FacilityRole.ResidentialConsumer;
                resTier = ResidentialTier.UpperClass;
                primaryGood = LogisticsGood.LuxuryCulture;
                label = $"UC Residence #{lotId}";
                return;
            }

            if (est == EstateType.BR || est == EstateType.AR || est == EstateType.BO || est == EstateType.AO)
            {
                role = FacilityRole.MarketCommercial;
                primaryGood = LogisticsGood.ConsumerGoods;
                label = (est == EstateType.BO || est == EstateType.AO) ? $"Commerce Office #{lotId}" : $"Market Store #{lotId}";
                return;
            }

            if (lot.serviceType == ServiceType.Depot || lot.serviceType == ServiceType.Recycling)
            {
                role = FacilityRole.Warehouse;
                primaryGood = LogisticsGood.ConstructionPrefabs;
                label = $"{lot.serviceType} Depot #{lotId}";
                return;
            }

            // Industrial / Rural lots
            string setId = (ld.buildingSetID ?? string.Empty).ToLowerInvariant();
            if (ContainsRuralToken(setId))
            {
                isRuralFarm = true;
                role = FacilityRole.Extractor;
                if (setId.Contains("timber") || setId.Contains("forest") || setId.Contains("log"))
                {
                    primaryGood = LogisticsGood.Timber;
                    depositRichnessBp = deposits.QueryRichnessBp(NaturalResourceType.TimberForest, ld.center.x, ld.center.z);
                    label = $"Rural Timber Camp #{lotId}";
                }
                else if (setId.Contains("quarry") || setId.Contains("stone"))
                {
                    primaryGood = LogisticsGood.Stone;
                    depositRichnessBp = deposits.QueryRichnessBp(NaturalResourceType.StoneAggregate, ld.center.x, ld.center.z);
                    label = $"Rural Quarry #{lotId}";
                }
                else
                {
                    primaryGood = LogisticsGood.Grain;
                    depositRichnessBp = deposits.QueryRichnessBp(NaturalResourceType.FertileSoil, ld.center.x, ld.center.z);
                    label = $"Rural Farmstead #{lotId}";
                }
                return;
            }

            NaturalResourceType dominant = deposits.GetDominantResource(ld.center.x, ld.center.z, out int domRichBp);
            if (domRichBp >= 5200 && (lotId % 3 != 2))
            {
                role = FacilityRole.Extractor;
                primaryGood = LogisticsCatalog.GetRawGoodForDeposit(dominant);
                depositRichnessBp = domRichBp;
                label = $"{LogisticsCatalog.GetSpec(primaryGood).DisplayName} Extractor #{lotId}";
                return;
            }

            if ((lotId % 2) == 0)
            {
                role = FacilityRole.Refinery;
                primaryGood = Tier1Cycle[Math.Abs(lotId) % Tier1Cycle.Length];
                label = $"{LogisticsCatalog.GetSpec(primaryGood).DisplayName} Refinery #{lotId}";
            }
            else
            {
                role = FacilityRole.Factory;
                primaryGood = Tier2Cycle[Math.Abs(lotId) % Tier2Cycle.Length];
                label = $"{LogisticsCatalog.GetSpec(primaryGood).DisplayName} Plant #{lotId}";
            }
        }

        private static bool ContainsRuralToken(string setId)
        {
            if (string.IsNullOrEmpty(setId)) return false;
            return setId.Contains("rural") ||
                   setId.Contains("farm") ||
                   setId.Contains("orchard") ||
                   setId.Contains("pasture") ||
                   setId.Contains("grain") ||
                   setId.Contains("timber") ||
                   setId.Contains("quarry");
        }

        private static bool IsRuralIndustriesAssemblyLoaded()
        {
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    string? name = assemblies[i].GetName().Name;
                    if (!string.IsNullOrEmpty(name) &&
                        name!.IndexOf("RuralIndustries", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Best effort detection
            }

            return false;
        }

        private static Vec3F[] SampleRoadPolyline(SGModEdit.Road road)
        {
            const int sampleCount = 6;
            var pts = new Vec3F[sampleCount];
            bool anyValid = false;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                Vector3 p;
                try
                {
                    p = SGModEdit.PointOn(road, t);
                }
                catch
                {
                    p = Vector3.Lerp(road.start, road.end, t);
                }

                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z))
                {
                    p = Vector3.Lerp(road.start, road.end, t);
                }

                if (p.sqrMagnitude > 0.001f) anyValid = true;
                pts[i] = new Vec3F(p.x, p.y, p.z);
            }

            if (!anyValid)
            {
                return new[]
                {
                    new Vec3F(road.start.x, road.start.y, road.start.z),
                    new Vec3F(road.end.x, road.end.y, road.end.z)
                };
            }

            return pts;
        }

        private static int ResolveOrCreateEndpointNode(
            SplineRoadGraph graph,
            int junctionIndex,
            Vec3F endpointPos,
            ref int nextVirtualNodeId)
        {
            if (junctionIndex >= 0 && graph.TryGetNodeByJunction(junctionIndex, out int existingNode))
            {
                return existingNode;
            }

            int nearId = graph.FindNearestNodeId(endpointPos.X, endpointPos.Z);
            if (nearId >= 0 && graph.TryGetNode(nearId, out RoadNode? nearNode) && nearNode != null)
            {
                if (Vec3F.DistanceXZ(nearNode.Position, endpointPos) <= 4.5f)
                {
                    return nearId;
                }
            }

            int vId = nextVirtualNodeId++;
            graph.AddOrUpdateNode(vId, junctionIndex: -1, endpointPos, congestionBp: 0);
            return vId;
        }

        private static int FindCentroidRoadNodeId(IEnumerable<FacilityNode> facilities, SplineRoadGraph graph)
        {
            double sx = 0.0;
            double sz = 0.0;
            int count = 0;
            foreach (FacilityNode f in facilities)
            {
                if (f.LotId < 0) continue;
                sx += f.WorldX;
                sz += f.WorldZ;
                count++;
            }

            if (count == 0)
            {
                foreach (RoadNode n in graph.Nodes)
                {
                    return n.NodeId;
                }

                return -1;
            }

            return graph.FindNearestNodeId((float)(sx / count), (float)(sz / count));
        }

        private static float ComputePolylineLength(Vec3F[] pts)
        {
            float len = 0f;
            for (int i = 1; i < pts.Length; i++)
            {
                len += Vec3F.Distance(pts[i - 1], pts[i]);
            }

            return len;
        }
    }
}
