using System;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Shared;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class EraProgressionContractTests
    {
        [Fact]
        public void LegacyBypassesAllEraGates()
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.LegacyUnlocked,
                EraId.Era0_Encampment, SettlementLevel.Encampment);
            Assert.Equal(EraId.Era4_Contemporary, snapshot.ActiveEra);
            Assert.Equal(SettlementLevel.Megacity, snapshot.SettlementLevel);
            Assert.False(snapshot.RequiresNonMonetaryConstruction);
            Assert.Empty(snapshot.GetConstructionRecipe(60, true).RequiredGoods);
            Assert.Equal(60, snapshot.GetMaxAllowedFloors(1));
            Assert.Equal(6, snapshot.UnlockedOutsideConnectionModes.Count);
            Assert.Equal(5, snapshot.UnlockedCivicInstitutions.Count);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 2)]
        [InlineData(2, 3)]
        [InlineData(3, 5)]
        [InlineData(4, 6)]
        public void CoupledGatesConnectionsInstitutionsAndDistricts(int era, int modes)
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                (EraId)era, EraProgressionEngine.MinLevelForEra((EraId)era));
            Assert.Equal(modes, snapshot.UnlockedOutsideConnectionModes.Count);
            foreach (OutsideConnectionMode mode in Enum.GetValues(typeof(OutsideConnectionMode)))
                Assert.Equal(EraProgressionEngine.IsOutsideModeAllowed((EraId)era, mode),
                    snapshot.IsOutsideModeAllowed(mode));
            Assert.Equal(era + 1, snapshot.UnlockedCivicInstitutions.Count);
            for (int institution = 0; institution < 5; institution++)
                Assert.Equal(institution <= era, snapshot.IsInstitutionAllowed((EraCivicInstitution)institution));
            for (int style = 0; style < 5; style++)
                Assert.Equal(style <= era, snapshot.IsDistrictStyleAllowed((EraId)style));
            Assert.Equal(era + 1, snapshot.CapDistrictMaturityTier(99));
            Assert.Equal(1, snapshot.CapDistrictMaturityTier(-1));
            Assert.True(snapshot.RequiresNonMonetaryConstruction);
            Assert.NotEmpty(snapshot.GetConstructionRecipe(2, false).RequiredGoods);
            Assert.Equal(EraProgressionEngine.GetMaxAllowedFloors((EraId)era,
                snapshot.SettlementLevel, 1), snapshot.GetMaxAllowedFloors(1));
        }

        [Theory]
        [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
        [InlineData(4)] [InlineData(5)] [InlineData(6)]
        public void RetainsEverySettlementLevelAcrossMetricLoss(int level)
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraProgressionEngine.EraForLevel((SettlementLevel)level), (SettlementLevel)level);
            Assert.Equal((SettlementLevel)level, snapshot.Advance(0, 0, 0).SettlementLevel);
        }

        [Fact]
        public void RecipesUseEraGoodsAndRawStarterBootstrap()
        {
            var medieval = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era1_Medieval, SettlementLevel.Village);
            Assert.True(medieval.GetConstructionRecipe(2, false).Requires(LogisticsGood.Lumber));
            var starter = medieval.GetConstructionRecipe(2, true);
            Assert.True(starter.IsStarterBootstrap);
            Assert.Equal(new[] { LogisticsGood.Timber, LogisticsGood.Stone }, starter.RequiredGoods);
            var modern = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era4_Contemporary, SettlementLevel.Megacity);
            Assert.True(modern.GetConstructionRecipe(60, false).Requires(LogisticsGood.Machinery));
            Assert.False(modern.GetConstructionRecipe(60, true).IsStarterBootstrap);
        }

        [Fact]
        public void BusPublishesAndAdvancesOneConsistentContract()
        {
            CrossModBus.ClearCityEraProgression();
            try
            {
                Assert.Equal(EraProgressionMode.LegacyUnlocked, CrossModBus.GetEraProgressionSnapshot().Mode);
                var initial = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                    EraId.Era0_Encampment, SettlementLevel.Encampment);
                CrossModBus.PublishEraProgression(initial);
                Assert.Same(initial, CrossModBus.GetEraProgressionSnapshot());
                var advanced = CrossModBus.AdvanceEraProgression(50000, 3, 6);
                Assert.Equal(SettlementLevel.IndustrialCity, advanced.SettlementLevel);
                Assert.Equal(EraId.Era2_EarlyIndustrial, advanced.ActiveEra);
                Assert.Same(advanced, CrossModBus.GetEraProgressionSnapshot());
                Assert.True(advanced.IsOutsideModeAllowed(OutsideConnectionMode.HeavyRailPortal));
                Assert.False(advanced.IsOutsideModeAllowed(OutsideConnectionMode.AirspaceCargoGateway));
                Assert.Equal(SettlementLevel.IndustrialCity,
                    CrossModBus.AdvanceEraProgression(0, 0, 0).SettlementLevel);
                Assert.Equal(SettlementLevel.Encampment, initial.SettlementLevel);
                Assert.Throws<ArgumentNullException>(() => CrossModBus.PublishEraProgression(null!));
            }
            finally { CrossModBus.ClearCityEraProgression(); }
            Assert.Equal(EraProgressionMode.LegacyUnlocked, CrossModBus.GetEraProgressionSnapshot().Mode);
        }

        [Fact]
        public void NormalizesInconsistentSavesAndRejectsInvalidGates()
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era0_Encampment, SettlementLevel.IndustrialCity);
            Assert.Equal(EraId.Era2_EarlyIndustrial, snapshot.ActiveEra);
            Assert.False(snapshot.IsDistrictStyleAllowed((EraId)(-1)));
            Assert.False(snapshot.IsInstitutionAllowed((EraCivicInstitution)99));
            Assert.False(snapshot.IsOutsideModeAllowed((OutsideConnectionMode)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EraProgressionSnapshot(
                (EraProgressionMode)99, EraId.Era0_Encampment, SettlementLevel.Encampment));
        }
    }
}
