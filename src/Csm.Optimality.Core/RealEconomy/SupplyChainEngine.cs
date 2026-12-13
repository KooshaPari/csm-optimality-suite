using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.RealEconomy
{
    public enum PhysicalGood
    {
        Food = 0,
        Fuel = 1,
        ConstructionMaterials = 2,
        ConsumerGoods = 3,
        IndustrialInputs = 4,
        PowerReserve = 5
    }

    public enum SupplyRecipeId
    {
        AgriProcessing = 0,
        RefineryDistillation = 1,
        PrefabMaterials = 2,
        LightManufacturing = 3,
        HeavyExtraction = 4,
        ThermalGridGeneration = 5
    }

    /// <summary>
    /// Fixed 6-good integer quantity vector (pure long units, zero floating point).
    /// </summary>
    public readonly struct GoodQuantities
    {
        public long Food { get; }
        public long Fuel { get; }
        public long ConstructionMaterials { get; }
        public long ConsumerGoods { get; }
        public long IndustrialInputs { get; }
        public long PowerReserve { get; }

        public static GoodQuantities Zero => new GoodQuantities(0, 0, 0, 0, 0, 0);

        public GoodQuantities(
            long food = 0L,
            long fuel = 0L,
            long constructionMaterials = 0L,
            long consumerGoods = 0L,
            long industrialInputs = 0L,
            long powerReserve = 0L)
        {
            Food = Math.Max(0L, food);
            Fuel = Math.Max(0L, fuel);
            ConstructionMaterials = Math.Max(0L, constructionMaterials);
            ConsumerGoods = Math.Max(0L, consumerGoods);
            IndustrialInputs = Math.Max(0L, industrialInputs);
            PowerReserve = Math.Max(0L, powerReserve);
        }

        public long Get(PhysicalGood good)
        {
            switch (good)
            {
                case PhysicalGood.Food: return Food;
                case PhysicalGood.Fuel: return Fuel;
                case PhysicalGood.ConstructionMaterials: return ConstructionMaterials;
                case PhysicalGood.ConsumerGoods: return ConsumerGoods;
                case PhysicalGood.IndustrialInputs: return IndustrialInputs;
                case PhysicalGood.PowerReserve: return PowerReserve;
                default: throw new ArgumentOutOfRangeException(nameof(good));
            }
        }

        public GoodQuantities With(PhysicalGood good, long value)
        {
            long v = Math.Max(0L, value);
            switch (good)
            {
                case PhysicalGood.Food: return new GoodQuantities(v, Fuel, ConstructionMaterials, ConsumerGoods, IndustrialInputs, PowerReserve);
                case PhysicalGood.Fuel: return new GoodQuantities(Food, v, ConstructionMaterials, ConsumerGoods, IndustrialInputs, PowerReserve);
                case PhysicalGood.ConstructionMaterials: return new GoodQuantities(Food, Fuel, v, ConsumerGoods, IndustrialInputs, PowerReserve);
                case PhysicalGood.ConsumerGoods: return new GoodQuantities(Food, Fuel, ConstructionMaterials, v, IndustrialInputs, PowerReserve);
                case PhysicalGood.IndustrialInputs: return new GoodQuantities(Food, Fuel, ConstructionMaterials, ConsumerGoods, v, PowerReserve);
                case PhysicalGood.PowerReserve: return new GoodQuantities(Food, Fuel, ConstructionMaterials, ConsumerGoods, IndustrialInputs, v);
                default: throw new ArgumentOutOfRangeException(nameof(good));
            }
        }

        public GoodQuantities Add(PhysicalGood good, long delta)
        {
            return With(good, Get(good) + delta);
        }

        public long TotalUnits =>
            Food + Fuel + ConstructionMaterials + ConsumerGoods + IndustrialInputs + PowerReserve;
    }

    public readonly struct RecipeInputItem
    {
        public PhysicalGood Good { get; }
        public long QuantityPerBatch { get; }

        public RecipeInputItem(PhysicalGood good, long quantityPerBatch)
        {
            Good = good;
            QuantityPerBatch = Math.Max(1L, quantityPerBatch);
        }
    }

    public sealed class SupplyRecipeDefinition
    {
        public SupplyRecipeId Id { get; }
        public string Key { get; }
        public string Name { get; }
        public IReadOnlyList<RecipeInputItem> Inputs { get; }
        public PhysicalGood OutputGood { get; }
        public long OutputQuantityPerBatch { get; }
        public long DomesticUnitCostMinor { get; }

        public SupplyRecipeDefinition(
            SupplyRecipeId id,
            string key,
            string name,
            IReadOnlyList<RecipeInputItem> inputs,
            PhysicalGood outputGood,
            long outputQuantityPerBatch,
            long domesticUnitCostMinor)
        {
            Id = id;
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Inputs = inputs ?? throw new ArgumentNullException(nameof(inputs));
            OutputGood = outputGood;
            OutputQuantityPerBatch = Math.Max(1L, outputQuantityPerBatch);
            DomesticUnitCostMinor = Math.Max(1L, domesticUnitCostMinor);
        }
    }

    public readonly struct StockLot
    {
        public long LotSequence { get; }
        public long Quantity { get; }
        public long UnitCostMinor { get; }
        public bool IsImported { get; }

        public StockLot(long lotSequence, long quantity, long unitCostMinor, bool isImported)
        {
            LotSequence = lotSequence;
            Quantity = Math.Max(0L, quantity);
            UnitCostMinor = Math.Max(0L, unitCostMinor);
            IsImported = isImported;
        }
    }

    /// <summary>
    /// Conserved integer two-sided stock ledger with FIFO valuation batches for one PhysicalGood.
    /// Invariant: OpeningStock + TotalProduced + TotalImported - TotalConsumed - TotalExported == CurrentStock
    /// AND CurrentStock == Sum(FifoLots.Quantity).
    /// </summary>
    public sealed class GoodStockLedger
    {
        private readonly List<StockLot> _fifoLots = new List<StockLot>();

        public PhysicalGood Good { get; }
        public long OpeningStock { get; private set; }
        public long TotalProduced { get; private set; }
        public long TotalImported { get; private set; }
        public long TotalConsumed { get; private set; }
        public long TotalExported { get; private set; }
        public long CurrentStock { get; private set; }
        public long NextLotSequence { get; private set; } = 1L;

        public IReadOnlyList<StockLot> FifoLots => _fifoLots;

        public GoodStockLedger(PhysicalGood good, long openingStock = 0L, long openingUnitCostMinor = 100L)
        {
            Good = good;
            long clamped = Math.Max(0L, openingStock);
            OpeningStock = clamped;
            CurrentStock = clamped;
            if (clamped > 0L)
            {
                _fifoLots.Add(new StockLot(NextLotSequence++, clamped, Math.Max(1L, openingUnitCostMinor), isImported: false));
            }
        }

        public void RecordProduction(long quantity, long unitCostMinor)
        {
            if (quantity < 0L) throw new ArgumentOutOfRangeException(nameof(quantity));
            if (quantity == 0L) return;

            TotalProduced += quantity;
            CurrentStock += quantity;
            _fifoLots.Add(new StockLot(NextLotSequence++, quantity, Math.Max(0L, unitCostMinor), isImported: false));
        }

        public void RecordImport(long quantity, long landedUnitCostMinor)
        {
            if (quantity < 0L) throw new ArgumentOutOfRangeException(nameof(quantity));
            if (quantity == 0L) return;

            TotalImported += quantity;
            CurrentStock += quantity;
            _fifoLots.Add(new StockLot(NextLotSequence++, quantity, Math.Max(0L, landedUnitCostMinor), isImported: true));
        }

        /// <summary>
        /// Consumes up to requestedQuantity strictly FIFO and returns (consumedUnits, fifoCostMinor).
        /// </summary>
        public long ConsumeFifo(long requestedQuantity, out long fifoCostMinor)
        {
            if (requestedQuantity < 0L) throw new ArgumentOutOfRangeException(nameof(requestedQuantity));
            long drawn = DrawFifoInternal(requestedQuantity, out fifoCostMinor);
            TotalConsumed += drawn;
            return drawn;
        }

        /// <summary>
        /// Exports up to requestedQuantity strictly FIFO and returns exported units.
        /// </summary>
        public long ExportFifo(long requestedQuantity, out long fifoCostMinor)
        {
            if (requestedQuantity < 0L) throw new ArgumentOutOfRangeException(nameof(requestedQuantity));
            long drawn = DrawFifoInternal(requestedQuantity, out fifoCostMinor);
            TotalExported += drawn;
            return drawn;
        }

        public bool VerifyConservation()
        {
            long expectedFromFlows = OpeningStock + TotalProduced + TotalImported - TotalConsumed - TotalExported;
            if (expectedFromFlows != CurrentStock || CurrentStock < 0L)
            {
                return false;
            }

            long lotSum = 0L;
            for (int i = 0; i < _fifoLots.Count; i++)
            {
                if (_fifoLots[i].Quantity <= 0L) return false;
                lotSum += _fifoLots[i].Quantity;
            }

            return lotSum == CurrentStock;
        }

        /// <summary>
        /// Restores exact ledger totals and FIFO lots from persistence or defect-injection tests.
        /// </summary>
        public void RestoreSnapshot(
            long openingStock,
            long totalProduced,
            long totalImported,
            long totalConsumed,
            long totalExported,
            long currentStock,
            long nextLotSequence,
            IReadOnlyList<StockLot> lots)
        {
            OpeningStock = openingStock;
            TotalProduced = totalProduced;
            TotalImported = totalImported;
            TotalConsumed = totalConsumed;
            TotalExported = totalExported;
            CurrentStock = currentStock;
            NextLotSequence = Math.Max(1L, nextLotSequence);
            _fifoLots.Clear();
            if (lots != null)
            {
                for (int i = 0; i < lots.Count; i++)
                {
                    _fifoLots.Add(lots[i]);
                }
            }
        }

        private long DrawFifoInternal(long requestedQuantity, out long fifoCostMinor)
        {
            fifoCostMinor = 0L;
            if (requestedQuantity == 0L || _fifoLots.Count == 0)
            {
                return 0L;
            }

            long remaining = requestedQuantity;
            long drawn = 0L;
            int headIndex = 0;

            while (remaining > 0L && headIndex < _fifoLots.Count)
            {
                StockLot lot = _fifoLots[headIndex];
                if (lot.Quantity <= remaining)
                {
                    drawn += lot.Quantity;
                    fifoCostMinor += lot.Quantity * lot.UnitCostMinor;
                    remaining -= lot.Quantity;
                    headIndex++;
                }
                else
                {
                    drawn += remaining;
                    fifoCostMinor += remaining * lot.UnitCostMinor;
                    _fifoLots[headIndex] = new StockLot(
                        lot.LotSequence,
                        lot.Quantity - remaining,
                        lot.UnitCostMinor,
                        lot.IsImported);
                    remaining = 0L;
                }
            }

            if (headIndex > 0)
            {
                _fifoLots.RemoveRange(0, headIndex);
            }

            CurrentStock -= drawn;
            return drawn;
        }
    }

    public readonly struct SupplyTickInput
    {
        public GoodQuantities BaseDomesticProduction { get; }
        public IReadOnlyDictionary<SupplyRecipeId, long>? RecipeBatchRequests { get; }
        public GoodQuantities CityDemand { get; }
        public GoodQuantities DesiredExports { get; }
        public int BorderCongestionBp { get; }
        public int RecyclingInputSavingsBp { get; }

        public SupplyTickInput(
            GoodQuantities baseDomesticProduction,
            GoodQuantities cityDemand,
            GoodQuantities desiredExports = default,
            IReadOnlyDictionary<SupplyRecipeId, long>? recipeBatchRequests = null,
            int borderCongestionBp = 0,
            int recyclingInputSavingsBp = 0)
        {
            BaseDomesticProduction = baseDomesticProduction;
            RecipeBatchRequests = recipeBatchRequests;
            CityDemand = cityDemand;
            DesiredExports = desiredExports;
            BorderCongestionBp = Math.Clamp(borderCongestionBp, 0, 10000);
            RecyclingInputSavingsBp = Math.Clamp(recyclingInputSavingsBp, 0, 5000);
        }
    }

    public sealed class SupplyTickResult
    {
        public GoodQuantities Produced { get; }
        public GoodQuantities Consumed { get; }
        public GoodQuantities Imported { get; }
        public GoodQuantities Exported { get; }
        public GoodQuantities EndingStock { get; }
        public IReadOnlyDictionary<PhysicalGood, int> ImportSurchargeBpByGood { get; }
        public long TotalFifoConsumptionCostMinor { get; }
        public long TotalImportBaseCostMinor { get; }
        public long TotalImportSurchargeMinor { get; }
        public long TotalImportSpendMinor { get; }
        public long TotalExportRevenueMinor { get; }
        public long NetTradeBalanceMinor { get; }
        public bool ConservationVerified { get; }

        public SupplyTickResult(
            GoodQuantities produced,
            GoodQuantities consumed,
            GoodQuantities imported,
            GoodQuantities exported,
            GoodQuantities endingStock,
            IReadOnlyDictionary<PhysicalGood, int> importSurchargeBpByGood,
            long totalFifoConsumptionCostMinor,
            long totalImportBaseCostMinor,
            long totalImportSurchargeMinor,
            long totalImportSpendMinor,
            long totalExportRevenueMinor,
            long netTradeBalanceMinor,
            bool conservationVerified)
        {
            Produced = produced;
            Consumed = consumed;
            Imported = imported;
            Exported = exported;
            EndingStock = endingStock;
            ImportSurchargeBpByGood = importSurchargeBpByGood;
            TotalFifoConsumptionCostMinor = totalFifoConsumptionCostMinor;
            TotalImportBaseCostMinor = totalImportBaseCostMinor;
            TotalImportSurchargeMinor = totalImportSurchargeMinor;
            TotalImportSpendMinor = totalImportSpendMinor;
            TotalExportRevenueMinor = totalExportRevenueMinor;
            NetTradeBalanceMinor = netTradeBalanceMinor;
            ConservationVerified = conservationVerified;
        }
    }

    /// <summary>
    /// Conserved integer two-sided &amp; FIFO physical supply chain engine across 6 core goods
    /// and 6 light 2-step recipes. Domestic shortfalls trigger automatic Border/Port imports
    /// with +20%..+60% (2_000..6_000 bp) surcharges instead of hard-locking cities.
    /// </summary>
    public sealed class SupplyChainEngine
    {
        public const int MinImportSurchargeBp = 2000; // +20%
        public const int MaxImportSurchargeBp = 6000; // +60%

        private static readonly PhysicalGood[] AllGoods = new PhysicalGood[]
        {
            PhysicalGood.Food,
            PhysicalGood.Fuel,
            PhysicalGood.ConstructionMaterials,
            PhysicalGood.ConsumerGoods,
            PhysicalGood.IndustrialInputs,
            PhysicalGood.PowerReserve
        };

        private static readonly long[] BaseUnitPricesMinor = new long[]
        {
            120_00L, // Food
            180_00L, // Fuel
            240_00L, // ConstructionMaterials
            310_00L, // ConsumerGoods
            150_00L, // IndustrialInputs
            90_00L   // PowerReserve
        };

        private static readonly SupplyRecipeDefinition[] Recipes;
        private static readonly Dictionary<SupplyRecipeId, SupplyRecipeDefinition> RecipeById;

        private readonly Dictionary<PhysicalGood, GoodStockLedger> _ledgers;

        static SupplyChainEngine()
        {
            Recipes = new SupplyRecipeDefinition[]
            {
                new SupplyRecipeDefinition(
                    SupplyRecipeId.AgriProcessing,
                    "agri_processing",
                    "Agri-Food Processing",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.IndustrialInputs, 1),
                        new RecipeInputItem(PhysicalGood.Fuel, 1)
                    },
                    PhysicalGood.Food,
                    outputQuantityPerBatch: 4,
                    domesticUnitCostMinor: 95_00L),

                new SupplyRecipeDefinition(
                    SupplyRecipeId.RefineryDistillation,
                    "refinery_distillation",
                    "Fuel Refinery Distillation",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.IndustrialInputs, 2),
                        new RecipeInputItem(PhysicalGood.PowerReserve, 1)
                    },
                    PhysicalGood.Fuel,
                    outputQuantityPerBatch: 4,
                    domesticUnitCostMinor: 145_00L),

                new SupplyRecipeDefinition(
                    SupplyRecipeId.PrefabMaterials,
                    "prefab_materials",
                    "Prefabricated Construction Materials",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.IndustrialInputs, 2),
                        new RecipeInputItem(PhysicalGood.Fuel, 1)
                    },
                    PhysicalGood.ConstructionMaterials,
                    outputQuantityPerBatch: 4,
                    domesticUnitCostMinor: 195_00L),

                new SupplyRecipeDefinition(
                    SupplyRecipeId.LightManufacturing,
                    "light_manufacturing",
                    "Light Consumer Manufacturing",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.IndustrialInputs, 2),
                        new RecipeInputItem(PhysicalGood.PowerReserve, 1)
                    },
                    PhysicalGood.ConsumerGoods,
                    outputQuantityPerBatch: 4,
                    domesticUnitCostMinor: 250_00L),

                new SupplyRecipeDefinition(
                    SupplyRecipeId.HeavyExtraction,
                    "heavy_extraction",
                    "Heavy Resource Extraction",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.Fuel, 1),
                        new RecipeInputItem(PhysicalGood.PowerReserve, 1)
                    },
                    PhysicalGood.IndustrialInputs,
                    outputQuantityPerBatch: 5,
                    domesticUnitCostMinor: 115_00L),

                new SupplyRecipeDefinition(
                    SupplyRecipeId.ThermalGridGeneration,
                    "thermal_grid_generation",
                    "Thermal & Reserve Grid Generation",
                    new RecipeInputItem[]
                    {
                        new RecipeInputItem(PhysicalGood.Fuel, 2)
                    },
                    PhysicalGood.PowerReserve,
                    outputQuantityPerBatch: 6,
                    domesticUnitCostMinor: 75_00L)
            };

            RecipeById = new Dictionary<SupplyRecipeId, SupplyRecipeDefinition>(Recipes.Length);
            for (int i = 0; i < Recipes.Length; i++)
            {
                RecipeById[Recipes[i].Id] = Recipes[i];
            }
        }

        public static IReadOnlyList<PhysicalGood> Goods => AllGoods;
        public static IReadOnlyList<SupplyRecipeDefinition> RecipeCatalog => Recipes;

        public static long GetBaseUnitPriceMinor(PhysicalGood good)
        {
            return BaseUnitPricesMinor[(int)good];
        }

        public static SupplyRecipeDefinition GetRecipe(SupplyRecipeId id)
        {
            if (RecipeById.TryGetValue(id, out SupplyRecipeDefinition? def) && def != null)
            {
                return def;
            }

            throw new ArgumentOutOfRangeException(nameof(id));
        }

        public SupplyChainEngine(GoodQuantities openingStock = default)
        {
            _ledgers = new Dictionary<PhysicalGood, GoodStockLedger>(AllGoods.Length);
            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                _ledgers[g] = new GoodStockLedger(g, openingStock.Get(g), GetBaseUnitPriceMinor(g));
            }
        }

        public GoodStockLedger GetLedger(PhysicalGood good)
        {
            return _ledgers[good];
        }

        public bool VerifyAllConservation()
        {
            for (int i = 0; i < AllGoods.Length; i++)
            {
                if (!_ledgers[AllGoods[i]].VerifyConservation())
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Deterministic import surcharge in [2_000, 6_000] bp (+20%..+60%) driven by shortfall ratio
        /// and border/port congestion. Returns 0 when shortfall == 0.
        /// </summary>
        public static int ComputeImportSurchargeBp(long shortfall, long totalDemand, int borderCongestionBp)
        {
            if (shortfall <= 0L) return 0;

            long denom = Math.Max(1L, totalDemand);
            long shortageRatioBp = Math.Min(10000L, (shortfall * 10000L) / denom);
            int clampedCongestion = Math.Clamp(borderCongestionBp, 0, 10000);

            // Base 2000 bp (+20%) + up to 2500 bp from shortage severity + up to 1500 bp from border congestion = 6000 bp (+60%)
            long severityBonus = (shortageRatioBp * 2500L) / 10000L;
            long congestionBonus = ((long)clampedCongestion * 1500L) / 10000L;
            return Math.Clamp((int)(MinImportSurchargeBp + severityBonus + congestionBonus), MinImportSurchargeBp, MaxImportSurchargeBp);
        }

        public SupplyTickResult StepTick(SupplyTickInput input)
        {
            GoodQuantities produced = GoodQuantities.Zero;
            GoodQuantities consumed = GoodQuantities.Zero;
            GoodQuantities imported = GoodQuantities.Zero;
            GoodQuantities exported = GoodQuantities.Zero;
            long totalFifoCostMinor = 0L;

            // 1. Record base domestic extraction/production
            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                long qty = input.BaseDomesticProduction.Get(g);
                if (qty > 0L)
                {
                    // Domestic base production at 85% of international spot price
                    long unitCost = (GetBaseUnitPriceMinor(g) * 8500L) / 10000L;
                    _ledgers[g].RecordProduction(qty, unitCost);
                    produced = produced.Add(g, qty);
                }
            }

            // 2. Run requested light 2-step recipes (bounded by available domestic inputs, recycling lowers raw input needs)
            if (input.RecipeBatchRequests != null)
            {
                for (int r = 0; r < Recipes.Length; r++)
                {
                    SupplyRecipeDefinition recipe = Recipes[r];
                    if (!input.RecipeBatchRequests.TryGetValue(recipe.Id, out long requestedBatches) || requestedBatches <= 0L)
                    {
                        continue;
                    }

                    long maxBatches = requestedBatches;
                    for (int k = 0; k < recipe.Inputs.Count; k++)
                    {
                        RecipeInputItem item = recipe.Inputs[k];
                        long available = _ledgers[item.Good].CurrentStock;
                        long neededForAll = ApplyRecyclingSavings(
                            item.Good,
                            requestedBatches * item.QuantityPerBatch,
                            input.RecyclingInputSavingsBp);

                        if (neededForAll > available)
                        {
                            // Determine largest batch count feasible under available stock
                            long feasible = FindMaxFeasibleBatches(item, requestedBatches, available, input.RecyclingInputSavingsBp);
                            if (feasible < maxBatches)
                            {
                                maxBatches = feasible;
                            }
                        }
                    }

                    if (maxBatches <= 0L) continue;

                    for (int k = 0; k < recipe.Inputs.Count; k++)
                    {
                        RecipeInputItem item = recipe.Inputs[k];
                        long consumeQty = ApplyRecyclingSavings(
                            item.Good,
                            maxBatches * item.QuantityPerBatch,
                            input.RecyclingInputSavingsBp);
                        long drawn = _ledgers[item.Good].ConsumeFifo(consumeQty, out long cost);
                        consumed = consumed.Add(item.Good, drawn);
                        totalFifoCostMinor += cost;
                    }

                    long outputQty = maxBatches * recipe.OutputQuantityPerBatch;
                    _ledgers[recipe.OutputGood].RecordProduction(outputQty, recipe.DomesticUnitCostMinor);
                    produced = produced.Add(recipe.OutputGood, outputQty);
                }
            }

            // 3. Satisfy city demand; auto-import any shortfall with +20%..+60% surcharge (no hard-lock)
            var surchargeMap = new Dictionary<PhysicalGood, int>(AllGoods.Length);
            long totalImportBaseCost = 0L;
            long totalImportSurcharge = 0L;

            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                long demand = input.CityDemand.Get(g);
                if (demand <= 0L)
                {
                    surchargeMap[g] = 0;
                    continue;
                }

                long stockBeforeDemand = _ledgers[g].CurrentStock;
                long shortfall = demand > stockBeforeDemand ? demand - stockBeforeDemand : 0L;

                if (shortfall > 0L)
                {
                    int surchargeBp = ComputeImportSurchargeBp(shortfall, demand, input.BorderCongestionBp);
                    surchargeMap[g] = surchargeBp;

                    long baseUnitPrice = GetBaseUnitPriceMinor(g);
                    long surchargeUnit = (baseUnitPrice * surchargeBp) / 10000L;
                    long landedUnitPrice = baseUnitPrice + surchargeUnit;

                    _ledgers[g].RecordImport(shortfall, landedUnitPrice);
                    imported = imported.Add(g, shortfall);

                    totalImportBaseCost += shortfall * baseUnitPrice;
                    totalImportSurcharge += shortfall * surchargeUnit;
                }
                else
                {
                    surchargeMap[g] = 0;
                }

                long consumedUnits = _ledgers[g].ConsumeFifo(demand, out long demandFifoCost);
                consumed = consumed.Add(g, consumedUnits);
                totalFifoCostMinor += demandFifoCost;
            }

            // 4. Fulfill desired exports out of remaining surplus stock
            long totalExportRevenue = 0L;
            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                long desiredExport = input.DesiredExports.Get(g);
                if (desiredExport <= 0L) continue;

                long exportedUnits = _ledgers[g].ExportFifo(desiredExport, out _);
                if (exportedUnits > 0L)
                {
                    exported = exported.Add(g, exportedUnits);
                    // Exports sell at 95% of international spot price (f.o.b. margin)
                    long exportUnitPrice = (GetBaseUnitPriceMinor(g) * 9500L) / 10000L;
                    totalExportRevenue += exportedUnits * exportUnitPrice;
                }
            }

            GoodQuantities endingStock = new GoodQuantities(
                food: _ledgers[PhysicalGood.Food].CurrentStock,
                fuel: _ledgers[PhysicalGood.Fuel].CurrentStock,
                constructionMaterials: _ledgers[PhysicalGood.ConstructionMaterials].CurrentStock,
                consumerGoods: _ledgers[PhysicalGood.ConsumerGoods].CurrentStock,
                industrialInputs: _ledgers[PhysicalGood.IndustrialInputs].CurrentStock,
                powerReserve: _ledgers[PhysicalGood.PowerReserve].CurrentStock);

            long totalImportSpend = totalImportBaseCost + totalImportSurcharge;
            long netTradeBalance = totalExportRevenue - totalImportSpend;

            return new SupplyTickResult(
                produced: produced,
                consumed: consumed,
                imported: imported,
                exported: exported,
                endingStock: endingStock,
                importSurchargeBpByGood: surchargeMap,
                totalFifoConsumptionCostMinor: totalFifoCostMinor,
                totalImportBaseCostMinor: totalImportBaseCost,
                totalImportSurchargeMinor: totalImportSurcharge,
                totalImportSpendMinor: totalImportSpend,
                totalExportRevenueMinor: totalExportRevenue,
                netTradeBalanceMinor: netTradeBalance,
                conservationVerified: VerifyAllConservation());
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                GoodStockLedger ledger = _ledgers[g];
                string prefix = "supply.g" + ((int)g).ToString(CultureInfo.InvariantCulture) + ".";
                block.SetInt64(prefix + "opening", ledger.OpeningStock);
                block.SetInt64(prefix + "produced", ledger.TotalProduced);
                block.SetInt64(prefix + "imported", ledger.TotalImported);
                block.SetInt64(prefix + "consumed", ledger.TotalConsumed);
                block.SetInt64(prefix + "exported", ledger.TotalExported);
                block.SetInt64(prefix + "current", ledger.CurrentStock);
                block.SetInt64(prefix + "next_seq", ledger.NextLotSequence);
                block.SetInt32(prefix + "lot_count", ledger.FifoLots.Count);

                for (int j = 0; j < ledger.FifoLots.Count; j++)
                {
                    StockLot lot = ledger.FifoLots[j];
                    string lp = prefix + "lot." + j.ToString(CultureInfo.InvariantCulture) + ".";
                    block.SetInt64(lp + "seq", lot.LotSequence);
                    block.SetInt64(lp + "qty", lot.Quantity);
                    block.SetInt64(lp + "cost", lot.UnitCostMinor);
                    block.SetBool(lp + "imp", lot.IsImported);
                }
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal);
            block.ValidateKnownKeys(knownExactKeys, new string[] { "supply." }, mode);

            for (int i = 0; i < AllGoods.Length; i++)
            {
                PhysicalGood g = AllGoods[i];
                string prefix = "supply.g" + ((int)g).ToString(CultureInfo.InvariantCulture) + ".";

                block.TryGetInt64(prefix + "opening", out long opening, mode);
                block.TryGetInt64(prefix + "produced", out long produced, mode);
                block.TryGetInt64(prefix + "imported", out long imported, mode);
                block.TryGetInt64(prefix + "consumed", out long consumed, mode);
                block.TryGetInt64(prefix + "exported", out long exported, mode);
                block.TryGetInt64(prefix + "current", out long current, mode);
                if (!block.TryGetInt64(prefix + "next_seq", out long nextSeq, mode))
                {
                    nextSeq = 1L;
                }

                var lots = new List<StockLot>();
                if (block.TryGetInt32(prefix + "lot_count", out int lotCount, mode) && lotCount > 0)
                {
                    for (int j = 0; j < lotCount; j++)
                    {
                        string lp = prefix + "lot." + j.ToString(CultureInfo.InvariantCulture) + ".";
                        block.TryGetInt64(lp + "seq", out long seq, mode);
                        block.TryGetInt64(lp + "qty", out long qty, mode);
                        block.TryGetInt64(lp + "cost", out long cost, mode);
                        block.TryGetBool(lp + "imp", out bool imp, mode);
                        if (qty > 0L)
                        {
                            lots.Add(new StockLot(seq, qty, cost, imp));
                        }
                    }
                }

                _ledgers[g].RestoreSnapshot(opening, produced, imported, consumed, exported, current, nextSeq, lots);
            }
        }

        private static long ApplyRecyclingSavings(PhysicalGood inputGood, long rawQuantity, int recyclingSavingsBp)
        {
            if (rawQuantity <= 0L || recyclingSavingsBp <= 0) return rawQuantity;
            if (inputGood != PhysicalGood.IndustrialInputs && inputGood != PhysicalGood.ConstructionMaterials)
            {
                return rawQuantity;
            }

            long keptBp = 10000L - Math.Clamp(recyclingSavingsBp, 0, 5000);
            long reduced = (rawQuantity * keptBp + 9999L) / 10000L;
            return Math.Max(1L, reduced);
        }

        private static long FindMaxFeasibleBatches(
            RecipeInputItem item,
            long requestedBatches,
            long availableStock,
            int recyclingSavingsBp)
        {
            if (availableStock <= 0L) return 0L;

            long lo = 0L;
            long hi = requestedBatches;
            while (lo < hi)
            {
                long mid = lo + ((hi - lo + 1L) / 2L);
                long req = ApplyRecyclingSavings(item.Good, mid * item.QuantityPerBatch, recyclingSavingsBp);
                if (req <= availableStock)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1L;
                }
            }

            return lo;
        }
    }
}
