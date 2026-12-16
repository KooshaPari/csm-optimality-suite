using System;
using System.Collections.Generic;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class LogisticsAntHillTests
    {
        [Fact]
        public void ResourceDepositGrid_CoversAll6Resources_IsDeterministic_AndScalesToMeridianMapBounds()
        {
            var vanillaBounds = new MapBounds(-4096f, 4096f, -4096f, 4096f);
            var meridianBounds = new MapBounds(-13824f, 13824f, -13824f, 13824f);

            var gridA = new ResourceDepositGrid(12345UL, vanillaBounds, 48, (x, z) => 35f);
            var gridB = new ResourceDepositGrid(12345UL, vanillaBounds, 48, (x, z) => 35f);

            Assert.Equal(
                gridA.QueryRichnessBp(NaturalResourceType.FertileSoil, 1200f, -900f),
                gridB.QueryRichnessBp(NaturalResourceType.FertileSoil, 1200f, -900f));

            foreach (NaturalResourceType res in Enum.GetValues(typeof(NaturalResourceType)))
            {
                IReadOnlyList<ResourceDepositHotspot> hotspots = gridA.GetHotspots(res, minRichnessBp: 3000);
                Assert.True(hotspots.Count >= 1, $"Expected hotspots for {res}");
                Assert.InRange(gridA.ComputeAverageRichnessBp(res), 1, 10000);
            }

            // Meridian 27.6km map spawns more veins across the larger area
            var meridianGrid = new ResourceDepositGrid(12345UL, meridianBounds, 48, (x, z) => 60f);
            Assert.True(meridianGrid.GetHotspots(minRichnessBp: 3500).Count > gridA.GetHotspots(minRichnessBp: 3500).Count);

            // Terrain slope modulation: flat valley boosts FertileSoil vs steep mountain
            var flatGrid = new ResourceDepositGrid(999UL, vanillaBounds, 32, (x, z) => 20f, (x, z) => 1f);
            var cliffGrid = new ResourceDepositGrid(999UL, vanillaBounds, 32, (x, z) => 260f, (x, z) => 32f);
            Assert.True(
                flatGrid.ComputeAverageRichnessBp(NaturalResourceType.FertileSoil) >
                cliffGrid.ComputeAverageRichnessBp(NaturalResourceType.FertileSoil));
        }

        [Fact]
        public void AnnoWrProductionEngine_Runs3Tier17GoodChain_FifoEscrow_LcMcUcNeeds_AndCausalTrace()
        {
            Assert.Equal(17, LogisticsCatalog.AllGoods.Count);

            SplineRoadGraph graph = BuildDiamondGraph();
            var prod = new AnnoWrProductionEngine();
            var agents = new AntHillAgentEngine();

            // Tier 0 Extractors
            var grainFarm = new FacilityNode(1, "Valley Grain Farm", FacilityRole.Extractor, 0f, 0f, LogisticsGood.Grain)
            {
                RoadNodeId = 0, DepositRichnessBp = 9000, Workers = 40, Jobs = 40, IsRuralFarm = true
            };
            // Tier 1 Refinery (Grain -> ProcessedFood)
            var bakery = new FacilityNode(2, "Central Food Mill", FacilityRole.Refinery, 100f, 0f, LogisticsGood.ProcessedFood)
            {
                RoadNodeId = 1, Workers = 30, Jobs = 30
            };
            // Market + DO
            var market = new FacilityNode(3, "Downtown Market", FacilityRole.MarketCommercial, 200f, 0f, LogisticsGood.ProcessedFood)
            {
                RoadNodeId = 3, Workers = 25, Jobs = 25
            };
            var distOffice = new FacilityNode(4, "Central DO", FacilityRole.DistributionOffice, 100f, 0f, LogisticsGood.ProcessedFood)
            {
                RoadNodeId = 1, MaxActiveTrucks = 8, TruckCapacityUnits = 40L
            };
            // Anno LC & UC residential consumers
            var lcHome = new FacilityNode(5, "Workers Block", FacilityRole.ResidentialConsumer, 210f, 10f, LogisticsGood.ProcessedFood, ResidentialTier.LowClass)
            {
                RoadNodeId = 3, Residents = 36
            };
            var ucHome = new FacilityNode(6, "Penthouse Manor", FacilityRole.ResidentialConsumer, 220f, -10f, LogisticsGood.LuxuryCulture, ResidentialTier.UpperClass)
            {
                RoadNodeId = 3, Residents = 36
            };

            prod.AddOrUpdateFacility(grainFarm);
            prod.AddOrUpdateFacility(bakery);
            prod.AddOrUpdateFacility(market);
            prod.AddOrUpdateFacility(distOffice);
            prod.AddOrUpdateFacility(lcHome);
            prod.AddOrUpdateFacility(ucHome);

            // Seed grainFarm past surplus threshold (>60% of 240 = 144) so DO dispatches Grain -> Bakery
            prod.SeedFacilityStock(1, LogisticsGood.Grain, 180L);
            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));

            // Tick 1: Grain Farm extracts, DO dispatches Grain -> Bakery, LC/UC report causal shortages!
            ProductionTickSummary t1 = prod.StepTick(agents.FindMostDelayedTruckForGood);
            Assert.True(t1.TotalExtractedUnits > 0L);
            Assert.True(t1.PendingDispatches.Count >= 1);
            Assert.True(t1.ShortageTraces.Count >= 1);

            for (int i = 0; i < t1.PendingDispatches.Count; i++)
            {
                FreightTruck? trk = agents.TryDispatchFreight(t1.PendingDispatches[i], graph, prod);
                Assert.NotNull(trk);
            }

            // Mid-transit conservation check (cargo held in FreightTruck escrow!)
            Assert.True(agents.ActiveFreightCount >= 1);
            Assert.True(agents.GetInTransitEscrowUnits(LogisticsGood.Grain) > 0L);
            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));

            // Inject heavy congestion on edge/junction so truck becomes Delayed and feeds causal trace
            graph.UpdateJunctionCongestion(1, 8500);
            graph.UpdateRoadCongestion(1, 8500);
            agents.StepFrame(0.5f, 600, graph, prod);
            DelayedTruckHint? hint = agents.FindMostDelayedTruckForGood(LogisticsGood.Grain);
            Assert.NotNull(hint);

            // Step until all trucks arrive at Bakery
            graph.UpdateJunctionCongestion(1, 0);
            graph.UpdateRoadCongestion(1, 0);
            for (int step = 0; step < 80 && agents.ActiveFreightCount > 0; step++)
            {
                agents.StepFrame(0.5f, 600, graph, prod);
            }

            Assert.Equal(0, agents.ActiveFreightCount);
            Assert.True(bakery.GetStockUnits(LogisticsGood.Grain) > 0L);
            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));

            // Tick 2: Bakery refines Grain -> ProcessedFood!
            ProductionTickSummary t2 = prod.StepTick(agents.FindMostDelayedTruckForGood);
            Assert.True(t2.TotalRefinedUnits > 0L);
            for (int i = 0; i < t2.PendingDispatches.Count; i++)
            {
                agents.TryDispatchFreight(t2.PendingDispatches[i], graph, prod);
            }
            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));

            // Supply Market with all LC needs and verify LC hits 100% while UC still needs Luxury/Machinery/etc.
            prod.SeedFacilityStock(3, LogisticsGood.ProcessedFood, 100L);
            prod.SeedFacilityStock(3, LogisticsGood.Fuel, 100L);
            prod.SeedFacilityStock(3, LogisticsGood.ConsumerGoods, 100L);
            ProductionTickSummary t3 = prod.StepTick(agents.FindMostDelayedTruckForGood);
            for (int i = 0; i < t3.PendingDispatches.Count; i++)
            {
                agents.TryDispatchFreight(t3.PendingDispatches[i], graph, prod);
            }
            Assert.Equal(10000, t3.LowClassSatisfactionBp);
            Assert.True(t3.UpperClassSatisfactionBp < 10000);
            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));
        }

        [Fact]
        public void SplineRoadGraph_And_AntHillAgentEngine_ReroutesOnCongestion_Runs24hCommuter_AndInspects()
        {
            SplineRoadGraph graph = BuildDiamondGraph();
            var prod = new AnnoWrProductionEngine();
            var agents = new AntHillAgentEngine();

            var home = new FacilityNode(10, "Oak Homes", FacilityRole.ResidentialConsumer, 0f, 0f, LogisticsGood.ProcessedFood, ResidentialTier.MidClass) { RoadNodeId = 0 };
            var work = new FacilityNode(11, "Harbor Steel", FacilityRole.Factory, 200f, 0f, LogisticsGood.Machinery) { RoadNodeId = 3 };
            var shop = new FacilityNode(12, "Plaza Market", FacilityRole.MarketCommercial, 100f, 80f, LogisticsGood.ConsumerGoods) { RoadNodeId = 2 };
            prod.AddOrUpdateFacility(home);
            prod.AddOrUpdateFacility(work);
            prod.AddOrUpdateFacility(shop);

            // Shortest path 0 -> 3 is via node 1 (length 200m) when uncongested
            PathResult clearPath = graph.FindPath(0, 3);
            Assert.True(clearPath.Found);
            Assert.Contains(1, clearPath.NodeIds);

            // Jam node 1 & road slot 1/2 at 98% -> A* switches to node 2 detour!
            graph.UpdateJunctionCongestion(1, 9800);
            graph.UpdateRoadCongestion(1, 9800);
            graph.UpdateRoadCongestion(2, 9800);
            PathResult detourPath = graph.FindPath(0, 3);
            Assert.True(detourPath.Found);
            Assert.Contains(2, detourPath.NodeIds);

            // Reset congestion and run full 24h PersistentCommuter cycle (Home -> Work -> Shop -> Home)
            graph.UpdateJunctionCongestion(1, 0);
            graph.UpdateRoadCongestion(1, 0);
            graph.UpdateRoadCongestion(2, 0);

            PersistentCommuter commuter = agents.RegisterOrUpdateCommuter(home, work, shop, graph, worldSeed: 77UL, useNarrowVanillaDayWindow: false);
            commuter.WorkStartMinuteOfDay = 480; // 08:00
            commuter.WorkEndMinuteOfDay = 1020;  // 17:00
            commuter.ShopDurationMinutes = 30;   // 17:30 home

            // 08:00 -> departs Home -> Work
            agents.StepFrame(0.25f, 480, graph, prod);
            Assert.Equal(CommuterTripLeg.HomeToWork, commuter.CurrentLeg);

            // Click/inspect moving commuter
            int picked = agents.PickNearestAgentId(commuter.Position.X, commuter.Position.Z, maxRadiusMeters: 250f);
            Assert.Equal(commuter.AgentId, picked);
            AgentInspectionReport? report = agents.InspectAgent(commuter.AgentId, graph);
            Assert.NotNull(report);
            Assert.Equal(AntHillAgentKind.Commuter, report!.Kind);
            Assert.True(report.ActivePathWaypoints.Count >= 2);

            for (int i = 0; i < 60 && commuter.CurrentLeg == CommuterTripLeg.HomeToWork; i++)
            {
                agents.StepFrame(0.5f, 485, graph, prod);
            }
            Assert.Equal(CommuterTripLeg.AtWork, commuter.CurrentLeg);

            // 17:00 -> Work -> Shop
            agents.StepFrame(0.25f, 1020, graph, prod);
            Assert.Equal(CommuterTripLeg.WorkToShop, commuter.CurrentLeg);
            for (int i = 0; i < 60 && commuter.CurrentLeg == CommuterTripLeg.WorkToShop; i++)
            {
                agents.StepFrame(0.5f, 1025, graph, prod);
            }
            Assert.Equal(CommuterTripLeg.Shopping, commuter.CurrentLeg);

            // 17:35 -> Shop -> Home
            agents.StepFrame(0.25f, 1055, graph, prod);
            Assert.Equal(CommuterTripLeg.ShopToHome, commuter.CurrentLeg);
            for (int i = 0; i < 60 && commuter.CurrentLeg == CommuterTripLeg.ShopToHome; i++)
            {
                agents.StepFrame(0.5f, 1060, graph, prod);
            }
            Assert.Equal(CommuterTripLeg.AtHome, commuter.CurrentLeg);
            Assert.Equal(1, commuter.TripsCompleted);

            // Service dispatch roundtrip
            ServiceDispatch? bus = agents.TryDispatchService(ServiceDispatchKind.GuestWorkerBus, "Guest Shuttle", shop, work, graph);
            Assert.NotNull(bus);
            for (int i = 0; i < 80 && agents.ActiveServiceDispatchCount > 0; i++)
            {
                agents.StepFrame(0.5f, 1100, graph, prod);
            }
            Assert.Equal(0, agents.ActiveServiceDispatchCount);
            Assert.Equal(1, agents.TotalServiceDispatchesCompleted);
        }

        [Fact]
        public void BorderCustoms_HandlesImportsExportsTariffs_AndAbortDispatchRefundsConservation()
        {
            SplineRoadGraph graph = BuildDiamondGraph();
            var prod = new AnnoWrProductionEngine();
            var agents = new AntHillAgentEngine();

            var customs = new FacilityNode(100, "Highway Customs", FacilityRole.BorderCustoms, 0f, 0f, LogisticsGood.ConsumerGoods)
            {
                RoadNodeId = 0, ImportTariffBp = 1500, FreightSurchargeBp = 2500, GuestWorkerVisaQuota = 100
            };
            var distOffice = new FacilityNode(101, "City DO", FacilityRole.DistributionOffice, 100f, 0f, LogisticsGood.ProcessedFood)
            {
                RoadNodeId = 1, MaxActiveTrucks = 16, TruckCapacityUnits = 30L
            };
            var market = new FacilityNode(102, "Empty Market", FacilityRole.MarketCommercial, 200f, 0f, LogisticsGood.ProcessedFood)
            {
                RoadNodeId = 3, Workers = 10, Jobs = 60
            };
            var warehouse = new FacilityNode(103, "Overflow Warehouse", FacilityRole.Warehouse, 100f, 80f, LogisticsGood.Timber)
            {
                RoadNodeId = 2
            };

            prod.AddOrUpdateFacility(customs);
            prod.AddOrUpdateFacility(distOffice);
            prod.AddOrUpdateFacility(market);
            prod.AddOrUpdateFacility(warehouse);
            // Seed warehouse Timber > 85% of 400 = 360 to trigger export to BorderCustoms
            prod.SeedFacilityStock(103, LogisticsGood.Timber, 370L);

            ProductionTickSummary summary = prod.StepTick();
            Assert.True(summary.ImportSpendMinor > 0L);
            Assert.True(summary.ImportTariffRevenueMinor > 0L);
            Assert.True(summary.ExportRevenueMinor > 0L);
            Assert.Equal(50, summary.DispatchedGuestWorkers); // 60 jobs - 10 workers = 50 gap

            // Add an isolated node 99 unreachable from node 0 to force real DO dispatch -> AbortDispatch refund
            graph.AddOrUpdateNode(99, 99, new Vec3F(5000f, 0f, 5000f));
            var isolated = new FacilityNode(104, "Island Market", FacilityRole.MarketCommercial, 5000f, 5000f, LogisticsGood.ProcessedFood) { RoadNodeId = 99 };
            prod.AddOrUpdateFacility(isolated);
            // Seed warehouse ProcessedFood (>60% of 400 = 240) so DO dispatches ProcessedFood to Island Market
            prod.SeedFacilityStock(103, LogisticsGood.ProcessedFood, 260L);

            foreach (FreightDispatchOrder order in summary.PendingDispatches)
            {
                agents.TryDispatchFreight(order, graph, prod);
            }

            // Keep Empty Market (102) stocked so DO targets Island Market (104)
            prod.SeedFacilityStock(102, LogisticsGood.ProcessedFood, 100L);
            ProductionTickSummary summary2 = prod.StepTick();
            bool sawAborted = false;
            foreach (FreightDispatchOrder order in summary2.PendingDispatches)
            {
                FreightTruck? dispatched = agents.TryDispatchFreight(order, graph, prod);
                if (order.DestinationLotId == 104)
                {
                    Assert.Null(dispatched);
                    sawAborted = true;
                }
            }
            Assert.True(sawAborted);

            Assert.True(prod.VerifyAllConservation(agents.GetInTransitEscrowUnits));
        }

        [Fact]
        public void LogisticsAntHillState_KeyedSaveCodecStrictRoundtrip_PreservesEscrowConservationAndSha256()
        {
            SplineRoadGraph graph = BuildDiamondGraph();
            var state = new LogisticsAntHillState(worldSeed: 8888UL, bounds: new MapBounds(-4096f, 4096f, -4096f, 4096f));

            var farm = new FacilityNode(1, "River Farm", FacilityRole.Extractor, 0f, 0f, LogisticsGood.Grain) { RoadNodeId = 0, Workers = 20, Jobs = 20 };
            var mill = new FacilityNode(2, "River Mill", FacilityRole.Refinery, 200f, 0f, LogisticsGood.ProcessedFood) { RoadNodeId = 3, Workers = 20, Jobs = 20 };
            var office = new FacilityNode(3, "Main DO", FacilityRole.DistributionOffice, 100f, 0f, LogisticsGood.Grain) { RoadNodeId = 1, MaxActiveTrucks = 4, TruckCapacityUnits = 30L };
            var home = new FacilityNode(4, "River Home", FacilityRole.ResidentialConsumer, 0f, 0f, LogisticsGood.ProcessedFood, ResidentialTier.LowClass) { RoadNodeId = 0, Residents = 24 };
            var shop = new FacilityNode(5, "River Shop", FacilityRole.MarketCommercial, 100f, 80f, LogisticsGood.ProcessedFood) { RoadNodeId = 2 };

            state.Production.AddOrUpdateFacility(farm);
            state.Production.AddOrUpdateFacility(mill);
            state.Production.AddOrUpdateFacility(office);
            state.Production.AddOrUpdateFacility(home);
            state.Production.AddOrUpdateFacility(shop);
            state.Production.SeedFacilityStock(1, LogisticsGood.Grain, 190L);

            state.Agents.RegisterOrUpdateCommuter(home, mill, shop, graph, 8888UL);
            state.Agents.TryDispatchService(ServiceDispatchKind.Maintenance, "Road Crew", office, mill, graph);

            ProductionTickSummary tick = state.Production.StepTick();
            for (int i = 0; i < tick.PendingDispatches.Count; i++)
            {
                state.Agents.TryDispatchFreight(tick.PendingDispatches[i], graph, state.Production);
            }

            // Advance 1 frame so truck is actively mid-route carrying FIFO cargo in escrow
            state.Agents.StepFrame(0.5f, 500, graph, state.Production);
            Assert.True(state.Agents.ActiveFreightCount >= 1);
            Assert.True(state.Production.VerifyAllConservation(state.Agents.GetInTransitEscrowUnits));

            // Save & StrictTagMismatch roundtrip
            KeyedSaveBlock savedBlock = state.SaveToBlock();
            byte[] bytes = KeyedSaveCodec.Encode(savedBlock);
            string sha = KeyedSaveCodec.ComputeSha256Hex(bytes);

            var restored = new LogisticsAntHillState();
            KeyedSaveBlock decodedStrict = KeyedSaveCodec.Decode(bytes, SaveReadMode.StrictTagMismatch);
            restored.LoadFromBlock(decodedStrict, SaveReadMode.StrictTagMismatch);

            Assert.Equal(sha, KeyedSaveCodec.ComputeBlockSha256Hex(restored.SaveToBlock()));
            Assert.Equal(state.Agents.ActiveFreightCount, restored.Agents.ActiveFreightCount);
            Assert.Equal(state.Agents.Commuters.Count, restored.Agents.Commuters.Count);
            Assert.Equal(state.Agents.ServiceDispatches.Count, restored.Agents.ServiceDispatches.Count);
            Assert.True(restored.Production.VerifyAllConservation(restored.Agents.GetInTransitEscrowUnits));

            // Finish delivering restored escrow trucks and verify conservation still holds
            for (int step = 0; step < 80 && restored.Agents.ActiveFreightCount > 0; step++)
            {
                restored.Agents.StepFrame(0.5f, 520, graph, restored.Production);
            }
            Assert.Equal(0, restored.Agents.ActiveFreightCount);
            Assert.True(restored.Production.VerifyAllConservation(restored.Agents.GetInTransitEscrowUnits));

            // Strict mode rejects unknown key; lenient mode skips it safely
            decodedStrict.SetInt32("lh.bogus_future_field", 42);
            byte[] mutated = KeyedSaveCodec.Encode(decodedStrict);
            Assert.Throws<SaveDecodeException>(() =>
                new LogisticsAntHillState().LoadFromBlock(
                    KeyedSaveCodec.Decode(mutated, SaveReadMode.StrictTagMismatch),
                    SaveReadMode.StrictTagMismatch));

            var lenient = new LogisticsAntHillState();
            lenient.LoadFromBlock(KeyedSaveCodec.Decode(mutated, SaveReadMode.LenientProduction), SaveReadMode.LenientProduction);
            Assert.True(lenient.Production.VerifyAllConservation(lenient.Agents.GetInTransitEscrowUnits));
        }

        private static SplineRoadGraph BuildDiamondGraph()
        {
            var g = new SplineRoadGraph();
            g.AddOrUpdateNode(0, 0, new Vec3F(0f, 0f, 0f));
            g.AddOrUpdateNode(1, 1, new Vec3F(100f, 0f, 0f));
            g.AddOrUpdateNode(2, 2, new Vec3F(100f, 0f, 80f));
            g.AddOrUpdateNode(3, 3, new Vec3F(200f, 0f, 0f));

            g.AddBidirectionalRoad(1, 0, 1, 100f, 20f, new[] { new Vec3F(0f, 0f, 0f), new Vec3F(100f, 0f, 0f) });
            g.AddBidirectionalRoad(2, 1, 3, 100f, 20f, new[] { new Vec3F(100f, 0f, 0f), new Vec3F(200f, 0f, 0f) });
            g.AddBidirectionalRoad(3, 0, 2, 128f, 15f, new[] { new Vec3F(0f, 0f, 0f), new Vec3F(100f, 0f, 80f) });
            g.AddBidirectionalRoad(4, 2, 3, 128f, 15f, new[] { new Vec3F(100f, 0f, 80f), new Vec3F(200f, 0f, 0f) });
            return g;
        }
    }
}
