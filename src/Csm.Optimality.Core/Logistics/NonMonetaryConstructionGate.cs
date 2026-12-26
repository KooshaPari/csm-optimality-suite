using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Eras;

namespace Csm.Optimality.Core.Logistics
{
    public enum ConstructionGateStatus
    {
        WaitingForMaterials = 0,
        ReadyToConstruct = 1,
        Constructing = 2,
        Bypassed = 3
    }

    public readonly struct ConstructionMaterialBundle
    {
        public long Lumber { get; }
        public long Concrete { get; }
        public long Steel { get; }
        public long ConstructionPrefabs { get; }

        public long TotalUnits => Lumber + Concrete + Steel + ConstructionPrefabs;

        public ConstructionMaterialBundle(long lumber, long concrete, long steel, long constructionPrefabs)
        {
            Lumber = Math.Max(0L, lumber);
            Concrete = Math.Max(0L, concrete);
            Steel = Math.Max(0L, steel);
            ConstructionPrefabs = Math.Max(0L, constructionPrefabs);
        }

        public long GetAmount(LogisticsGood good)
        {
            switch (good)
            {
                case LogisticsGood.Lumber:
                    return Lumber;
                case LogisticsGood.Concrete:
                    return Concrete;
                case LogisticsGood.Steel:
                    return Steel;
                case LogisticsGood.ConstructionPrefabs:
                    return ConstructionPrefabs;
                default:
                    return 0L;
            }
        }
    }

    public static class ConstructionMaterialsCatalog
    {
        public const int MaterialCount = 9;
        public const string StagingStubPropTag = "csm_opt_pallet_staging";

        // Keep the historical four-good public recipe stable for legacy consumers.
        public static readonly IReadOnlyList<LogisticsGood> RequiredGoods = Array.AsReadOnly(new[]
        {
            LogisticsGood.Lumber, LogisticsGood.Concrete, LogisticsGood.Steel, LogisticsGood.ConstructionPrefabs
        });

        public static readonly IReadOnlyList<LogisticsGood> AllConstructionGoods = Array.AsReadOnly(new[]
        {
            LogisticsGood.Lumber,
            LogisticsGood.Concrete,
            LogisticsGood.Steel,
            LogisticsGood.ConstructionPrefabs,
            LogisticsGood.Timber, LogisticsGood.Stone, LogisticsGood.IronOre,
            LogisticsGood.Machinery, LogisticsGood.ConsumerGoods
        });

        public static bool IsConstructionMaterial(LogisticsGood good)
        {
            return good == LogisticsGood.Lumber ||
                   good == LogisticsGood.Concrete ||
                   good == LogisticsGood.Steel ||
                   good == LogisticsGood.ConstructionPrefabs || good == LogisticsGood.Timber ||
                   good == LogisticsGood.Stone || good == LogisticsGood.IronOre ||
                   good == LogisticsGood.Machinery || good == LogisticsGood.ConsumerGoods;
        }

        public static int GetMaterialIndex(LogisticsGood good)
        {
            switch (good)
            {
                case LogisticsGood.Lumber:
                    return 0;
                case LogisticsGood.Concrete:
                    return 1;
                case LogisticsGood.Steel:
                    return 2;
                case LogisticsGood.ConstructionPrefabs: return 3;
                case LogisticsGood.Timber: return 4;
                case LogisticsGood.Stone: return 5;
                case LogisticsGood.IronOre: return 6;
                case LogisticsGood.Machinery: return 7;
                case LogisticsGood.ConsumerGoods: return 8;
                default:
                    throw new ArgumentOutOfRangeException(nameof(good), $"Good {good} is not a construction material.");
            }
        }

        public static string GetPropTag(LogisticsGood good)
        {
            switch (good)
            {
                case LogisticsGood.Lumber:
                    return "csm_opt_pallet_lumber";
                case LogisticsGood.Concrete:
                    return "csm_opt_pallet_concrete";
                case LogisticsGood.Steel:
                    return "csm_opt_pallet_steel";
                case LogisticsGood.ConstructionPrefabs:
                    return "csm_opt_pallet_prefabs";
                default:
                    return StagingStubPropTag;
            }
        }

        /// <summary>
        /// Computes physical construction material requirements in integer units from LotUnit footprint and floors.
        /// </summary>
        public static ConstructionMaterialBundle ComputeRequirements(
            int footprintWidthCells,
            int footprintDepthCells,
            int floors,
            int demandScaleBp = 10000)
        {
            int w = Math.Max(1, footprintWidthCells);
            int d = Math.Max(1, footprintDepthCells);
            return ComputeRequirementsForArea(w * d, floors, demandScaleBp);
        }

