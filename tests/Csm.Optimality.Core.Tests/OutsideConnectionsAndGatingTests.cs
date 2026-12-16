using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class OutsideConnectionsAndGatingTests
    {
        private static OutsideConnectionPoi MakePoi(int id, OutsideConnectionMode mode, long freightCap = 1000L, int tariffBp = 500, int guestQuota = 0)
        {
            return new OutsideConnectionPoi(
                poiId: id,
                label: "POI-" + id.ToString(),
                mode: mode,
                borderX: 10f,
                borderZ: -20f,
                dailyFreightCapacityUnits: freightCap,
                dailyPassengerCapacity: 500,
                tariffRateBp: tariffBp,
                guestWorkerQuota: guestQuota,
                isEnabled: true);
        }

        // ---------- OutsideConnectionsEngine ----------

        [Fact]
        public void Outside_ModeCountIsSix_AndEveryModeHasProfile()
        {
            Assert.Equal(6, OutsideConnectionCatalog.ModeCount);
            var modes = new[]
            {
                OutsideConnectionMode.HighwayCustoms,
                OutsideConnectionMode.PedBikeBorderGate,
                OutsideConnectionMode.ShorelineHarbor,
                OutsideConnectionMode.HeavyRailPortal,
                OutsideConnectionMode.SubwayBorderPortal,
                OutsideConnectionMode.AirspaceCargoGateway,
            };
            foreach (OutsideConnectionMode m in modes)
            {
                Assert.Equal(m, OutsideConnectionCatalog.GetProfile(m).Mode);
            }
        }

        [Fact]
        public void Outside_ModeProfiles_ExposeExpectedCapabilities()
        {
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.HighwayCustoms).SupportsCar);
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.PedBikeBorderGate).SupportsWalker);
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.ShorelineHarbor).SupportsShipSchedule);
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.HeavyRailPortal).SupportsTrain);
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.SubwayBorderPortal).SupportsTrain);
            Assert.True(OutsideConnectionCatalog.GetProfile(OutsideConnectionMode.AirspaceCargoGateway).SupportsAirSchedule);
        }

        [Fact]
        public void Outside_RegisterPoi_IsRetrievable_AndCarriesIntegerTariffBp()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(1, OutsideConnectionMode.HighwayCustoms, tariffBp: 750));

            Assert.True(engine.TryGetPoi(1, out OutsideConnectionPoi? poi));
            Assert.NotNull(poi);
            Assert.Equal(750, poi!.TariffRateBp);
            Assert.Equal(OutsideConnectionMode.HighwayCustoms, poi.Mode);
        }

        [Fact]
        public void Outside_ImportRequest_ConsumesCapacityByAcceptedUnits()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(2, OutsideConnectionMode.HighwayCustoms, freightCap: 1000L));
            engine.TryGetPoi(2, out OutsideConnectionPoi? poi);
            long before = poi!.RemainingDailyFreightCapacity;

            OutsideFlowOutcome outcome = engine.RequestImport(2, LogisticsGood.Lumber, 100L, 0, 0f, 0f, null, -1);

            Assert.True(outcome.AcceptedUnits + outcome.RejectedUnits == 100L);
            Assert.Equal(before - outcome.AcceptedUnits, poi.RemainingDailyFreightCapacity);
            Assert.True(engine.VerifyConservation());
        }

        [Fact]
        public void Outside_ImportRequest_ToDisabledPoi_IsRejected()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(3, OutsideConnectionMode.ShorelineHarbor));
            Assert.True(engine.SetPoiEnabled(3, false));

            OutsideFlowOutcome outcome = engine.RequestImport(3, LogisticsGood.Steel, 50L, 0, 0f, 0f, null, -1);

            Assert.False(outcome.Accepted);
            Assert.Equal(0L, outcome.AcceptedUnits);
        }

        [Fact]
        public void Outside_ImportRequest_NonPositiveUnits_IsRejected()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(4, OutsideConnectionMode.HeavyRailPortal));

            OutsideFlowOutcome outcome = engine.RequestImport(4, LogisticsGood.Concrete, 0L, 0, 0f, 0f, null, -1);

            Assert.False(outcome.Accepted);
        }

        [Fact]
        public void Outside_GuestWorkerAllocation_ZeroDeficit_AssignsNobody()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(5, OutsideConnectionMode.AirspaceCargoGateway, guestQuota: 40));

            GuestWorkerAllocationResult result = engine.AllocateGuestWorkers(0);

            Assert.Equal(0, result.InitialLaborDeficit);
            Assert.Equal(0, result.TotalActiveGuestWorkers);
            Assert.Equal(0L, result.GrossMonthlyWagesMinor);
        }

        [Fact]
        public void Outside_SaveLoad_RoundTripsWithVersionOne()
        {
            var engine = new OutsideConnectionsEngine();
            engine.RegisterOrUpdatePoi(MakePoi(6, OutsideConnectionMode.SubwayBorderPortal, freightCap: 800L));
            engine.RequestImport(6, LogisticsGood.Lumber, 25L, 0, 0f, 0f, null, -1);

            KeyedSaveBlock block = engine.SaveToBlock();
            Assert.Equal(1, block.SaveVersion);

            string b64 = KeyedSaveCodec.EncodeBase64(block);
            KeyedSaveBlock decoded = KeyedSaveCodec.DecodeBase64(b64, SaveReadMode.StrictTagMismatch);

            var restored = new OutsideConnectionsEngine();
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.True(restored.TryGetPoi(6, out OutsideConnectionPoi? poi));
            Assert.NotNull(poi);
            Assert.Equal(OutsideConnectionMode.SubwayBorderPortal, poi!.Mode);
            Assert.Equal(engine.GetTotalImportedUnits(LogisticsGood.Lumber), restored.GetTotalImportedUnits(LogisticsGood.Lumber));
            Assert.True(restored.VerifyConservation());
        }

        // ---------- NonMonetaryConstructionGate ----------

        [Fact]
        public void Gate_CatalogListsFourPhysicalMaterials()
        {
            IReadOnlyList<LogisticsGood> goods = ConstructionMaterialsCatalog.RequiredGoods;

            Assert.Contains(LogisticsGood.Lumber, goods);
            Assert.Contains(LogisticsGood.Concrete, goods);
            Assert.Contains(LogisticsGood.Steel, goods);
            Assert.Contains(LogisticsGood.ConstructionPrefabs, goods);
            Assert.True(ConstructionMaterialsCatalog.IsConstructionMaterial(LogisticsGood.Steel));
        }

        [Fact]
        public void Gate_NewLot_IsBlockedUntilEveryMaterialArrives()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 10, label: "Lot-10", footprintWidthCells: 2, footprintDepthCells: 2, floors: 2);

            ConstructionGateDecision decision = gate.TryDevelopOrConstruct(10);

            Assert.False(decision.AllowedToConstruct);
            Assert.Equal(ConstructionGateStatus.WaitingForMaterials, decision.Status);
            Assert.True(decision.MissingLumber > 0L);
            Assert.True(decision.MissingConcrete > 0L);
        }

        [Fact]
        public void Gate_PartialDelivery_LeavesRemainingMissing()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 11, label: "Lot-11", footprintWidthCells: 2, footprintDepthCells: 2, floors: 1);
            ConstructionLotEntry lot = gate.Lots[11];
            long needLumber = lot.GetRequiredUnits(LogisticsGood.Lumber);
            Assert.True(needLumber > 1L);

            gate.DeliverMaterialLot(11, LogisticsGood.Lumber, needLumber / 2L, sourceId: 1, tick: 1L);
            ConstructionGateDecision decision = gate.EvaluateCanDevelopOrConstruct(11);

            Assert.False(decision.AllowedToConstruct);
            Assert.Equal(needLumber - needLumber / 2L, decision.MissingLumber);
        }

        [Fact]
        public void Gate_FullDelivery_UnlocksDevelopOrConstruct()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 12, label: "Lot-12", footprintWidthCells: 2, footprintDepthCells: 3, floors: 2);
            ConstructionLotEntry lot = gate.Lots[12];

            foreach (LogisticsGood good in ConstructionMaterialsCatalog.RequiredGoods)
            {
                long need = lot.GetRequiredUnits(good);
                if (need > 0L)
                {
                    gate.DeliverMaterialLot(12, good, need, sourceId: 2, tick: 2L);
                }
            }

            ConstructionGateDecision decision = gate.TryDevelopOrConstruct(12);

            Assert.True(decision.AllowedToConstruct);
            Assert.Equal(0L, decision.MissingLumber);
            Assert.Equal(0L, decision.MissingConcrete);
            Assert.Equal(0L, decision.MissingSteel);
            Assert.Equal(0L, decision.MissingConstructionPrefabs);
            Assert.True(gate.VerifyConservation());
        }

        [Fact]
        public void Gate_FifoConsumption_DrawsOldestBatchFirst()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 13, label: "Lot-13", footprintWidthCells: 1, footprintDepthCells: 1, floors: 1);
            ConstructionLotEntry lot = gate.Lots[13];

            MaterialFifoLot? first = gate.DeliverMaterialLot(13, LogisticsGood.Steel, 4L, sourceId: 3, tick: 1L);
            MaterialFifoLot? second = gate.DeliverMaterialLot(13, LogisticsGood.Steel, 6L, sourceId: 3, tick: 2L);
            Assert.NotNull(first);
            Assert.NotNull(second);

            long consumed = gate.ConsumeFifoFromLot(13, LogisticsGood.Steel, 3L);

            Assert.Equal(3L, consumed);
            Assert.Equal(3L, lot.GetConsumedUnits(LogisticsGood.Steel));
            Assert.Equal(10L - 3L, lot.GetAvailableUnits(LogisticsGood.Steel));
            Assert.True(gate.VerifyConservation());
        }

        [Fact]
        public void Gate_BypassOverride_AllowsConstructionWithoutMaterials()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 14, label: "Lot-14", footprintWidthCells: 2, footprintDepthCells: 2, floors: 3);
            Assert.True(gate.SetLotBypassOverride(14, true));

            ConstructionGateDecision decision = gate.TryDevelopOrConstruct(14);

            Assert.True(decision.AllowedToConstruct);
            Assert.True(decision.WasBypassed);
        }

        [Fact]
        public void Gate_SaveLoad_RoundTripsWithVersionOne()
        {
            var gate = new NonMonetaryConstructionGate();
            gate.RegisterOrUpdateLot(lotId: 15, label: "Lot-15", footprintWidthCells: 2, footprintDepthCells: 2, floors: 1);
            gate.DeliverMaterialLot(15, LogisticsGood.Concrete, 5L, sourceId: 4, tick: 9L);

            KeyedSaveBlock block = gate.SaveToBlock();
            Assert.Equal(1, block.SaveVersion);

            string b64 = KeyedSaveCodec.EncodeBase64(block);
            KeyedSaveBlock decoded = KeyedSaveCodec.DecodeBase64(b64, SaveReadMode.StrictTagMismatch);

            var restored = new NonMonetaryConstructionGate();
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.True(restored.Lots.ContainsKey(15));
            Assert.Equal(gate.GetTotalDeliveredUnits(LogisticsGood.Concrete), restored.GetTotalDeliveredUnits(LogisticsGood.Concrete));
            Assert.True(restored.VerifyConservation());
        }
    }
}
