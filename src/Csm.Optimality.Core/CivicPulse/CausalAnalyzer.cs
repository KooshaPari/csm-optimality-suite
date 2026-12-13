using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Core.CivicPulse
{
    /// <summary>
    /// Deterministic causal chain analyzer for Mod 2 (CSM: Civic Pulse).
    /// Produces ranked, concise explanations for fiscal drift, inflation surge, approval drop,
    /// unrest escalation, housing affordability squeeze, and unemployment/mobility stalls.
    /// </summary>
    public static class CausalAnalyzer
    {
        public static IReadOnlyList<CausalChain> Analyze(CityMacroInput macro, StatecraftState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            PolicyEffects effects = PolicyCatalog.AggregateEffects(state.ActivePolicyStances);
            var chains = new List<CausalChain>(6);

            // 1. Fiscal Drift & Solvency
            if (macro.DebtToGdpBp >= 7500 || macro.ReservesMinor < 0L || state.CentralBank.CreditRating >= CreditRating.BB)
            {
                CausalSeverity sev =
                    (macro.DebtToGdpBp >= 12000 || state.CentralBank.CreditRating >= CreditRating.B)
                        ? CausalSeverity.Critical
                        : CausalSeverity.Warning;

                int impact = Math.Clamp((macro.DebtToGdpBp / 2) + (macro.ReservesMinor < 0L ? 1500 : 0), 1000, 10000);
                string root = macro.ReservesMinor < 0L
                    ? "Negative municipal reserves compounding sovereign debt burden"
                    : $"Elevated debt-to-GDP ({FormatBp(macro.DebtToGdpBp)}) pushing bond spreads higher";

                var steps = new List<string>
                {
                    $"Debt-to-GDP reached {FormatBp(macro.DebtToGdpBp)} with credit rating {state.CentralBank.CreditRating}.",
                    $"Bond spread surcharge adds +{FormatBp(CentralBankState.GetBondSpreadBp(state.CentralBank.CreditRating))} to borrowing costs."
                };
                if (effects.UpkeepPerCapitaMinor > 250L)
                {
                    steps.Add($"Active policy upkeep ({effects.UpkeepPerCapitaMinor} cents/citizen/mo) widens monthly fiscal outlays.");
                }

                chains.Add(new CausalChain(
                    id: "causal_fiscal_drift",
                    title: "Fiscal Drift & Sovereign Credit Stress",
                    severity: sev,
                    rootCause: root,
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: "Trim high-upkeep policies, raise revenue via LVT or progressive brackets, or halt deficit borrowing.",
                    impactScoreBp: impact));
            }

            // 2. Inflation Surge
            if (state.CentralBank.AnnualizedInflationBp >= 500)
            {
                bool printingDriven = state.CentralBank.MonthlyMoneyPrintMinor > 0L || state.CentralBank.CumulativePrintedMinor > 0L;
                bool phillipsDriven = macro.UnemploymentBp < 600;

                CausalSeverity sev = state.CentralBank.AnnualizedInflationBp >= 900
                    ? CausalSeverity.Critical
                    : CausalSeverity.Warning;

                string root;
                if (printingDriven)
                {
                    root = "Central Bank monetary expansion injecting excess liquidity into the city economy";
                }
                else if (phillipsDriven)
                {
                    root = $"Overheated labor market ({FormatBp(macro.UnemploymentBp)} unemployment < 6.00% Phillips threshold)";
                }
                else
                {
                    root = "Accommodative policy rate and pro-inflationary municipal policies";
                }

                var steps = new List<string>
                {
                    $"Annualized inflation climbed to {FormatBp(state.CentralBank.AnnualizedInflationBp)} (policy rate {FormatBp(state.CentralBank.PolicyRateBp)})."
                };
                if (printingDriven)
                {
                    steps.Add($"Money printing adds direct liquidity pressure (cumulative printed: {state.CentralBank.CumulativePrintedMinor} minor units).");
                }

                if (phillipsDriven)
                {
                    steps.Add($"Tight unemployment ({FormatBp(macro.UnemploymentBp)}) drives wage-push Phillips-curve inflation.");
                }

                steps.Add($"Inflation erodes citizen approval by {FormatSignedBp(state.Approval.InflationFactorBp)} and raises unrest pressure.");

                chains.Add(new CausalChain(
                    id: "causal_inflation_surge",
                    title: "Inflation Surge",
                    severity: sev,
                    rootCause: root,
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: "Halt money printing, raise the Central Bank policy rate, or enact supply-expanding zoning and free-trade policies.",
                    impactScoreBp: Math.Clamp(state.CentralBank.AnnualizedInflationBp * 8, 1000, 10000)));
            }

            // 3. Approval Drop
            if (state.Approval.TotalApprovalBp < 4500)
            {
                IReadOnlyList<ApprovalFactor> factors = state.Approval.GetNamedFactors();
                ApprovalFactor worst1 = factors[0];
                ApprovalFactor worst2 = factors[1];
                if (worst2.DeltaBp < worst1.DeltaBp)
                {
                    ApprovalFactor tmp = worst1;
                    worst1 = worst2;
                    worst2 = tmp;
                }

                for (int i = 2; i < factors.Count; i++)
                {
                    if (factors[i].DeltaBp < worst1.DeltaBp)
                    {
                        worst2 = worst1;
                        worst1 = factors[i];
                    }
                    else if (factors[i].DeltaBp < worst2.DeltaBp)
                    {
                        worst2 = factors[i];
                    }
                }

                CausalSeverity sev = state.Approval.TotalApprovalBp < 3000
                    ? CausalSeverity.Critical
                    : CausalSeverity.Warning;

                var steps = new List<string>
                {
                    $"Overall approval dropped to {FormatBp(state.Approval.TotalApprovalBp)}.",
                    $"Primary drag: {worst1.Name} ({FormatSignedBp(worst1.DeltaBp)}); secondary drag: {worst2.Name} ({FormatSignedBp(worst2.DeltaBp)}).",
                    "Low approval increases incumbency penalty in upcoming elections and feeds civic unrest."
                };

                chains.Add(new CausalChain(
                    id: "causal_approval_drop",
                    title: "Public Approval Erosion",
                    severity: sev,
                    rootCause: $"Severe voter dissatisfaction driven by {worst1.Name} and {worst2.Name}",
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: $"Address {worst1.Name} directly and avoid stacking rapid policy shocks.",
                    impactScoreBp: Math.Clamp((5000 - state.Approval.TotalApprovalBp) * 2, 1000, 10000)));
            }

            // 4. Unrest Escalation
            if (state.UnrestLevel >= UnrestLevel.Protest)
            {
                CausalSeverity sev = state.UnrestLevel >= UnrestLevel.Strike
                    ? CausalSeverity.Critical
                    : CausalSeverity.Warning;

                var steps = new List<string>
                {
                    $"Civic unrest escalated to {state.UnrestLevel} (index {FormatBp(state.UnrestScoreBp)}).",
                    $"Compounding stressors: approval {FormatBp(state.Approval.TotalApprovalBp)}, Gini {FormatBp(state.GiniBp)}, inflation {FormatBp(state.CentralBank.AnnualizedInflationBp)}.",
                    "Active protests/strikes/riots directly reduce tax collection, productivity, and creditworthiness."
                };

                chains.Add(new CausalChain(
                    id: "causal_unrest_escalation",
                    title: $"Civil Unrest Escalation ({state.UnrestLevel})",
                    severity: sev,
                    rootCause: "Sustained low approval and socioeconomic strain overwhelming civic stability",
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: "Stabilize prices and housing affordability, invest in QoL/community policing, and relieve regressive tax burdens.",
                    impactScoreBp: Math.Clamp(state.UnrestScoreBp, 2000, 10000)));
            }

            // 5. Housing Affordability Squeeze
            if (macro.RentAffordabilityBp < 4500)
            {
                CausalSeverity sev = macro.RentAffordabilityBp < 2800
                    ? CausalSeverity.Critical
                    : CausalSeverity.Warning;

                var steps = new List<string>
                {
                    $"Rent affordability fell to {FormatBp(macro.RentAffordabilityBp)}.",
                    $"Housing cost stress reduces approval by {FormatSignedBp(state.Approval.HousingAffordabilityFactorBp)} and lifts monthly unrest pressure.",
                    "Restrictive zoning or uncontrolled vacancy amplifies land-value pressure on working households."
                };

                chains.Add(new CausalChain(
                    id: "causal_housing_squeeze",
                    title: "Housing Affordability Squeeze",
                    severity: sev,
                    rootCause: "Housing supply lagging residential demand and rent pressure",
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: "Enact By-Right Upzoning, Split-Rate LVT, Vienna-Model Social Housing, or targeted Rent Control districts.",
                    impactScoreBp: Math.Clamp((5500 - macro.RentAffordabilityBp) * 2, 1000, 10000)));
            }

            // 6. Unemployment & Social Mobility Stall
            if (macro.UnemploymentBp >= 800 || effects.SocialMobilityBp <= -300 || state.GiniBp >= 4800)
            {
                CausalSeverity sev = (macro.UnemploymentBp >= 1300 || state.GiniBp >= 6000)
                    ? CausalSeverity.Critical
                    : CausalSeverity.Watch;

                var steps = new List<string>
                {
                    $"Unemployment is {FormatBp(macro.UnemploymentBp)} with Gini inequality at {FormatBp(state.GiniBp)}.",
                    $"Policy social-mobility modifier stands at {FormatSignedBp(effects.SocialMobilityBp)}.",
                    "Persistent joblessness and rigid class stratification polarize voter blocs and depress long-run tax base."
                };

                chains.Add(new CausalChain(
                    id: "causal_labor_mobility_stall",
                    title: "Unemployment & Social Mobility Stall",
                    severity: sev,
                    rootCause: macro.UnemploymentBp >= 800
                        ? "Weak labor absorption leaving residents underemployed"
                        : "Widening income inequality and blocked upward mobility",
                    chainSteps: steps.AsReadOnly(),
                    suggestedAction: "Support STEM/apprenticeship pipelines, cut punitive business frictions, or expand mobility-enhancing welfare/education.",
                    impactScoreBp: Math.Clamp((macro.UnemploymentBp * 4) + Math.Max(0, state.GiniBp - 3500), 800, 10000)));
            }

            // Deterministic ranking: Severity desc -> ImpactScoreBp desc -> Id ordinal asc
            chains.Sort((a, b) =>
            {
                int cmp = b.Severity.CompareTo(a.Severity);
                if (cmp != 0) return cmp;
                cmp = b.ImpactScoreBp.CompareTo(a.ImpactScoreBp);
                if (cmp != 0) return cmp;
                return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });

            return chains.AsReadOnly();
        }

        private static string FormatBp(int bp)
        {
            return $"{bp / 100}.{Math.Abs(bp % 100):D2}%";
        }

        private static string FormatSignedBp(int bp)
        {
            string sign = bp >= 0 ? "+" : "-";
            int abs = Math.Abs(bp);
            return $"{sign}{abs / 100}.{abs % 100:D2}%";
        }
    }
}
