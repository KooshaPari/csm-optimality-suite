using System;
using Csm.LogisticsMobility.Mod.Construction;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class LogisticsMobilityGateBridgeTests
    {
        private static (NonMonetaryConstructionGate Gate, OutsideConnectionsEngine Outside, NonMonetaryConstructionGateBridge Bridge) CreateBridge()
        {
            var gate = new NonMonetaryConstructionGate();
            var outside = new OutsideConnectionsEngine();
            var bridge = new NonMonetaryConstructionGateBridge(gate, outside);
            return (gate, outside, bridge);
        }

        [Fact]
        public void Bridge_DefaultsToEnabled_AndDefersWhenMaterialsMissing_WithoutLosingLot()
        {
            var (gate, _, bridge) = CreateBridge();
            Assert.True(bridge.GateEnabled);

            int firstPass = bridge.EvaluateLotDevelopment(101, "LC", 2, 2, 3, 10f, 20f, out ConstructionGateDecision? d1);
            int secondPass = bridge.EvaluateLotDevelopment(101, "LC", 2, 2, 3, 10f, 20f, out ConstructionGateDecision? d2);

            Assert.Equal(-1, firstPass);
            Assert.Equal(-1, secondPass);
            Assert.NotNull(d1);
            Assert.NotNull(d2);
            Assert.False(d2!.AllowedToConstruct);
            Assert.Contains(101, bridge.GetDeferredLotIds());
            Assert.Equal(2, bridge.DeferredCount);
            Assert.True(gate.TryGetLot(101, out ConstructionLotEntry? entry));
            Assert.False(entry!.IsConstructed);
        }

        [Fact]
        public void Bridge_ReleasesAndConsumesFifo_OnceAllRequiredMaterialsDelivered()
        {
            var (gate, _, bridge) = CreateBridge();

            Assert.Equal(-1, bridge.EvaluateLotDevelopment(202, "MC", 2, 3, 4, 5f, 15f, out _));
            ConstructionLotEntry entry = gate.Lots[202];

            foreach (LogisticsGood good in ConstructionMaterialsCatalog.RequiredGoods)
            {
                long need = entry.GetRequiredUnits(good);
                Assert.NotNull(bridge.DeliverMaterials(202, good, need, sourceId: 1, tick: 1L));
            }

            int floors = bridge.EvaluateLotDevelopment(202, "MC", 2, 3, 4, 5f, 15f, out ConstructionGateDecision? ready);
            Assert.Equal(4, floors);
            Assert.NotNull(ready);
            Assert.True(ready!.AllowedToConstruct);
            Assert.Equal(1, bridge.ReleasedCount);
            Assert.Empty(bridge.GetDeferredLotIds());

            ConstructionGateDecision? committed = bridge.CommitLotConstruction(202);
            Assert.NotNull(committed);
            Assert.True(committed!.AllowedToConstruct);
            Assert.Equal(ConstructionGateStatus.Constructing, committed.Status);
            Assert.Equal(1, bridge.CommittedCount);
            Assert.True(gate.VerifyConservation());
        }

        [Fact]
        public void Bridge_WaitingLotDoesNotBlockReadyLot()
        {
            var (gate, _, bridge) = CreateBridge();

            Assert.Equal(-1, bridge.EvaluateLotDevelopment(301, "LC", 2, 2, 2, 0f, 0f, out _));
            Assert.Equal(-1, bridge.EvaluateLotDevelopment(302, "LC", 2, 2, 2, 20f, 20f, out _));

            ConstructionLotEntry readyEntry = gate.Lots[302];
            foreach (LogisticsGood good in ConstructionMaterialsCatalog.RequiredGoods)
            {
                bridge.DeliverMaterials(302, good, readyEntry.GetRequiredUnits(good), sourceId: 1, tick: 1L);
            }

            Assert.Equal(-1, bridge.EvaluateLotDevelopment(301, "LC", 2, 2, 2, 0f, 0f, out _));
            Assert.Equal(2, bridge.EvaluateLotDevelopment(302, "LC", 2, 2, 2, 20f, 20f, out _));
            Assert.Contains(301, bridge.GetDeferredLotIds());
            Assert.DoesNotContain(302, bridge.GetDeferredLotIds());
        }

        [Fact]
        public void Bridge_ToggleOffBypassesGate_AndToggleOnReEnforces()
        {
            var (gate, _, bridge) = CreateBridge();
            bridge.GateEnabled = false;
            Assert.True(gate.GlobalBypassEnabled);

            int floors = bridge.EvaluateLotDevelopment(401, "LC", 2, 2, 2, 0f, 0f, out _);
            Assert.Equal(2, floors);
            Assert.Empty(bridge.GetDeferredLotIds());

            bridge.GateEnabled = true;
            Assert.False(gate.GlobalBypassEnabled);

            int gated = bridge.EvaluateLotDevelopment(402, "LC", 2, 2, 2, 10f, 10f, out _);
            Assert.Equal(-1, gated);
            Assert.Contains(402, bridge.GetDeferredLotIds());
        }

        [Fact]
        public void Bridge_DispatchesFromEnabledFreightPoi_AndRebuildsIndexAfterLoad()
        {
            var (gate, outside, bridge) = CreateBridge();
            Assert.Equal(-1, bridge.EvaluateLotDevelopment(501, "I", 2, 2, 1, 10f, 10f, out _));
            Assert.Equal(0, bridge.TryDispatchFromOutsideConnections(1L));

            outside.RegisterOrUpdatePoi(new OutsideConnectionPoi(
                poiId: 1,
                label: "Customs-1",
                mode: OutsideConnectionMode.HighwayCustoms,
                borderX: 100f,
                borderZ: 0f,
                dailyFreightCapacityUnits: 5000L,
                dailyPassengerCapacity: 500,
                tariffRateBp: 500,
                guestWorkerQuota: 0,
                isEnabled: true));

            int deliveries = bridge.TryDispatchFromOutsideConnections(2L);
            Assert.True(deliveries >= ConstructionMaterialsCatalog.RequiredGoods.Count);

            int floors = bridge.EvaluateLotDevelopment(501, "I", 2, 2, 1, 10f, 10f, out _);
            Assert.Equal(1, floors);

            // Verify deferred index rebuild on reload for an unsatisfied lot
            Assert.Equal(-1, bridge.EvaluateLotDevelopment(502, "C", 2, 2, 2, 30f, 30f, out _));
            KeyedSaveBlock block = gate.SaveToBlock();
            var restoredGate = new NonMonetaryConstructionGate();
            restoredGate.LoadFromBlock(block, SaveReadMode.StrictTagMismatch);
            var restoredBridge = new NonMonetaryConstructionGateBridge(restoredGate, outside);
            restoredBridge.RebuildDeferredIndex();
            Assert.Contains(502, restoredBridge.GetDeferredLotIds());
            Assert.DoesNotContain(501, restoredBridge.GetDeferredLotIds());
        }
    }
}