        public static ConstructionMaterialBundle ComputeRequirementsForArea(
            int footprintAreaCells,
            int floors,
            int demandScaleBp = 10000)
        {
            int area = Math.Max(1, footprintAreaCells);
            int f = Math.Max(1, floors);
            int scale = Math.Clamp(demandScaleBp, 2500, 50000);

            long rawLumber = (area * 2L) + ((long)area * Math.Min(f, 8));
            long rawConcrete = (area * 3L) + ((long)area * f * 2L);
            long rawSteel = (f <= 1) ? (long)area : ((long)area * f * 2L);
            long rawPrefabs = Math.Max(1L, (((long)area * f) + 1L) / 2L);

            return new ConstructionMaterialBundle(
                ScaleUnits(rawLumber, scale),
                ScaleUnits(rawConcrete, scale),
                ScaleUnits(rawSteel, scale),
                ScaleUnits(rawPrefabs, scale));
        }

        private static long ScaleUnits(long rawUnits, int scaleBp)
        {
            return Math.Max(1L, ((rawUnits * scaleBp) + 5000L) / 10000L);
        }
    }

    public sealed class MaterialFifoLot
    {
        public long BatchId { get; }
        public LogisticsGood Good { get; }
        public long InitialUnits { get; }
        public long RemainingUnits { get; internal set; }
        public int SourceId { get; }
        public long DeliveredTick { get; }

        public MaterialFifoLot(
            long batchId,
            LogisticsGood good,
            long initialUnits,
            long remainingUnits,
            int sourceId,
            long deliveredTick)
        {
            BatchId = batchId;
            Good = good;
            InitialUnits = Math.Max(0L, initialUnits);
            RemainingUnits = Math.Clamp(remainingUnits, 0L, InitialUnits);
            SourceId = sourceId;
            DeliveredTick = deliveredTick;
        }
    }

    /// <summary>
    /// Spatial prop descriptor consumed by VPIGPropManager.RegisterTrash for waiting construction sites.
    /// </summary>
    public sealed class WaitingPalletPropDescriptor
    {
        public int LotId { get; }
        public string PropTag { get; }
        public LogisticsGood? Material { get; }
        public long StagedUnits { get; }
        public int PalletIndex { get; }
        public bool IsStagingStub { get; }
        public float WorldX { get; }
        public float WorldY { get; }
        public float WorldZ { get; }
        public float YawDegrees { get; }

        public WaitingPalletPropDescriptor(
            int lotId,
            string propTag,
            LogisticsGood? material,
            long stagedUnits,
            int palletIndex,
            bool isStagingStub,
            float worldX,
            float worldY,
            float worldZ,
            float yawDegrees)
        {
            LotId = lotId;
            PropTag = propTag ?? ConstructionMaterialsCatalog.StagingStubPropTag;
            Material = material;
            StagedUnits = Math.Max(0L, stagedUnits);
            PalletIndex = palletIndex;
            IsStagingStub = isStagingStub;
            WorldX = worldX;
            WorldY = worldY;
            WorldZ = worldZ;
            YawDegrees = yawDegrees;
        }
    }

    public sealed class ConstructionGateDecision
    {
        public bool AllowedToConstruct { get; }
        public bool ShouldWait => !AllowedToConstruct;
        public bool WasBypassed { get; }
        public int LotId { get; }
        public ConstructionGateStatus Status { get; }
        public int FulfillmentBp { get; }
        public long MissingLumber { get; }
        public long MissingConcrete { get; }
        public long MissingSteel { get; }
        public long MissingConstructionPrefabs { get; }
        public string Reason { get; }

        public ConstructionGateDecision(
            bool allowedToConstruct,
            bool wasBypassed,
            int lotId,
            ConstructionGateStatus status,
            int fulfillmentBp,
            long missingLumber,
            long missingConcrete,
            long missingSteel,
            long missingConstructionPrefabs,
            string reason)
        {
            AllowedToConstruct = allowedToConstruct;
            WasBypassed = wasBypassed;
            LotId = lotId;
            Status = status;
            FulfillmentBp = Math.Clamp(fulfillmentBp, 0, 10000);
            MissingLumber = Math.Max(0L, missingLumber);
            MissingConcrete = Math.Max(0L, missingConcrete);
            MissingSteel = Math.Max(0L, missingSteel);
            MissingConstructionPrefabs = Math.Max(0L, missingConstructionPrefabs);
            Reason = reason ?? string.Empty;
        }
    }

    public sealed class ConstructionLotEntry
    {
        private bool? _eraStarterBootstrap;
        public bool IsEraStarterBootstrap => _eraStarterBootstrap == true;

        private readonly long[] _required = new long[ConstructionMaterialsCatalog.MaterialCount];
        private readonly long[] _consumed = new long[ConstructionMaterialsCatalog.MaterialCount];
        private readonly List<MaterialFifoLot>[] _fifoLots = new List<MaterialFifoLot>[ConstructionMaterialsCatalog.MaterialCount];

