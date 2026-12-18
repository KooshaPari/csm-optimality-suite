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
    /// DLC 2 Statecraft unrest/approval, and DLC 3 district maturity growth. No Unity dependency;
    /// targets net8.0 + netstandard2.1 with C# 9 language rules.
    /// </summary>
    public static class CrossDlcFeedbackEngine
    {
        public const int MaxUnrestDeltaBp = 1200;
        public const int MinApprovalDeltaBp = -800;
        public const int MinMaturityPressureBp = -600;
        public const int MaxMaturityPressureBp = 300;
        public const int CriticalUnrestThresholdBp = 7500;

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
