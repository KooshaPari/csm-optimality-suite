using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.Statecraft
{
    /// <summary>
    /// Deterministic monthly civic-political simulation engine for Mod 1 (CSM: Statecraft).
    /// Zero Unity references; pure integer fixed-point math (floats used solely for 2D district polygons).
    /// </summary>
    public sealed class StatecraftEngine
    {
        private const ulong DomainCitizenVoice = 0x53544154_564F4943UL; // "STATVOIC"
        private const int MaxRecentNewsHistory = 32;
        private const int PhillipsFullEmploymentThresholdBp = 600; // 6.00% unemployment

        public StatecraftState State { get; }

        public StatecraftEngine(ulong worldSeed = 1UL)
        {
            State = new StatecraftState
            {
                WorldSeed = worldSeed
            };

            // Initialize all 36 policies at neutral baseline stance 0.
            IReadOnlyList<PolicyDefinition> all = PolicyCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                State.ActivePolicyStances[all[i].Id] = 0;
            }

            RecalculateCompassAndRegime();
            RefreshParliament();
        }

        public bool TryAddOrUpdateCustomPolicy(CustomPolicySpec spec, out string? error)
        {
            if (!CustomPolicyCreator.TryValidate(spec, out error))
            {
                return false;
            }

            for (int i = 0; i < State.CustomPolicies.Count; i++)
            {
                if (string.Equals(State.CustomPolicies[i].Id, spec.Id, StringComparison.Ordinal))
                {
                    State.CustomPolicies[i] = spec;
                    RecalculateCompassAndRegime();
                    RefreshParliament();
                    return true;
                }
            }

            if (State.CustomPolicies.Count >= CustomPolicyCreator.MaxCustomPolicies)
            {
                error = $"Maximum of {CustomPolicyCreator.MaxCustomPolicies} custom policies reached.";
                return false;
            }

            State.CustomPolicies.Add(spec);
            State.PolicyShockCooldownMonths = Math.Min(12, State.PolicyShockCooldownMonths + 2);
            State.PolicyShockBp = Math.Min(1500, State.PolicyShockBp + 150);
            RecalculateCompassAndRegime();
            RefreshParliament();

            RecordNews(new NewsEvent(
                id: $"custom_policy:{spec.Id}:m{State.LastMonthIndex}",
                category: NewsEventCategory.CustomPolicyEnacted,
                monthIndex: State.LastMonthIndex,
                year: State.LastYear,
                title: $"Capitol Law Enacted: {spec.Name}",
                body: $"Custom law passed with {CustomPolicyCreator.GetBenefitLabel(spec.PrimaryBenefit)} (+{FormatBpPercent(spec.PrimaryBenefitBp)}) balanced by {CustomPolicyCreator.GetCostLabel(spec.CostLever)} ({FormatBpPercent(spec.CostMagnitudeBp)})."));

            error = null;
            return true;
        }

        public bool RemoveCustomPolicy(string policyId)
        {
            if (string.IsNullOrEmpty(policyId)) return false;

            for (int i = 0; i < State.CustomPolicies.Count; i++)
            {
                if (string.Equals(State.CustomPolicies[i].Id, policyId, StringComparison.Ordinal))
                {
                    State.CustomPolicies.RemoveAt(i);
                    RecalculateCompassAndRegime();
                    RefreshParliament();
                    return true;
                }
            }

            return false;
        }

        public bool SetCustomPolicyEnabled(string policyId, bool enabled)
        {
            if (string.IsNullOrEmpty(policyId)) return false;

            for (int i = 0; i < State.CustomPolicies.Count; i++)
            {
                if (string.Equals(State.CustomPolicies[i].Id, policyId, StringComparison.Ordinal))
                {
                    if (State.CustomPolicies[i].Enabled == enabled)
                    {
                        return true;
                    }

                    State.CustomPolicies[i].Enabled = enabled;
                    RecalculateCompassAndRegime();
                    RefreshParliament();
                    return true;
                }
            }

            return false;
        }

        public PolicySupportPreview PreviewPolicySupport(string policyId, int stanceIndex)
        {
            if (!PolicyCatalog.TryGetById(policyId, out PolicyDefinition? def) ||
                def == null ||
                stanceIndex < 0 ||
                stanceIndex >= def.Stances.Count)
            {
                return new PolicySupportPreview(0, 0, CoalitionParliament.TotalSeats, false, "Invalid policy or stance.");
            }

            return CoalitionParliament.PreviewPolicySupport(State.Parliament, def.Stances[stanceIndex].Effects, State.IsAutocracy);
        }

        public PolicySupportPreview PreviewCustomPolicySupport(CustomPolicySpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            bool wasEnabled = spec.Enabled;
            spec.Enabled = true;
            PolicyEffects fx = spec.ComputeEffects();
            spec.Enabled = wasEnabled;
            return CoalitionParliament.PreviewPolicySupport(State.Parliament, fx, State.IsAutocracy);
        }

        public NewsEvent? CallSnapElection(CityMacroInput input)
        {
            if (State.IsAutocracy)
            {
                return null;
            }

            State.LastMonthIndex = input.MonthIndex;
            State.LastYear = input.Year;
            State.SnapElectionsCalled++;
            NewsEvent electionNews = RunElection(input, isSnapElection: true, reason: "Snap Election");
            RecordNews(electionNews);
            RefreshParliament();
            return electionNews;
        }

        public void SetCentralBankPolicyRate(int policyRateBp)
        {
            State.CentralBank.PolicyRateBp = Math.Clamp(policyRateBp, 0, 2500);
        }

        public void SetMonthlyMoneyPrint(long monthlyPrintMinor)
        {
            State.CentralBank.MonthlyMoneyPrintMinor = Math.Max(0L, monthlyPrintMinor);
        }

        public void AddOrReplaceDistrict(DistrictDefinition district)
        {
            if (district == null) throw new ArgumentNullException(nameof(district));

            for (int i = 0; i < State.Districts.Count; i++)
            {
                if (string.Equals(State.Districts[i].Id, district.Id, StringComparison.Ordinal))
                {
                    State.Districts[i] = district;
                    return;
                }
            }

            State.Districts.Add(district);
        }

        public bool RemoveDistrict(string districtId)
        {
            if (string.IsNullOrEmpty(districtId)) return false;

            for (int i = 0; i < State.Districts.Count; i++)
            {
                if (string.Equals(State.Districts[i].Id, districtId, StringComparison.Ordinal))
                {
                    State.Districts.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public PolicyEnactResult EnactPolicy(string policyId, int stanceIndex)
        {
            if (!PolicyCatalog.TryGetById(policyId, out PolicyDefinition? definition) || definition == null)
            {
                return new PolicyEnactResult(
                    success: false,
                    changed: false,
                    error: $"Unknown policy id '{policyId}'.",
                    generatedEvent: null,
                    newGovernmentType: State.Compass.GovernmentType);
            }

            if (stanceIndex < 0 || stanceIndex >= definition.Stances.Count)
            {
                return new PolicyEnactResult(
                    success: false,
                    changed: false,
                    error: $"Stance index {stanceIndex} out of range for policy '{policyId}'.",
                    generatedEvent: null,
                    newGovernmentType: State.Compass.GovernmentType);
            }

            int previousStance = State.GetPolicyStance(policyId);
            if (previousStance == stanceIndex)
            {
                return new PolicyEnactResult(
                    success: true,
                    changed: false,
                    error: null,
                    generatedEvent: null,
                    newGovernmentType: State.Compass.GovernmentType);
            }

            GovernmentType previousGov = State.Compass.GovernmentType;
            State.ActivePolicyStances[policyId] = stanceIndex;
            State.PolicyShockCooldownMonths = Math.Min(12, State.PolicyShockCooldownMonths + 3);
            State.PolicyShockBp = Math.Min(1500, State.PolicyShockBp + 250);

            RecalculateCompassAndRegime();

            PolicyStance stance = definition.Stances[stanceIndex];
            var news = new NewsEvent(
                id: $"policy:{policyId}:{stanceIndex}:m{State.LastMonthIndex}",
                category: NewsEventCategory.PolicyEnacted,
                monthIndex: State.LastMonthIndex,
                year: State.LastYear,
                title: $"Policy Enacted: {definition.Name} — {stance.Name}",
                body: $"{stance.Summary} (Political alignment: {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)}.)");

            RecordNews(news);

            if (State.Compass.GovernmentType != previousGov)
            {
                RecordNews(new NewsEvent(
                    id: $"gov:{State.Compass.GovernmentType}:m{State.LastMonthIndex}",
                    category: NewsEventCategory.GovernmentShifted,
                    monthIndex: State.LastMonthIndex,
                    year: State.LastYear,
                    title: $"Regime Shift: {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)}",
                    body: $"Cumulative policy reforms have shifted governance from {PoliticalCompass.GetDisplayName(previousGov)} to {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)}."));
            }

            return new PolicyEnactResult(
                success: true,
                changed: true,
                error: null,
                generatedEvent: news,
                newGovernmentType: State.Compass.GovernmentType);
        }

        public StatecraftTickResult StepMonth(CityMacroInput input)
        {
            State.LastMonthIndex = input.MonthIndex;
            State.LastYear = input.Year;

            var tickNews = new List<NewsEvent>();

            // 1. Aggregate all active policy effects (36 core + enabled custom laws) & update 2D political compass
            PolicyEffects effects = AggregateAllPolicyEffects();
            GovernmentType priorGov = State.Compass.GovernmentType;
            RecalculateCompassAndRegime(effects);

            if (State.Compass.GovernmentType != priorGov)
            {
                AddTickNews(tickNews, new NewsEvent(
                    id: $"gov:{State.Compass.GovernmentType}:m{input.MonthIndex}",
                    category: NewsEventCategory.GovernmentShifted,
                    monthIndex: input.MonthIndex,
                    year: input.Year,
                    title: $"Governance Shift: {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)}",
                    body: $"City governance transitioned to {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)}."));
            }

            // 2. Decay policy shock & post-election no-confidence honeymoon cooldown
            if (State.NoConfidenceCooldownMonths > 0)
            {
                State.NoConfidenceCooldownMonths--;
            }
            // 2b. Decay policy shock cooldown
            if (State.PolicyShockCooldownMonths > 0)
            {
                State.PolicyShockCooldownMonths--;
            }

            if (State.PolicyShockBp > 0)
            {
                State.PolicyShockBp = Math.Max(0, State.PolicyShockBp - 85);
            }

            // 3. Compute exact integer Gini coefficient from LC/MC/UC class distribution + policy equity adjustments
            State.GiniBp = ComputeGiniBp(input.LowClassCount, input.MiddleClassCount, input.UpperClassCount, effects);

            // 4. Update Central Bank inflation (Phillips curve + money printing + policy rate + policy catalog)
            long printedThisMonth = State.CentralBank.MonthlyMoneyPrintMinor;
            if (printedThisMonth > 0L)
            {
                State.CentralBank.CumulativePrintedMinor += printedThisMonth;
            }

            State.CentralBank.AnnualizedInflationBp = ComputeNextInflationBp(input, effects, printedThisMonth);

            // 5. Update 5-bloc electorate shares (exact sum == 10_000 bp)
            State.VoterBlocs = ComputeVoterBlocs(input, State.Compass, State.GiniBp);

            // 6. Compute 8-factor ApprovalBreakdown with exact conservation
            State.Approval = ComputeApprovalBreakdown(input, effects, State.CentralBank.AnnualizedInflationBp, State.GiniBp, State.VoterBlocs, State.Compass, State.PolicyShockBp, State.UnrestLevel);

            // 7. Update unrest escalation / de-escalation and emit news on level transition
            UnrestLevel priorUnrest = State.UnrestLevel;
            UpdateUnrest(input, effects, State.Approval.TotalApprovalBp, State.CentralBank.AnnualizedInflationBp, State.GiniBp, State.IsAutocracy);
            if (State.UnrestLevel != priorUnrest)
            {
                bool escalated = State.UnrestLevel > priorUnrest;
                AddTickNews(tickNews, new NewsEvent(
                    id: $"unrest:{State.UnrestLevel}:m{input.MonthIndex}",
                    category: NewsEventCategory.UnrestChanged,
                    monthIndex: input.MonthIndex,
                    year: input.Year,
                    title: escalated
                        ? $"Civic Unrest Escalates to {State.UnrestLevel}"
                        : $"Civic Tensions Ease to {State.UnrestLevel}",
                    body: $"Unrest index moved to {FormatBpPercent(State.UnrestScoreBp)} with approval at {FormatBpPercent(State.Approval.TotalApprovalBp)}."));
            }

            // 8. Update Credit Rating (AAA..D) and emit news on upgrade/downgrade
            CreditRating priorRating = State.CentralBank.CreditRating;
            State.CentralBank.CreditRating = ComputeCreditRating(input, State.CentralBank, State.UnrestLevel);
            if (State.CentralBank.CreditRating != priorRating)
            {
                bool downgraded = State.CentralBank.CreditRating > priorRating;
                AddTickNews(tickNews, new NewsEvent(
                    id: $"credit:{State.CentralBank.CreditRating}:m{input.MonthIndex}",
                    category: NewsEventCategory.CreditRatingChanged,
                    monthIndex: input.MonthIndex,
                    year: input.Year,
                    title: downgraded
                        ? $"Credit Downgrade: Municipal Bonds Cut to {State.CentralBank.CreditRating}"
                        : $"Credit Upgrade: Municipal Bonds Raised to {State.CentralBank.CreditRating}",
                    body: $"Debt-to-GDP stands at {FormatBpPercent(input.DebtToGdpBp)} with inflation at {FormatBpPercent(State.CentralBank.AnnualizedInflationBp)}."));
            }

            // 9. Update Coalition Parliament, check Vote of No Confidence, and advance election cycle
            RefreshParliament();
            if (State.IsAutocracy)
            {
                State.RulingCoalition = RulingCoalition.AuthoritarianRegime;
                RefreshParliament();
            }
            else if (State.Parliament.VoteOfNoConfidenceTriggered && State.NoConfidenceCooldownMonths <= 0 && State.MonthsUntilElection > 6)
            {
                State.NoConfidenceVotesTriggered++;
                AddTickNews(tickNews, new NewsEvent(
                    id: $"noconfidence:{State.NoConfidenceVotesTriggered}:m{input.MonthIndex}",
                    category: NewsEventCategory.VoteOfNoConfidence,
                    monthIndex: input.MonthIndex,
                    year: input.Year,
                    title: $"Vote of No Confidence Topples {State.RulingCoalition}",
                    body: $"With approval at {FormatBpPercent(State.Approval.TotalApprovalBp)} and coalition holding {State.Parliament.RulingCoalitionSeats}/100 seats (stability {FormatBpPercent(State.Parliament.CoalitionStabilityBp)}), Parliament forced an immediate snap election."));

                NewsEvent snapNews = RunElection(input, isSnapElection: true, reason: "Vote of No Confidence");
                AddTickNews(tickNews, snapNews);
                RefreshParliament();
            }
            else
            {
                State.MonthsUntilElection--;
                if (State.MonthsUntilElection <= 0)
                {
                    NewsEvent electionNews = RunElection(input, isSnapElection: false, reason: null);
                    AddTickNews(tickNews, electionNews);
                    RefreshParliament();
                }
            }

            // 10. Compute exact additive hook outputs for CSM Budget / Economy / LotUtils
            long monthlyPolicyUpkeepMinor = effects.UpkeepPerCapitaMinor * (long)input.Population;
            int unrestProductivityDragBp = GetUnrestProductivityPenaltyBp(State.UnrestLevel);
            int unrestTaxDragBp = GetUnrestTaxPenaltyBp(State.UnrestLevel);
            int rateDemandDeltaBp = (350 - State.CentralBank.PolicyRateBp) / 2;
            int bondSpreadBp = CentralBankState.GetBondSpreadBp(State.CentralBank.CreditRating);

            return new StatecraftTickResult(
                taxRevenueModifierBp: effects.TaxRevenueBp - unrestTaxDragBp,
                monthlyPolicyUpkeepMinor: monthlyPolicyUpkeepMinor,
                moneyPrintedThisMonthMinor: printedThisMonth,
                bondInterestSpreadBp: bondSpreadBp,
                residentialDemandModifierBp: effects.ResidentialDemandBp + (rateDemandDeltaBp / 2),
                businessDemandModifierBp: effects.BusinessDemandBp + rateDemandDeltaBp,
                socialMobilityModifierBp: effects.SocialMobilityBp,
                landValueModifierBp: effects.LandValueBp,
                qolModifierBp: effects.QoLBp,
                productivityModifierBp: effects.ProductivityBp - unrestProductivityDragBp,
                securityModifierBp: effects.SecurityBp,
                annualizedInflationBp: State.CentralBank.AnnualizedInflationBp,
                giniBp: State.GiniBp,
                unrestLevel: State.UnrestLevel,
                creditRating: State.CentralBank.CreditRating,
                governmentType: State.Compass.GovernmentType,
                approval: State.Approval,
                voterBlocs: State.VoterBlocs,
                generatedNews: tickNews.AsReadOnly());
        }

        public DistrictModifiers GetDistrictModifiersAt(float x, float z)
        {
            DistrictModifiers aggregated = DistrictModifiers.None;
            for (int i = 0; i < State.Districts.Count; i++)
            {
                DistrictDefinition district = State.Districts[i];
                if (district.ContainsPoint(x, z))
                {
                    aggregated = aggregated + district.Ordinances.ComputeModifiers();
                }
            }

            return aggregated;
        }

        public IReadOnlyList<DistrictDefinition> GetDistrictsAt(float x, float z)
        {
            var matches = new List<DistrictDefinition>();
            for (int i = 0; i < State.Districts.Count; i++)
            {
                if (State.Districts[i].ContainsPoint(x, z))
                {
                    matches.Add(State.Districts[i]);
                }
            }

            return matches;
        }

        /// <summary>
        /// Concise formatted summary ready to populate CSM's dormant Census.policies UI field.
        /// </summary>
        public string FormatCensusPolicySummary(float x, float z)
        {
            var sb = new StringBuilder(256);
            sb.Append(PoliticalCompass.GetDisplayName(State.Compass.GovernmentType));
            sb.Append(" | Approval: ").Append(FormatBpPercent(State.Approval.TotalApprovalBp));
            sb.Append(" | Credit: ").Append(State.CentralBank.CreditRating);
            sb.Append(" | Inflation: ").Append(FormatBpPercent(State.CentralBank.AnnualizedInflationBp));
            sb.Append(" | Gini: ").Append(FormatBpDecimal(State.GiniBp));
            sb.Append(" | Unrest: ").Append(State.UnrestLevel);
            sb.Append(" | Active Policies: ").Append(State.CountActiveNonNeutralPolicies()).Append('/').Append(PolicyCatalog.All.Count);

            IReadOnlyList<DistrictDefinition> localDistricts = GetDistrictsAt(x, z);
            if (localDistricts.Count > 0)
            {
                sb.Append(" | District: ");
                for (int i = 0; i < localDistricts.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    DistrictDefinition d = localDistricts[i];
                    sb.Append(d.Name);
                    string ordSummary = FormatOrdinances(d.Ordinances);
                    if (ordSummary.Length > 0)
                    {
                        sb.Append(" [").Append(ordSummary).Append(']');
                    }
                }
            }
            else
            {
                sb.Append(" | District: Unincorporated");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Deterministic political voice and top grievance/praise line for CSM's CensusAgent display.
        /// classTier: 0 = Low Class (LC), 1 = Middle Class (MC), 2 = Upper Class (UC).
        /// educationBp: 0..10_000.
        /// </summary>
        public string DescribeCitizenPoliticalVoice(int agentId, int classTier, int educationBp)
        {
            int clampedTier = Math.Clamp(classTier, 0, 2);
            int clampedEdu = Math.Clamp(educationBp, 0, 10000);

            SplitMix64 rng = SplitMix64.Create(State.WorldSeed, DomainCitizenVoice, State.LastMonthIndex, agentId);

            // Compute weighted leaning from voter blocs + citizen classTier + educationBp
            int leftW = State.VoterBlocs.LeftBp + (clampedTier == 0 ? 1400 : 0) + (clampedEdu > 6500 ? 400 : 0);
            int centerW = State.VoterBlocs.CenterBp + (clampedTier == 1 ? 1400 : 0);
            int rightW = State.VoterBlocs.RightBp + (clampedTier == 2 ? 1800 : 0);
            int libW = State.VoterBlocs.LibertarianBp + (clampedEdu > 6000 ? 700 : 0);
            int authW = State.VoterBlocs.AuthoritarianBp + (State.UnrestLevel >= UnrestLevel.Protest ? 800 : 0);

            int totalW = Math.Max(1, leftW + centerW + rightW + libW + authW);
            int roll = rng.NextInt(0, totalW);

            string leaning;
            if (roll < leftW) leaning = "Progressive";
            else if (roll < leftW + centerW) leaning = "Centrist";
            else if (roll < leftW + centerW + rightW) leaning = "Market Conservative";
            else if (roll < leftW + centerW + rightW + libW) leaning = "Civil Libertarian";
            else leaning = "Order-First Statist";

            IReadOnlyList<ApprovalFactor> factors = State.Approval.GetNamedFactors();
            ApprovalFactor worst = factors[0];
            ApprovalFactor best = factors[0];
            for (int i = 1; i < factors.Count; i++)
            {
                if (factors[i].DeltaBp < worst.DeltaBp) worst = factors[i];
                if (factors[i].DeltaBp > best.DeltaBp) best = factors[i];
            }

            if (State.UnrestLevel >= UnrestLevel.Strike)
            {
                return $"{leaning} voter: \"The streets are boiling over {worst.Name.ToLowerInvariant()} — City Hall must act now.\"";
            }

            if (worst.DeltaBp <= -250)
            {
                return $"{leaning} voter: \"Frustrated with {worst.Name.ToLowerInvariant()} ({FormatSignedBpPercent(worst.DeltaBp)}).\"";
            }

            if (best.DeltaBp >= 200)
            {
                return $"{leaning} voter: \"Pleased with the city's {best.Name.ToLowerInvariant()} ({FormatSignedBpPercent(best.DeltaBp)}).\"";
            }

            return $"{leaning} voter: \"Watching City Hall's {PoliticalCompass.GetDisplayName(State.Compass.GovernmentType)} agenda closely.\"";
        }

        /// <summary>
        /// Exact integer Lorenz-curve Gini calculation in basis points (0..10_000) across LC/MC/UC classes.
        /// Normalized to basis-point population shares first to prevent 64-bit overflow at any city population.
        /// </summary>
        public static int ComputeGiniBp(int lowClassCount, int middleClassCount, int upperClassCount, PolicyEffects effects)
        {
            long lc = Math.Max(0, lowClassCount);
            long mc = Math.Max(0, middleClassCount);
            long uc = Math.Max(0, upperClassCount);
            long totalPop = lc + mc + uc;
            if (totalPop <= 0L)
            {
                return 0;
            }

            // Normalize counts into exact basis-point shares (sum == 10_000)
            long p1 = (lc * 10000L) / totalPop;
            long p2 = (mc * 10000L) / totalPop;
            long p3 = 10000L - p1 - p2;

            // Relative class income weights (pure integer, strictly ordered 0 < y1 <= y2 <= y3)
            // Progressive policies / social mobility narrow the top-bottom ratio; laissez-faire widens it slightly.
            int equityShift = Math.Clamp((effects.SocialMobilityBp - (effects.EconomicFreedomBp / 6)) / 20, -60, 60);
            long y1 = Math.Max(60L, 100L + (equityShift / 2));
            long y2 = Math.Max(y1 + 50L, 320L);
            long y3 = Math.Max(y2 + 100L, 1200L - (equityShift * 5L));

            long numerator =
                (p1 * p2 * (y2 - y1)) +
                (p1 * p3 * (y3 - y1)) +
                (p2 * p3 * (y3 - y2));

            long totalIncome = (p1 * y1) + (p2 * y2) + (p3 * y3);
            long denominator = 10000L * totalIncome;
            if (denominator <= 0L)
            {
                return 0;
            }

            return (int)Math.Clamp((numerator * 10000L) / denominator, 0L, 10000L);
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt64("statecraft.world_seed", unchecked((long)State.WorldSeed));
            block.SetInt32("statecraft.last_month", State.LastMonthIndex);
            block.SetInt32("statecraft.last_year", State.LastYear);
            block.SetInt32("statecraft.election_cycle", State.ElectionCycleMonths);
            block.SetInt32("statecraft.months_until_election", State.MonthsUntilElection);
            block.SetInt32("statecraft.elections_held", State.ElectionsHeld);
            block.SetInt32("statecraft.ruling_coalition", (int)State.RulingCoalition);
            block.SetBool("statecraft.is_autocracy", State.IsAutocracy);
            block.SetInt32("statecraft.policy_shock_cooldown", State.PolicyShockCooldownMonths);
            block.SetInt32("statecraft.policy_shock_bp", State.PolicyShockBp);
            block.SetInt32("statecraft.cb_policy_rate_bp", State.CentralBank.PolicyRateBp);
            block.SetInt64("statecraft.cb_monthly_print_minor", State.CentralBank.MonthlyMoneyPrintMinor);
            block.SetInt64("statecraft.cb_cumulative_print_minor", State.CentralBank.CumulativePrintedMinor);
            block.SetInt32("statecraft.cb_inflation_bp", State.CentralBank.AnnualizedInflationBp);
            block.SetInt32("statecraft.cb_credit_rating", (int)State.CentralBank.CreditRating);
            block.SetInt32("statecraft.gini_bp", State.GiniBp);
            block.SetInt32("statecraft.unrest_score_bp", State.UnrestScoreBp);
            block.SetInt32("statecraft.unrest_level", (int)State.UnrestLevel);

            block.SetInt32("statecraft.blocs.left", State.VoterBlocs.LeftBp);
            block.SetInt32("statecraft.blocs.center", State.VoterBlocs.CenterBp);
            block.SetInt32("statecraft.blocs.right", State.VoterBlocs.RightBp);
            block.SetInt32("statecraft.blocs.libertarian", State.VoterBlocs.LibertarianBp);
            block.SetInt32("statecraft.blocs.authoritarian", State.VoterBlocs.AuthoritarianBp);

            IReadOnlyList<PolicyDefinition> allPolicies = PolicyCatalog.All;
            for (int i = 0; i < allPolicies.Count; i++)
            {
                string id = allPolicies[i].Id;
                block.SetInt32("policy." + id, State.GetPolicyStance(id));
            }

            block.SetInt32("district.count", State.Districts.Count);
            for (int i = 0; i < State.Districts.Count; i++)
            {
                DistrictDefinition d = State.Districts[i];
                string prefix = "district." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetString(prefix + "id", d.Id);
                block.SetString(prefix + "name", d.Name);
                block.SetInt32(prefix + "tax_surcharge_bp", d.Ordinances.TaxSurchargeBp);
                block.SetBool(prefix + "rent_control", d.Ordinances.RentControl);
                block.SetBool(prefix + "historic", d.Ordinances.HistoricPreservation);
                block.SetBool(prefix + "sez", d.Ordinances.SpecialEconomicZone);
                block.SetBool(prefix + "quiet_policing", d.Ordinances.QuietPolicingOrdinance);
                block.SetString(prefix + "polygon", SerializePolygon(d.Polygon));
            }

            block.SetInt32("statecraft.no_confidence_count", State.NoConfidenceVotesTriggered);
            block.SetInt32("statecraft.snap_elections_called", State.SnapElectionsCalled);
            block.SetInt32("custom_policy.count", State.CustomPolicies.Count);
            for (int i = 0; i < State.CustomPolicies.Count; i++)
            {
                CustomPolicySpec cp = State.CustomPolicies[i];
                string prefix = "custom_policy." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetString(prefix + "id", cp.Id);
                block.SetString(prefix + "name", cp.Name);
                block.SetInt32(prefix + "primary_lever", (int)cp.PrimaryBenefit);
                block.SetInt32(prefix + "primary_bp", cp.PrimaryBenefitBp);
                block.SetBool(prefix + "has_secondary", cp.SecondaryBenefit.HasValue);
                block.SetInt32(prefix + "secondary_lever", cp.SecondaryBenefit.HasValue ? (int)cp.SecondaryBenefit.Value : 0);
                block.SetInt32(prefix + "secondary_bp", cp.SecondaryBenefitBp);
                block.SetInt32(prefix + "cost_lever", (int)cp.CostLever);
                block.SetInt32(prefix + "cost_bp", cp.CostMagnitudeBp);
                block.SetBool(prefix + "enabled", cp.Enabled);
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                "statecraft.world_seed",
                "statecraft.last_month",
                "statecraft.last_year",
                "statecraft.election_cycle",
                "statecraft.months_until_election",
                "statecraft.elections_held",
                "statecraft.ruling_coalition",
                "statecraft.is_autocracy",
                "statecraft.policy_shock_cooldown",
                "statecraft.policy_shock_bp",
                "statecraft.cb_policy_rate_bp",
                "statecraft.cb_monthly_print_minor",
                "statecraft.cb_cumulative_print_minor",
                "statecraft.cb_inflation_bp",
                "statecraft.cb_credit_rating",
                "statecraft.gini_bp",
                "statecraft.unrest_score_bp",
                "statecraft.unrest_level",
                "statecraft.blocs.left",
                "statecraft.blocs.center",
                "statecraft.blocs.right",
                "statecraft.blocs.libertarian",
                "statecraft.blocs.authoritarian",
                "statecraft.no_confidence_count",
                "statecraft.snap_elections_called",
                "district.count",
                "custom_policy.count"
            };

            block.ValidateKnownKeys(knownExactKeys, new string[] { "policy.", "district.", "custom_policy." }, mode);

            if (block.TryGetInt64("statecraft.world_seed", out long seed, mode))
            {
                State.WorldSeed = unchecked((ulong)seed);
            }

            if (block.TryGetInt32("statecraft.last_month", out int lastMonth, mode)) State.LastMonthIndex = lastMonth;
            if (block.TryGetInt32("statecraft.last_year", out int lastYear, mode)) State.LastYear = lastYear;
            if (block.TryGetInt32("statecraft.election_cycle", out int cycle, mode)) State.ElectionCycleMonths = Math.Max(1, cycle);
            if (block.TryGetInt32("statecraft.months_until_election", out int rem, mode)) State.MonthsUntilElection = Math.Max(0, rem);
            if (block.TryGetInt32("statecraft.elections_held", out int held, mode)) State.ElectionsHeld = Math.Max(0, held);
            if (block.TryGetInt32("statecraft.ruling_coalition", out int coal, mode))
            {
                State.RulingCoalition = Enum.IsDefined(typeof(RulingCoalition), coal)
                    ? (RulingCoalition)coal
                    : RulingCoalition.CenterCoalition;
            }

            if (block.TryGetBool("statecraft.is_autocracy", out bool autocracy, mode)) State.IsAutocracy = autocracy;
            if (block.TryGetInt32("statecraft.policy_shock_cooldown", out int cd, mode)) State.PolicyShockCooldownMonths = Math.Clamp(cd, 0, 12);
            if (block.TryGetInt32("statecraft.policy_shock_bp", out int shock, mode)) State.PolicyShockBp = Math.Clamp(shock, 0, 1500);

            if (block.TryGetInt32("statecraft.cb_policy_rate_bp", out int rate, mode)) State.CentralBank.PolicyRateBp = Math.Clamp(rate, 0, 2500);
            if (block.TryGetInt64("statecraft.cb_monthly_print_minor", out long mprint, mode)) State.CentralBank.MonthlyMoneyPrintMinor = Math.Max(0L, mprint);
            if (block.TryGetInt64("statecraft.cb_cumulative_print_minor", out long cprint, mode)) State.CentralBank.CumulativePrintedMinor = Math.Max(0L, cprint);
            if (block.TryGetInt32("statecraft.cb_inflation_bp", out int infl, mode)) State.CentralBank.AnnualizedInflationBp = Math.Clamp(infl, -2000, 10000);
            if (block.TryGetInt32("statecraft.cb_credit_rating", out int rating, mode))
            {
                State.CentralBank.CreditRating = Enum.IsDefined(typeof(CreditRating), rating)
                    ? (CreditRating)rating
                    : CreditRating.AAA;
            }

            if (block.TryGetInt32("statecraft.gini_bp", out int gini, mode)) State.GiniBp = Math.Clamp(gini, 0, 10000);
            if (block.TryGetInt32("statecraft.unrest_score_bp", out int unrestScore, mode)) State.UnrestScoreBp = Math.Clamp(unrestScore, 0, 10000);
            if (block.TryGetInt32("statecraft.unrest_level", out int unrestLevel, mode))
            {
                State.UnrestLevel = Enum.IsDefined(typeof(UnrestLevel), unrestLevel)
                    ? (UnrestLevel)unrestLevel
                    : UnrestLevel.Calm;
            }

            if (block.TryGetInt32("statecraft.blocs.left", out int bl, mode) &&
                block.TryGetInt32("statecraft.blocs.center", out int bc, mode) &&
                block.TryGetInt32("statecraft.blocs.right", out int br, mode) &&
                block.TryGetInt32("statecraft.blocs.libertarian", out int bli, mode) &&
                block.TryGetInt32("statecraft.blocs.authoritarian", out int ba, mode))
            {
                State.VoterBlocs = VoterBlocShares.Normalize(bl, bc, br, bli, ba);
            }

            IReadOnlyList<PolicyDefinition> allPolicies = PolicyCatalog.All;
            for (int i = 0; i < allPolicies.Count; i++)
            {
                PolicyDefinition def = allPolicies[i];
                if (block.TryGetInt32("policy." + def.Id, out int stance, mode))
                {
                    State.ActivePolicyStances[def.Id] = Math.Clamp(stance, 0, def.Stances.Count - 1);
                }
                else
                {
                    State.ActivePolicyStances[def.Id] = 0;
                }
            }

            State.Districts.Clear();
            if (block.TryGetInt32("district.count", out int districtCount, mode) && districtCount > 0)
            {
                for (int i = 0; i < districtCount; i++)
                {
                    string prefix = "district." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (block.TryGetString(prefix + "id", out string did, mode) &&
                        block.TryGetString(prefix + "name", out string dname, mode) &&
                        block.TryGetString(prefix + "polygon", out string polyRaw, mode))
                    {
                        List<Vec2> vertices = DeserializePolygon(polyRaw);
                        if (vertices.Count >= 3)
                        {
                            var ord = new DistrictOrdinances();
                            if (block.TryGetInt32(prefix + "tax_surcharge_bp", out int ts, mode)) ord.TaxSurchargeBp = ts;
                            if (block.TryGetBool(prefix + "rent_control", out bool rc, mode)) ord.RentControl = rc;
                            if (block.TryGetBool(prefix + "historic", out bool hp, mode)) ord.HistoricPreservation = hp;
                            if (block.TryGetBool(prefix + "sez", out bool sez, mode)) ord.SpecialEconomicZone = sez;
                            if (block.TryGetBool(prefix + "quiet_policing", out bool qp, mode)) ord.QuietPolicingOrdinance = qp;

                            State.Districts.Add(new DistrictDefinition(did, dname, vertices, ord));
                        }
                    }
                }
            }

            State.NoConfidenceVotesTriggered = 0;
            if (block.TryGetInt32("statecraft.no_confidence_count", out int noConf, mode))
            {
                State.NoConfidenceVotesTriggered = Math.Max(0, noConf);
            }

            State.SnapElectionsCalled = 0;
            if (block.TryGetInt32("statecraft.snap_elections_called", out int snapCount, mode))
            {
                State.SnapElectionsCalled = Math.Max(0, snapCount);
            }

            State.CustomPolicies.Clear();
            if (block.TryGetInt32("custom_policy.count", out int customCount, mode) && customCount > 0)
            {
                int capped = Math.Min(customCount, CustomPolicyCreator.MaxCustomPolicies);
                for (int i = 0; i < capped; i++)
                {
                    string prefix = "custom_policy." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (block.TryGetString(prefix + "id", out string cpid, mode) &&
                        block.TryGetString(prefix + "name", out string cpname, mode) &&
                        block.TryGetInt32(prefix + "primary_lever", out int pLever, mode) &&
                        block.TryGetInt32(prefix + "primary_bp", out int pBp, mode) &&
                        block.TryGetInt32(prefix + "cost_lever", out int cLever, mode) &&
                        block.TryGetInt32(prefix + "cost_bp", out int cBp, mode))
                    {
                        bool hasSec = false;
                        int secLever = 0;
                        int secBp = 0;
                        bool enabled = true;
                        block.TryGetBool(prefix + "has_secondary", out hasSec, mode);
                        block.TryGetInt32(prefix + "secondary_lever", out secLever, mode);
                        block.TryGetInt32(prefix + "secondary_bp", out secBp, mode);
                        block.TryGetBool(prefix + "enabled", out enabled, mode);

                        CustomPolicyBenefitLever? secOpt = hasSec && Enum.IsDefined(typeof(CustomPolicyBenefitLever), secLever)
                            ? (CustomPolicyBenefitLever?)secLever
                            : null;

                        var spec = new CustomPolicySpec(
                            id: cpid,
                            name: cpname,
                            primaryBenefit: Enum.IsDefined(typeof(CustomPolicyBenefitLever), pLever) ? (CustomPolicyBenefitLever)pLever : CustomPolicyBenefitLever.QualityOfLife,
                            primaryBenefitBp: pBp,
                            secondaryBenefit: secOpt,
                            secondaryBenefitBp: secOpt.HasValue ? secBp : 0,
                            costLever: Enum.IsDefined(typeof(CustomPolicyCostLever), cLever) ? (CustomPolicyCostLever)cLever : CustomPolicyCostLever.MunicipalUpkeep,
                            costMagnitudeBp: cBp,
                            enabled: enabled);

                        if (CustomPolicyCreator.TryValidate(spec, out _))
                        {
                            State.CustomPolicies.Add(spec);
                        }
                    }
                }
            }

            RecalculateCompassAndRegime();
            RefreshParliament();
        }

        private PolicyEffects AggregateAllPolicyEffects()
        {
            return PolicyCatalog.AggregateEffects(State.ActivePolicyStances) +
                   CustomPolicyCreator.AggregateEffects(State.CustomPolicies);
        }

        private void RecalculateCompassAndRegime()
        {
            PolicyEffects effects = AggregateAllPolicyEffects();
            RecalculateCompassAndRegime(effects);
        }

        private void RefreshParliament()
        {
            State.Parliament = CoalitionParliament.Evaluate(
                State.VoterBlocs,
                State.RulingCoalition,
                State.Approval.TotalApprovalBp,
                State.UnrestScoreBp,
                State.IsAutocracy,
                State.NoConfidenceVotesTriggered,
                State.SnapElectionsCalled);
        }

        private void RecalculateCompassAndRegime(PolicyEffects effects)
        {
            State.Compass = PoliticalCompass.Evaluate(effects);
            State.IsAutocracy = PoliticalCompass.IsAutocratic(State.Compass.GovernmentType, State.Compass.CivilLibertiesAxisBp);
        }

        private int ComputeNextInflationBp(CityMacroInput input, PolicyEffects effects, long printedThisMonthMinor)
        {
            // Baseline structural inflation target: 2.00% (200 bp)
            int targetBp = 200;

            // Phillips-curve pressure when labor market is tight (unemployment < 6.00% = 600 bp)
            if (input.UnemploymentBp < PhillipsFullEmploymentThresholdBp)
            {
                int tightnessBp = PhillipsFullEmploymentThresholdBp - input.UnemploymentBp;
                targetBp += (tightnessBp * 3) / 4; // up to +450 bp at 0% unemployment
            }
            else if (input.UnemploymentBp > 800)
            {
                int slackBp = input.UnemploymentBp - 800;
                targetBp -= Math.Min(200, slackBp / 4);
            }

            // Central Bank money printing direct impulse + cumulative monetary overhang
            long monthlyGdpFloor = Math.Max(1_000_000L, input.GdpMinor / 12L);
            if (printedThisMonthMinor > 0L)
            {
                long printRatioBp = Math.Min(10000L, (printedThisMonthMinor * 10000L) / monthlyGdpFloor);
                targetBp += (int)(printRatioBp * 2L);
            }

            if (State.CentralBank.CumulativePrintedMinor > 0L)
            {
                long annualGdpFloor = Math.Max(12_000_000L, input.GdpMinor);
                long overhangBp = Math.Min(3000L, (State.CentralBank.CumulativePrintedMinor * 1500L) / annualGdpFloor);
                targetBp += (int)overhangBp;
            }

            // Policy interest rate damping relative to 3.50% (350 bp) neutral rate
            targetBp += (350 - State.CentralBank.PolicyRateBp) / 2;

            // Direct policy catalog inflation modifier
            targetBp += effects.InflationBp;

            // Clamp target and blend 50/50 with current inflation for responsive, deterministic dynamics
            targetBp = Math.Clamp(targetBp, -500, 10000);
            int next = (State.CentralBank.AnnualizedInflationBp + targetBp) / 2;
            return Math.Clamp(next, -500, 10000);
        }

        private static VoterBlocShares ComputeVoterBlocs(CityMacroInput input, PoliticalCompassPoint compass, int giniBp)
        {
            long totalClass = Math.Max(1L, (long)input.LowClassCount + input.MiddleClassCount + input.UpperClassCount);
            long lcShareBp = (input.LowClassCount * 10000L) / totalClass;
            long mcShareBp = (input.MiddleClassCount * 10000L) / totalClass;
            long ucShareBp = 10000L - lcShareBp - mcShareBp;

            long rawLeft = 1400L + (lcShareBp / 3L) + (giniBp > 4000 ? (giniBp - 4000) / 3L : 0L) + (input.UnemploymentBp / 5L);
            long rawCenter = 2000L + (mcShareBp / 3L) + (input.AverageQoLBp / 8L);
            long rawRight = 1400L + ((ucShareBp * 2L) / 3L) + (input.AverageTaxBp > 2500 ? (input.AverageTaxBp - 2500) / 4L : 0L);
            long rawLib = 900L + (input.EducationBp / 6L) + (compass.CivilLibertiesAxisBp > 0 ? compass.CivilLibertiesAxisBp / 15L : 0L);
            long rawAuth = 700L + ((10000 - input.SecurityBp) / 5L) + (compass.CivilLibertiesAxisBp < 0 ? (-compass.CivilLibertiesAxisBp) / 12L : 0L);

            return VoterBlocShares.Normalize(rawLeft, rawCenter, rawRight, rawLib, rawAuth);
        }

        private static ApprovalBreakdown ComputeApprovalBreakdown(
            CityMacroInput input,
            PolicyEffects effects,
            int inflationBp,
            int giniBp,
            VoterBlocShares blocs,
            PoliticalCompassPoint compass,
            int policyShockBp,
            UnrestLevel currentUnrest)
        {
            // 1. Economy factor: unemployment around 5% (500 bp) neutral; mobility bonus
            int economyBp = ((500 - input.UnemploymentBp) * 2) / 3 + (effects.SocialMobilityBp / 5);
            economyBp = Math.Clamp(economyBp, -2000, 1500);

            // 2. Tax burden factor: 20% (2000 bp) neutral
            int taxBurdenBp = ((2000 - input.AverageTaxBp) * 3) / 5;
            taxBurdenBp = Math.Clamp(taxBurdenBp, -1800, 1200);

            // 3. Inflation factor: <= 300 bp benign; above 300 bp increasingly painful
            int inflationFactorBp;
            if (inflationBp <= 300 && inflationBp >= 0)
            {
                inflationFactorBp = 150;
            }
            else if (inflationBp < 0)
            {
                inflationFactorBp = Math.Max(-800, inflationBp); // deflation drags approval
            }
            else
            {
                inflationFactorBp = -Math.Min(2500, ((inflationBp - 300) * 4) / 3);
            }

            // 4. Quality of Life + Education factor (5000 bp neutral)
            int effectiveQoL = Math.Clamp(input.AverageQoLBp + (effects.QoLBp / 2), 0, 10000);
            int qolFactorBp = ((effectiveQoL - 5000) / 3) + ((input.EducationBp - 5000) / 8);
            qolFactorBp = Math.Clamp(qolFactorBp, -1800, 1800);

            // 5. Housing affordability factor (5500 bp neutral)
            int housingFactorBp = (input.RentAffordabilityBp - 5500) / 3;
            housingFactorBp = Math.Clamp(housingFactorBp, -1800, 1200);

            // 6. Security factor (5500 bp neutral)
            int effectiveSecurity = Math.Clamp(input.SecurityBp + (effects.SecurityBp / 2), 0, 10000);
            int securityFactorBp = (effectiveSecurity - 5500) / 4;
            securityFactorBp = Math.Clamp(securityFactorBp, -1500, 1200);

            // 7. Inequality (Gini) factor (3500 bp neutral; high Gini hurts approval)
            int inequalityFactorBp = (3500 - giniBp) / 3;
            inequalityFactorBp = Math.Clamp(inequalityFactorBp, -1500, 800);

            // 8. Policy alignment & shock factor
            int preferredEconBp = ((blocs.RightBp + (blocs.LibertarianBp / 2)) - (blocs.LeftBp + (blocs.AuthoritarianBp / 4))) * 2;
            int econMismatchBp = Math.Abs(compass.EconomicAxisBp - Math.Clamp(preferredEconBp, -10000, 10000));
            int alignmentBonusBp = 350 - (econMismatchBp / 14);
            int unrestPenaltyBp = (int)currentUnrest * 150;
            int policyAlignmentFactorBp = Math.Clamp(alignmentBonusBp - policyShockBp - unrestPenaltyBp, -2000, 800);

            return new ApprovalBreakdown(
                baseApprovalBp: ApprovalBreakdown.DefaultBaseBp,
                economyFactorBp: economyBp,
                taxBurdenFactorBp: taxBurdenBp,
                inflationFactorBp: inflationFactorBp,
                qualityOfLifeFactorBp: qolFactorBp,
                housingAffordabilityFactorBp: housingFactorBp,
                securityFactorBp: securityFactorBp,
                inequalityFactorBp: inequalityFactorBp,
                policyAlignmentFactorBp: policyAlignmentFactorBp);
        }

        private void UpdateUnrest(
            CityMacroInput input,
            PolicyEffects effects,
            int approvalBp,
            int inflationBp,
            int giniBp,
            bool isAutocracy)
        {
            int pressure = 0;

            if (approvalBp < 4500)
            {
                pressure += ((4500 - approvalBp) * 3) / 4;
            }
            else if (approvalBp > 5800)
            {
                pressure -= ((approvalBp - 5800) * 3) / 4;
            }

            if (input.UnemploymentBp > 800)
            {
                pressure += (input.UnemploymentBp - 800) / 2;
            }

            if (inflationBp > 600)
            {
                pressure += (inflationBp - 600) / 2;
            }

            if (giniBp > 4500)
            {
                pressure += (giniBp - 4500) / 3;
            }

            if (input.RentAffordabilityBp < 4000)
            {
                pressure += (4000 - input.RentAffordabilityBp) / 3;
            }

            pressure += effects.UnrestBp / 2;

            if (isAutocracy && approvalBp < 4000)
            {
                pressure += 350;
            }

            // Security provides damping against active unrest
            int effectiveSecurity = Math.Clamp(input.SecurityBp + effects.SecurityBp, 0, 10000);
            if (effectiveSecurity > 5000)
            {
                pressure -= (effectiveSecurity - 5000) / 5;
            }
            else
            {
                pressure += (5000 - effectiveSecurity) / 5;
            }

            // Apply bounded monthly delta so escalation and de-escalation progress visibly across ticks
            int monthlyDelta = Math.Clamp(pressure / 2, -1600, 1800);
            State.UnrestScoreBp = Math.Clamp(State.UnrestScoreBp + monthlyDelta, 0, 10000);
            State.UnrestLevel = ClassifyUnrest(State.UnrestScoreBp);
        }

        public static UnrestLevel ClassifyUnrest(int unrestScoreBp)
        {
            if (unrestScoreBp >= 8000) return UnrestLevel.Riot;
            if (unrestScoreBp >= 6000) return UnrestLevel.Strike;
            if (unrestScoreBp >= 4000) return UnrestLevel.Protest;
            if (unrestScoreBp >= 2000) return UnrestLevel.Discontent;
            return UnrestLevel.Calm;
        }

        public static CreditRating ComputeCreditRating(CityMacroInput input, CentralBankState centralBank, UnrestLevel unrest)
        {
            int score = 10000;

            if (input.DebtToGdpBp > 4000)
            {
                score -= ((input.DebtToGdpBp - 4000) * 6) / 10;
            }

            if (input.ReservesMinor < 0L)
            {
                long gdpFloor = Math.Max(1_000_000L, input.GdpMinor);
                long deficitRatioBp = Math.Min(10000L, ((-input.ReservesMinor) * 10000L) / gdpFloor);
                score -= (int)Math.Min(3500L, 400L + (deficitRatioBp / 2L));
            }

            if (centralBank.AnnualizedInflationBp > 600)
            {
                score -= Math.Min(2500, (centralBank.AnnualizedInflationBp - 600) / 2);
            }

            if (centralBank.MonthlyMoneyPrintMinor > 0L)
            {
                score -= 450;
            }

            switch (unrest)
            {
                case UnrestLevel.Protest: score -= 250; break;
                case UnrestLevel.Strike: score -= 650; break;
                case UnrestLevel.Riot: score -= 1300; break;
            }

            if (score >= 8500) return CreditRating.AAA;
            if (score >= 7200) return CreditRating.AA;
            if (score >= 5800) return CreditRating.A;
            if (score >= 4400) return CreditRating.BBB;
            if (score >= 3000) return CreditRating.BB;
            if (score >= 1800) return CreditRating.B;
            if (score >= 800) return CreditRating.CCC;
            return CreditRating.D;
        }

        private NewsEvent RunElection(CityMacroInput input, bool isSnapElection = false, string? reason = null)
        {
            RulingCoalition incumbent = State.RulingCoalition;
            int incumbencyAdjustment = (State.Approval.TotalApprovalBp - 5000) / 2;

            int leftScore = State.VoterBlocs.LeftBp + (incumbent == RulingCoalition.LeftCoalition ? incumbencyAdjustment : 0);
            int centerScore = State.VoterBlocs.CenterBp + (incumbent == RulingCoalition.CenterCoalition ? incumbencyAdjustment : 0);
            int rightScore = State.VoterBlocs.RightBp + (incumbent == RulingCoalition.RightCoalition ? incumbencyAdjustment : 0);
            int libScore = State.VoterBlocs.LibertarianBp + (incumbent == RulingCoalition.LibertarianCoalition ? incumbencyAdjustment : 0);
            int authScore = State.VoterBlocs.AuthoritarianBp + (incumbent == RulingCoalition.AuthoritarianRegime ? incumbencyAdjustment : 0);

            RulingCoalition winner = RulingCoalition.CenterCoalition;
            int bestScore = centerScore;

            if (leftScore > bestScore) { bestScore = leftScore; winner = RulingCoalition.LeftCoalition; }
            if (rightScore > bestScore) { bestScore = rightScore; winner = RulingCoalition.RightCoalition; }
            if (libScore > bestScore) { bestScore = libScore; winner = RulingCoalition.LibertarianCoalition; }
            if (authScore > bestScore) { winner = RulingCoalition.AuthoritarianRegime; }

            State.RulingCoalition = winner;
            State.ElectionsHeld++;
            State.MonthsUntilElection = State.ElectionCycleMonths;
            State.NoConfidenceCooldownMonths = Math.Min(6, Math.Max(1, State.ElectionCycleMonths / 2));

            string outcome = winner == incumbent
                ? $"{winner} retains power"
                : $"{winner} unseats {incumbent}";
            string prefix = isSnapElection
                ? (string.IsNullOrEmpty(reason) ? "Snap Election" : reason)
                : "Municipal Election";

            return new NewsEvent(
                id: $"election:{State.ElectionsHeld}:m{input.MonthIndex}",
                category: NewsEventCategory.ElectionHeld,
                monthIndex: input.MonthIndex,
                year: input.Year,
                title: $"{prefix} #{State.ElectionsHeld}: {outcome}",
                body: $"Voters went to the polls with {FormatBpPercent(State.Approval.TotalApprovalBp)} approval. Blocs: Left {FormatBpPercent(State.VoterBlocs.LeftBp)}, Center {FormatBpPercent(State.VoterBlocs.CenterBp)}, Right {FormatBpPercent(State.VoterBlocs.RightBp)}.");
        }

        private void AddTickNews(List<NewsEvent> tickNews, NewsEvent item)
        {
            tickNews.Add(item);
            RecordNews(item);
        }

        private void RecordNews(NewsEvent item)
        {
            State.RecentNews.Add(item);
            while (State.RecentNews.Count > MaxRecentNewsHistory)
            {
                State.RecentNews.RemoveAt(0);
            }
        }

        private static int GetUnrestProductivityPenaltyBp(UnrestLevel level)
        {
            switch (level)
            {
                case UnrestLevel.Discontent: return 100;
                case UnrestLevel.Protest: return 350;
                case UnrestLevel.Strike: return 1200;
                case UnrestLevel.Riot: return 2500;
                default: return 0;
            }
        }

        private static int GetUnrestTaxPenaltyBp(UnrestLevel level)
        {
            switch (level)
            {
                case UnrestLevel.Protest: return 150;
                case UnrestLevel.Strike: return 600;
                case UnrestLevel.Riot: return 1500;
                default: return 0;
            }
        }

        private static string FormatOrdinances(DistrictOrdinances ord)
        {
            var parts = new List<string>(5);
            if (ord.TaxSurchargeBp != 0) parts.Add($"Tax {FormatSignedBpPercent(ord.TaxSurchargeBp)}");
            if (ord.RentControl) parts.Add("Rent Control");
            if (ord.HistoricPreservation) parts.Add("Historic");
            if (ord.SpecialEconomicZone) parts.Add("SEZ");
            if (ord.QuietPolicingOrdinance) parts.Add("Quiet Policing");
            return string.Join(", ", parts);
        }

        private static string FormatBpPercent(int bp)
        {
            int whole = bp / 100;
            int frac = Math.Abs(bp % 100);
            return $"{whole}.{frac:D2}%";
        }

        private static string FormatSignedBpPercent(int bp)
        {
            string sign = bp >= 0 ? "+" : "-";
            int abs = Math.Abs(bp);
            return $"{sign}{abs / 100}.{abs % 100:D2}%";
        }

        private static string FormatBpDecimal(int bp)
        {
            int whole = bp / 10000;
            int frac = Math.Abs(bp % 10000);
            return $"{whole}.{frac:D4}";
        }

        private static string SerializePolygon(IReadOnlyList<Vec2> polygon)
        {
            var sb = new StringBuilder(polygon.Count * 16);
            for (int i = 0; i < polygon.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(polygon[i].X.ToString("R", CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(polygon[i].Z.ToString("R", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static List<Vec2> DeserializePolygon(string raw)
        {
            var result = new List<Vec2>();
            if (string.IsNullOrWhiteSpace(raw)) return result;

            string[] pairs = raw.Split(';');
            for (int i = 0; i < pairs.Length; i++)
            {
                string[] coords = pairs[i].Split(',');
                if (coords.Length == 2 &&
                    float.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                {
                    result.Add(new Vec2(x, z));
                }
            }

            return result;
        }
    }
}
