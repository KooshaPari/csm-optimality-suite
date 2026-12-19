using System;
using Csm.Optimality.Core.Eras;

namespace Csm.Optimality.Core.CrossDlc
{
    /// <summary>Severity bucket shared by DLC 1 shortage telemetry and DLC 2 civic impact.</summary>
    public enum ShortageSeverity
    {
        None = 0,
        Minor = 1,
        Severe = 2,
        Critical = 3
    }

    /// <summary>Immutable DLC 1 -&gt; DLC 2 causal impact result (basis points).</summary>
    public readonly struct ShortageCivicImpact
    {
        public int UnrestDeltaBp { get; }
        public int ApprovalDeltaBp { get; }
        public ShortageSeverity Severity { get; }
        public string Headline { get; }
        public string Recommendation { get; }

        public ShortageCivicImpact(
            int unrestDeltaBp,
            int approvalDeltaBp,
            ShortageSeverity severity,
            string headline,
            string recommendation)
        {
            UnrestDeltaBp = unrestDeltaBp;
            ApprovalDeltaBp = approvalDeltaBp;
            Severity = severity;
            Headline = headline ?? string.Empty;
            Recommendation = recommendation ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure-Core mirror of the shared CivisWarfareBusSnapshot. Core stays Unity/Shared-free; the
    /// Shared bus struct exposes an implicit conversion to this type so consumers can call
    /// ComputeWarfareImpact(CrossModBus.GetCivisWarfareSnapshot()) directly.
    /// </summary>
    public readonly struct WarfareBusInput
    {
        public int ActiveConflictSeverityBp { get; }
        public long SupplyDemandUnits { get; }
        public int MobilizedRatioBp { get; }
        public string DiplomacyState { get; }
        public long UpdatedAtUnixMs { get; }

        public WarfareBusInput(
            int activeConflictSeverityBp,
            long supplyDemandUnits,
            int mobilizedRatioBp,
            string diplomacyState,
            long updatedAtUnixMs)
        {
            ActiveConflictSeverityBp = Math.Min(10000, Math.Max(0, activeConflictSeverityBp));
            SupplyDemandUnits = supplyDemandUnits;
            MobilizedRatioBp = Math.Min(10000, Math.Max(0, mobilizedRatioBp));
            DiplomacyState = string.IsNullOrEmpty(diplomacyState) ? "Peace" : diplomacyState;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }

        public static WarfareBusInput Neutral => new WarfareBusInput(0, 0L, 0, "Peace", 0L);
    }

    /// <summary>Immutable Civis warfare -&gt; DLC 1/2 causal impact result.</summary>
    public readonly struct WarfareCivicImpact
    {
        public int UnrestDeltaBp { get; }
        public int ApprovalDeltaBp { get; }
        public long LogisticsSupplyDrawUnits { get; }
        public string Headline { get; }

        public WarfareCivicImpact(
            int unrestDeltaBp,
            int approvalDeltaBp,
            long logisticsSupplyDrawUnits,
            string headline)
        {
            UnrestDeltaBp = unrestDeltaBp;
            ApprovalDeltaBp = approvalDeltaBp;
            LogisticsSupplyDrawUnits = logisticsSupplyDrawUnits;
            Headline = headline ?? string.Empty;
        }

        public static WarfareCivicImpact Zero => new WarfareCivicImpact(0, 0, 0L, string.Empty);
    }

    /// <summary>Immutable DLC 2 -&gt; DLC 3 governance maturity result.</summary>
    public readonly struct GovernanceMaturityImpact
    {
        public int MaturityPressureBp { get; }
        public bool HighUnrestGrowthThrottle { get; }

        public GovernanceMaturityImpact(int maturityPressureBp, bool highUnrestGrowthThrottle)
        {
            MaturityPressureBp = maturityPressureBp;
            HighUnrestGrowthThrottle = highUnrestGrowthThrottle;
        }
    }

    /// <summary>
    /// Pure deterministic bidirectional feedback core linking DLC 1 construction/material gates,
    /// Civis warfare/diplomacy pressure, DLC 2 Statecraft unrest/approval, and DLC 3 district maturity growth.
    /// No Unity dependency; targets net8.0 + netstandard2.1 with C# 9 language rules.
    /// </summary>
    public static class CrossDlcFeedbackEngine
    {
        public const int MaxUnrestDeltaBp = 1200;
        public const int MinApprovalDeltaBp = -800;
        public const int MinMaturityPressureBp = -600;
        public const int MaxMaturityPressureBp = 300;
        public const int CriticalUnrestThresholdBp = 7500;
        public const int MaxWarfareUnrestDeltaBp = 900;
        public const int MinWarfareApprovalDeltaBp = -600;
        public const long MaxWarfareSupplyDrawUnits = 500000L;
        public const int WarMobilizationHeadlineThresholdBp = 5000;

        /// <summary>
        /// DLC 1 -&gt; DLC 2. Converts stalled builds / material deficits into bounded civic impact
        /// with a deterministic headline and recommendation. Higher eras amplify unrest slightly
        /// (more complex supply chains), but starter shortages stay Minor to protect bootstraps.
        /// </summary>
        public static ShortageCivicImpact ComputeShortageCivicImpact(
            int deferredLotCount,
            int activeShortageGoodsCount,
            long deficitUnits,
            EraId activeEra)
        {
            int lots = Math.Max(0, deferredLotCount);
            int goods = Math.Max(0, activeShortageGoodsCount);
            long deficit = Math.Max(0L, deficitUnits);
            int era = (int)EraProgressionEngine.ClampEra((int)activeEra);

            if (lots == 0 || (goods == 0 && deficit == 0L))
            {
                return new ShortageCivicImpact(0, 0, ShortageSeverity.None, string.Empty, string.Empty);
            }

            // Bounded score: stalled lots dominate, with a smaller log-scaled deficit/goods term.
            long deficitTerm = deficit > 0L ? Math.Min(12L, (long)Math.Floor(Math.Log10(deficit + 1.0))) : 0L;
            long rawLong = (long)Math.Min(lots, 100000) * 90L + (long)Math.Min(goods, 100000) * 55L + deficitTerm * 35L + (long)era * 15L;
            if (lots <= EraProgressionEngine.StarterBootstrapLotCount && goods <= 2)
            {
                rawLong = Math.Min(rawLong, 480L);
            }

            ShortageSeverity severity = rawLong >= 2000
                ? ShortageSeverity.Critical
                : (rawLong >= 650 ? ShortageSeverity.Severe : ShortageSeverity.Minor);

            int unrestCap = severity == ShortageSeverity.Critical ? MaxUnrestDeltaBp : (severity == ShortageSeverity.Severe ? 900 : 480);
            int unrest = Clamp((int)Math.Min(rawLong, int.MaxValue), 40, unrestCap);
            int approval = -Clamp((int)Math.Min(rawLong / 2L, int.MaxValue), 25, -MinApprovalDeltaBp);
            string eraName = GetEraDisplayName((EraId)era);
            string headline = $"Supply Bottleneck ({eraName}): {lots} stalled builds, {goods} short goods";
            string recommendation = severity == ShortageSeverity.Minor
                ? $"Route starter Timber/Stone to {lots} deferred lot(s) before expanding."
                : $"Restore {goods} bottlenecked material chain(s) ({deficit} units) via Outside Connections freight.";
            return new ShortageCivicImpact(unrest, approval, severity, headline, recommendation);
        }

        /// <summary>
        /// Civis warfare -&gt; DLC 1/2. Converts active conflict severity, supply-demand pressure and
        /// mobilization ratio into bounded unrest/approval deltas and a bounded logistics supply draw.
        /// Peace with zero demand is a strict no-op; a zero-severity nonzero-demand state is treated as
        /// tension for supply while keeping civic deltas zero. All bounds are deterministic and clamped.
        /// </summary>
        public static WarfareCivicImpact ComputeWarfareImpact(WarfareBusInput warfare)
        {
            int severity = Clamp(warfare.ActiveConflictSeverityBp, 0, 10000);
            int mobilized = Clamp(warfare.MobilizedRatioBp, 0, 10000);
            long demand = Math.Max(0L, warfare.SupplyDemandUnits);
            string diplomacy = string.IsNullOrEmpty(warfare.DiplomacyState) ? "Peace" : warfare.DiplomacyState;

            if (severity == 0 && demand == 0L)
            {
                return WarfareCivicImpact.Zero;
            }

            // Unified pressure: severity dominates, supply pressure adds a bounded log-scaled term,
            // mobilization contributes a smaller amplification. Deterministic across frameworks.
            long supplyTerm = demand > 0L ? Math.Min(1000L, (long)Math.Floor(Math.Log10(demand + 1.0)) * 100L) : 0L;
            long raw = (long)severity + supplyTerm + (long)mobilized / 20L;

            int unrest = Clamp((int)Math.Min(raw, int.MaxValue), 0, MaxWarfareUnrestDeltaBp);
            int approval = -Clamp((int)Math.Min(raw / 2L, int.MaxValue), 0, -MinWarfareApprovalDeltaBp);
            long draw = demand > 0L
                ? Math.Min(MaxWarfareSupplyDrawUnits, demand)
                : Math.Min(MaxWarfareSupplyDrawUnits, (long)severity * 50L + (long)mobilized * 10L);

            string headline = severity >= WarMobilizationHeadlineThresholdBp
                ? $"War Mobilization: {diplomacy} - severity {severity / 100}% consumes {draw} supply units."
                : string.Empty;
            return new WarfareCivicImpact(unrest, approval, draw, headline);
        }

        /// <summary>Convenience overload for the shared bus snapshot shape.</summary>
        public static WarfareCivicImpact ComputeWarfareImpact(
            int activeConflictSeverityBp,
            long supplyDemandUnits,
            int mobilizedRatioBp,
            string diplomacyState) => ComputeWarfareImpact(new WarfareBusInput(
                activeConflictSeverityBp, supplyDemandUnits, mobilizedRatioBp, diplomacyState, 0L));

        /// <summary>
        /// DLC 2 -&gt; DLC 3. High unrest throttles fast upzoning pressure; stable civic life gives a
        /// bounded maturity bonus. Starter-level unrest never triggers the growth throttle.
        /// </summary>
        public static GovernanceMaturityImpact ComputeGovernanceMaturityImpact(
            int approvalBp,
            int unrestScoreBp,
            EraId activeEra)
        {
            int approval = Clamp(approvalBp, -10000, 10000);
            int unrest = Clamp(unrestScoreBp, 0, 10000);
            int era = (int)EraProgressionEngine.ClampEra((int)activeEra);

            int pressure = ((approval - 5000) / 16) - (unrest / 30);
            pressure = Clamp(pressure, MinMaturityPressureBp, MaxMaturityPressureBp);

            bool throttle = unrest >= CriticalUnrestThresholdBp && approval < 4500;
            if (throttle)
            {
                pressure = Math.Min(pressure, -150);
            }

            // Era0/Era1 starter settlements remain stable even if approval dips slightly.
            if (era <= 1 && unrest < CriticalUnrestThresholdBp + 1500)
            {
                throttle = false;
            }

            return new GovernanceMaturityImpact(pressure, throttle);
        }

        /// <summary>
        /// Compact single-line era/gate readout for native inspectors and settings panels.
        /// </summary>
        public static string FormatEraBadgeText(
            bool erasEnabled,
            EraId era,
            SettlementLevel level,
            int maxFloors,
            int deferredLots)
        {
            if (!erasEnabled)
            {
                return "Eras: Off (Contemporary)";
            }

            int floors = Math.Max(1, maxFloors);
            int stalled = Math.Max(0, deferredLots);
            return $"Era {(int)EraProgressionEngine.ClampEra((int)era)} {GetEraDisplayName(era)} | {level} | Cap {floors}F | Stalled: {stalled}";
        }

        /// <summary>
        /// True when a severity transition crosses Minor -&gt; Severe/Critical. Used by DLC 2 to
        /// cooldown-throttle causal news so unchanged months never spam the player.
        /// </summary>
        public static bool ShouldPublishSeverityHeadline(
            ShortageSeverity previous,
            ShortageSeverity current,
            long nowUnixMs,
            long lastPublishedUnixMs,
            long cooldownMs)
        {
            if (current < ShortageSeverity.Severe)
            {
                return false;
            }

            bool escalated = current > previous;
            bool cooldownExpired = lastPublishedUnixMs <= 0L ||
                                   nowUnixMs - lastPublishedUnixMs >= Math.Max(0L, cooldownMs);
            return escalated || cooldownExpired;
        }

        /// <summary>
        /// Cooldown-throttled causal headline gate for Civis warfare mobilization. Only active
        /// conflicts at or above the mobilization threshold publish, and only on escalation or
        /// after the cooldown window elapses.
        /// </summary>
        public static bool ShouldPublishWarfareHeadline(
            int previousSeverityBp,
            int currentSeverityBp,
            long nowUnixMs,
            long lastPublishedUnixMs,
            long cooldownMs)
        {
            if (currentSeverityBp < WarMobilizationHeadlineThresholdBp)
            {
                return false;
            }

            bool escalated = currentSeverityBp > previousSeverityBp;
            bool cooldownExpired = lastPublishedUnixMs <= 0L ||
                                   nowUnixMs - lastPublishedUnixMs >= Math.Max(0L, cooldownMs);
            return escalated || cooldownExpired;
        }

        public static string GetEraDisplayName(EraId era)
        {
            switch (EraProgressionEngine.ClampEra((int)era))
            {
                case EraId.Era0_Encampment: return "Encampment";
                case EraId.Era1_Medieval: return "Medieval";
                case EraId.Era2_EarlyIndustrial: return "EarlyIndustrial";
                case EraId.Era3_Mid20th: return "Mid20th";
                case EraId.Era4_Contemporary:
                default: return "Contemporary";
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
