using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Csm.Optimality.Core.Logistics
{
    /// <summary>
    /// 17 physical goods across 3 real production tiers (Anno + Workers &amp; Resources + Manor Lords + CS2).
    /// </summary>
    public enum LogisticsGood
    {
        // Tier 0: Raw Extraction (6)
        Grain = 0,
        Timber = 1,
        Coal = 2,
        IronOre = 3,
        CrudeOil = 4,
        Stone = 5,

        // Tier 1: Intermediate Refining (6)
        ProcessedFood = 6,
        Lumber = 7,
        Steel = 8,
        Concrete = 9,
        Fuel = 10,
        Textiles = 11,

        // Tier 2: Finished & Civic Goods (5)
        ConstructionPrefabs = 12,
        ConsumerGoods = 13,
        Machinery = 14,
        PharmaMedical = 15,
        LuxuryCulture = 16
    }

    public enum FacilityRole
    {
        Extractor = 0,
        Refinery = 1,
        Factory = 2,
        Warehouse = 3,
        DistributionOffice = 4,
        BorderCustoms = 5,
        MarketCommercial = 6,
        ResidentialConsumer = 7,
        ConstructionSite = 8
    }

    public enum ResidentialTier
    {
        None = 0,
        LowClass = 1,
        MidClass = 2,
        UpperClass = 3
    }

    public readonly struct RecipeIngredient
    {
        public LogisticsGood Good { get; }
        public long UnitsPerBatch { get; }

        public RecipeIngredient(LogisticsGood good, long unitsPerBatch)
        {
            Good = good;
            UnitsPerBatch = Math.Max(1L, unitsPerBatch);
        }
    }

    public sealed class LogisticsGoodSpec
    {
        public LogisticsGood Good { get; }
        public int Tier { get; }
        public string DisplayName { get; }
        public long BaseUnitPriceMinor { get; }
        public NaturalResourceType? SourceDeposit { get; }
        public IReadOnlyList<RecipeIngredient> Inputs { get; }
        public long OutputUnitsPerBatch { get; }

        public LogisticsGoodSpec(
            LogisticsGood good,
            int tier,
            string displayName,
            long baseUnitPriceMinor,
            NaturalResourceType? sourceDeposit,
            IReadOnlyList<RecipeIngredient> inputs,
            long outputUnitsPerBatch)
        {
            Good = good;
            Tier = tier;
            DisplayName = displayName;
            BaseUnitPriceMinor = Math.Max(1L, baseUnitPriceMinor);
            SourceDeposit = sourceDeposit;
            Inputs = inputs;
            OutputUnitsPerBatch = Math.Max(1L, outputUnitsPerBatch);
        }
    }

    public static class LogisticsCatalog
    {
        public const int GoodCount = 17;

        public static readonly IReadOnlyList<LogisticsGood> AllGoods = Array.AsReadOnly(new[]
        {
            LogisticsGood.Grain,
            LogisticsGood.Timber,
            LogisticsGood.Coal,
            LogisticsGood.IronOre,
            LogisticsGood.CrudeOil,
            LogisticsGood.Stone,
            LogisticsGood.ProcessedFood,
            LogisticsGood.Lumber,
            LogisticsGood.Steel,
            LogisticsGood.Concrete,
            LogisticsGood.Fuel,
            LogisticsGood.Textiles,
            LogisticsGood.ConstructionPrefabs,
            LogisticsGood.ConsumerGoods,
            LogisticsGood.Machinery,
            LogisticsGood.PharmaMedical,
            LogisticsGood.LuxuryCulture
        });

        public static readonly IReadOnlyList<LogisticsGood> LowClassNeeds = Array.AsReadOnly(new[]
        {
            LogisticsGood.ProcessedFood,
            LogisticsGood.Fuel,
            LogisticsGood.ConsumerGoods
        });

        public static readonly IReadOnlyList<LogisticsGood> MidClassNeeds = Array.AsReadOnly(new[]
        {
            LogisticsGood.ProcessedFood,
            LogisticsGood.Fuel,
            LogisticsGood.ConsumerGoods,
            LogisticsGood.Textiles,
            LogisticsGood.PharmaMedical
        });

        public static readonly IReadOnlyList<LogisticsGood> UpperClassNeeds = Array.AsReadOnly(new[]
        {
            LogisticsGood.ProcessedFood,
            LogisticsGood.Fuel,
            LogisticsGood.ConsumerGoods,
            LogisticsGood.Textiles,
            LogisticsGood.PharmaMedical,
            LogisticsGood.LuxuryCulture,
            LogisticsGood.Machinery
        });

        private static readonly LogisticsGoodSpec[] Specs = BuildSpecs();

        private static LogisticsGoodSpec[] BuildSpecs()
        {
            var arr = new LogisticsGoodSpec[GoodCount];
            IReadOnlyList<RecipeIngredient> none = Array.Empty<RecipeIngredient>();

            // Tier 0: Raw Extraction (6)
            arr[(int)LogisticsGood.Grain] = new LogisticsGoodSpec(LogisticsGood.Grain, 0, "Grain", 12_00L, NaturalResourceType.FertileSoil, none, 20L);
            arr[(int)LogisticsGood.Timber] = new LogisticsGoodSpec(LogisticsGood.Timber, 0, "Timber", 14_00L, NaturalResourceType.TimberForest, none, 18L);
            arr[(int)LogisticsGood.Coal] = new LogisticsGoodSpec(LogisticsGood.Coal, 0, "Coal", 18_00L, NaturalResourceType.CoalSeam, none, 16L);
            arr[(int)LogisticsGood.IronOre] = new LogisticsGoodSpec(LogisticsGood.IronOre, 0, "Iron Ore", 22_00L, NaturalResourceType.IronOre, none, 15L);
            arr[(int)LogisticsGood.CrudeOil] = new LogisticsGoodSpec(LogisticsGood.CrudeOil, 0, "Crude Oil", 28_00L, NaturalResourceType.CrudeOil, none, 14L);
            arr[(int)LogisticsGood.Stone] = new LogisticsGoodSpec(LogisticsGood.Stone, 0, "Stone", 10_00L, NaturalResourceType.StoneAggregate, none, 22L);

            // Tier 1: Intermediate Refining (6)
            arr[(int)LogisticsGood.ProcessedFood] = new LogisticsGoodSpec(
                LogisticsGood.ProcessedFood, 1, "Processed Food", 30_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.Grain, 2L) }), 3L);

            arr[(int)LogisticsGood.Lumber] = new LogisticsGoodSpec(
                LogisticsGood.Lumber, 1, "Lumber", 32_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.Timber, 2L) }), 3L);

            arr[(int)LogisticsGood.Steel] = new LogisticsGoodSpec(
                LogisticsGood.Steel, 1, "Steel", 68_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.IronOre, 2L), new RecipeIngredient(LogisticsGood.Coal, 1L) }), 2L);

            arr[(int)LogisticsGood.Concrete] = new LogisticsGoodSpec(
                LogisticsGood.Concrete, 1, "Concrete", 42_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.Stone, 2L), new RecipeIngredient(LogisticsGood.Coal, 1L) }), 3L);

            arr[(int)LogisticsGood.Fuel] = new LogisticsGoodSpec(
                LogisticsGood.Fuel, 1, "Fuel", 54_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.CrudeOil, 2L) }), 3L);

            arr[(int)LogisticsGood.Textiles] = new LogisticsGoodSpec(
                LogisticsGood.Textiles, 1, "Textiles", 52_00L, null,
                Array.AsReadOnly(new[] { new RecipeIngredient(LogisticsGood.Grain, 1L), new RecipeIngredient(LogisticsGood.CrudeOil, 1L) }), 2L);

            // Tier 2: Finished & Civic Goods (5)
            arr[(int)LogisticsGood.ConstructionPrefabs] = new LogisticsGoodSpec(
                LogisticsGood.ConstructionPrefabs, 2, "Construction Prefabs", 145_00L, null,
                Array.AsReadOnly(new[]
                {
                    new RecipeIngredient(LogisticsGood.Steel, 1L),
                    new RecipeIngredient(LogisticsGood.Concrete, 2L),
                    new RecipeIngredient(LogisticsGood.Lumber, 1L)
                }), 3L);

            arr[(int)LogisticsGood.ConsumerGoods] = new LogisticsGoodSpec(
                LogisticsGood.ConsumerGoods, 2, "Consumer Goods", 110_00L, null,
                Array.AsReadOnly(new[]
                {
                    new RecipeIngredient(LogisticsGood.Lumber, 1L),
                    new RecipeIngredient(LogisticsGood.Textiles, 1L)
                }), 3L);

            arr[(int)LogisticsGood.Machinery] = new LogisticsGoodSpec(
                LogisticsGood.Machinery, 2, "Machinery", 185_00L, null,
                Array.AsReadOnly(new[]
                {
                    new RecipeIngredient(LogisticsGood.Steel, 2L),
                    new RecipeIngredient(LogisticsGood.Fuel, 1L)
                }), 2L);

            arr[(int)LogisticsGood.PharmaMedical] = new LogisticsGoodSpec(
                LogisticsGood.PharmaMedical, 2, "Pharma & Medical", 170_00L, null,
                Array.AsReadOnly(new[]
                {
                    new RecipeIngredient(LogisticsGood.ProcessedFood, 1L),
                    new RecipeIngredient(LogisticsGood.Fuel, 1L)
                }), 2L);

            arr[(int)LogisticsGood.LuxuryCulture] = new LogisticsGoodSpec(
                LogisticsGood.LuxuryCulture, 2, "Luxury & Culture", 240_00L, null,
                Array.AsReadOnly(new[]
                {
                    new RecipeIngredient(LogisticsGood.ConsumerGoods, 1L),
                    new RecipeIngredient(LogisticsGood.Textiles, 1L),
                    new RecipeIngredient(LogisticsGood.Steel, 1L)
                }), 2L);

            return arr;
        }

        public static LogisticsGoodSpec GetSpec(LogisticsGood good)
        {
            int idx = (int)good;
            if (idx < 0 || idx >= GoodCount)
            {
                throw new ArgumentOutOfRangeException(nameof(good));
            }

            return Specs[idx];
        }

        public static LogisticsGood GetRawGoodForDeposit(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return LogisticsGood.Grain;
                case NaturalResourceType.TimberForest: return LogisticsGood.Timber;
                case NaturalResourceType.CoalSeam: return LogisticsGood.Coal;
                case NaturalResourceType.IronOre: return LogisticsGood.IronOre;
                case NaturalResourceType.CrudeOil: return LogisticsGood.CrudeOil;
                case NaturalResourceType.StoneAggregate: return LogisticsGood.Stone;
                default: return LogisticsGood.Grain;
            }
        }

        public static IReadOnlyList<LogisticsGood> GetNeedsForResidentialTier(ResidentialTier tier)
        {
            switch (tier)
            {
                case ResidentialTier.LowClass: return LowClassNeeds;
                case ResidentialTier.MidClass: return MidClassNeeds;
                case ResidentialTier.UpperClass: return UpperClassNeeds;
                default: return Array.Empty<LogisticsGood>();
            }
        }
    }

    public readonly struct FifoCargoBatch
    {
        public long Units { get; }
        public long UnitCostMinor { get; }
        public int SourceLotId { get; }

        public FifoCargoBatch(long units, long unitCostMinor, int sourceLotId)
        {
            Units = Math.Max(0L, units);
            UnitCostMinor = Math.Max(0L, unitCostMinor);
            SourceLotId = sourceLotId;
        }
    }

    /// <summary>
    /// Strict per-lot FIFO inventory buffer (pure integer quantities and minor-unit costs).
    /// </summary>
    public sealed class LotInventorySlot
    {
        private readonly List<FifoCargoBatch> _batches = new List<FifoCargoBatch>();

        public LogisticsGood Good { get; }
        public long CapacityUnits { get; set; }
        public long TotalUnits { get; private set; }
        public long IncomingEscrowUnits { get; internal set; }

        public IReadOnlyList<FifoCargoBatch> Batches => _batches;

        public int FillRatioBp
        {
            get
            {
                if (CapacityUnits <= 0L)
                {
                    return 0;
                }

                long bp = (TotalUnits * 10000L) / CapacityUnits;
                return (int)Math.Clamp(bp, 0L, 10000L);
            }
        }

        public int EffectiveFillWithIncomingBp
        {
            get
            {
                if (CapacityUnits <= 0L)
                {
                    return 0;
                }

                long bp = ((TotalUnits + IncomingEscrowUnits) * 10000L) / CapacityUnits;
                return (int)Math.Clamp(bp, 0L, 10000L);
            }
        }

        public long FreeSpaceUnits => Math.Max(0L, CapacityUnits - TotalUnits - IncomingEscrowUnits);

        public LotInventorySlot(LogisticsGood good, long capacityUnits)
        {
            Good = good;
            CapacityUnits = Math.Max(1L, capacityUnits);
        }

        public long Enqueue(long units, long unitCostMinor, int sourceLotId, bool allowOverCapacity = false)
        {
            if (units <= 0L)
            {
                return 0L;
            }

            long accepted = allowOverCapacity ? units : Math.Min(units, Math.Max(0L, CapacityUnits - TotalUnits));
            if (accepted <= 0L)
            {
                return 0L;
            }

            _batches.Add(new FifoCargoBatch(accepted, unitCostMinor, sourceLotId));
            TotalUnits += accepted;
            return accepted;
        }

        public long DequeueFifo(long requestedUnits, out long totalCostMinor)
        {
            totalCostMinor = 0L;
            if (requestedUnits <= 0L || TotalUnits <= 0L)
            {
                return 0L;
            }

            long remaining = Math.Min(requestedUnits, TotalUnits);
            long consumed = 0L;

            while (remaining > 0L && _batches.Count > 0)
            {
                FifoCargoBatch head = _batches[0];
                if (head.Units <= remaining)
                {
                    totalCostMinor += head.Units * head.UnitCostMinor;
                    consumed += head.Units;
                    remaining -= head.Units;
                    _batches.RemoveAt(0);
                }
                else
                {
                    totalCostMinor += remaining * head.UnitCostMinor;
                    consumed += remaining;
                    _batches[0] = new FifoCargoBatch(head.Units - remaining, head.UnitCostMinor, head.SourceLotId);
                    remaining = 0L;
                }
            }

            TotalUnits -= consumed;
            return consumed;
        }

        public void Clear()
        {
            _batches.Clear();
            TotalUnits = 0L;
            IncomingEscrowUnits = 0L;
        }
    }

    public sealed class FacilityNode
    {
        private readonly Dictionary<LogisticsGood, LotInventorySlot> _inventory = new Dictionary<LogisticsGood, LotInventorySlot>();

        public int LotId { get; }
        public string Label { get; set; }
        public FacilityRole Role { get; set; }
        public ResidentialTier ResidentialTier { get; set; }
        public float WorldX { get; set; }
        public float WorldZ { get; set; }
        public int RoadNodeId { get; set; } = -1;
        public LogisticsGood PrimaryGood { get; set; }
        public int DepositRichnessBp { get; set; } = 5000;
        public int Workers { get; set; }
        public int Jobs { get; set; }
        public int Residents { get; set; }
        public bool IsPlayerDesignated { get; set; }
        public bool IsRuralFarm { get; set; }

        // Anno need satisfaction & productivity linkage (0..10_000 bp)
        public int NeedSatisfactionBp { get; internal set; } = 10000;
        public int ProductivityMultiplierBp { get; internal set; } = 10000;
        public LogisticsGood? PrimaryMissingGood { get; internal set; }
        public string LastCausalShortageTrace { get; internal set; } = string.Empty;

        // Distribution Office parameters
        public int SurplusThresholdBp { get; set; } = 6000;
        public int DeficitThresholdBp { get; set; } = 4000;
        public int MaxActiveTrucks { get; set; } = 6;
        public long TruckCapacityUnits { get; set; } = 40L;
        public int ActiveTruckCount { get; internal set; }
        public List<int> LinkedSourceLotIds { get; } = new List<int>();
        public List<int> LinkedSinkLotIds { get; } = new List<int>();

        // Border Customs parameters
        public int ImportTariffBp { get; set; } = 1200;
        public int FreightSurchargeBp { get; set; } = 2500;
        public int GuestWorkerVisaQuota { get; set; } = 250;
        public int ActiveGuestWorkers { get; internal set; }

        public IReadOnlyDictionary<LogisticsGood, LotInventorySlot> Inventory => _inventory;

        public FacilityNode(
            int lotId,
            string label,
            FacilityRole role,
            float worldX,
            float worldZ,
            LogisticsGood primaryGood = LogisticsGood.Grain,
            ResidentialTier residentialTier = ResidentialTier.None)
        {
            LotId = lotId;
            Label = string.IsNullOrWhiteSpace(label) ? $"Lot #{lotId}" : label;
            Role = role;
            WorldX = worldX;
            WorldZ = worldZ;
            PrimaryGood = primaryGood;
            ResidentialTier = residentialTier;
            ConfigureDefaultSlots();
        }

        public LotInventorySlot GetOrCreateSlot(LogisticsGood good, long defaultCapacity = 160L)
        {
            if (!_inventory.TryGetValue(good, out LotInventorySlot? slot) || slot == null)
            {
                slot = new LotInventorySlot(good, defaultCapacity);
                _inventory[good] = slot;
            }

            return slot;
        }

        public bool TryGetSlot(LogisticsGood good, out LotInventorySlot? slot)
        {
            return _inventory.TryGetValue(good, out slot);
        }

        public long GetStockUnits(LogisticsGood good)
        {
            return _inventory.TryGetValue(good, out LotInventorySlot? slot) && slot != null ? slot.TotalUnits : 0L;
        }

        public void ConfigureDefaultSlots()
        {
            switch (Role)
            {
                case FacilityRole.Extractor:
                    GetOrCreateSlot(PrimaryGood, 240L);
                    break;

                case FacilityRole.Refinery:
                case FacilityRole.Factory:
                    LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(PrimaryGood);
                    GetOrCreateSlot(PrimaryGood, 200L);
                    for (int i = 0; i < spec.Inputs.Count; i++)
                    {
                        GetOrCreateSlot(spec.Inputs[i].Good, 160L);
                    }

                    break;

                case FacilityRole.Warehouse:
                    for (int i = 0; i < LogisticsCatalog.GoodCount; i++)
                    {
                        GetOrCreateSlot((LogisticsGood)i, 400L);
                    }

                    break;

                case FacilityRole.MarketCommercial:
                    IReadOnlyList<LogisticsGood> marketGoods = LogisticsCatalog.UpperClassNeeds;
                    for (int i = 0; i < marketGoods.Count; i++)
                    {
                        GetOrCreateSlot(marketGoods[i], 180L);
                    }

                    break;

                case FacilityRole.ResidentialConsumer:
                    IReadOnlyList<LogisticsGood> needs = LogisticsCatalog.GetNeedsForResidentialTier(
                        ResidentialTier == ResidentialTier.None ? ResidentialTier.LowClass : ResidentialTier);
                    for (int i = 0; i < needs.Count; i++)
                    {
                        GetOrCreateSlot(needs[i], 60L);
                    }

                    break;

                case FacilityRole.ConstructionSite:
                    GetOrCreateSlot(LogisticsGood.ConstructionPrefabs, 120L);
                    GetOrCreateSlot(LogisticsGood.Concrete, 120L);
                    GetOrCreateSlot(LogisticsGood.Steel, 80L);
                    GetOrCreateSlot(LogisticsGood.Lumber, 80L);
                    break;

                case FacilityRole.BorderCustoms:
                case FacilityRole.DistributionOffice:
                    break;
            }
        }
    }

    public readonly struct DelayedTruckHint
    {
        public int AgentId { get; }
        public int DistributionOfficeLotId { get; }
        public int CongestedJunctionId { get; }
        public int CongestionBp { get; }

        public DelayedTruckHint(int agentId, int distributionOfficeLotId, int congestedJunctionId, int congestionBp)
        {
            AgentId = agentId;
            DistributionOfficeLotId = distributionOfficeLotId;
            CongestedJunctionId = congestedJunctionId;
            CongestionBp = Math.Clamp(congestionBp, 0, 10000);
        }
    }

    public readonly struct FreightDispatchOrder
    {
        public int DistributionOfficeLotId { get; }
        public int OriginLotId { get; }
        public int DestinationLotId { get; }
        public LogisticsGood Good { get; }
        public long QuantityUnits { get; }
        public long TotalCostMinor { get; }
        public long TariffMinor { get; }
        public long FreightSurchargeMinor { get; }
        public bool IsImportFromCustoms { get; }
        public bool IsExportToCustoms { get; }

        public FreightDispatchOrder(
            int distributionOfficeLotId,
            int originLotId,
            int destinationLotId,
            LogisticsGood good,
            long quantityUnits,
            long totalCostMinor,
            long tariffMinor,
            long freightSurchargeMinor,
            bool isImportFromCustoms,
            bool isExportToCustoms)
        {
            DistributionOfficeLotId = distributionOfficeLotId;
            OriginLotId = originLotId;
            DestinationLotId = destinationLotId;
            Good = good;
            QuantityUnits = Math.Max(0L, quantityUnits);
            TotalCostMinor = Math.Max(0L, totalCostMinor);
            TariffMinor = Math.Max(0L, tariffMinor);
            FreightSurchargeMinor = Math.Max(0L, freightSurchargeMinor);
            IsImportFromCustoms = isImportFromCustoms;
            IsExportToCustoms = isExportToCustoms;
        }
    }

    public sealed class ShortageCausalTrace
    {
        public int ConsumerLotId { get; }
        public string ConsumerLabel { get; }
        public LogisticsGood MissingGood { get; }
        public int NeedSatisfactionBp { get; }
        public int SeverityBp { get; }
        public string TraceSummary { get; }
        public IReadOnlyList<string> Hops { get; }

        public ShortageCausalTrace(
            int consumerLotId,
            string consumerLabel,
            LogisticsGood missingGood,
            int needSatisfactionBp,
            int severityBp,
            string traceSummary,
            IReadOnlyList<string> hops)
        {
            ConsumerLotId = consumerLotId;
            ConsumerLabel = consumerLabel;
            MissingGood = missingGood;
            NeedSatisfactionBp = Math.Clamp(needSatisfactionBp, 0, 10000);
            SeverityBp = Math.Clamp(severityBp, 0, 10000);
            TraceSummary = traceSummary;
            Hops = hops;
        }
    }

    public sealed class ProductionTickSummary
    {
        public long TickIndex { get; }
        public long TotalExtractedUnits { get; }
        public long TotalRefinedUnits { get; }
        public long TotalManufacturedUnits { get; }
        public long TotalConsumedUnits { get; }
        public int CityNeedSatisfactionBp { get; }
        public int LowClassSatisfactionBp { get; }
        public int MidClassSatisfactionBp { get; }
        public int UpperClassSatisfactionBp { get; }
        public long ImportSpendMinor { get; }
        public long ImportTariffRevenueMinor { get; }
        public long ImportFreightSurchargeMinor { get; }
        public long ExportRevenueMinor { get; }
        public int DispatchedGuestWorkers { get; }
        public IReadOnlyList<FreightDispatchOrder> PendingDispatches { get; }
        public IReadOnlyList<ShortageCausalTrace> ShortageTraces { get; }
        public long[] DomesticStockByGood { get; }

        public ProductionTickSummary(
            long tickIndex,
            long totalExtractedUnits,
            long totalRefinedUnits,
            long totalManufacturedUnits,
            long totalConsumedUnits,
            int cityNeedSatisfactionBp,
            int lowClassSatisfactionBp,
            int midClassSatisfactionBp,
            int upperClassSatisfactionBp,
            long importSpendMinor,
            long importTariffRevenueMinor,
            long importFreightSurchargeMinor,
            long exportRevenueMinor,
            int dispatchedGuestWorkers,
            IReadOnlyList<FreightDispatchOrder> pendingDispatches,
            IReadOnlyList<ShortageCausalTrace> shortageTraces,
            long[] domesticStockByGood)
        {
            TickIndex = tickIndex;
            TotalExtractedUnits = totalExtractedUnits;
            TotalRefinedUnits = totalRefinedUnits;
            TotalManufacturedUnits = totalManufacturedUnits;
            TotalConsumedUnits = totalConsumedUnits;
            CityNeedSatisfactionBp = Math.Clamp(cityNeedSatisfactionBp, 0, 10000);
            LowClassSatisfactionBp = Math.Clamp(lowClassSatisfactionBp, 0, 10000);
            MidClassSatisfactionBp = Math.Clamp(midClassSatisfactionBp, 0, 10000);
            UpperClassSatisfactionBp = Math.Clamp(upperClassSatisfactionBp, 0, 10000);
            ImportSpendMinor = importSpendMinor;
            ImportTariffRevenueMinor = importTariffRevenueMinor;
            ImportFreightSurchargeMinor = importFreightSurchargeMinor;
            ExportRevenueMinor = exportRevenueMinor;
            DispatchedGuestWorkers = dispatchedGuestWorkers;
            PendingDispatches = pendingDispatches;
            ShortageTraces = shortageTraces;
            DomesticStockByGood = domesticStockByGood;
        }
    }

    /// <summary>
    /// Physical lot-bound 17-good 3-tier Anno/Workers &amp; Resources/Manor Lords production,
    /// FIFO inventory, Distribution Office dispatch, Border Customs, and exact causal shortage tracer.
    /// Zero floating point in accounting or conservation ledgers.
    /// </summary>
    public sealed class AnnoWrProductionEngine
    {
        private readonly Dictionary<int, FacilityNode> _facilities = new Dictionary<int, FacilityNode>();

        // Exact conservation ledgers per good (integer units):
        // Initial + Produced + Imported - Consumed - Exported == CurrentFacilityStock + InTransitEscrow
        private readonly long[] _initialStock = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _cumulativeProduced = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _cumulativeImported = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _cumulativeConsumed = new long[LogisticsCatalog.GoodCount];
        private readonly long[] _cumulativeExported = new long[LogisticsCatalog.GoodCount];

        public long TickIndex { get; internal set; }
        public long CumulativeImportSpendMinor { get; internal set; }
        public long CumulativeTariffRevenueMinor { get; internal set; }
        public long CumulativeFreightSurchargeMinor { get; internal set; }
        public long CumulativeExportRevenueMinor { get; internal set; }
        public int GlobalImportTariffBp { get; set; } = 1200;
        public int GlobalGuestWorkerQuota { get; set; } = 250;

        public IReadOnlyDictionary<int, FacilityNode> Facilities => _facilities;

        public void Clear()
        {
            _facilities.Clear();
            Array.Clear(_initialStock, 0, _initialStock.Length);
            Array.Clear(_cumulativeProduced, 0, _cumulativeProduced.Length);
            Array.Clear(_cumulativeImported, 0, _cumulativeImported.Length);
            Array.Clear(_cumulativeConsumed, 0, _cumulativeConsumed.Length);
            Array.Clear(_cumulativeExported, 0, _cumulativeExported.Length);
            TickIndex = 0L;
            CumulativeImportSpendMinor = 0L;
            CumulativeTariffRevenueMinor = 0L;
            CumulativeFreightSurchargeMinor = 0L;
            CumulativeExportRevenueMinor = 0L;
        }

        public FacilityNode AddOrUpdateFacility(FacilityNode facility)
        {
            if (facility == null)
            {
                throw new ArgumentNullException(nameof(facility));
            }

            if (_facilities.TryGetValue(facility.LotId, out FacilityNode? existing) && existing != null)
            {
                // Preserve existing FIFO stock and player designation if updating metadata.
                existing.Label = facility.Label;
                existing.WorldX = facility.WorldX;
                existing.WorldZ = facility.WorldZ;
                existing.RoadNodeId = facility.RoadNodeId;
                existing.DepositRichnessBp = facility.DepositRichnessBp;
                existing.Workers = facility.Workers;
                existing.Jobs = facility.Jobs;
                existing.Residents = facility.Residents;
                existing.IsRuralFarm = facility.IsRuralFarm;
                if (!existing.IsPlayerDesignated)
                {
                    existing.Role = facility.Role;
                    existing.PrimaryGood = facility.PrimaryGood;
                    existing.ResidentialTier = facility.ResidentialTier;
                    existing.ConfigureDefaultSlots();
                }

                return existing;
            }

            // Record any pre-seeded initial stock on this newly added facility for conservation tracking.
            foreach (KeyValuePair<LogisticsGood, LotInventorySlot> kv in facility.Inventory)
            {
                _initialStock[(int)kv.Key] += kv.Value.TotalUnits;
            }

            _facilities[facility.LotId] = facility;
            return facility;
        }

        public bool RemoveFacility(int lotId)
        {
            if (!_facilities.TryGetValue(lotId, out FacilityNode? existing) || existing == null)
            {
                return false;
            }

            foreach (KeyValuePair<LogisticsGood, LotInventorySlot> kv in existing.Inventory)
            {
                // Account for demolished lot stock as consumed/written off so conservation invariant stays exact.
                _cumulativeConsumed[(int)kv.Key] += kv.Value.TotalUnits;
            }

            return _facilities.Remove(lotId);
        }

        public bool TryGetFacility(int lotId, out FacilityNode? facility)
        {
            return _facilities.TryGetValue(lotId, out facility);
        }

        public bool SeedFacilityStock(int lotId, LogisticsGood good, long units, long? unitCostMinor = null)
        {
            if (units <= 0L || !_facilities.TryGetValue(lotId, out FacilityNode? node) || node == null)
            {
                return false;
            }

            LotInventorySlot slot = node.GetOrCreateSlot(good);
            long cost = unitCostMinor ?? LogisticsCatalog.GetSpec(good).BaseUnitPriceMinor;
            long added = slot.Enqueue(units, cost, lotId, allowOverCapacity: true);
            _initialStock[(int)good] += added;
            return added > 0L;
        }

        public bool SetPlayerDesignatedRole(int lotId, FacilityRole role, LogisticsGood? primaryGood = null)
        {
            if (!_facilities.TryGetValue(lotId, out FacilityNode? node) || node == null)
            {
                return false;
            }

            node.Role = role;
            node.IsPlayerDesignated = true;
            if (primaryGood.HasValue)
            {
                node.PrimaryGood = primaryGood.Value;
            }

            node.ConfigureDefaultSlots();
            return true;
        }

        public void SetGlobalBorderPolicy(int importTariffBp, int guestWorkerQuota)
        {
            GlobalImportTariffBp = Math.Clamp(importTariffBp, 0, 4000);
            GlobalGuestWorkerQuota = Math.Clamp(guestWorkerQuota, 0, 50000);
            foreach (FacilityNode node in _facilities.Values)
            {
                if (node.Role == FacilityRole.BorderCustoms)
                {
                    node.ImportTariffBp = GlobalImportTariffBp;
                    node.GuestWorkerVisaQuota = GlobalGuestWorkerQuota;
                }
            }
        }

        /// <summary>
        /// Steps physical 3-tier extraction/refining/manufacturing, Anno LC/MC/UC consumption,
        /// causal shortage tracing, Distribution Office matching, and Border Customs fallback.
        /// </summary>
        public ProductionTickSummary StepTick(
            Func<LogisticsGood, DelayedTruckHint?>? delayedTruckLookup = null,
            int maxDispatchesPerTick = 24,
            float marketReachMeters = 900f)
        {
            TickIndex++;
            List<FacilityNode> ordered = GetOrderedFacilities();

            long totalExtracted = 0L;
            long totalRefined = 0L;
            long totalManufactured = 0L;
            long totalConsumed = 0L;
            long tickImportSpend = 0L;
            long tickTariffRev = 0L;
            long tickFreightSurcharge = 0L;
            long tickExportRev = 0L;

            // 1. Tier 0 Extractors
            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if (f.Role != FacilityRole.Extractor)
                {
                    continue;
                }

                LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(f.PrimaryGood);
                int laborBp = ComputeLaborEfficiencyBp(f);
                int depositBp = Math.Clamp(f.DepositRichnessBp, 1500, 10000);
                // Rural farms get a modest +15% yield bonus on FertileSoil
                int ruralBonusBp = (f.IsRuralFarm && f.PrimaryGood == LogisticsGood.Grain) ? 11500 : 10000;
                long rawOut = (spec.OutputUnitsPerBatch * depositBp / 10000L) * laborBp / 10000L;
                rawOut = (rawOut * ruralBonusBp) / 10000L;
                rawOut = Math.Max(1L, rawOut);

                LotInventorySlot outSlot = f.GetOrCreateSlot(f.PrimaryGood, 240L);
                long stored = outSlot.Enqueue(rawOut, spec.BaseUnitPriceMinor, f.LotId);
                _cumulativeProduced[(int)f.PrimaryGood] += stored;
                totalExtracted += stored;

                f.PrimaryMissingGood = null;
                f.ProductivityMultiplierBp = Math.Clamp(7500 + ((depositBp * 35) / 100), 6500, 11500);
                f.LastCausalShortageTrace = string.Empty;
            }

            // 2. Tier 1 Refineries & Tier 2 Factories (consume strictly from own per-lot FIFO input slots!)
            for (int tierPass = 1; tierPass <= 2; tierPass++)
            {
                FacilityRole targetRole = tierPass == 1 ? FacilityRole.Refinery : FacilityRole.Factory;
                for (int i = 0; i < ordered.Count; i++)
                {
                    FacilityNode f = ordered[i];
                    if (f.Role != targetRole)
                    {
                        continue;
                    }

                    LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(f.PrimaryGood);
                    int laborBp = ComputeLaborEfficiencyBp(f);
                    long desiredBatches = Math.Max(1L, (4L * laborBp) / 10000L);

                    LotInventorySlot outSlot = f.GetOrCreateSlot(f.PrimaryGood, 200L);
                    long spaceBatches = Math.Max(0L, (outSlot.CapacityUnits - outSlot.TotalUnits) / spec.OutputUnitsPerBatch);
                    long possibleBatches = Math.Min(desiredBatches, spaceBatches);

                    LogisticsGood? limitingInput = null;
                    for (int k = 0; k < spec.Inputs.Count; k++)
                    {
                        RecipeIngredient ing = spec.Inputs[k];
                        LotInventorySlot inSlot = f.GetOrCreateSlot(ing.Good, 160L);
                        long inputBatches = inSlot.TotalUnits / ing.UnitsPerBatch;
                        if (inputBatches < possibleBatches)
                        {
                            possibleBatches = inputBatches;
                            limitingInput = ing.Good;
                        }
                    }

                    if (possibleBatches > 0L)
                    {
                        long totalInputCostMinor = 0L;
                        for (int k = 0; k < spec.Inputs.Count; k++)
                        {
                            RecipeIngredient ing = spec.Inputs[k];
                            long need = ing.UnitsPerBatch * possibleBatches;
                            LotInventorySlot inSlot = f.GetOrCreateSlot(ing.Good, 160L);
                            long used = inSlot.DequeueFifo(need, out long costMinor);
                            _cumulativeConsumed[(int)ing.Good] += used;
                            totalInputCostMinor += costMinor;
                        }

                        long producedUnits = spec.OutputUnitsPerBatch * possibleBatches;
                        long unitCost = Math.Max(spec.BaseUnitPriceMinor, (totalInputCostMinor / Math.Max(1L, producedUnits)) + 6_00L);
                        long accepted = outSlot.Enqueue(producedUnits, unitCost, f.LotId);
                        _cumulativeProduced[(int)f.PrimaryGood] += accepted;
                        if (tierPass == 1)
                        {
                            totalRefined += accepted;
                        }
                        else
                        {
                            totalManufactured += accepted;
                        }

                        f.PrimaryMissingGood = null;
                        f.LastCausalShortageTrace = string.Empty;
                        f.ProductivityMultiplierBp = Math.Clamp(9500 + (int)((possibleBatches * 500L) / Math.Max(1L, desiredBatches)), 8800, 11200);
                    }
                    else if (limitingInput.HasValue)
                    {
                        f.PrimaryMissingGood = limitingInput.Value;
                        f.ProductivityMultiplierBp = 7600; // -24% productivity penalty from physical input starvation
                        f.LastCausalShortageTrace = $"{f.Label} out of {LogisticsCatalog.GetSpec(limitingInput.Value).DisplayName}";
                    }
                    else
                    {
                        // Output warehouse full (not starved)
                        f.PrimaryMissingGood = null;
                        f.ProductivityMultiplierBp = 10000;
                    }
                }
            }

            // 3. Construction Sites consume materials from their own FIFO slots
            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if (f.Role != FacilityRole.ConstructionSite)
                {
                    continue;
                }

                LogisticsGood[] buildGoods =
                {
                    LogisticsGood.ConstructionPrefabs,
                    LogisticsGood.Concrete,
                    LogisticsGood.Steel,
                    LogisticsGood.Lumber
                };
                int met = 0;
                LogisticsGood? missing = null;
                for (int g = 0; g < buildGoods.Length; g++)
                {
                    LotInventorySlot slot = f.GetOrCreateSlot(buildGoods[g], 100L);
                    long taken = slot.DequeueFifo(2L, out _);
                    _cumulativeConsumed[(int)buildGoods[g]] += taken;
                    totalConsumed += taken;
                    if (taken >= 2L)
                    {
                        met++;
                    }
                    else if (!missing.HasValue)
                    {
                        missing = buildGoods[g];
                    }
                }

                f.NeedSatisfactionBp = (met * 10000) / buildGoods.Length;
                f.PrimaryMissingGood = missing;
                f.ProductivityMultiplierBp = Math.Clamp(7000 + ((f.NeedSatisfactionBp * 40) / 100), 7000, 11000);
            }

            // 4. Anno-Style Tiered Population Consumption (LC / MC / UC) + Multi-Hop Causal Shortage Trace
            var markets = new List<FacilityNode>();
            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].Role == FacilityRole.MarketCommercial)
                {
                    markets.Add(ordered[i]);
                }
            }

            long sumSatAll = 0L;
            int cntAll = 0;
            long sumLc = 0L; int cntLc = 0;
            long sumMc = 0L; int cntMc = 0;
            long sumUc = 0L; int cntUc = 0;
            var shortageTraces = new List<ShortageCausalTrace>();

            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode res = ordered[i];
                if (res.Role != FacilityRole.ResidentialConsumer)
                {
                    continue;
                }

                ResidentialTier tier = res.ResidentialTier == ResidentialTier.None
                    ? ResidentialTier.LowClass
                    : res.ResidentialTier;
                IReadOnlyList<LogisticsGood> needs = LogisticsCatalog.GetNeedsForResidentialTier(tier);
                long demandPerGood = Math.Max(1L, Math.Max(res.Residents, 12) / 18L);

                FacilityNode? nearestMarket = FindNearestMarket(res, markets, marketReachMeters);
                long totalRequired = needs.Count * demandPerGood;
                long totalFulfilled = 0L;
                LogisticsGood? worstMissing = null;
                long worstDeficit = 0L;

                for (int n = 0; n < needs.Count; n++)
                {
                    LogisticsGood good = needs[n];
                    long remainingNeed = demandPerGood;

                    // First draw from residential lot's own local pantry FIFO
                    if (res.TryGetSlot(good, out LotInventorySlot? pantry) && pantry != null && pantry.TotalUnits > 0L)
                    {
                        long fromPantry = pantry.DequeueFifo(remainingNeed, out _);
                        _cumulativeConsumed[(int)good] += fromPantry;
                        totalConsumed += fromPantry;
                        totalFulfilled += fromPantry;
                        remainingNeed -= fromPantry;
                    }

                    // Next draw from nearest MarketCommercial lot's FIFO inventory
                    if (remainingNeed > 0L && nearestMarket != null)
                    {
                        LotInventorySlot mSlot = nearestMarket.GetOrCreateSlot(good, 180L);
                        long fromMarket = mSlot.DequeueFifo(remainingNeed, out _);
                        _cumulativeConsumed[(int)good] += fromMarket;
                        totalConsumed += fromMarket;
                        totalFulfilled += fromMarket;
                        remainingNeed -= fromMarket;
                    }

                    if (remainingNeed > worstDeficit)
                    {
                        worstDeficit = remainingNeed;
                        worstMissing = good;
                    }
                }

                int satBp = totalRequired > 0L
                    ? (int)Math.Clamp((totalFulfilled * 10000L) / totalRequired, 0L, 10000L)
                    : 10000;
                res.NeedSatisfactionBp = satBp;
                res.PrimaryMissingGood = worstMissing;
                res.ProductivityMultiplierBp = Math.Clamp(8500 + ((satBp * 25) / 100), 8500, 11000);

                sumSatAll += satBp; cntAll++;
                if (tier == ResidentialTier.LowClass) { sumLc += satBp; cntLc++; }
                else if (tier == ResidentialTier.MidClass) { sumMc += satBp; cntMc++; }
                else if (tier == ResidentialTier.UpperClass) { sumUc += satBp; cntUc++; }

                if (worstMissing.HasValue && satBp < 9500)
                {
                    ShortageCausalTrace trace = BuildCausalShortageTrace(
                        res,
                        worstMissing.Value,
                        nearestMarket,
                        ordered,
                        delayedTruckLookup);
                    res.LastCausalShortageTrace = trace.TraceSummary;
                    shortageTraces.Add(trace);
                }
                else
                {
                    res.LastCausalShortageTrace = string.Empty;
                }
            }

            // Update MarketCommercial productivity based on shelf stocking across consumer goods
            for (int i = 0; i < markets.Count; i++)
            {
                FacilityNode m = markets[i];
                IReadOnlyList<LogisticsGood> shelfGoods = LogisticsCatalog.LowClassNeeds;
                long sumFill = 0L;
                LogisticsGood? emptyGood = null;
                for (int g = 0; g < shelfGoods.Count; g++)
                {
                    LotInventorySlot s = m.GetOrCreateSlot(shelfGoods[g], 180L);
                    sumFill += s.FillRatioBp;
                    if (s.TotalUnits == 0L && !emptyGood.HasValue)
                    {
                        emptyGood = shelfGoods[g];
                    }
                }

                int avgFillBp = (int)(sumFill / shelfGoods.Count);
                m.NeedSatisfactionBp = avgFillBp;
                m.PrimaryMissingGood = emptyGood;
                m.ProductivityMultiplierBp = Math.Clamp(8600 + ((avgFillBp * 24) / 100), 8600, 11000);
            }

            // 5. W&R Distribution Offices (DOs) & Border Customs dispatch physical freight orders
            List<FreightDispatchOrder> pendingDispatches = PlanDistributionDispatches(
                ordered,
                maxDispatchesPerTick,
                ref tickImportSpend,
                ref tickTariffRev,
                ref tickFreightSurcharge,
                ref tickExportRev);

            // 6. Border Customs guest-worker bus allocation
            int totalWorkers = 0;
            int totalJobs = 0;
            int totalGuestWorkers = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                totalWorkers += ordered[i].Workers;
                totalJobs += ordered[i].Jobs;
            }

            int laborGap = Math.Max(0, totalJobs - totalWorkers);
            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if (f.Role == FacilityRole.BorderCustoms)
                {
                    int assigned = Math.Min(laborGap, f.GuestWorkerVisaQuota);
                    f.ActiveGuestWorkers = assigned;
                    totalGuestWorkers += assigned;
                    laborGap = Math.Max(0, laborGap - assigned);
                }
            }

            CumulativeImportSpendMinor += tickImportSpend;
            CumulativeTariffRevenueMinor += tickTariffRev;
            CumulativeFreightSurchargeMinor += tickFreightSurcharge;
            CumulativeExportRevenueMinor += tickExportRev;

            // Sort shortage traces worst-first deterministically
            shortageTraces.Sort((a, b) =>
            {
                int cmp = b.SeverityBp.CompareTo(a.SeverityBp);
                return cmp != 0 ? cmp : a.ConsumerLotId.CompareTo(b.ConsumerLotId);
            });

            long[] stockTotals = ComputeDomesticStockTotals();

            return new ProductionTickSummary(
                tickIndex: TickIndex,
                totalExtractedUnits: totalExtracted,
                totalRefinedUnits: totalRefined,
                totalManufacturedUnits: totalManufactured,
                totalConsumedUnits: totalConsumed,
                cityNeedSatisfactionBp: cntAll > 0 ? (int)(sumSatAll / cntAll) : 10000,
                lowClassSatisfactionBp: cntLc > 0 ? (int)(sumLc / cntLc) : 10000,
                midClassSatisfactionBp: cntMc > 0 ? (int)(sumMc / cntMc) : 10000,
                upperClassSatisfactionBp: cntUc > 0 ? (int)(sumUc / cntUc) : 10000,
                importSpendMinor: tickImportSpend,
                importTariffRevenueMinor: tickTariffRev,
                importFreightSurchargeMinor: tickFreightSurcharge,
                exportRevenueMinor: tickExportRev,
                dispatchedGuestWorkers: totalGuestWorkers,
                pendingDispatches: pendingDispatches,
                shortageTraces: shortageTraces,
                domesticStockByGood: stockTotals);
        }

        /// <summary>
        /// Physically unloads cargo from an arriving AntHillAgent truck into the destination lot's FIFO inventory.
        /// </summary>
        public void CompleteDelivery(
            int distributionOfficeLotId,
            int originLotId,
            int destinationLotId,
            LogisticsGood good,
            long quantityUnits,
            long totalCostMinor,
            bool isExportToCustoms)
        {
            if (distributionOfficeLotId >= 0 &&
                _facilities.TryGetValue(distributionOfficeLotId, out FacilityNode? doNode) &&
                doNode != null &&
                doNode.ActiveTruckCount > 0)
            {
                doNode.ActiveTruckCount--;
            }

            if (quantityUnits <= 0L)
            {
                return;
            }

            if (isExportToCustoms)
            {
                // Export truck reached Border Customs: units exit domestic inventory cleanly as exports.
                _cumulativeExported[(int)good] += quantityUnits;
                return;
            }

            if (_facilities.TryGetValue(destinationLotId, out FacilityNode? dest) && dest != null)
            {
                LotInventorySlot slot = dest.GetOrCreateSlot(good);
                slot.IncomingEscrowUnits = Math.Max(0L, slot.IncomingEscrowUnits - quantityUnits);
                long unitCost = totalCostMinor / Math.Max(1L, quantityUnits);
                slot.Enqueue(quantityUnits, unitCost, originLotId, allowOverCapacity: true);
            }
            else
            {
                // Destination lot was demolished while truck was en route: return to origin or account as consumed.
                if (_facilities.TryGetValue(originLotId, out FacilityNode? origin) && origin != null)
                {
                    LotInventorySlot oSlot = origin.GetOrCreateSlot(good);
                    oSlot.Enqueue(quantityUnits, totalCostMinor / Math.Max(1L, quantityUnits), originLotId, allowOverCapacity: true);
                }
                else
                {
                    _cumulativeConsumed[(int)good] += quantityUnits;
                }
            }
        }

        /// <summary>
        /// Refunds escrowed cargo back to origin if road pathfinding fails so zero units are ever lost.
        /// </summary>
        public void AbortDispatch(FreightDispatchOrder order)
        {
            if (order.DistributionOfficeLotId >= 0 &&
                _facilities.TryGetValue(order.DistributionOfficeLotId, out FacilityNode? doNode) &&
                doNode != null &&
                doNode.ActiveTruckCount > 0)
            {
                doNode.ActiveTruckCount--;
            }

            if (order.QuantityUnits <= 0L)
            {
                return;
            }

            if (!order.IsExportToCustoms &&
                _facilities.TryGetValue(order.DestinationLotId, out FacilityNode? dest) &&
                dest != null &&
                dest.TryGetSlot(order.Good, out LotInventorySlot? dSlot) &&
                dSlot != null)
            {
                dSlot.IncomingEscrowUnits = Math.Max(0L, dSlot.IncomingEscrowUnits - order.QuantityUnits);
            }

            if (order.IsImportFromCustoms)
            {
                _cumulativeImported[(int)order.Good] = Math.Max(0L, _cumulativeImported[(int)order.Good] - order.QuantityUnits);
            }
            else if (_facilities.TryGetValue(order.OriginLotId, out FacilityNode? origin) && origin != null)
            {
                LotInventorySlot oSlot = origin.GetOrCreateSlot(order.Good);
                long unitCost = order.TotalCostMinor / Math.Max(1L, order.QuantityUnits);
                oSlot.Enqueue(order.QuantityUnits, unitCost, order.OriginLotId, allowOverCapacity: true);
            }
        }

        public long[] ComputeDomesticStockTotals()
        {
            var totals = new long[LogisticsCatalog.GoodCount];
            foreach (FacilityNode f in _facilities.Values)
            {
                foreach (KeyValuePair<LogisticsGood, LotInventorySlot> kv in f.Inventory)
                {
                    totals[(int)kv.Key] += kv.Value.TotalUnits;
                }
            }

            return totals;
        }

        /// <summary>
        /// Verifies strict integer conservation across all 17 goods:
        /// Initial + Produced + Imported - Consumed - Exported == DomesticFacilityStock + InTransitEscrow.
        /// </summary>
        public bool VerifyAllConservation(Func<LogisticsGood, long>? inTransitEscrowProvider = null)
        {
            long[] domestic = ComputeDomesticStockTotals();
            for (int i = 0; i < LogisticsCatalog.GoodCount; i++)
            {
                LogisticsGood g = (LogisticsGood)i;
                long expected = _initialStock[i] + _cumulativeProduced[i] + _cumulativeImported[i]
                                - _cumulativeConsumed[i] - _cumulativeExported[i];
                long escrow = inTransitEscrowProvider != null ? inTransitEscrowProvider(g) : 0L;
                long actual = domestic[i] + escrow;
                if (expected != actual)
                {
                    return false;
                }
            }

            return true;
        }

        internal void ExportConservationCounters(
            out long[] initial,
            out long[] produced,
            out long[] imported,
            out long[] consumed,
            out long[] exported)
        {
            initial = (long[])_initialStock.Clone();
            produced = (long[])_cumulativeProduced.Clone();
            imported = (long[])_cumulativeImported.Clone();
            consumed = (long[])_cumulativeConsumed.Clone();
            exported = (long[])_cumulativeExported.Clone();
        }

        internal void ImportConservationCounters(
            long[] initial,
            long[] produced,
            long[] imported,
            long[] consumed,
            long[] exported)
        {
            Array.Copy(initial, _initialStock, Math.Min(initial.Length, LogisticsCatalog.GoodCount));
            Array.Copy(produced, _cumulativeProduced, Math.Min(produced.Length, LogisticsCatalog.GoodCount));
            Array.Copy(imported, _cumulativeImported, Math.Min(imported.Length, LogisticsCatalog.GoodCount));
            Array.Copy(consumed, _cumulativeConsumed, Math.Min(consumed.Length, LogisticsCatalog.GoodCount));
            Array.Copy(exported, _cumulativeExported, Math.Min(exported.Length, LogisticsCatalog.GoodCount));
        }

        private List<FreightDispatchOrder> PlanDistributionDispatches(
            List<FacilityNode> ordered,
            int maxDispatches,
            ref long tickImportSpend,
            ref long tickTariffRev,
            ref long tickFreightSurcharge,
            ref long tickExportRev)
        {
            var dispatches = new List<FreightDispatchOrder>();
            var offices = new List<FacilityNode>();
            var customs = new List<FacilityNode>();

            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].Role == FacilityRole.DistributionOffice)
                {
                    offices.Add(ordered[i]);
                }
                else if (ordered[i].Role == FacilityRole.BorderCustoms)
                {
                    customs.Add(ordered[i]);
                }
            }

            if (offices.Count == 0 && customs.Count == 0)
            {
                return dispatches;
            }

            // Use all DOs (or a virtual customs dispatcher if only Customs exists)
            for (int oIdx = 0; oIdx < offices.Count && dispatches.Count < maxDispatches; oIdx++)
            {
                FacilityNode office = offices[oIdx];
                int availableTrucks = Math.Max(0, office.MaxActiveTrucks - office.ActiveTruckCount);
                if (availableTrucks <= 0)
                {
                    continue;
                }

                // Scan every good for needy sinks (< DeficitThresholdBp) and surplus sources (> SurplusThresholdBp)
                for (int gIdx = 0; gIdx < LogisticsCatalog.GoodCount && availableTrucks > 0 && dispatches.Count < maxDispatches; gIdx++)
                {
                    LogisticsGood good = (LogisticsGood)gIdx;
                    FacilityNode? bestSink = FindBestDeficitSink(ordered, office, good);
                    if (bestSink == null)
                    {
                        continue;
                    }

                    LotInventorySlot sinkSlot = bestSink.GetOrCreateSlot(good);
                    long neededUnits = Math.Min(office.TruckCapacityUnits, sinkSlot.FreeSpaceUnits);
                    if (neededUnits <= 0L)
                    {
                        continue;
                    }

                    FacilityNode? bestSource = FindBestSurplusSource(ordered, office, bestSink, good);
                    if (bestSource != null)
                    {
                        LotInventorySlot srcSlot = bestSource.GetOrCreateSlot(good);
                        long minKeep = (srcSlot.CapacityUnits * Math.Max(0, office.SurplusThresholdBp - 2500)) / 10000L;
                        long availableSurplus = Math.Max(0L, srcSlot.TotalUnits - minKeep);
                        long loadUnits = Math.Min(neededUnits, Math.Max(1L, Math.Min(availableSurplus, srcSlot.TotalUnits)));
                        if (loadUnits > 0L && srcSlot.TotalUnits >= loadUnits)
                        {
                            long taken = srcSlot.DequeueFifo(loadUnits, out long cargoCostMinor);
                            if (taken > 0L)
                            {
                                sinkSlot.IncomingEscrowUnits += taken;
                                office.ActiveTruckCount++;
                                availableTrucks--;
                                dispatches.Add(new FreightDispatchOrder(
                                    office.LotId,
                                    bestSource.LotId,
                                    bestSink.LotId,
                                    good,
                                    taken,
                                    cargoCostMinor,
                                    tariffMinor: 0L,
                                    freightSurchargeMinor: 0L,
                                    isImportFromCustoms: false,
                                    isExportToCustoms: false));
                            }
                        }
                    }
                    else if (customs.Count > 0 && bestSink.Role != FacilityRole.Warehouse && sinkSlot.EffectiveFillWithIncomingBp < Math.Min(2500, office.DeficitThresholdBp))
                    {
                        // Domestic surplus unavailable and sink is critically low -> Border Customs import dispatch!
                        FacilityNode gate = FindNearestNode(bestSink, customs);
                        LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(good);
                        long importUnits = Math.Min(neededUnits, office.TruckCapacityUnits);
                        long baseCost = importUnits * spec.BaseUnitPriceMinor;
                        long tariff = (baseCost * gate.ImportTariffBp) / 10000L;
                        long freight = (baseCost * gate.FreightSurchargeBp) / 10000L;
                        long landedCost = baseCost + tariff + freight;

                        _cumulativeImported[(int)good] += importUnits;
                        tickImportSpend += baseCost;
                        tickTariffRev += tariff;
                        tickFreightSurcharge += freight;

                        sinkSlot.IncomingEscrowUnits += importUnits;
                        office.ActiveTruckCount++;
                        availableTrucks--;
                        dispatches.Add(new FreightDispatchOrder(
                            office.LotId,
                            gate.LotId,
                            bestSink.LotId,
                            good,
                            importUnits,
                            landedCost,
                            tariff,
                            freight,
                            isImportFromCustoms: true,
                            isExportToCustoms: false));
                    }
                }

                // Export overflow (> 85% full warehouses or extractors) to Border Customs for city export revenue!
                if (customs.Count > 0 && availableTrucks > 0 && dispatches.Count < maxDispatches)
                {
                    for (int i = 0; i < ordered.Count && availableTrucks > 0 && dispatches.Count < maxDispatches; i++)
                    {
                        FacilityNode src = ordered[i];
                        if (src.Role != FacilityRole.Warehouse &&
                            src.Role != FacilityRole.Factory &&
                            src.Role != FacilityRole.Refinery &&
                            src.Role != FacilityRole.Extractor)
                        {
                            continue;
                        }

                        foreach (KeyValuePair<LogisticsGood, LotInventorySlot> kv in src.Inventory)
                        {
                            if (availableTrucks <= 0 || dispatches.Count >= maxDispatches)
                            {
                                break;
                            }

                            if (kv.Value.FillRatioBp < 8500 || kv.Value.TotalUnits < 10L)
                            {
                                continue;
                            }

                            // Only export primary output for producers (don't export their raw inputs!)
                            if (src.Role != FacilityRole.Warehouse && kv.Key != src.PrimaryGood)
                            {
                                continue;
                            }

                            FacilityNode gate = FindNearestNode(src, customs);
                            long exportUnits = Math.Min(office.TruckCapacityUnits, kv.Value.TotalUnits / 3L);
                            if (exportUnits <= 0L)
                            {
                                continue;
                            }

                            long taken = kv.Value.DequeueFifo(exportUnits, out long cargoCost);
                            if (taken > 0L)
                            {
                                long exportPrice = taken * LogisticsCatalog.GetSpec(kv.Key).BaseUnitPriceMinor;
                                tickExportRev += exportPrice;
                                office.ActiveTruckCount++;
                                availableTrucks--;
                                dispatches.Add(new FreightDispatchOrder(
                                    office.LotId,
                                    src.LotId,
                                    gate.LotId,
                                    kv.Key,
                                    taken,
                                    cargoCost,
                                    tariffMinor: 0L,
                                    freightSurchargeMinor: 0L,
                                    isImportFromCustoms: false,
                                    isExportToCustoms: true));
                            }
                        }
                    }
                }
            }

            return dispatches;
        }

        private static FacilityNode? FindBestDeficitSink(List<FacilityNode> ordered, FacilityNode office, LogisticsGood good)
        {
            FacilityNode? best = null;
            int lowestFillBp = office.DeficitThresholdBp;

            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if (office.LinkedSinkLotIds.Count > 0 && !office.LinkedSinkLotIds.Contains(f.LotId))
                {
                    continue;
                }

                if (!CanReceiveGood(f, good))
                {
                    continue;
                }

                if (!f.TryGetSlot(good, out LotInventorySlot? slot) || slot == null || slot.FreeSpaceUnits <= 0L)
                {
                    continue;
                }

                int effFill = slot.EffectiveFillWithIncomingBp;
                if (effFill < lowestFillBp)
                {
                    lowestFillBp = effFill;
                    best = f;
                }
            }

            return best;
        }

        private static FacilityNode? FindBestSurplusSource(
            List<FacilityNode> ordered,
            FacilityNode office,
            FacilityNode sink,
            LogisticsGood good)
        {
            FacilityNode? best = null;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if (f.LotId == sink.LotId)
                {
                    continue;
                }

                if (office.LinkedSourceLotIds.Count > 0 && !office.LinkedSourceLotIds.Contains(f.LotId))
                {
                    continue;
                }

                if (!CanSupplyGood(f, good))
                {
                    continue;
                }

                if (!f.TryGetSlot(good, out LotInventorySlot? slot) || slot == null)
                {
                    continue;
                }

                // Warehouses can dispatch down to 25% when supplying non-warehouse sinks; producers require > SurplusThresholdBp (default 60%)
                int minThreshold = (f.Role == FacilityRole.Warehouse && sink.Role != FacilityRole.Warehouse)
                    ? Math.Min(2500, office.SurplusThresholdBp)
                    : office.SurplusThresholdBp;

                if (slot.FillRatioBp <= minThreshold || slot.TotalUnits <= 0L)
                {
                    continue;
                }

                // Avoid ping-ponging warehouse-to-warehouse unless source is much fuller
                if (f.Role == FacilityRole.Warehouse && sink.Role == FacilityRole.Warehouse && slot.FillRatioBp < 7500)
                {
                    continue;
                }

                float dx = f.WorldX - sink.WorldX;
                float dz = f.WorldZ - sink.WorldZ;
                float dist = (float)Math.Sqrt((dx * dx) + (dz * dz));
                float score = (slot.FillRatioBp / 100f) - (dist / 250f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = f;
                }
            }

            return best;
        }

        private static bool CanSupplyGood(FacilityNode f, LogisticsGood good)
        {
            switch (f.Role)
            {
                case FacilityRole.Extractor:
                case FacilityRole.Refinery:
                case FacilityRole.Factory:
                    return f.PrimaryGood == good;
                case FacilityRole.Warehouse:
                    return true;
                default:
                    return false;
            }
        }

        private static bool CanReceiveGood(FacilityNode f, LogisticsGood good)
        {
            switch (f.Role)
            {
                case FacilityRole.Refinery:
                case FacilityRole.Factory:
                    LogisticsGoodSpec spec = LogisticsCatalog.GetSpec(f.PrimaryGood);
                    for (int i = 0; i < spec.Inputs.Count; i++)
                    {
                        if (spec.Inputs[i].Good == good)
                        {
                            return true;
                        }
                    }

                    return false;

                case FacilityRole.Warehouse:
                    return true;

                case FacilityRole.MarketCommercial:
                    IReadOnlyList<LogisticsGood> marketGoods = LogisticsCatalog.UpperClassNeeds;
                    for (int i = 0; i < marketGoods.Count; i++)
                    {
                        if (marketGoods[i] == good)
                        {
                            return true;
                        }
                    }

                    return false;

                case FacilityRole.ConstructionSite:
                    return good == LogisticsGood.ConstructionPrefabs ||
                           good == LogisticsGood.Concrete ||
                           good == LogisticsGood.Steel ||
                           good == LogisticsGood.Lumber;

                default:
                    return false;
            }
        }

        private static ShortageCausalTrace BuildCausalShortageTrace(
            FacilityNode consumer,
            LogisticsGood missingGood,
            FacilityNode? nearestMarket,
            List<FacilityNode> ordered,
            Func<LogisticsGood, DelayedTruckHint?>? delayedTruckLookup)
        {
            string goodName = LogisticsCatalog.GetSpec(missingGood).DisplayName;
            var hops = new List<string>
            {
                $"{consumer.Label} ({consumer.ResidentialTier}) missing {goodName}"
            };

            if (nearestMarket == null)
            {
                hops.Add("No MarketCommercial lot within service reach");
            }
            else
            {
                long mStock = nearestMarket.GetStockUnits(missingGood);
                hops.Add(mStock == 0L
                    ? $"{nearestMarket.Label} empty of {goodName}"
                    : $"{nearestMarket.Label} low on {goodName} ({mStock}u left)");
            }

            // Check live Ant-Hill delayed freight truck for this good
            DelayedTruckHint? delayed = delayedTruckLookup != null ? delayedTruckLookup(missingGood) : null;
            if (delayed.HasValue)
            {
                string doTag = delayed.Value.DistributionOfficeLotId >= 0
                    ? $"Distribution Office #{delayed.Value.DistributionOfficeLotId}"
                    : "Freight Dispatch";
                hops.Add($"{doTag} truck #{delayed.Value.AgentId} stuck at congested Junction #{delayed.Value.CongestedJunctionId} ({delayed.Value.CongestionBp / 100}% jam)");
            }

            // Trace upstream producer (Factory -> Refinery -> Extractor)
            FacilityNode? producer = FindUpstreamProducer(ordered, missingGood);
            if (producer == null)
            {
                hops.Add($"No domestic {goodName} producer built (relying on Border Customs imports)");
            }
            else if (producer.PrimaryMissingGood.HasValue)
            {
                LogisticsGood upstreamInput = producer.PrimaryMissingGood.Value;
                string upName = LogisticsCatalog.GetSpec(upstreamInput).DisplayName;
                hops.Add($"{producer.Label} out of {upName}");

                FacilityNode? rawProducer = FindUpstreamProducer(ordered, upstreamInput);
                if (rawProducer == null)
                {
                    hops.Add($"No domestic {upName} extractor/refinery built");
                }
                else if (rawProducer.DepositRichnessBp < 3500 && rawProducer.Role == FacilityRole.Extractor)
                {
                    hops.Add($"{rawProducer.Label} sits on poor deposit ({rawProducer.DepositRichnessBp / 100}% richness)");
                }
            }
            else if (producer.Workers < producer.Jobs / 2 && producer.Jobs > 0)
            {
                hops.Add($"{producer.Label} understaffed ({producer.Workers}/{producer.Jobs} workers)");
            }

            var sb = new StringBuilder();
            for (int i = 0; i < hops.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(" <- ");
                }

                sb.Append(hops[i]);
            }

            int severity = Math.Clamp(10000 - consumer.NeedSatisfactionBp, 500, 10000);
            return new ShortageCausalTrace(
                consumer.LotId,
                consumer.Label,
                missingGood,
                consumer.NeedSatisfactionBp,
                severity,
                sb.ToString(),
                hops);
        }

        private static FacilityNode? FindUpstreamProducer(List<FacilityNode> ordered, LogisticsGood good)
        {
            FacilityNode? starved = null;
            FacilityNode? any = null;
            for (int i = 0; i < ordered.Count; i++)
            {
                FacilityNode f = ordered[i];
                if ((f.Role == FacilityRole.Extractor || f.Role == FacilityRole.Refinery || f.Role == FacilityRole.Factory) &&
                    f.PrimaryGood == good)
                {
                    if (any == null) any = f;
                    if (f.PrimaryMissingGood.HasValue && starved == null)
                    {
                        starved = f;
                    }
                }
            }

            return starved ?? any;
        }

        private static FacilityNode? FindNearestMarket(FacilityNode consumer, List<FacilityNode> markets, float maxReachMeters)
        {
            FacilityNode? best = null;
            float bestDistSq = maxReachMeters * maxReachMeters;
            for (int i = 0; i < markets.Count; i++)
            {
                FacilityNode m = markets[i];
                float dx = m.WorldX - consumer.WorldX;
                float dz = m.WorldZ - consumer.WorldZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = m;
                }
            }

            return best;
        }

        private static FacilityNode FindNearestNode(FacilityNode from, List<FacilityNode> candidates)
        {
            FacilityNode best = candidates[0];
            float bestDistSq = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                FacilityNode c = candidates[i];
                float dx = c.WorldX - from.WorldX;
                float dz = c.WorldZ - from.WorldZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            return best;
        }

        private static int ComputeLaborEfficiencyBp(FacilityNode f)
        {
            if (f.Jobs <= 0)
            {
                return 8500;
            }

            int ratioBp = (int)Math.Clamp(((long)f.Workers * 10000L) / f.Jobs, 2500L, 12000L);
            return ratioBp;
        }

        private List<FacilityNode> GetOrderedFacilities()
        {
            var list = new List<FacilityNode>(_facilities.Values);
            list.Sort((a, b) => a.LotId.CompareTo(b.LotId));
            return list;
        }
    }
}
