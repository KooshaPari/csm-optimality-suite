using Csm.Optimality.Core.Eras;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class EraSettlementRetentionTests
    {
        [Theory]
        [InlineData(SettlementLevel.Encampment)]
        [InlineData(SettlementLevel.Hamlet)]
        [InlineData(SettlementLevel.Village)]
        [InlineData(SettlementLevel.Town)]
        [InlineData(SettlementLevel.IndustrialCity)]
        [InlineData(SettlementLevel.Metropolis)]
        [InlineData(SettlementLevel.Megacity)]
        public void RetainsEveryAchievedLevelAfterMetricsFall(SettlementLevel level)
        {
            EraId era = EraProgressionEngine.EraForLevel(level);
            var result = EraProgressionEngine.EvaluateEraAndLevel(era, level, 0, 0, 0);
            Assert.Equal(era, result.Era);
            Assert.Equal(level, result.Level);
        }

        [Fact]
        public void RetainedLevelCannotLeaveEraBehind()
        {
            var result = EraProgressionEngine.EvaluateEraAndLevel(
                EraId.Era0_Encampment, SettlementLevel.IndustrialCity, 0, 0, 0);
            Assert.Equal(EraId.Era2_EarlyIndustrial, result.Era);
            Assert.Equal(SettlementLevel.IndustrialCity, result.Level);
        }

        [Fact]
        public void CurrentEraStillImposesMinimumSettlementLevel()
        {
            var result = EraProgressionEngine.EvaluateEraAndLevel(
                EraId.Era3_Mid20th, SettlementLevel.Hamlet, 0, 0, 0);
            Assert.Equal(SettlementLevel.Metropolis, result.Level);
        }

        [Fact]
        public void RetainedLevelStillAdvancesWithQualifiedMetrics()
        {
            var result = EraProgressionEngine.EvaluateEraAndLevel(
                EraId.Era0_Encampment, SettlementLevel.Hamlet, 450000, 4, 12);
            Assert.Equal(EraId.Era4_Contemporary, result.Era);
            Assert.Equal(SettlementLevel.Megacity, result.Level);
        }
    }
}
