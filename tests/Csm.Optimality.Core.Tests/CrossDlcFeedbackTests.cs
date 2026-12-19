using System;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Shared;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class CrossDlcFeedbackTests
    {
        [Fact]
        public void Shortage_NoDeferredLots_ProducesNone()
        {
            ShortageCivicImpact impact = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                0, 3, 5000L, EraId.Era2_EarlyIndustrial);
            Assert.Equal(ShortageSeverity.None, impact.Severity);
            Assert.Equal(0, impact.UnrestDeltaBp);
            Assert.Equal(0, impact.ApprovalDeltaBp);
            Assert.Equal(string.Empty, impact.Headline);
        }

        [Fact]
        public void Shortage_MinorStarterShortage_IsCappedAndDeterministic()
        {
            ShortageCivicImpact a = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                4, 2, 300L, EraId.Era1_Medieval);
            ShortageCivicImpact b = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                4, 2, 300L, EraId.Era1_Medieval);
            Assert.Equal(ShortageSeverity.Minor, a.Severity);
            Assert.InRange(a.UnrestDeltaBp, 40, 480);
            Assert.InRange(a.ApprovalDeltaBp, -240, -25);
            Assert.Equal(a.UnrestDeltaBp, b.UnrestDeltaBp);
            Assert.Equal(a.ApprovalDeltaBp, b.ApprovalDeltaBp);
            Assert.Equal(a.Headline, b.Headline);
            Assert.Contains("Supply Bottleneck (Medieval): 4 stalled builds", a.Headline);
            Assert.Contains("Timber/Stone", a.Recommendation);
        }

        [Fact]
        public void Shortage_CriticalShortage_ClampsAtDocumentedBounds()
        {
            ShortageCivicImpact impact = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                int.MaxValue, int.MaxValue, long.MaxValue, EraId.Era4_Contemporary);
            Assert.Equal(ShortageSeverity.Critical, impact.Severity);
            Assert.Equal(CrossDlcFeedbackEngine.MaxUnrestDeltaBp, impact.UnrestDeltaBp);
            Assert.Equal(CrossDlcFeedbackEngine.MinApprovalDeltaBp, impact.ApprovalDeltaBp);
            Assert.Contains("Era 4 Contemporary", CrossDlcFeedbackEngine.FormatEraBadgeText(
                true, impact.Severity == ShortageSeverity.Critical ? EraId.Era4_Contemporary : EraId.Era0_Encampment,
                SettlementLevel.Megacity, 60, 25));
        }

        [Fact]
        public void Shortage_SeverityEscalatesWithDeferredLots()
        {
            ShortageCivicImpact minor = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                3, 1, 100L, EraId.Era2_EarlyIndustrial);
            ShortageCivicImpact severe = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                12, 4, 10000L, EraId.Era2_EarlyIndustrial);
            ShortageCivicImpact critical = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                30, 5, 100000L, EraId.Era2_EarlyIndustrial);
            Assert.Equal(ShortageSeverity.Minor, minor.Severity);
            Assert.Equal(ShortageSeverity.Severe, severe.Severity);
            Assert.Equal(ShortageSeverity.Critical, critical.Severity);
            Assert.True(critical.UnrestDeltaBp > severe.UnrestDeltaBp);
        }

        [Fact]
        public void HeadlineCooldown_SuppressesUnchangedMinorAndRepeats()
        {
            Assert.False(CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                ShortageSeverity.None, ShortageSeverity.Minor, 100000L, 0L, 300000L));
            Assert.True(CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                ShortageSeverity.Minor, ShortageSeverity.Severe, 100000L, 0L, 300000L));
            Assert.False(CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                ShortageSeverity.Severe, ShortageSeverity.Severe, 100001L, 100000L, 300000L));
            Assert.True(CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                ShortageSeverity.Severe, ShortageSeverity.Severe, 400001L, 100000L, 300000L));
            Assert.True(CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                ShortageSeverity.Severe, ShortageSeverity.Critical, 100001L, 100000L, 300000L));
        }

        [Fact]
        public void Governance_StableCity_GrantsBoundedBonus()
        {
            GovernanceMaturityImpact impact = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                8200, 900, EraId.Era3_Mid20th);
            Assert.True(impact.MaturityPressureBp > 0);
            Assert.InRange(impact.MaturityPressureBp, CrossDlcFeedbackEngine.MinMaturityPressureBp,
                CrossDlcFeedbackEngine.MaxMaturityPressureBp);
            Assert.False(impact.HighUnrestGrowthThrottle);
        }

        [Fact]
        public void Governance_HighUnrest_ThrottlesAndDampsGrowth()
        {
            GovernanceMaturityImpact impact = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                3200, 9500, EraId.Era4_Contemporary);
            Assert.True(impact.HighUnrestGrowthThrottle);
            Assert.True(impact.MaturityPressureBp <= -150);
            Assert.InRange(impact.MaturityPressureBp, CrossDlcFeedbackEngine.MinMaturityPressureBp, -150);
        }

        [Fact]
        public void Governance_StarterEra_NeverThrottles()
        {
            GovernanceMaturityImpact impact = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                3000, 5000, EraId.Era0_Encampment);
            Assert.False(impact.HighUnrestGrowthThrottle);
        }

        [Fact]
        public void Governance_ExtremeInputs_Clamped()
        {
            GovernanceMaturityImpact low = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                int.MinValue, int.MaxValue, EraId.Era4_Contemporary);
            GovernanceMaturityImpact high = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                int.MaxValue, int.MinValue, EraId.Era4_Contemporary);
            Assert.Equal(CrossDlcFeedbackEngine.MinMaturityPressureBp, low.MaturityPressureBp);
            Assert.Equal(CrossDlcFeedbackEngine.MaxMaturityPressureBp, high.MaturityPressureBp);
        }

        [Fact]
        public void EraBadge_OffAndOnFormats()
        {
            Assert.Equal("Eras: Off (Contemporary)", CrossDlcFeedbackEngine.FormatEraBadgeText(
                false, EraId.Era1_Medieval, SettlementLevel.Village, 4, 2));
            Assert.Equal("Era 1 Medieval | Village | Cap 4F | Stalled: 2", CrossDlcFeedbackEngine.FormatEraBadgeText(
                true, EraId.Era1_Medieval, SettlementLevel.Village, 4, 2));
        }

        [Fact]
        public void CrossModBus_EraAndGovernanceRoundtripAndClear()
        {
            CrossModBus.ClearCityEraLogistics();
            CrossModBus.ClearCityStatecraftGovernance();
            Assert.False(CrossModBus.GetEraLogisticsSnapshot().HasValue);
            Assert.False(CrossModBus.GetStatecraftGovernanceSnapshot().HasValue);

            var logistics = new EraLogisticsBusSnapshot(
                EraId.Era2_EarlyIndustrial, 7, 3, 12500L, 460, -230,
                ShortageSeverity.Severe, "Supply Bottleneck", "Restore rail freight.",
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var governance = new StatecraftGovernanceBusSnapshot(
                7200, 3100, EraId.Era2_EarlyIndustrial, 180, true,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            CrossModBus.PublishEraLogistics(logistics);
            CrossModBus.PublishStatecraftGovernance(governance);
            EraLogisticsBusSnapshot? gotLogistics = CrossModBus.GetEraLogisticsSnapshot();
            StatecraftGovernanceBusSnapshot? gotGovernance = CrossModBus.GetStatecraftGovernanceSnapshot();
            Assert.True(gotLogistics.HasValue);
            Assert.True(gotGovernance.HasValue);
            Assert.Equal(7, gotLogistics!.Value.DeferredLotCount);
            Assert.Equal(ShortageSeverity.Severe, gotLogistics!.Value.Severity);
            Assert.Equal(7200, gotGovernance!.Value.ApprovalBp);
            Assert.True(gotGovernance!.Value.HighUnrestGrowthThrottle);

            CrossModBus.ClearCityEraLogistics();
            CrossModBus.ClearCityStatecraftGovernance();
            Assert.False(CrossModBus.GetEraLogisticsSnapshot().HasValue);
            Assert.False(CrossModBus.GetStatecraftGovernanceSnapshot().HasValue);
        }

        [Fact]
        public void Warfare_NeutralZeroOp()
        {
            WarfareCivicImpact impact = CrossDlcFeedbackEngine.ComputeWarfareImpact(
                new WarfareBusInput(0, 0L, 0, "Peace", 0L));
            Assert.Equal(0, impact.UnrestDeltaBp);
            Assert.Equal(0, impact.ApprovalDeltaBp);
            Assert.Equal(0L, impact.LogisticsSupplyDrawUnits);
            Assert.Equal(string.Empty, impact.Headline);
        }

        [Fact]
        public void Warfare_TensionBoundedDeltas()
        {
            WarfareCivicImpact impact = CrossDlcFeedbackEngine.ComputeWarfareImpact(
                new WarfareBusInput(3000, 250L, 2000, "Tension", 5L));
            Assert.InRange(impact.UnrestDeltaBp, 0, CrossDlcFeedbackEngine.MaxWarfareUnrestDeltaBp);
            Assert.InRange(impact.ApprovalDeltaBp, CrossDlcFeedbackEngine.MinWarfareApprovalDeltaBp, 0);
            Assert.Equal(250L, impact.LogisticsSupplyDrawUnits);
            Assert.Equal(string.Empty, impact.Headline);
        }

        [Fact]
        public void Warfare_WarMobilizationDeterministicHeadlineAndSaturation()
        {
            WarfareBusInput input = new WarfareBusInput(9000, long.MaxValue, 10000, "War", 7L);
            WarfareCivicImpact a = CrossDlcFeedbackEngine.ComputeWarfareImpact(input);
            WarfareCivicImpact b = CrossDlcFeedbackEngine.ComputeWarfareImpact(input);
            Assert.Equal(CrossDlcFeedbackEngine.MaxWarfareUnrestDeltaBp, a.UnrestDeltaBp);
            Assert.Equal(CrossDlcFeedbackEngine.MinWarfareApprovalDeltaBp, a.ApprovalDeltaBp);
            Assert.Equal(CrossDlcFeedbackEngine.MaxWarfareSupplyDrawUnits, a.LogisticsSupplyDrawUnits);
            Assert.Equal(a.Headline, b.Headline);
            Assert.Contains("War Mobilization: War", a.Headline);
        }

        [Fact]
        public void Warfare_HeadlineCooldownThrottlesRepeats()
        {
            Assert.True(CrossDlcFeedbackEngine.ShouldPublishWarfareHeadline(
                0, 6000, 100000L, 0L, 300000L));
            Assert.False(CrossDlcFeedbackEngine.ShouldPublishWarfareHeadline(
                6000, 6000, 100001L, 100000L, 300000L));
            Assert.True(CrossDlcFeedbackEngine.ShouldPublishWarfareHeadline(
                6000, 6000, 400001L, 100000L, 300000L));
            Assert.False(CrossDlcFeedbackEngine.ShouldPublishWarfareHeadline(
                6000, 4000, 400001L, 100000L, 300000L));
        }

        [Fact]
        public void CrossModBus_CivisWarfareSnapshotIntegration()
        {
            CrossModBus.ClearCityCivisWarfare();
            Assert.Equal("Peace", CrossModBus.GetCivisWarfareSnapshot().DiplomacyState);

            var warfare = new CivisWarfareBusSnapshot(6250, 340L, 4200, "War", 1700000000123L);
            CrossModBus.PublishCivisWarfare(warfare);
            CivisWarfareBusSnapshot read = CrossModBus.GetCivisWarfareSnapshot();
            Assert.Equal(6250, read.ActiveConflictSeverityBp);
            Assert.Equal(340L, read.SupplyDemandUnits);

            // Implicit Shared -> Core projection feeds the pure engine directly.
            WarfareCivicImpact impact = CrossDlcFeedbackEngine.ComputeWarfareImpact(read);
            Assert.InRange(impact.UnrestDeltaBp, 0, CrossDlcFeedbackEngine.MaxWarfareUnrestDeltaBp);
            Assert.Equal(340L, impact.LogisticsSupplyDrawUnits);
            Assert.Contains("War Mobilization: War", impact.Headline);

            CrossModBus.ClearCityCivisWarfare();
            Assert.Equal(0, CrossModBus.GetCivisWarfareSnapshot().ActiveConflictSeverityBp);
        }

        [Fact]
        public void CrossModBus_ExternalCausalAlertClearWhenResolved()
        {
            CrossModBus.ClearExternalCausalAlerts("LogisticsShortage");
            var chain = new CausalChain(
                "logistics.shortage", "Supply Bottleneck", CausalSeverity.Warning,
                "Stalled builds", new[] { "Gate", "Unrest" }, "Restore freight", 500);
            CrossModBus.PublishExternalCausalAlerts("LogisticsShortage", new[] { chain });
            Assert.Contains(CrossModBus.GetExternalCausalAlerts(), c => c.Id == "logistics.shortage");
            CrossModBus.PublishExternalCausalAlerts("LogisticsShortage", Array.Empty<CausalChain>());
            Assert.DoesNotContain(CrossModBus.GetExternalCausalAlerts(), c => c.Id == "logistics.shortage");
        }
    }
}
