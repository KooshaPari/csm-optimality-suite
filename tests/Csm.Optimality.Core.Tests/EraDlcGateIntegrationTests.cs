using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Logistics;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class EraDlcGateIntegrationTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void EraRecipesRequireExactlyThePhysicalEraGoods(int eraIndex)
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                (EraId)eraIndex, EraProgressionEngine.MinLevelForEra((EraId)eraIndex));
            var gate = new NonMonetaryConstructionGate();
            var lot = gate.RegisterOrUpdateLot(1, "era", 2, 3, 2);
            lot.ApplyEraRecipe(snapshot, false);
            var recipe = snapshot.GetConstructionRecipe(2, false);
            foreach (var good in ConstructionMaterialsCatalog.AllConstructionGoods)
                Assert.Equal(recipe.Requires(good) ? 12L : 0L, lot.GetRequiredUnits(good));
            Assert.False(gate.EvaluateCanDevelopOrConstruct(1).AllowedToConstruct);
            foreach (var good in recipe.RequiredGoods)
                gate.DeliverMaterialLot(1, good, lot.GetRequiredUnits(good));
            Assert.True(gate.TryDevelopOrConstruct(1).AllowedToConstruct);
            foreach (var good in recipe.RequiredGoods)
                Assert.Equal(12L, lot.GetConsumedUnits(good));
        }

        [Fact]
        public void BootstrapUsesRawGoodsAndRoundTripsFifoStock()
        {
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era1_Medieval, SettlementLevel.Village);
            var gate = new NonMonetaryConstructionGate();
            var lot = gate.RegisterOrUpdateLot(1, "bootstrap", 1, 1, 1);
            lot.ApplyEraRecipe(snapshot, true);
            gate.DeliverMaterialLot(1, LogisticsGood.Timber, 1);
            gate.DeliverMaterialLot(1, LogisticsGood.Stone, 1);
            var restored = new NonMonetaryConstructionGate();
            restored.LoadFromBlock(gate.SaveToBlock());
            Assert.True(restored.TryDevelopOrConstruct(1).AllowedToConstruct);
        }

        [Fact]
        public void SwitchingBackToLegacyRestoresOriginalRecipeWithoutLosingStock()
        {
            var gate = new NonMonetaryConstructionGate();
            var lot = gate.RegisterOrUpdateLot(1, "legacy", 2, 2, 2);
            long lumber = lot.GetRequiredUnits(LogisticsGood.Lumber);
            lot.ApplyEraRecipe(new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era0_Encampment, SettlementLevel.Encampment), true);
            gate.DeliverMaterialLot(1, LogisticsGood.Timber, 4);
            lot.ApplyEraRecipe(EraProgressionSnapshot.LegacyUnlocked, false);
            Assert.Equal(lumber, lot.GetRequiredUnits(LogisticsGood.Lumber));
            Assert.Equal(0L, lot.GetRequiredUnits(LogisticsGood.Timber));
            Assert.Equal(4L, lot.GetAvailableUnits(LogisticsGood.Timber));
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, "Era_Medieval_HalfTimber")]
        [InlineData(2, "Era_Industrial_RedBrick")]
        [InlineData(3, "Era_MidCentury_Panelka")]
        [InlineData(4, "EastAsian_HighDensity_Tower")]
        public void ModernGrowablesAreFilteredAtEveryEra(int eraIndex, string? expected)
        {
            var era = (EraId)eraIndex;
            var snapshot = new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                era, EraProgressionEngine.MinLevelForEra(era));
            Assert.Equal(expected, EraGrowableStylePolicy.Filter(snapshot, "EastAsian_HighDensity_Tower"));
            Assert.Equal(eraIndex + 1, snapshot.CapDistrictMaturityTier(5));
        }

        [Fact]
        public void LegacyPreservesUnknownThirdPartyStyles()
        {
            Assert.Equal("ThirdParty", EraGrowableStylePolicy.Filter(EraProgressionSnapshot.LegacyUnlocked, "ThirdParty"));
        }
    }
}