        public int LotId { get; }
        public string Label { get; set; }
        public int FootprintWidthCells { get; }
        public int FootprintDepthCells { get; }
        public int Floors { get; }
        public int DemandScaleBp { get; }
        public float WorldX { get; set; }
        public float WorldZ { get; set; }
        public bool BypassGateOverride { get; set; }
        public bool IsConstructed { get; internal set; }
        public ConstructionGateStatus Status { get; internal set; } = ConstructionGateStatus.WaitingForMaterials;

        public ConstructionLotEntry(
            int lotId,
            string label,
            int footprintWidthCells,
            int footprintDepthCells,
            int floors,
            float worldX,
            float worldZ,
            int demandScaleBp = 10000,
            bool bypassGateOverride = false)
        {
            if (lotId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lotId), "Lot id must be positive.");
            }

            LotId = lotId;
            Label = string.IsNullOrWhiteSpace(label) ? $"Lot #{lotId}" : label;
            FootprintWidthCells = Math.Max(1, footprintWidthCells);
            FootprintDepthCells = Math.Max(1, footprintDepthCells);
            Floors = Math.Max(1, floors);
            DemandScaleBp = Math.Clamp(demandScaleBp, 2500, 50000);
            WorldX = worldX;
            WorldZ = worldZ;
            BypassGateOverride = bypassGateOverride;

            for (int i = 0; i < _fifoLots.Length; i++)
            {
                _fifoLots[i] = new List<MaterialFifoLot>();
            }

            ConstructionMaterialBundle req = ConstructionMaterialsCatalog.ComputeRequirements(
                FootprintWidthCells,
                FootprintDepthCells,
                Floors,
                DemandScaleBp);

