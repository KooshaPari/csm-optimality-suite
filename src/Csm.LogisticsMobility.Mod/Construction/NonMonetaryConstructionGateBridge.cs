using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Shared;

namespace Csm.LogisticsMobility.Mod.Construction
{
    /// <summary>
    /// Coroutine-safe coordination bridge over <see cref="NonMonetaryConstructionGate"/> and
    /// <see cref="OutsideConnectionsEngine"/>.
    /// Called by non-coroutine Harmony postfixes on <c>Economy.FloorsToBuild</c> (evaluation/deferral)
    /// and <c>Economy.ReserveDemand</c> (FIFO material consumption upon construction commit),
    /// ensuring deferred lots remain Vacant/Built and are re-queued by <c>World.GodLoop</c>
    /// on subsequent passes until required physical materials arrive.
    /// </summary>
    public sealed class NonMonetaryConstructionGateBridge
    {
        private readonly NonMonetaryConstructionGate _gate;
        private readonly OutsideConnectionsEngine _outside;
        private readonly SortedSet<int> _deferredLotIds = new SortedSet<int>();
        private bool _gateEnabled = true;

        public NonMonetaryConstructionGateBridge(
            NonMonetaryConstructionGate gate,
            OutsideConnectionsEngine outside)
        {
            _gate = gate ?? throw new ArgumentNullException(nameof(gate));
            _outside = outside ?? throw new ArgumentNullException(nameof(outside));
        }

        public bool GateEnabled
        {
            get => _gateEnabled;
            set
            {
                _gateEnabled = value;
                _gate.GlobalBypassEnabled = !value;
            }
        }

        public int EvaluatedCount { get; private set; }
        public int DeferredCount { get; private set; }
        public int ReleasedCount { get; private set; }
        public int CommittedCount { get; private set; }

        public int DeferredLotCount => _deferredLotIds.Count;

        public void Clear()
        {
            _deferredLotIds.Clear();
            EvaluatedCount = 0;
            DeferredCount = 0;
            ReleasedCount = 0;
            CommittedCount = 0;
        }

        /// <summary>
        /// Rebuilds the deferred-lot index from <see cref="NonMonetaryConstructionGate.Lots"/> after save load.
        /// </summary>
        public void RebuildDeferredIndex()
        {
            _deferredLotIds.Clear();
            foreach (KeyValuePair<int, ConstructionLotEntry> kv in _gate.Lots)
            {
                ConstructionLotEntry lot = kv.Value;
                if (!lot.IsConstructed && !lot.BypassGateOverride && !lot.IsPhysicallySatisfied)
                {
                    _deferredLotIds.Add(lot.LotId);
                }
            }
        }

        /// <summary>
        /// Evaluates whether a lot may proceed with construction in <c>Economy.FloorsToBuild</c>.
        /// Returns <paramref name="proposedFloors"/> when allowed (or bypassed/disabled), or <c>-1</c>
        /// to defer without consuming pass budget or losing the lot from future passes.
        /// </summary>
        public int EvaluateLotDevelopment(
            int lotId,
            string label,
            int footprintWidthCells,
            int footprintDepthCells,
            int proposedFloors,
            float worldX,
            float worldZ,
            out ConstructionGateDecision? decision)
        {
            // ADV-5: lotId == 0 is invalid (ConstructionLotEntry requires lotId > 0); guarding it here
            // avoids a caught ArgumentOutOfRangeException and keeps lotIndex == 0 a clean no-op.
            if (!_gateEnabled || proposedFloors <= 0 || lotId <= 0)
            {
                decision = null;
                return proposedFloors;
            }

            EvaluatedCount++;
            ConstructionLotEntry entry = _gate.RegisterOrUpdateLot(
                lotId,
                string.IsNullOrWhiteSpace(label) ? $"Lot-{lotId}" : label,
                Math.Max(1, footprintWidthCells),
                Math.Max(1, footprintDepthCells),
                proposedFloors,
                worldX,
                worldZ);

            entry.ApplyEraRecipe(CrossModBus.GetEraProgressionSnapshot(),
                _gate.Lots.Count <= EraProgressionEngine.StarterBootstrapLotCount);
            decision = _gate.EvaluateCanDevelopOrConstruct(lotId);
            if (!decision.AllowedToConstruct)
            {
                _deferredLotIds.Add(lotId);
                DeferredCount++;
                return -1;
            }

            if (_deferredLotIds.Remove(lotId))
            {
                ReleasedCount++;
            }

            return proposedFloors;
        }

