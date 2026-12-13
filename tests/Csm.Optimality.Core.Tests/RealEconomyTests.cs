using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.RealEconomy;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class RealEconomyTests
    {
        [Fact]
        public void SupplyChainEngine_ConservesAll6Goods_Runs2StepRecipes_AndAutoImportsWith20To60PercentSurcharge()
        {
            Assert.Equal(6, SupplyChainEngine.Goods.Count);
            Assert.Equal(6, SupplyChainEngine.RecipeCatalog.Count);

            var engine = new SupplyChainEngine(new GoodQuantities(
                food: 50,
                fuel: 80,
                constructionMaterials: 40,
                consumerGoods: 20,
                industrialInputs: 120,
                powerReserve: 60));

            var batches = new Dictionary<SupplyRecipeId, long>
            {
                { SupplyRecipeId.AgriProcessing, 10 },        // consumes 10 ind + 10 fuel -> produces 40 food
                { SupplyRecipeId.PrefabMaterials, 10 },       // consumes 20 ind + 10 fuel -> produces 40 mats
                { SupplyRecipeId.LightManufacturing, 10 }     // consumes 20 ind + 10 power -> produces 40 consumer
            };

            // Demand 150 Food (we have 50 opening + 40 produced = 90 -> shortfall 60 auto-imported!)
            // Demand 100 ConsumerGoods (we have 20 opening + 40 produced = 60 -> shortfall 40 auto-imported!)
            SupplyTickResult res = engine.StepTick(new SupplyTickInput(
                baseDomesticProduction: new GoodQuantities(industrialInputs: 30, powerReserve: 20),
                cityDemand: new GoodQuantities(food: 150, fuel: 30, constructionMaterials: 50, consumerGoods: 100),
                desiredExports: new GoodQuantities(industrialInputs: 25),
                recipeBatchRequests: batches,
                borderCongestionBp: 5000,
                recyclingInputSavingsBp: 2000));

            Assert.True(res.ConservationVerified);
            Assert.True(engine.VerifyAllConservation());
            Assert.Equal(60L, res.Imported.Food);
            Assert.Equal(40L, res.Imported.ConsumerGoods);
            Assert.Equal(0L, res.Imported.Fuel);

            // Auto-import surcharges strictly in [+20%..+60%] -> [2000..6000] bp
            Assert.InRange(res.ImportSurchargeBpByGood[PhysicalGood.Food], 2000, 6000);
            Assert.InRange(res.ImportSurchargeBpByGood[PhysicalGood.ConsumerGoods], 2000, 6000);
            Assert.Equal(0, res.ImportSurchargeBpByGood[PhysicalGood.Fuel]);
            Assert.True(res.TotalImportSurchargeMinor > 0L);
            Assert.Equal(25L, res.Exported.IndustrialInputs);
            Assert.True(res.TotalExportRevenueMinor > 0L);

            // Verify double-entry conservation identity on every single good ledger
            foreach (PhysicalGood g in SupplyChainEngine.Goods)
            {
                GoodStockLedger ledger = engine.GetLedger(g);
                Assert.Equal(
                    ledger.OpeningStock + ledger.TotalProduced + ledger.TotalImported - ledger.TotalConsumed - ledger.TotalExported,
                    ledger.CurrentStock);
            }
        }

        [Fact]
        public void SupplyChainEngine_StrictFifoCosting_AndDefectInjectionConservationBreak()
        {
            var ledger = new GoodStockLedger(PhysicalGood.Fuel, openingStock: 10, openingUnitCostMinor: 100);
            ledger.RecordImport(quantity: 10, landedUnitCostMinor: 250);
            Assert.True(ledger.VerifyConservation());

            // Consume 15 units FIFO: 10 @ 100 + 5 @ 250 = 1000 + 1250 = 2250 minor
            long drawn = ledger.ConsumeFifo(15, out long fifoCost);
            Assert.Equal(15L, drawn);
            Assert.Equal(2250L, fifoCost);
            Assert.Equal(5L, ledger.CurrentStock);
            Assert.True(ledger.VerifyConservation());

            // Defect-injection: corrupt CurrentStock by +1 without changing flows/lots -> MUST fail conservation!
            ledger.RestoreSnapshot(
                openingStock: ledger.OpeningStock,
                totalProduced: ledger.TotalProduced,
                totalImported: ledger.TotalImported,
                totalConsumed: ledger.TotalConsumed,
                totalExported: ledger.TotalExported,
                currentStock: ledger.CurrentStock + 1L,
                nextLotSequence: ledger.NextLotSequence,
                lots: ledger.FifoLots);

            Assert.False(ledger.VerifyConservation());
        }

        [Fact]
        public void CustomsAndCommutingEngine_ComputesTariffsGuestVisasFreightDelaysAndCivicPulseCausalChains()
        {
            var customs = new CustomsAndCommutingEngine(new CustomsPolicy(
                importTariffRateBp: 1500,
                guestWorkerVisaQuota: 800,
                guestWorkerMonthlyWageMinor: 2_500_00L,
                remittanceShareBp: 4000));

            CustomsTickResult res = customs.StepMonth(new CustomsTickInput(
                totalImportValueMinor: 2_000_000_00L,
                totalImportSurchargeMinor: 650_000_00L,
                requiredJobs: 5000,
                availableDomesticWorkers: 3500,
                roadCongestionBp: 8500,
                autonomousFreightBonusBp: 0));

            Assert.Equal(300_000_00L, res.CustomsTariffRevenueMinor);
            Assert.Equal(1500, res.InitialLaborDeficit);
            Assert.Equal(800, res.ActiveGuestWorkers);
            Assert.Equal(700, res.RemainingLaborDeficit);
            Assert.True(res.GuestWorkerRemittanceOutflowMinor > 0L);
            Assert.True(res.PoliticalTradeoffBp < 0); // >5% guest share incurs political friction
            Assert.True(res.FreightDelayMultiplierBp > 20000); // severe congestion > 2.0x delay
            Assert.True(res.FreightCostSurchargeBp > 3000);

            // CausalChains feed CivicPulse cleanly
            Assert.True(res.CausalChains.Count >= 3);
            Assert.Contains(res.CausalChains, c => c.Id == "realecon.freight_congestion" && c.Severity == CausalSeverity.Critical);
            Assert.Contains(res.CausalChains, c => c.Id == "realecon.import_surcharge_shock");
            Assert.Contains(res.CausalChains, c => c.Id == "realecon.labor_deficit");
            Assert.Contains(res.CausalChains, c => c.Id == "realecon.guest_worker_political_strain");

            // AutonomousFreight reduces congestion delay monotonically
            int delayWithoutAuto = CustomsAndCommutingEngine.ComputeFreightDelayMultiplierBp(8000, 0);
            int delayWithAuto = CustomsAndCommutingEngine.ComputeFreightDelayMultiplierBp(8000, 2000);
            Assert.True(delayWithAuto < delayWithoutAuto);
        }

        [Fact]
        public void InfrastructureLifelineEngine_ModelsSeasonalPeaksCircularWasteAndPublicWorksDecay()
        {
            var lifelines = new InfrastructureLifelineEngine();
            lifelines.AddOrUpdateDistrict(new DistrictLifelineState(
                "downtown", powerCapacityKw: 10000, waterCapacityM3: 8000,
                basePowerLoadKw: 8000, baseWaterLoadM3: 5000,
                monthlyWasteTonnes: 400, wasteStrategy: WasteStrategy.Recycling,
                roadConditionBp: 8500, buildingConditionBp: 9000));
            lifelines.AddOrUpdateDistrict(new DistrictLifelineState(
                "harbor", powerCapacityKw: 10000, waterCapacityM3: 8000,
                basePowerLoadKw: 8000, baseWaterLoadM3: 5000,
                monthlyWasteTonnes: 400, wasteStrategy: WasteStrategy.WasteToEnergy,
                roadConditionBp: 8500, buildingConditionBp: 9000));

            // Heatwave grid surge (+55% power load -> 12,400 kW) + underfunded public works (30% funding)
            // Downtown (Recycling, 10,000 kW cap) overloads, while Harbor (WasteToEnergy +2,400 kW -> 12,400 kW cap) barely holds!
            LifelineTickResult peakUnderfunded = lifelines.StepMonth(new LifelineTickInput(
                seasonalPowerLoadMultiplierBp: 15500,
                seasonalWaterLoadMultiplierBp: 13000,
                distributedPowerOffsetBp: 0,
                publicWorksFundingBp: 3000,
                trafficWearBp: 7000,
                weatherWearBp: 5000,
                recyclingTechBonusBp: 1000));

            Assert.Equal(1, peakUnderfunded.OverloadedDistrictCount);
            Assert.True(peakUnderfunded.TotalWasteToEnergyKw > 0L);
            Assert.True(peakUnderfunded.CityRawInputSavingsBp > 1000);

            DistrictLifelineReport downtown = peakUnderfunded.DistrictReports[0];
            DistrictLifelineReport harbor = peakUnderfunded.DistrictReports[1];
            Assert.True(downtown.IsPowerOverloaded);
            Assert.False(harbor.IsPowerOverloaded);
            Assert.True(downtown.RawInputSavingsBp > harbor.RawInputSavingsBp);
            Assert.True(harbor.WasteToEnergyBonusKw > downtown.WasteToEnergyBonusKw);
            Assert.True(downtown.RoadConditionBp < 8500); // decayed under 30% funding

            int decayedRoad = downtown.RoadConditionBp;

            // Now add RooftopSolar offset (35%) + 125% Public Works funding -> clears overload and repairs roads
            LifelineTickResult recovery = lifelines.StepMonth(new LifelineTickInput(
                seasonalPowerLoadMultiplierBp: 15500,
                seasonalWaterLoadMultiplierBp: 11000,
                distributedPowerOffsetBp: 3500,
                publicWorksFundingBp: 12500,
                trafficWearBp: 4000,
                weatherWearBp: 2000));

            Assert.Equal(0, recovery.OverloadedDistrictCount);
            Assert.True(recovery.DistrictReports[0].RoadConditionBp > decayedRoad);
        }

        [Fact]
        public void RealEconomyEngines_KeyedSaveCodecStrictRoundtrip_PreservesExactStateAndSha256()
        {
            var supply = new SupplyChainEngine(new GoodQuantities(100, 100, 100, 100, 100, 100));
            supply.StepTick(new SupplyTickInput(
                baseDomesticProduction: new GoodQuantities(food: 25),
                cityDemand: new GoodQuantities(food: 150, fuel: 40),
                borderCongestionBp: 3000));

            byte[] supplyBytes = KeyedSaveCodec.Encode(supply.SaveToBlock());
            var supplyRestored = new SupplyChainEngine();
            supplyRestored.LoadFromBlock(KeyedSaveCodec.Decode(supplyBytes, SaveReadMode.StrictTagMismatch), SaveReadMode.StrictTagMismatch);
            Assert.True(supplyRestored.VerifyAllConservation());
            Assert.Equal(KeyedSaveCodec.ComputeSha256Hex(supplyBytes), KeyedSaveCodec.ComputeBlockSha256Hex(supplyRestored.SaveToBlock()));

            var customs = new CustomsAndCommutingEngine(new CustomsPolicy(1200, 450, 2200_00L, 3000));
            customs.StepMonth(new CustomsTickInput(500_000_00L, 100_000_00L, 2000, 1700, 6000));
            byte[] customsBytes = KeyedSaveCodec.Encode(customs.SaveToBlock());
            var customsRestored = new CustomsAndCommutingEngine();
            customsRestored.LoadFromBlock(KeyedSaveCodec.Decode(customsBytes, SaveReadMode.StrictTagMismatch), SaveReadMode.StrictTagMismatch);
            Assert.Equal(customs.CumulativeTariffRevenueMinor, customsRestored.CumulativeTariffRevenueMinor);
            Assert.Equal(customs.Policy.GuestWorkerVisaQuota, customsRestored.Policy.GuestWorkerVisaQuota);

            var lifelines = new InfrastructureLifelineEngine();
            lifelines.AddOrUpdateDistrict(new DistrictLifelineState("midtown", 12000, 9000, 7500, 4500, 250, WasteStrategy.Recycling, 7800, 8100));
            byte[] lifelineBytes = KeyedSaveCodec.Encode(lifelines.SaveToBlock());
            var lifelinesRestored = new InfrastructureLifelineEngine();
            lifelinesRestored.LoadFromBlock(KeyedSaveCodec.Decode(lifelineBytes, SaveReadMode.StrictTagMismatch), SaveReadMode.StrictTagMismatch);
            Assert.True(lifelinesRestored.TryGetDistrict("midtown", out DistrictLifelineState? restoredDistrict));
            Assert.NotNull(restoredDistrict);
            Assert.Equal(7800, restoredDistrict!.RoadConditionBp);
            Assert.Equal(WasteStrategy.Recycling, restoredDistrict.WasteStrategy);
        }
    }
}
