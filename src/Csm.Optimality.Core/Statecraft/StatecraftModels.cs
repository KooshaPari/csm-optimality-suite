using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    public enum CreditRating
    {
        AAA = 0,
        AA = 1,
        A = 2,
        BBB = 3,
        BB = 4,
        B = 5,
        CCC = 6,
        D = 7
    }

    public enum UnrestLevel
    {
        Calm = 0,
        Discontent = 1,
        Protest = 2,
        Strike = 3,
        Riot = 4
    }

    public enum RulingCoalition
    {
        LeftCoalition = 0,
        CenterCoalition = 1,
        RightCoalition = 2,
        LibertarianCoalition = 3,
        AuthoritarianRegime = 4
    }

    public enum NewsEventCategory
    {
        PolicyEnacted = 0,
        ElectionHeld = 1,
        CreditRatingChanged = 2,
        UnrestChanged = 3,
        CentralBankAction = 4,
        GovernmentShifted = 5,
        VoteOfNoConfidence = 6,
        CustomPolicyEnacted = 7
    }

    /// <summary>
    /// Pure macro telemetry snapshot fed from CSM's Budget, Economy, World, and LotManager.
    /// Zero Unity references; pure integer minor units and basis points.
    /// </summary>
    public readonly struct CityMacroInput
    {
        public int Population { get; }
        public int LowClassCount { get; }
        public int MiddleClassCount { get; }
        public int UpperClassCount { get; }
        public int UnemploymentBp { get; }
        public int AverageTaxBp { get; }
        public int DebtToGdpBp { get; }
        public long ReservesMinor { get; }
        public long GdpMinor { get; }
        public int AverageQoLBp { get; }
        public int EducationBp { get; }
        public int SecurityBp { get; }
        public int RentAffordabilityBp { get; }
        public int MonthIndex { get; }
        public int Year { get; }

        public CityMacroInput(
            int population,
            int lowClassCount,
            int middleClassCount,
            int upperClassCount,
            int unemploymentBp,
            int averageTaxBp,
            int debtToGdpBp,
            long reservesMinor,
            long gdpMinor,
            int averageQoLBp,
            int educationBp,
            int securityBp,
            int rentAffordabilityBp,
            int monthIndex,
            int year)
        {
            Population = Math.Max(0, population);
            LowClassCount = Math.Max(0, lowClassCount);
            MiddleClassCount = Math.Max(0, middleClassCount);
            UpperClassCount = Math.Max(0, upperClassCount);
            UnemploymentBp = Math.Clamp(unemploymentBp, 0, 10000);
            AverageTaxBp = Math.Clamp(averageTaxBp, 0, 10000);
            DebtToGdpBp = Math.Clamp(debtToGdpBp, 0, 100000);
            ReservesMinor = reservesMinor;
            GdpMinor = Math.Max(0L, gdpMinor);
            AverageQoLBp = Math.Clamp(averageQoLBp, 0, 10000);
            EducationBp = Math.Clamp(educationBp, 0, 10000);
            SecurityBp = Math.Clamp(securityBp, 0, 10000);
            RentAffordabilityBp = Math.Clamp(rentAffordabilityBp, 0, 10000);
            MonthIndex = Math.Max(0, monthIndex);
            Year = year;
        }
    }

    /// <summary>
    /// Five-bloc electorate share distribution in basis points strictly conserving SumBp == 10_000.
    /// </summary>
    public readonly struct VoterBlocShares
    {
        public const int TotalBp = 10000;

        public int LeftBp { get; }
        public int CenterBp { get; }
        public int RightBp { get; }
        public int LibertarianBp { get; }
        public int AuthoritarianBp { get; }

        public int SumBp => LeftBp + CenterBp + RightBp + LibertarianBp + AuthoritarianBp;

        public bool IsValid =>
            LeftBp >= 0 &&
            CenterBp >= 0 &&
            RightBp >= 0 &&
            LibertarianBp >= 0 &&
            AuthoritarianBp >= 0 &&
            SumBp == TotalBp;

        public VoterBlocShares(int leftBp, int centerBp, int rightBp, int libertarianBp, int authoritarianBp)
        {
            LeftBp = leftBp;
            CenterBp = centerBp;
            RightBp = rightBp;
            LibertarianBp = libertarianBp;
            AuthoritarianBp = authoritarianBp;
        }

        public static VoterBlocShares Default => new VoterBlocShares(2200, 3200, 2200, 1400, 1000);

        /// <summary>
        /// Normalizes five non-negative integer weights to exact basis-point shares summing to 10_000
        /// using Hamilton's largest-remainder apportionment (pure integer arithmetic).
        /// </summary>
        public static VoterBlocShares Normalize(long rawLeft, long rawCenter, long rawRight, long rawLibertarian, long rawAuthoritarian)
        {
            long[] weights = new long[5]
            {
                Math.Max(0L, rawLeft),
                Math.Max(0L, rawCenter),
                Math.Max(0L, rawRight),
                Math.Max(0L, rawLibertarian),
                Math.Max(0L, rawAuthoritarian)
            };

            long total = 0L;
            for (int i = 0; i < 5; i++)
            {
                total += weights[i];
            }

            if (total <= 0L)
            {
                return Default;
            }

            int[] shares = new int[5];
            long[] remainders = new long[5];
            int assigned = 0;

            for (int i = 0; i < 5; i++)
            {
                long scaled = weights[i] * TotalBp;
                shares[i] = (int)(scaled / total);
                remainders[i] = scaled % total;
                assigned += shares[i];
            }

            int remaining = TotalBp - assigned;
            while (remaining > 0)
            {
                int bestIndex = 0;
                long bestRem = -1L;
                for (int i = 0; i < 5; i++)
                {
                    if (remainders[i] > bestRem)
                    {
                        bestRem = remainders[i];
                        bestIndex = i;
                    }
                }

                shares[bestIndex]++;
                remainders[bestIndex] = -1L;
                remaining--;
            }

            return new VoterBlocShares(shares[0], shares[1], shares[2], shares[3], shares[4]);
        }
    }

    public readonly struct ApprovalFactor
    {
        public string Name { get; }
        public int DeltaBp { get; }

        public ApprovalFactor(string name, int deltaBp)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            DeltaBp = deltaBp;
        }
    }

    /// <summary>
    /// Transparent 8-factor approval decomposition strictly conserving:
    ///   UnclampedTotalBp = BaseApprovalBp + sum(8 named signed factors)
    ///   TotalApprovalBp  = Clamp(UnclampedTotalBp, 0, 10_000)
    /// </summary>
    public readonly struct ApprovalBreakdown
    {
        public const int DefaultBaseBp = 5000;

        public int BaseApprovalBp { get; }
        public int EconomyFactorBp { get; }
        public int TaxBurdenFactorBp { get; }
        public int InflationFactorBp { get; }
        public int QualityOfLifeFactorBp { get; }
        public int HousingAffordabilityFactorBp { get; }
        public int SecurityFactorBp { get; }
        public int InequalityFactorBp { get; }
        public int PolicyAlignmentFactorBp { get; }
        public int UnclampedTotalBp { get; }
        public int TotalApprovalBp { get; }
        public int ClampDeltaBp => TotalApprovalBp - UnclampedTotalBp;

        public int FactorsSumBp =>
            EconomyFactorBp +
            TaxBurdenFactorBp +
            InflationFactorBp +
            QualityOfLifeFactorBp +
            HousingAffordabilityFactorBp +
            SecurityFactorBp +
            InequalityFactorBp +
            PolicyAlignmentFactorBp;

        public ApprovalBreakdown(
            int baseApprovalBp,
            int economyFactorBp,
            int taxBurdenFactorBp,
            int inflationFactorBp,
            int qualityOfLifeFactorBp,
            int housingAffordabilityFactorBp,
            int securityFactorBp,
            int inequalityFactorBp,
            int policyAlignmentFactorBp)
        {
            BaseApprovalBp = baseApprovalBp;
            EconomyFactorBp = economyFactorBp;
            TaxBurdenFactorBp = taxBurdenFactorBp;
            InflationFactorBp = inflationFactorBp;
            QualityOfLifeFactorBp = qualityOfLifeFactorBp;
            HousingAffordabilityFactorBp = housingAffordabilityFactorBp;
            SecurityFactorBp = securityFactorBp;
            InequalityFactorBp = inequalityFactorBp;
            PolicyAlignmentFactorBp = policyAlignmentFactorBp;
            UnclampedTotalBp = baseApprovalBp +
                economyFactorBp +
                taxBurdenFactorBp +
                inflationFactorBp +
                qualityOfLifeFactorBp +
                housingAffordabilityFactorBp +
                securityFactorBp +
                inequalityFactorBp +
                policyAlignmentFactorBp;
            TotalApprovalBp = Math.Clamp(UnclampedTotalBp, 0, 10000);
        }

        /// <summary>
        /// Explicit constructor allowing verification/defect-injection tests to check conservation invariants.
        /// </summary>
        public ApprovalBreakdown(
            int baseApprovalBp,
            int economyFactorBp,
            int taxBurdenFactorBp,
            int inflationFactorBp,
            int qualityOfLifeFactorBp,
            int housingAffordabilityFactorBp,
            int securityFactorBp,
            int inequalityFactorBp,
            int policyAlignmentFactorBp,
            int unclampedTotalBp,
            int totalApprovalBp)
        {
            BaseApprovalBp = baseApprovalBp;
            EconomyFactorBp = economyFactorBp;
            TaxBurdenFactorBp = taxBurdenFactorBp;
            InflationFactorBp = inflationFactorBp;
            QualityOfLifeFactorBp = qualityOfLifeFactorBp;
            HousingAffordabilityFactorBp = housingAffordabilityFactorBp;
            SecurityFactorBp = securityFactorBp;
            InequalityFactorBp = inequalityFactorBp;
            PolicyAlignmentFactorBp = policyAlignmentFactorBp;
            UnclampedTotalBp = unclampedTotalBp;
            TotalApprovalBp = totalApprovalBp;
        }

        public static ApprovalBreakdown Neutral =>
            new ApprovalBreakdown(DefaultBaseBp, 0, 0, 0, 0, 0, 0, 0, 0);

        public bool VerifyConservation()
        {
            int expectedUnclamped = BaseApprovalBp + FactorsSumBp;
            if (UnclampedTotalBp != expectedUnclamped)
            {
                return false;
            }

            int expectedClamped = Math.Clamp(expectedUnclamped, 0, 10000);
            return TotalApprovalBp == expectedClamped && TotalApprovalBp >= 0 && TotalApprovalBp <= 10000;
        }

        public IReadOnlyList<ApprovalFactor> GetNamedFactors()
        {
            return new ApprovalFactor[8]
            {
                new ApprovalFactor("Economy", EconomyFactorBp),
                new ApprovalFactor("Tax Burden", TaxBurdenFactorBp),
                new ApprovalFactor("Inflation", InflationFactorBp),
                new ApprovalFactor("Quality of Life", QualityOfLifeFactorBp),
                new ApprovalFactor("Housing Affordability", HousingAffordabilityFactorBp),
                new ApprovalFactor("Security", SecurityFactorBp),
                new ApprovalFactor("Inequality", InequalityFactorBp),
                new ApprovalFactor("Policy Alignment", PolicyAlignmentFactorBp)
            };
        }
    }

    public sealed class CentralBankState
    {
        public int PolicyRateBp { get; set; } = 350;
        public long MonthlyMoneyPrintMinor { get; set; } = 0L;
        public long CumulativePrintedMinor { get; set; } = 0L;
        public int AnnualizedInflationBp { get; set; } = 200;
        public CreditRating CreditRating { get; set; } = CreditRating.AAA;

        public static int GetBondSpreadBp(CreditRating rating)
        {
            switch (rating)
            {
                case CreditRating.AAA: return 0;
                case CreditRating.AA: return 50;
                case CreditRating.A: return 120;
                case CreditRating.BBB: return 220;
                case CreditRating.BB: return 400;
                case CreditRating.B: return 650;
                case CreditRating.CCC: return 1100;
                case CreditRating.D: return 2000;
                default: return 0;
            }
        }
    }

    /// <summary>
    /// 2D map coordinate for polygon district geometry. (Floats permitted strictly for 2D geometry.)
    /// </summary>
    public readonly struct Vec2
    {
        public float X { get; }
        public float Z { get; }

        public Vec2(float x, float z)
        {
            X = x;
            Z = z;
        }
    }

    public sealed class DistrictOrdinances
    {
        /// <summary>
        /// Local property/business tax surcharge (or rebate if negative) in basis points (-1500..+2500).
        /// </summary>
        public int TaxSurchargeBp { get; set; }
        public bool RentControl { get; set; }
        public bool HistoricPreservation { get; set; }
        public bool SpecialEconomicZone { get; set; }
        public bool QuietPolicingOrdinance { get; set; }

        public DistrictModifiers ComputeModifiers()
        {
            int taxDelta = Math.Clamp(TaxSurchargeBp, -1500, 2500);
            int landValue = 0;
            int resDemand = 0;
            int bizDemand = 0;
            int rentCap = 0;
            int security = 0;
            int qol = 0;
            int unrest = 0;
            int productivity = 0;

            if (taxDelta > 0)
            {
                resDemand -= taxDelta / 4;
                bizDemand -= taxDelta / 3;
                unrest += taxDelta / 5;
            }
            else if (taxDelta < 0)
            {
                resDemand += (-taxDelta) / 4;
                bizDemand += (-taxDelta) / 3;
            }

            if (RentControl)
            {
                rentCap += 2500;
                landValue -= 300;
                resDemand -= 100;
                qol += 150;
                unrest -= 150;
            }

            if (HistoricPreservation)
            {
                landValue += 400;
                qol += 250;
                resDemand -= 120;
                bizDemand -= 100;
                productivity -= 80;
            }

            if (SpecialEconomicZone)
            {
                taxDelta -= 300;
                bizDemand += 550;
                productivity += 350;
                landValue += 200;
                qol -= 100;
                unrest += 100;
            }

            if (QuietPolicingOrdinance)
            {
                security += 300;
                qol += 120;
                unrest -= 180;
                bizDemand -= 60;
            }

            return new DistrictModifiers(
                matchingDistrictCount: 1,
                taxDeltaBp: taxDelta,
                landValueBp: landValue,
                residentialDemandBp: resDemand,
                businessDemandBp: bizDemand,
                rentCapBp: rentCap,
                securityBp: security,
                qolBp: qol,
                unrestBp: unrest,
                productivityBp: productivity);
        }
    }

    public readonly struct DistrictModifiers
    {
        public static readonly DistrictModifiers None = new DistrictModifiers();

        public int MatchingDistrictCount { get; }
        public int TaxDeltaBp { get; }
        public int LandValueBp { get; }
        public int ResidentialDemandBp { get; }
        public int BusinessDemandBp { get; }
        public int RentCapBp { get; }
        public int SecurityBp { get; }
        public int QoLBp { get; }
        public int UnrestBp { get; }
        public int ProductivityBp { get; }

        public DistrictModifiers(
            int matchingDistrictCount = 0,
            int taxDeltaBp = 0,
            int landValueBp = 0,
            int residentialDemandBp = 0,
            int businessDemandBp = 0,
            int rentCapBp = 0,
            int securityBp = 0,
            int qolBp = 0,
            int unrestBp = 0,
            int productivityBp = 0)
        {
            MatchingDistrictCount = matchingDistrictCount;
            TaxDeltaBp = taxDeltaBp;
            LandValueBp = landValueBp;
            ResidentialDemandBp = residentialDemandBp;
            BusinessDemandBp = businessDemandBp;
            RentCapBp = rentCapBp;
            SecurityBp = securityBp;
            QoLBp = qolBp;
            UnrestBp = unrestBp;
            ProductivityBp = productivityBp;
        }

        public static DistrictModifiers operator +(DistrictModifiers a, DistrictModifiers b)
        {
            return new DistrictModifiers(
                matchingDistrictCount: a.MatchingDistrictCount + b.MatchingDistrictCount,
                taxDeltaBp: a.TaxDeltaBp + b.TaxDeltaBp,
                landValueBp: a.LandValueBp + b.LandValueBp,
                residentialDemandBp: a.ResidentialDemandBp + b.ResidentialDemandBp,
                businessDemandBp: a.BusinessDemandBp + b.BusinessDemandBp,
                rentCapBp: Math.Clamp(a.RentCapBp + b.RentCapBp, 0, 10000),
                securityBp: a.SecurityBp + b.SecurityBp,
                qolBp: a.QoLBp + b.QoLBp,
                unrestBp: a.UnrestBp + b.UnrestBp,
                productivityBp: a.ProductivityBp + b.ProductivityBp);
        }
    }

    public sealed class DistrictDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public IReadOnlyList<Vec2> Polygon { get; }
        public DistrictOrdinances Ordinances { get; }

        public DistrictDefinition(string id, string name, IReadOnlyList<Vec2> polygon, DistrictOrdinances? ordinances = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("District id required.", nameof(id));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("District name required.", nameof(name));
            if (polygon == null || polygon.Count < 3)
            {
                throw new ArgumentException("District polygon requires at least 3 vertices.", nameof(polygon));
            }

            Id = id;
            Name = name;
            var copy = new Vec2[polygon.Count];
            for (int i = 0; i < polygon.Count; i++)
            {
                copy[i] = polygon[i];
            }

            Polygon = Array.AsReadOnly(copy);
            Ordinances = ordinances ?? new DistrictOrdinances();
        }

        /// <summary>
        /// Deterministic 2D ray-casting point-in-polygon check with boundary segment inclusion.
        /// </summary>
        public bool ContainsPoint(float x, float z)
        {
            int count = Polygon.Count;
            if (count < 3) return false;

            bool inside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                Vec2 a = Polygon[j];
                Vec2 b = Polygon[i];

                if (IsPointOnSegment(x, z, a, b))
                {
                    return true;
                }

                bool crossesY = (a.Z > z) != (b.Z > z);
                if (crossesY)
                {
                    float intersectX = a.X + ((z - a.Z) * (b.X - a.X) / (b.Z - a.Z));
                    if (x < intersectX)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        private static bool IsPointOnSegment(float px, float pz, Vec2 a, Vec2 b)
        {
            const float eps = 1e-4f;
            float cross = ((pz - a.Z) * (b.X - a.X)) - ((px - a.X) * (b.Z - a.Z));
            if (Math.Abs(cross) > eps)
            {
                return false;
            }

            float minX = Math.Min(a.X, b.X) - eps;
            float maxX = Math.Max(a.X, b.X) + eps;
            float minZ = Math.Min(a.Z, b.Z) - eps;
            float maxZ = Math.Max(a.Z, b.Z) + eps;
            return px >= minX && px <= maxX && pz >= minZ && pz <= maxZ;
        }
    }

    public sealed class NewsEvent
    {
        public string Id { get; }
        public NewsEventCategory Category { get; }
        public int MonthIndex { get; }
        public int Year { get; }
        public string Title { get; }
        public string Body { get; }

        public NewsEvent(string id, NewsEventCategory category, int monthIndex, int year, string title, string body)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Category = category;
            MonthIndex = monthIndex;
            Year = year;
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Body = body ?? throw new ArgumentNullException(nameof(body));
        }
    }

    public sealed class PolicyEnactResult
    {
        public bool Success { get; }
        public bool Changed { get; }
        public string? Error { get; }
        public NewsEvent? GeneratedEvent { get; }
        public GovernmentType NewGovernmentType { get; }

        public PolicyEnactResult(
            bool success,
            bool changed,
            string? error,
            NewsEvent? generatedEvent,
            GovernmentType newGovernmentType)
        {
            Success = success;
            Changed = changed;
            Error = error;
            GeneratedEvent = generatedEvent;
            NewGovernmentType = newGovernmentType;
        }
    }

    public sealed class StatecraftState
    {
        public ulong WorldSeed { get; set; } = 1UL;
        public int LastMonthIndex { get; set; } = 0;
        public int LastYear { get; set; } = 2025;

        public Dictionary<string, int> ActivePolicyStances { get; } =
            new Dictionary<string, int>(StringComparer.Ordinal);

        public PoliticalCompassPoint Compass { get; set; } =
            new PoliticalCompassPoint(0, 0, GovernmentType.CivicRepublic);

        public VoterBlocShares VoterBlocs { get; set; } = VoterBlocShares.Default;
        public ApprovalBreakdown Approval { get; set; } = ApprovalBreakdown.Neutral;

        public int ElectionCycleMonths { get; set; } = 48;
        public int MonthsUntilElection { get; set; } = 48;
        public int ElectionsHeld { get; set; } = 0;
        public RulingCoalition RulingCoalition { get; set; } = RulingCoalition.CenterCoalition;
        public bool IsAutocracy { get; set; } = false;

        public int PolicyShockCooldownMonths { get; set; } = 0;
        public int PolicyShockBp { get; set; } = 0;

        public CentralBankState CentralBank { get; } = new CentralBankState();

        public int GiniBp { get; set; } = 3200;
        public int UnrestScoreBp { get; set; } = 0;
        public UnrestLevel UnrestLevel { get; set; } = UnrestLevel.Calm;

        public List<DistrictDefinition> Districts { get; } = new List<DistrictDefinition>();
        public List<NewsEvent> RecentNews { get; } = new List<NewsEvent>();
        public List<CustomPolicySpec> CustomPolicies { get; } = new List<CustomPolicySpec>();
        public ParliamentSnapshot Parliament { get; set; } = CoalitionParliament.Evaluate(
            VoterBlocShares.Default,
            RulingCoalition.CenterCoalition,
            ApprovalBreakdown.DefaultBaseBp,
            0,
            false);
        public int NoConfidenceVotesTriggered { get; set; } = 0;
        public int SnapElectionsCalled { get; set; } = 0;
        public int NoConfidenceCooldownMonths { get; set; } = 0;

        public int GetPolicyStance(string policyId)
        {
            return ActivePolicyStances.TryGetValue(policyId, out int stance) ? stance : 0;
        }

        public int CountEnabledCustomPolicies()
        {
            int count = 0;
            for (int i = 0; i < CustomPolicies.Count; i++)
            {
                if (CustomPolicies[i].Enabled)
                {
                    count++;
                }
            }

            return count;
        }

        public int CountActiveNonNeutralPolicies()
        {
            int count = 0;
            foreach (KeyValuePair<string, int> kv in ActivePolicyStances)
            {
                if (kv.Value > 0)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// Exact additive modifiers and events emitted by StatecraftEngine.StepMonth for CSM's
    /// Budget, Economy, and LotUtils hooks. Pure integer basis points and minor units.
    /// </summary>
    public sealed class StatecraftTickResult
    {
        public int TaxRevenueModifierBp { get; }
        public long MonthlyPolicyUpkeepMinor { get; }
        public long MoneyPrintedThisMonthMinor { get; }
        public int BondInterestSpreadBp { get; }
        public int ResidentialDemandModifierBp { get; }
        public int BusinessDemandModifierBp { get; }
        public int SocialMobilityModifierBp { get; }
        public int LandValueModifierBp { get; }
        public int QoLModifierBp { get; }
        public int ProductivityModifierBp { get; }
        public int SecurityModifierBp { get; }
        public int AnnualizedInflationBp { get; }
        public int GiniBp { get; }
        public UnrestLevel UnrestLevel { get; }
        public CreditRating CreditRating { get; }
        public GovernmentType GovernmentType { get; }
        public ApprovalBreakdown Approval { get; }
        public VoterBlocShares VoterBlocs { get; }
        public IReadOnlyList<NewsEvent> GeneratedNews { get; }

        public StatecraftTickResult(
            int taxRevenueModifierBp,
            long monthlyPolicyUpkeepMinor,
            long moneyPrintedThisMonthMinor,
            int bondInterestSpreadBp,
            int residentialDemandModifierBp,
            int businessDemandModifierBp,
            int socialMobilityModifierBp,
            int landValueModifierBp,
            int qolModifierBp,
            int productivityModifierBp,
            int securityModifierBp,
            int annualizedInflationBp,
            int giniBp,
            UnrestLevel unrestLevel,
            CreditRating creditRating,
            GovernmentType governmentType,
            ApprovalBreakdown approval,
            VoterBlocShares voterBlocs,
            IReadOnlyList<NewsEvent> generatedNews)
        {
            TaxRevenueModifierBp = taxRevenueModifierBp;
            MonthlyPolicyUpkeepMinor = monthlyPolicyUpkeepMinor;
            MoneyPrintedThisMonthMinor = moneyPrintedThisMonthMinor;
            BondInterestSpreadBp = bondInterestSpreadBp;
            ResidentialDemandModifierBp = residentialDemandModifierBp;
            BusinessDemandModifierBp = businessDemandModifierBp;
            SocialMobilityModifierBp = socialMobilityModifierBp;
            LandValueModifierBp = landValueModifierBp;
            QoLModifierBp = qolModifierBp;
            ProductivityModifierBp = productivityModifierBp;
            SecurityModifierBp = securityModifierBp;
            AnnualizedInflationBp = annualizedInflationBp;
            GiniBp = giniBp;
            UnrestLevel = unrestLevel;
            CreditRating = creditRating;
            GovernmentType = governmentType;
            Approval = approval;
            VoterBlocs = voterBlocs;
            GeneratedNews = generatedNews;
        }
    }
}