        /// <summary>
        /// Commits construction for a lot in <c>Economy.ReserveDemand</c> right before
        /// <c>LotUnit.ConstructBuilding</c> starts, consuming FIFO material batches.
        /// </summary>
        public ConstructionGateDecision? CommitLotConstruction(int lotId)
        {
            if (!_gateEnabled || lotId <= 0)
            {
                return null;
            }

            ConstructionGateDecision decision = _gate.TryDevelopOrConstruct(lotId);
            _deferredLotIds.Remove(lotId);
            if (decision.AllowedToConstruct)
            {
                CommittedCount++;
            }

            return decision;
        }

        public MaterialFifoLot? DeliverMaterials(
            int lotId,
            LogisticsGood good,
            long units,
            int sourceId = 0,
            long tick = 0L)
        {
            return _gate.DeliverMaterialLot(lotId, good, units, sourceId, tick);
        }

        /// <summary>
        /// Dispatches missing physical construction materials to deferred lots from enabled
        /// <see cref="OutsideConnectionsEngine"/> freight POIs that have remaining capacity.
        /// Does nothing when no active freight POIs exist.
        /// </summary>
        public int TryDispatchFromOutsideConnections(long currentTick)
        {
            if (!_gateEnabled || _deferredLotIds.Count == 0 || _outside.Pois.Count == 0)
            {
                return 0;
            }

            var freightPois = new List<OutsideConnectionPoi>();
            foreach (OutsideConnectionPoi poi in _outside.Pois.Values)
            {
                if (poi.IsEnabled && CrossModBus.GetEraProgressionSnapshot().IsOutsideModeAllowed(poi.Mode) &&
                    poi.RemainingDailyFreightCapacity > 0L &&
                    OutsideConnectionCatalog.GetProfile(poi.Mode).SupportsFreight)
                {
                    freightPois.Add(poi);
                }
            }

            if (freightPois.Count == 0)
            {
                return 0;
            }

            freightPois.Sort((a, b) => a.PoiId.CompareTo(b.PoiId));
            int[] lotIds = new int[_deferredLotIds.Count];
            _deferredLotIds.CopyTo(lotIds);

            int deliveries = 0;
            for (int i = 0; i < lotIds.Length; i++)
            {
                if (!_gate.TryGetLot(lotIds[i], out ConstructionLotEntry? lot) || lot == null || lot.IsConstructed)
                {
                    _deferredLotIds.Remove(lotIds[i]);
                    continue;
                }

                for (int m = 0; m < ConstructionMaterialsCatalog.AllConstructionGoods.Count; m++)
                {
                    LogisticsGood good = ConstructionMaterialsCatalog.AllConstructionGoods[m];
                    long missing = lot.GetMissingUnits(good);
                    if (missing <= 0L)
                    {
                        continue;
                    }

                    for (int p = 0; p < freightPois.Count && missing > 0L; p++)
                    {
                        OutsideConnectionPoi poi = freightPois[p];
                        if (poi.RemainingDailyFreightCapacity <= 0L)
                        {
                            continue;
                        }

                        OutsideFlowOutcome outcome = _outside.RequestImport(
                            poi.PoiId,
                            good,
                            missing,
                            lot.LotId,
                            lot.WorldX,
                            lot.WorldZ);
                        if (outcome.AcceptedUnits > 0L)
                        {
                            _gate.DeliverMaterialLot(lot.LotId, good, outcome.AcceptedUnits, poi.PoiId, currentTick);
                            missing -= outcome.AcceptedUnits;
                            deliveries++;
                        }
                    }
                }
            }

            return deliveries;
        }

        public void OnLotRemoved(int lotId)
        {
            _deferredLotIds.Remove(lotId);
        }

        public IReadOnlyCollection<int> GetDeferredLotIds()
        {
            int[] snapshot = new int[_deferredLotIds.Count];
            _deferredLotIds.CopyTo(snapshot);
            return Array.AsReadOnly(snapshot);
        }

        public string GetStatusLine()
        {
            string mode = _gateEnabled ? "ON" : "OFF (bypass)";
            return $"NonMonetaryConstructionGate: {mode} | tracked={_gate.Lots.Count}, deferred={_deferredLotIds.Count}, released={ReleasedCount}, committed={CommittedCount}";
        }
    }
}
