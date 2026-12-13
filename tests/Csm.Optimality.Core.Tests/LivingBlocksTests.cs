using System;
using System.Collections.Generic;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Persistence;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class LivingBlocksTests
    {
        [Fact]
        public void ParcelExtensionCatalog_HasAll10ModernExtensions_AndEnforcesLotAreaAndUniqueness()
        {
            Assert.Equal(10, ParcelExtensionCatalog.All.Count);

            var state = new LivingBlocksState();
            long treasury = 200_000_00L;

            // MicroClinic requires 350 sqm -> rejected on 250 sqm lot
            Assert.False(state.TryInstallExtension(101L, 250, ParcelExtensionType.MicroClinic, ref treasury, out string? areaErr));
            Assert.Contains("below minimum", areaErr);
            Assert.Equal(200_000_00L, treasury);

            // RooftopSolar requires 180 sqm -> succeeds on 250 sqm lot
            Assert.True(state.TryInstallExtension(101L, 250, ParcelExtensionType.RooftopSolar, ref treasury, out string? okErr));
            Assert.Null(okErr);
            Assert.Equal(200_000_00L - ParcelExtensionCatalog.GetByType(ParcelExtensionType.RooftopSolar).UpfrontCostMinor, treasury);

            // Duplicate RooftopSolar on same lot rejected (MaxPerLot == 1)
            Assert.False(state.TryInstallExtension(101L, 250, ParcelExtensionType.RooftopSolar, ref treasury, out string? dupErr));
            Assert.Contains("maximum", dupErr);

            // Install CornerGrocer + NeighborhoodCafe on same 250 sqm lot
            Assert.True(state.TryInstallExtension(101L, 250, ParcelExtensionType.CornerGrocer, ref treasury, out _));
            Assert.True(state.TryInstallExtension(101L, 250, ParcelExtensionType.NeighborhoodCafe, ref treasury, out _));

            ExtensionEffects effects = state.GetLotEffects(101L);
            Assert.True(effects.PowerOffsetBp > 0);
            Assert.True(effects.WalkabilityBp >= 1800);
            Assert.True(effects.DailyNeedsBp >= 2000);
            Assert.True(effects.CultureThirdPlacesBp >= 1900);
            Assert.True(state.GetTotalMonthlyUpkeepMinor() > 0L);
        }

        [Fact]
        public void NeighborhoodMaturityEngine_BlocksFlatLandValueSpamming_AndRewardsMultiCategoryCoverage()
        {
            // Max land value (10_000 bp) but only 1 amenity category populated -> MUST NOT reach Tier 3!
            var flatSpamInput = new MaturityInput(
                currentTier: 2,
                landValueBp: 10000,
                baseAmenities: new AmenityScoresBp(
                    dailyNeedsBp: 9500,
                    mobilityBp: 500,
                    civicHealthBp: 500,
                    cultureThirdPlacesBp: 500,
                    environmentalQualityBp: 500),
                installedExtensionEffects: ExtensionEffects.Zero,
                stabilityMonths: 12);

            MaturityEvaluationResult blocked = NeighborhoodMaturityEngine.Evaluate(flatSpamInput);
            Assert.False(blocked.CanTierUp);
            Assert.Equal(1, blocked.DistinctCategoriesQualified);
            Assert.Equal(4, blocked.MissingCategoriesForNextTier.Count);
            Assert.Contains(AmenityCategory.Mobility, blocked.MissingCategoriesForNextTier);
            Assert.Contains(AmenityCategory.CivicHealth, blocked.MissingCategoriesForNextTier);

            // Adding parcel extensions + balanced neighborhood amenities unlocks Tier 3 -> Tier 5
            ExtensionEffects blockExtensions = ParcelExtensionCatalog.AggregateEffects(new ParcelExtensionType[]
            {
                ParcelExtensionType.CornerGrocer,
                ParcelExtensionType.EvChargingBay,
                ParcelExtensionType.MicroClinic,
                ParcelExtensionType.NeighborhoodCafe,
                ParcelExtensionType.PocketCourtyard
            });

            var balancedTier5Input = new MaturityInput(
                currentTier: 4,
                landValueBp: 8800,
                baseAmenities: new AmenityScoresBp(6800, 6500, 6400, 6800, 6800),
                installedExtensionEffects: blockExtensions,
                stabilityMonths: 6);

            MaturityEvaluationResult promoted = NeighborhoodMaturityEngine.Evaluate(balancedTier5Input);
            Assert.True(promoted.CanTierUp);
            Assert.False(promoted.ShouldDegrade);
            Assert.Equal(5, promoted.RecommendedTier);
            Assert.Equal(5, promoted.DistinctCategoriesQualified);
            Assert.Empty(promoted.MissingCategoriesForNextTier);
        }

        [Fact]
        public void UniversityRdEngine_GeneratesPoints_EnforcesPrerequisites_AndSinksTreasuryMaterialsForMegaprojects()
        {
            Assert.Equal(12, UniversityRdEngine.TechCatalog.Count);
            Assert.Equal(4, UniversityRdEngine.MegaprojectCatalog.Count);

            var rd = new UniversityRdEngine();
            var state = new LivingBlocksState();

            // Accumulate CivicInnovationPoints over 10 months
            for (int m = 0; m < 10; m++)
            {
                ResearchTickResult tick = rd.StepMonth(state, new ResearchTickInput(
                    universityCount: 3,
                    researchParkCount: 2,
                    educationBp: 8500,
                    researchFundingBp: 10000,
                    coWorkingExtensionCount: 5));
                Assert.True(tick.PointsGenerated > 0L);
            }

            long treasury = 80_000_000_00L;
            long materials = 100_000L;

            // DistrictGeothermal requires SmartGrid first -> rejected
            Assert.False(rd.TryUnlockTech(state, CivicTechId.DistrictGeothermal, ref treasury, out string? preErr));
            Assert.Contains("Prerequisite", preErr);

            // Unlock SmartGrid -> DistrictGeothermal -> MicrogridStorage
            Assert.True(rd.TryUnlockTech(state, CivicTechId.SmartGrid, ref treasury, out _));
            Assert.True(rd.TryUnlockTech(state, CivicTechId.DistrictGeothermal, ref treasury, out _));
            Assert.True(rd.TryUnlockTech(state, CivicTechId.MicrogridStorage, ref treasury, out _));

            // Contribute to OrbitalSpaceport (requires MicrogridStorage)
            MegaprojectDefinition spaceportDef = UniversityRdEngine.GetMegaproject(MegaprojectId.OrbitalSpaceport);
            long treasuryBefore = treasury;
            long materialsBefore = materials;

            Assert.True(rd.TryContributeMegaproject(
                state,
                MegaprojectId.OrbitalSpaceport,
                requestedTreasuryMinor: 30_000_000_00L,
                requestedMaterialsUnits: 45_000L,
                ref treasury,
                ref materials,
                out long spentT1,
                out long spentM1,
                out _));

            Assert.Equal(30_000_000_00L, spentT1);
            Assert.Equal(45_000L, spentM1);
            MegaprojectProgress progress = state.GetOrCreateMegaprojectProgress(MegaprojectId.OrbitalSpaceport);
            Assert.False(progress.IsCompleted);
            Assert.Equal(5000, progress.GetCompletionBp(spaceportDef));

            // Finish megaproject (request excess to verify exact capping to remaining cost)
            Assert.True(rd.TryContributeMegaproject(
                state,
                MegaprojectId.OrbitalSpaceport,
                requestedTreasuryMinor: 50_000_000_00L,
                requestedMaterialsUnits: 60_000L,
                ref treasury,
                ref materials,
                out long spentT2,
                out long spentM2,
                out _));

            Assert.Equal(30_000_000_00L, spentT2);
            Assert.Equal(45_000L, spentM2);
            Assert.True(progress.IsCompleted);
            Assert.Equal(10000, progress.GetCompletionBp(spaceportDef));
            Assert.Equal(treasuryBefore - spaceportDef.TotalTreasuryCostMinor, treasury);
            Assert.Equal(materialsBefore - spaceportDef.TotalMaterialsUnits, materials);

            CivicTechBonuses bonuses = rd.AggregateBonuses(state);
            Assert.True(bonuses.PrestigeBonusBp >= 2500);
            Assert.True(bonuses.PowerEfficiencyBp >= 4500);
        }

        [Fact]
        public void LivingBlocksState_KeyedSaveCodecRoundtrip_IsStrictAndDetectsCorruptedExtensionId()
        {
            var rd = new UniversityRdEngine();
            var original = new LivingBlocksState { CivicInnovationPoints = 2500L, LastMonthIndex = 14 };
            long treasury = 40_000_000_00L;
            long materials = 50_000L;

            Assert.True(original.TryInstallExtension(42L, 400, ParcelExtensionType.AduAnnex, ref treasury, out _));
            Assert.True(original.TryInstallExtension(42L, 400, ParcelExtensionType.RooftopSolar, ref treasury, out _));
            Assert.True(original.TryInstallExtension(7L, 360, ParcelExtensionType.MicroClinic, ref treasury, out _));
            Assert.True(rd.TryUnlockTech(original, CivicTechId.FintechDistrict, ref treasury, out _));
            Assert.True(rd.TryContributeMegaproject(
                original, MegaprojectId.SovereignFinanceCenter, 10_000_000_00L, 12_000L,
                ref treasury, ref materials, out _, out _, out _));

            KeyedSaveBlock block = original.SaveToBlock();
            byte[] wire = KeyedSaveCodec.Encode(block);
            string hashBefore = KeyedSaveCodec.ComputeSha256Hex(wire);

            KeyedSaveBlock decoded = KeyedSaveCodec.Decode(wire, SaveReadMode.StrictTagMismatch);
            var restored = new LivingBlocksState();
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.Equal(original.CivicInnovationPoints, restored.CivicInnovationPoints);
            Assert.Equal(original.LastMonthIndex, restored.LastMonthIndex);
            Assert.Equal(original.UnlockedTechs.Count, restored.UnlockedTechs.Count);
            Assert.Contains(CivicTechId.FintechDistrict, restored.UnlockedTechs);
            Assert.Equal(2, restored.GetLotExtensions(42L).Count);
            Assert.Single(restored.GetLotExtensions(7L));
            Assert.Equal(10_000_000_00L, restored.Megaprojects[MegaprojectId.SovereignFinanceCenter].TreasuryContributedMinor);
            Assert.Equal(hashBefore, KeyedSaveCodec.ComputeBlockSha256Hex(restored.SaveToBlock()));

            // Defect-injection: inject an unknown extension ID into the saved CSV
            block.SetString("lb.lot.0.exts", "micro_clinic,bogus_extension_xyz");
            var strictTarget = new LivingBlocksState();
            Assert.Throws<SaveDecodeException>(() =>
                strictTarget.LoadFromBlock(block, SaveReadMode.StrictTagMismatch));

            // Lenient mode skips unknown ID safely
            var lenientTarget = new LivingBlocksState();
            lenientTarget.LoadFromBlock(block, SaveReadMode.LenientProduction);
            Assert.Single(lenientTarget.GetLotExtensions(7L));
        }
    }
}