            _required[0] = req.Lumber;
            _required[1] = req.Concrete;
            _required[2] = req.Steel;
            _required[3] = req.ConstructionPrefabs;
        }

        /// <summary>Re-targets only outstanding physical demand, preserving all FIFO stock and consumption.</summary>
        public void ApplyEraRecipe(EraProgressionSnapshot snapshot, bool starterBootstrap)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (IsConstructed) return;
            if (!snapshot.RequiresNonMonetaryConstruction)
            {
                var legacy = ConstructionMaterialsCatalog.ComputeRequirements(FootprintWidthCells, FootprintDepthCells, Floors, DemandScaleBp);
                foreach (var good in ConstructionMaterialsCatalog.AllConstructionGoods)
                    _required[ConstructionMaterialsCatalog.GetMaterialIndex(good)] = legacy.GetAmount(good);
                RefreshStatus();
                return;
            }
            _eraStarterBootstrap ??= starterBootstrap;
            var recipe = snapshot.GetConstructionRecipe(Floors, _eraStarterBootstrap.Value);
            long units = Math.Max(1L, (long)FootprintWidthCells * FootprintDepthCells * Floors);
            foreach (var good in ConstructionMaterialsCatalog.AllConstructionGoods)
                _required[ConstructionMaterialsCatalog.GetMaterialIndex(good)] = recipe.Requires(good) ? units : 0L;
            RefreshStatus();
        }

        public long GetRequiredUnits(LogisticsGood good)
        {
            return _required[ConstructionMaterialsCatalog.GetMaterialIndex(good)];
        }

        public long GetConsumedUnits(LogisticsGood good)
        {
            return _consumed[ConstructionMaterialsCatalog.GetMaterialIndex(good)];
        }

        public long GetAvailableUnits(LogisticsGood good)
        {
            int idx = ConstructionMaterialsCatalog.GetMaterialIndex(good);
            long sum = 0L;
            List<MaterialFifoLot> list = _fifoLots[idx];
            for (int i = 0; i < list.Count; i++)
            {
                sum += list[i].RemainingUnits;
            }

            return sum;
        }

        public long GetDeliveredTotalUnits(LogisticsGood good)
        {
            return GetAvailableUnits(good) + GetConsumedUnits(good);
        }

        public long GetMissingUnits(LogisticsGood good)
        {
            long req = GetRequiredUnits(good);
            long covered = GetDeliveredTotalUnits(good);
            return Math.Max(0L, req - covered);
        }

        public IReadOnlyList<MaterialFifoLot> GetFifoLots(LogisticsGood good)
        {
            return _fifoLots[ConstructionMaterialsCatalog.GetMaterialIndex(good)];
        }

        public bool IsPhysicallySatisfied
        {
            get
            {
                for (int i = 0; i < ConstructionMaterialsCatalog.AllConstructionGoods.Count; i++)
                {
                    if (GetMissingUnits(ConstructionMaterialsCatalog.AllConstructionGoods[i]) > 0L)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public int FulfillmentBp
        {
            get
            {
                long totalReq = 0L;
                long totalCovered = 0L;
                for (int i = 0; i < ConstructionMaterialsCatalog.AllConstructionGoods.Count; i++)
                {
                    LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[i];
                    long req = GetRequiredUnits(g);
                    totalReq += req;
                    totalCovered += Math.Min(req, GetDeliveredTotalUnits(g));
                }

                if (totalReq <= 0L)
                {
                    return 10000;
                }

                return (int)Math.Clamp((totalCovered * 10000L) / totalReq, 0L, 10000L);
            }
        }

        internal void EnqueueLot(MaterialFifoLot batch)
        {
            int idx = ConstructionMaterialsCatalog.GetMaterialIndex(batch.Good);
            _fifoLots[idx].Add(batch);
            RefreshStatus();
        }

        internal long DequeueFifo(LogisticsGood good, long requestedUnits)
        {
            if (requestedUnits <= 0L)
            {
                return 0L;
            }

            int idx = ConstructionMaterialsCatalog.GetMaterialIndex(good);
            List<MaterialFifoLot> list = _fifoLots[idx];
            long remaining = requestedUnits;
            long taken = 0L;

            while (list.Count > 0 && remaining > 0L)
            {
                MaterialFifoLot head = list[0];
                long take = Math.Min(head.RemainingUnits, remaining);
                head.RemainingUnits -= take;
                remaining -= take;
                taken += take;

                if (head.RemainingUnits <= 0L)
                {
                    list.RemoveAt(0);
                }
            }

            _consumed[idx] += taken;
            return taken;
        }

        internal void RestoreEraBootstrap(bool value) => _eraStarterBootstrap = value;

        internal void RestoreCounters(LogisticsGood good, long required, long consumed)
        {
            int idx = ConstructionMaterialsCatalog.GetMaterialIndex(good);
            _required[idx] = Math.Max(0L, required);
            _consumed[idx] = Math.Max(0L, consumed);
        }

        internal void RefreshStatus()
        {
            if (IsConstructed)
            {
                return;
            }

            Status = IsPhysicallySatisfied
                ? ConstructionGateStatus.ReadyToConstruct
                : ConstructionGateStatus.WaitingForMaterials;
        }
    }

    /// <summary>
    /// Tracks physical construction material requirements and FIFO delivered lots per LotUnit,
    /// gating Economy.DevelopLot / LotUnit.ConstructBuilding until materials arrive (unless bypassed),
    /// emitting waiting-pallet prop descriptors for VPIGPropManager.RegisterTrash, and persisting via KeyedSaveCodec.
    /// </summary>
    public sealed class NonMonetaryConstructionGate
    {
        private static readonly HashSet<string> KnownExactKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "cg.bypass",
            "cg.next_batch_id",
            "cg.pallet_units",
            "cg.max_pallets",
            "cg.lot_count"
        };

        private static readonly string[] KnownPrefixes =
        {
            "cg.g.",
            "cg.lot."
        };

        private readonly SortedDictionary<int, ConstructionLotEntry> _lots = new SortedDictionary<int, ConstructionLotEntry>();
        private readonly long[] _totalDeliveredByGood = new long[ConstructionMaterialsCatalog.MaterialCount];
        private readonly long[] _totalConsumedByGood = new long[ConstructionMaterialsCatalog.MaterialCount];

        public bool GlobalBypassEnabled { get; set; }
        public long NextBatchId { get; private set; } = 1L;
        public long UnitsPerPalletProp { get; set; } = 8L;
        public int MaxPalletsPerMaterialPerLot { get; set; } = 4;

        public IReadOnlyDictionary<int, ConstructionLotEntry> Lots => _lots;

        public void Clear()
        {
            _lots.Clear();
            Array.Clear(_totalDeliveredByGood, 0, _totalDeliveredByGood.Length);
            Array.Clear(_totalConsumedByGood, 0, _totalConsumedByGood.Length);
            GlobalBypassEnabled = false;
            NextBatchId = 1L;
            UnitsPerPalletProp = 8L;
            MaxPalletsPerMaterialPerLot = 4;
        }

        public long GetTotalDeliveredUnits(LogisticsGood good)
        {
            return _totalDeliveredByGood[ConstructionMaterialsCatalog.GetMaterialIndex(good)];
        }

        public long GetTotalConsumedUnits(LogisticsGood good)
        {
            return _totalConsumedByGood[ConstructionMaterialsCatalog.GetMaterialIndex(good)];
        }

        public long GetTotalOnSiteAvailableUnits(LogisticsGood good)
        {
            long sum = 0L;
            foreach (ConstructionLotEntry lot in _lots.Values)
            {
                sum += lot.GetAvailableUnits(good);
            }

            return sum;
        }

        public ConstructionLotEntry RegisterOrUpdateLot(
            int lotId,
            string label,
            int footprintWidthCells,
            int footprintDepthCells,
            int floors,
            float worldX = 0f,
            float worldZ = 0f,
            int demandScaleBp = 10000,
            bool bypassOverride = false)
        {
            if (_lots.TryGetValue(lotId, out ConstructionLotEntry? existing))
            {
                existing.Label = string.IsNullOrWhiteSpace(label) ? existing.Label : label;
                existing.WorldX = worldX;
                existing.WorldZ = worldZ;
                existing.BypassGateOverride = bypassOverride;
                return existing;
            }

            var entry = new ConstructionLotEntry(
                lotId,
                label,
                footprintWidthCells,
                footprintDepthCells,
                floors,
                worldX,
                worldZ,
                demandScaleBp,
                bypassOverride);
            _lots[lotId] = entry;
            return entry;
        }

        public bool TryGetLot(int lotId, out ConstructionLotEntry? lot)
        {
            return _lots.TryGetValue(lotId, out lot);
        }

        public bool SetLotBypassOverride(int lotId, bool bypass)
        {
            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot))
            {
                return false;
            }

            lot.BypassGateOverride = bypass;
            return true;
        }

        public MaterialFifoLot? DeliverMaterialLot(
            int lotId,
            LogisticsGood good,
            long units,
            int sourceId = 0,
            long tick = 0L)
        {
            if (units <= 0L || !ConstructionMaterialsCatalog.IsConstructionMaterial(good))
            {
                return null;
            }

            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot))
            {
                return null;
            }

            var batch = new MaterialFifoLot(NextBatchId++, good, units, units, sourceId, tick);
            lot.EnqueueLot(batch);
            _totalDeliveredByGood[ConstructionMaterialsCatalog.GetMaterialIndex(good)] += units;
            return batch;
        }

        public long ConsumeFifoFromLot(int lotId, LogisticsGood good, long requestedUnits)
        {
            if (requestedUnits <= 0L || !ConstructionMaterialsCatalog.IsConstructionMaterial(good))
            {
                return 0L;
            }

            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot))
            {
                return 0L;
            }

            long taken = lot.DequeueFifo(good, requestedUnits);
            _totalConsumedByGood[ConstructionMaterialsCatalog.GetMaterialIndex(good)] += taken;
            return taken;
        }

        public ConstructionGateDecision EvaluateCanDevelopOrConstruct(int lotId)
        {
            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot))
            {
                return new ConstructionGateDecision(
                    false,
                    false,
                    lotId,
                    ConstructionGateStatus.WaitingForMaterials,
                    0,
                    0L,
                    0L,
                    0L,
                    0L,
                    "Lot not registered with construction gate.");
            }

            long missLumber = lot.GetMissingUnits(LogisticsGood.Lumber);
            long missConcrete = lot.GetMissingUnits(LogisticsGood.Concrete);
            long missSteel = lot.GetMissingUnits(LogisticsGood.Steel);
            long missPrefabs = lot.GetMissingUnits(LogisticsGood.ConstructionPrefabs);

            if (lot.IsConstructed)
            {
                return new ConstructionGateDecision(
                    true,
                    lot.Status == ConstructionGateStatus.Bypassed,
                    lotId,
                    lot.Status,
                    lot.FulfillmentBp,
                    missLumber,
                    missConcrete,
                    missSteel,
                    missPrefabs,
                    "Lot construction already unlocked.");
            }

            if (GlobalBypassEnabled || lot.BypassGateOverride)
            {
                return new ConstructionGateDecision(
                    true,
                    true,
                    lotId,
                    ConstructionGateStatus.Bypassed,
                    lot.FulfillmentBp,
                    missLumber,
                    missConcrete,
                    missSteel,
                    missPrefabs,
                    "Bypass flag enabled.");
            }

            if (lot.IsPhysicallySatisfied)
            {
                return new ConstructionGateDecision(
                    true,
                    false,
                    lotId,
                    ConstructionGateStatus.ReadyToConstruct,
                    10000,
                    0L,
                    0L,
                    0L,
                    0L,
                    "All required construction materials delivered.");
            }

            return new ConstructionGateDecision(
                false,
                false,
                lotId,
                ConstructionGateStatus.WaitingForMaterials,
                lot.FulfillmentBp,
                missLumber,
                missConcrete,
                missSteel,
                missPrefabs,
                "Waiting for physical construction material deliveries.");
        }

        /// <summary>
        /// Gate entry point for Economy.DevelopLot / LotUnit.ConstructBuilding.
        /// Consumes required FIFO material batches when physically satisfied, or allows without consumption when bypassed.
        /// </summary>
        public ConstructionGateDecision TryDevelopOrConstruct(int lotId)
        {
            ConstructionGateDecision eval = EvaluateCanDevelopOrConstruct(lotId);
            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot))
            {
                return eval;
            }

            if (!eval.AllowedToConstruct)
            {
                return eval;
            }

            if (lot.IsConstructed)
            {
                return eval;
            }

            if (eval.WasBypassed)
            {
                lot.Status = ConstructionGateStatus.Bypassed;
                lot.IsConstructed = true;
                return eval;
            }

            for (int i = 0; i < ConstructionMaterialsCatalog.AllConstructionGoods.Count; i++)
            {
                LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[i];
                long stillNeededToConsume = Math.Max(0L, lot.GetRequiredUnits(g) - lot.GetConsumedUnits(g));
                if (stillNeededToConsume > 0L)
                {
                    long taken = lot.DequeueFifo(g, stillNeededToConsume);
                    _totalConsumedByGood[ConstructionMaterialsCatalog.GetMaterialIndex(g)] += taken;
                }
            }

            lot.Status = ConstructionGateStatus.Constructing;
            lot.IsConstructed = true;

            return new ConstructionGateDecision(
                true,
                false,
                lotId,
                ConstructionGateStatus.Constructing,
                10000,
                0L,
                0L,
                0L,
                0L,
                "Materials consumed FIFO; construction unlocked.");
        }

        public IReadOnlyList<WaitingPalletPropDescriptor> GetWaitingPalletProps(
            int lotId,
            bool includeEmptyStagingStub = true)
        {
            if (!_lots.TryGetValue(lotId, out ConstructionLotEntry? lot) || lot.IsConstructed)
            {
                return Array.Empty<WaitingPalletPropDescriptor>();
            }

            var props = new List<WaitingPalletPropDescriptor>();
            AppendLotPalletProps(lot, includeEmptyStagingStub, props);
            return props;
        }

        public IReadOnlyList<WaitingPalletPropDescriptor> GetAllWaitingPalletProps(bool includeEmptyStagingStub = true)
        {
            var props = new List<WaitingPalletPropDescriptor>();
            foreach (ConstructionLotEntry lot in _lots.Values)
            {
                if (!lot.IsConstructed)
                {
                    AppendLotPalletProps(lot, includeEmptyStagingStub, props);
                }
            }

            return props;
        }

        public bool VerifyConservation(out string? failureReason)
        {
            long[] sumOnSite = new long[ConstructionMaterialsCatalog.MaterialCount];
            long[] sumConsumed = new long[ConstructionMaterialsCatalog.MaterialCount];

            foreach (ConstructionLotEntry lot in _lots.Values)
            {
                for (int i = 0; i < ConstructionMaterialsCatalog.AllConstructionGoods.Count; i++)
                {
                    LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[i];
                    long batchSum = 0L;
                    IReadOnlyList<MaterialFifoLot> batches = lot.GetFifoLots(g);
                    for (int b = 0; b < batches.Count; b++)
                    {
                        if (batches[b].RemainingUnits < 0L || batches[b].RemainingUnits > batches[b].InitialUnits)
                        {
                            failureReason = $"Lot {lot.LotId} batch {batches[b].BatchId} has invalid remaining units.";
                            return false;
                        }

                        batchSum += batches[b].RemainingUnits;
                    }

                    sumOnSite[i] += batchSum;
                    sumConsumed[i] += lot.GetConsumedUnits(g);
                }
            }

            for (int i = 0; i < ConstructionMaterialsCatalog.AllConstructionGoods.Count; i++)
            {
                LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[i];
                if (sumConsumed[i] != _totalConsumedByGood[i])
                {
                    failureReason = $"Consumed mismatch for {g}: lot sum {sumConsumed[i]} != engine {_totalConsumedByGood[i]}.";
                    return false;
                }

                if (_totalDeliveredByGood[i] != _totalConsumedByGood[i] + sumOnSite[i])
                {
                    failureReason = $"Conservation failed for {g}: delivered {_totalDeliveredByGood[i]} != consumed {_totalConsumedByGood[i]} + onSite {sumOnSite[i]}.";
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
            block.SetBool("cg.bypass", GlobalBypassEnabled);
            block.SetInt64("cg.next_batch_id", NextBatchId);
            block.SetInt64("cg.pallet_units", Math.Max(1L, UnitsPerPalletProp));
            block.SetInt32("cg.max_pallets", Math.Max(1, MaxPalletsPerMaterialPerLot));

            for (int i = 0; i < ConstructionMaterialsCatalog.MaterialCount; i++)
            {
                string gp = "cg.g." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(gp + "del", _totalDeliveredByGood[i]);
                block.SetInt64(gp + "con", _totalConsumedByGood[i]);
            }

            var orderedLots = new List<ConstructionLotEntry>(_lots.Values);
            orderedLots.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            block.SetInt32("cg.lot_count", orderedLots.Count);

            for (int i = 0; i < orderedLots.Count; i++)
            {
                ConstructionLotEntry lot = orderedLots[i];
                string lp = "cg.lot." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt32(lp + "id", lot.LotId);
                block.SetString(lp + "lbl", lot.Label);
                block.SetInt32(lp + "w", lot.FootprintWidthCells);
                block.SetInt32(lp + "d", lot.FootprintDepthCells);
                block.SetInt32(lp + "fl", lot.Floors);
                block.SetInt32(lp + "sc", lot.DemandScaleBp);
                block.SetInt64(lp + "x_mm", ToMm(lot.WorldX));
                block.SetInt64(lp + "z_mm", ToMm(lot.WorldZ));
                block.SetBool(lp + "byp", lot.BypassGateOverride);
                block.SetBool(lp + "done", lot.IsConstructed);
                block.SetBool(lp + "starter", lot.IsEraStarterBootstrap);
                block.SetInt32(lp + "st", (int)lot.Status);

                for (int m = 0; m < ConstructionMaterialsCatalog.AllConstructionGoods.Count; m++)
                {
                    LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[m];
                    string mp = lp + "m" + m.ToString(CultureInfo.InvariantCulture) + ".";
                    block.SetInt64(mp + "req", lot.GetRequiredUnits(g));
                    block.SetInt64(mp + "con", lot.GetConsumedUnits(g));

                    IReadOnlyList<MaterialFifoLot> batches = lot.GetFifoLots(g);
                    block.SetInt32(mp + "bn", batches.Count);
                    for (int b = 0; b < batches.Count; b++)
                    {
                        MaterialFifoLot batch = batches[b];
                        string bp = mp + "b" + b.ToString(CultureInfo.InvariantCulture) + ".";
                        block.SetInt64(bp + "id", batch.BatchId);
                        block.SetInt64(bp + "init", batch.InitialUnits);
                        block.SetInt64(bp + "rem", batch.RemainingUnits);
                        block.SetInt32(bp + "src", batch.SourceId);
                        block.SetInt64(bp + "tick", batch.DeliveredTick);
                    }
                }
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

            if (block.TryGetBool("cg.bypass", out bool gBypass, mode)) GlobalBypassEnabled = gBypass;
            if (block.TryGetInt64("cg.next_batch_id", out long nextBid, mode)) NextBatchId = Math.Max(1L, nextBid);
            if (block.TryGetInt64("cg.pallet_units", out long pUnits, mode)) UnitsPerPalletProp = Math.Max(1L, pUnits);
            if (block.TryGetInt32("cg.max_pallets", out int maxPal, mode)) MaxPalletsPerMaterialPerLot = Math.Max(1, maxPal);

            for (int i = 0; i < ConstructionMaterialsCatalog.MaterialCount; i++)
            {
                string gp = "cg.g." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (block.TryGetInt64(gp + "del", out long del, mode)) _totalDeliveredByGood[i] = Math.Max(0L, del);
                if (block.TryGetInt64(gp + "con", out long con, mode)) _totalConsumedByGood[i] = Math.Max(0L, con);
            }

            int lotCount = block.TryGetInt32("cg.lot_count", out int lc, mode) ? Math.Max(0, lc) : 0;
            for (int i = 0; i < lotCount; i++)
            {
                string lp = "cg.lot." + i.ToString(CultureInfo.InvariantCulture) + ".";
                if (!block.TryGetInt32(lp + "id", out int lotId, mode) || lotId <= 0)
                {
                    continue;
                }

                string lbl = block.TryGetString(lp + "lbl", out string sLbl, mode) ? sLbl : $"Lot #{lotId}";
                int w = block.TryGetInt32(lp + "w", out int wVal, mode) ? wVal : 1;
                int d = block.TryGetInt32(lp + "d", out int dVal, mode) ? dVal : 1;
                int fl = block.TryGetInt32(lp + "fl", out int flVal, mode) ? flVal : 1;
                int sc = block.TryGetInt32(lp + "sc", out int scVal, mode) ? scVal : 10000;
                float wx = block.TryGetInt64(lp + "x_mm", out long xMm, mode) ? FromMm(xMm) : 0f;
                float wz = block.TryGetInt64(lp + "z_mm", out long zMm, mode) ? FromMm(zMm) : 0f;
                bool byp = block.TryGetBool(lp + "byp", out bool bypVal, mode) && bypVal;
                bool done = block.TryGetBool(lp + "done", out bool doneVal, mode) && doneVal;
                int stRaw = block.TryGetInt32(lp + "st", out int stVal, mode) ? stVal : 0;

                var entry = new ConstructionLotEntry(lotId, lbl, w, d, fl, wx, wz, sc, byp)
                {
                    IsConstructed = done,
                    Status = (ConstructionGateStatus)Math.Clamp(stRaw, 0, 3)
                };

                if (block.TryGetBool(lp + "starter", out bool starter, mode)) entry.RestoreEraBootstrap(starter);
                for (int m = 0; m < ConstructionMaterialsCatalog.AllConstructionGoods.Count; m++)
                {
                    LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[m];
                    string mp = lp + "m" + m.ToString(CultureInfo.InvariantCulture) + ".";
                    long req = block.TryGetInt64(mp + "req", out long rVal, mode) ? Math.Max(0L, rVal) : entry.GetRequiredUnits(g);
                    long con = block.TryGetInt64(mp + "con", out long cVal, mode) ? Math.Max(0L, cVal) : 0L;
                    entry.RestoreCounters(g, req, con);

                    int bn = block.TryGetInt32(mp + "bn", out int bnVal, mode) ? Math.Max(0, bnVal) : 0;
                    for (int b = 0; b < bn; b++)
                    {
                        string bp = mp + "b" + b.ToString(CultureInfo.InvariantCulture) + ".";
                        if (!block.TryGetInt64(bp + "id", out long bid, mode))
                        {
                            continue;
                        }

                        long init = block.TryGetInt64(bp + "init", out long iv, mode) ? iv : 0L;
                        long rem = block.TryGetInt64(bp + "rem", out long rv, mode) ? rv : 0L;
                        int src = block.TryGetInt32(bp + "src", out int sv, mode) ? sv : 0;
                        long tick = block.TryGetInt64(bp + "tick", out long tv, mode) ? tv : 0L;
                        entry.EnqueueLot(new MaterialFifoLot(bid, g, init, rem, src, tick));
                    }
                }

                entry.IsConstructed = done;
                entry.Status = (ConstructionGateStatus)Math.Clamp(stRaw, 0, 3);
                _lots[entry.LotId] = entry;
            }

            if (mode == SaveReadMode.StrictTagMismatch && !VerifyConservation(out string? reason))
            {
                throw new SaveDecodeException($"NonMonetaryConstructionGate conservation failed on load: {reason}");
            }
        }

        private void AppendLotPalletProps(
            ConstructionLotEntry lot,
            bool includeEmptyStagingStub,
            List<WaitingPalletPropDescriptor> output)
        {
            long unitsPerPallet = Math.Max(1L, UnitsPerPalletProp);
            int maxPallets = Math.Max(1, MaxPalletsPerMaterialPerLot);
            int globalIdx = 0;

            for (int m = 0; m < ConstructionMaterialsCatalog.AllConstructionGoods.Count; m++)
            {
                LogisticsGood g = ConstructionMaterialsCatalog.AllConstructionGoods[m];
                long avail = lot.GetAvailableUnits(g);
                if (avail <= 0L)
                {
                    continue;
                }

                int palletCount = (int)Math.Clamp((avail + unitsPerPallet - 1L) / unitsPerPallet, 1L, maxPallets);
                long remainingToDescribe = avail;
                for (int p = 0; p < palletCount; p++)
                {
                    long unitsOnThisPallet = (p == palletCount - 1)
                        ? remainingToDescribe
                        : Math.Min(unitsPerPallet, remainingToDescribe);
                    remainingToDescribe -= unitsOnThisPallet;

                    float offsetX = ((m - 1.5f) * 1.6f) + ((p % 2) * 0.7f);
                    float offsetZ = ((p / 2) * 0.9f) - 0.5f;
                    float yaw = ((m * 90) + (p * 15)) % 360;

                    output.Add(new WaitingPalletPropDescriptor(
                        lot.LotId,
                        ConstructionMaterialsCatalog.GetPropTag(g),
                        g,
                        unitsOnThisPallet,
                        globalIdx++,
                        isStagingStub: false,
                        lot.WorldX + offsetX,
                        0f,
                        lot.WorldZ + offsetZ,
                        yaw));
                }
            }

            if (globalIdx == 0 && includeEmptyStagingStub)
            {
                output.Add(new WaitingPalletPropDescriptor(
                    lot.LotId,
                    ConstructionMaterialsCatalog.StagingStubPropTag,
                    null,
                    0L,
                    0,
                    isStagingStub: true,
                    lot.WorldX,
                    0f,
                    lot.WorldZ,
                    0f));
            }
        }

        private static long ToMm(float meters) => (long)MathF.Round(meters * 1000f);
        private static float FromMm(long mm) => mm / 1000f;
    }
}
