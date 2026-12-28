using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    [CollectionDefinition("CityEraPersistence", DisableParallelization = true)]
    public sealed class CityEraPersistenceCollection { }

    [Collection("CityEraPersistence")]
    public sealed class EraPersistenceAndMaturityTests
    {
        private static MaturityInput Rich => new MaturityInput(1, 10000,
            new AmenityScoresBp(10000, 10000, 10000, 10000, 10000), ExtensionEffects.Zero, 0);
        private static KeyedSaveBlock Roundtrip(KeyedSaveBlock block) => KeyedSaveCodec.Decode(KeyedSaveCodec.Encode(block));

        [Theory]
        [InlineData(SettlementLevel.Encampment)]
        [InlineData(SettlementLevel.Hamlet)]
        [InlineData(SettlementLevel.Village)]
        [InlineData(SettlementLevel.Town)]
        [InlineData(SettlementLevel.IndustrialCity)]
        [InlineData(SettlementLevel.Metropolis)]
        [InlineData(SettlementLevel.Megacity)]
        public void CityEraRoundtripRetainsEverySettlement(SettlementLevel level)
        {
            var era = new EraProgressionSnapshot(EraProgressionMode.EraCoupled, EraProgressionEngine.EraForLevel(level), level);
            CrossModBus.PublishEraProgression(era);
            var saved = Roundtrip(CrossModBus.SaveEraProgression());
            CrossModBus.ClearCityEraProgression();
            Assert.Equal(EraProgressionMode.LegacyUnlocked, CrossModBus.GetEraProgressionSnapshot().Mode);
            Assert.True(CrossModBus.RestoreEraProgression(saved));
            var restored = CrossModBus.GetEraProgressionSnapshot();
            Assert.Equal(era.Mode, restored.Mode);
            Assert.Equal(era.ActiveEra, restored.ActiveEra);
            Assert.Equal(level, restored.SettlementLevel);
            CrossModBus.ClearCityEraProgression();
        }
        [Fact]
        public void LegacyModeRoundtripsAndMissingOrInvalidKeysAreIgnored()
        {
            CrossModBus.ClearCityEraProgression();
            Assert.True(CrossModBus.RestoreEraProgression(Roundtrip(CrossModBus.SaveEraProgression())));
            Assert.Equal(EraProgressionMode.LegacyUnlocked, CrossModBus.GetEraProgressionSnapshot().Mode);
            Assert.False(CrossModBus.RestoreEraProgression(new KeyedSaveBlock()));
            var bad = CrossModBus.SaveEraProgression();
            bad.SetInt32("EraMode", 99);
            Assert.False(CrossModBus.RestoreEraProgression(bad));
        }
        [Fact]
        public void AllThreeBarObserversSeePublishAdvanceRestoreAndUnloadRevisions()
        {
            long logistics = CrossModBus.EraRevision, civic = logistics, placemaker = logistics;
            CrossModBus.PublishEraProgression(new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                EraId.Era0_Encampment, SettlementLevel.Encampment));
            Assert.True(CrossModBus.EraRevision > logistics);
            logistics = civic = placemaker = CrossModBus.EraRevision;
            CrossModBus.AdvanceEraProgression(450000, 5, 12);
            Assert.True(CrossModBus.EraRevision > logistics && CrossModBus.EraRevision > civic && CrossModBus.EraRevision > placemaker);
            long beforeRestore = CrossModBus.EraRevision;
            CrossModBus.RestoreEraProgression(CrossModBus.SaveEraProgression());
            Assert.True(CrossModBus.EraRevision > beforeRestore);
            long beforeUnload = CrossModBus.EraRevision;
            CrossModBus.ClearCityEraProgression();
            Assert.True(CrossModBus.EraRevision > beforeUnload);
        }
        [Fact]
        public void LotStabilityAndLevelSurviveSaveAndDuplicateMonthsDoNotAdvance()
        {
            var history = new PersistentNeighborhoodMaturity();
            history.Tick(7, 10, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(1, history.Get(7).Tier);
            Assert.Equal(1, history.Get(7).StabilityMonths);
            history.Tick(7, 10, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(1, history.Get(7).StabilityMonths);
            var saved = new KeyedSaveBlock();
            history.SaveToBlock(saved);
            history = new PersistentNeighborhoodMaturity();
            history.LoadFromBlock(Roundtrip(saved), EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(10, history.Get(7).LastMonth);
            history.Tick(7, 11, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(2, history.Get(7).Tier);
            Assert.Equal(0, history.Get(7).StabilityMonths);
            for (int month = 12; month <= 14; month++) history.Tick(7, month, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(3, history.Get(7).Tier);
            Assert.Equal(1, history.Get(8).Tier);
        }
        [Fact]
        public void EraCeilingClampsLiveAndRestoredMaturity()
        {
            var history = new PersistentNeighborhoodMaturity();
            for (int month = 0; month < 24; month++) history.Tick(1, month, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(5, history.Get(1).Tier);
            var saved = new KeyedSaveBlock();
            history.SaveToBlock(saved);
            var early = new EraProgressionSnapshot(EraProgressionMode.EraCoupled, EraId.Era0_Encampment, SettlementLevel.Encampment);
            history.Tick(1, 24, Rich, early);
            Assert.Equal(1, history.Get(1).Tier);
            history.LoadFromBlock(Roundtrip(saved), early);
            Assert.Equal(1, history.Get(1).Tier);
        }
        [Fact]
        public void FailedConditionsResetStability()
        {
            var history = new PersistentNeighborhoodMaturity();
            history.Tick(1, 1, Rich, EraProgressionSnapshot.LegacyUnlocked);
            history.Tick(1, 2, new MaturityInput(1, 0, default, ExtensionEffects.Zero, 0), EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(0, history.Get(1).StabilityMonths);
            history.Tick(1, 3, Rich, EraProgressionSnapshot.LegacyUnlocked);
            Assert.Equal(1, history.Get(1).Tier);
        }
    }
}
