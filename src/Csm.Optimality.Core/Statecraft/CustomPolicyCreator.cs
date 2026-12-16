using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    public enum CustomPolicyBenefitLever
    {
        Education = 0,
        QualityOfLife = 1,
        SocialMobility = 2,
        Security = 3,
        BusinessGrowth = 4,
        LandValue = 5
    }

    public enum CustomPolicyCostLever
    {
        MunicipalUpkeep = 0,
        EconomicFreedom = 1,
        CivilLiberties = 2
    }

    /// <summary>
    /// Player-authored Capitol custom city law with bounded integer basis-point trade-offs.
    /// Zero floating-point math.
    /// </summary>
    public sealed class CustomPolicySpec
    {
        public string Id { get; }
        public string Name { get; }
        public CustomPolicyBenefitLever PrimaryBenefit { get; }
        public int PrimaryBenefitBp { get; }
        public CustomPolicyBenefitLever? SecondaryBenefit { get; }
        public int SecondaryBenefitBp { get; }
        public CustomPolicyCostLever CostLever { get; }
        public int CostMagnitudeBp { get; }
        public bool Enabled { get; set; }

        public int TotalBenefitBp => PrimaryBenefitBp + (SecondaryBenefit.HasValue ? SecondaryBenefitBp : 0);

        public CustomPolicySpec(
            string id,
            string name,
            CustomPolicyBenefitLever primaryBenefit,
            int primaryBenefitBp,
            CustomPolicyBenefitLever? secondaryBenefit,
            int secondaryBenefitBp,
            CustomPolicyCostLever costLever,
            int costMagnitudeBp,
            bool enabled = true)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            PrimaryBenefit = primaryBenefit;
            PrimaryBenefitBp = primaryBenefitBp;
            SecondaryBenefit = secondaryBenefit;
            SecondaryBenefitBp = secondaryBenefit.HasValue ? secondaryBenefitBp : 0;
            CostLever = costLever;
            CostMagnitudeBp = costMagnitudeBp;
            Enabled = enabled;
        }

        public PolicyEffects ComputeEffects()
        {
            if (!Enabled)
            {
                return PolicyEffects.Zero;
            }

            PolicyEffects total = BuildBenefitEffects(PrimaryBenefit, PrimaryBenefitBp);
            if (SecondaryBenefit.HasValue && SecondaryBenefitBp > 0)
            {
                total = total + BuildBenefitEffects(SecondaryBenefit.Value, SecondaryBenefitBp);
            }

            total = total + BuildCostEffects(CostLever, CostMagnitudeBp);
            return total;
        }

        private static PolicyEffects BuildBenefitEffects(CustomPolicyBenefitLever lever, int bp)
        {
            int magnitude = Math.Max(0, bp);
            switch (lever)
            {
                case CustomPolicyBenefitLever.Education:
                    return new PolicyEffects(
                        socialMobilityBp: (magnitude * 3) / 4,
                        productivityBp: (magnitude * 2) / 3,
                        qolBp: magnitude / 4);

                case CustomPolicyBenefitLever.QualityOfLife:
                    return new PolicyEffects(
                        qolBp: magnitude,
                        residentialDemandBp: magnitude / 2,
                        unrestBp: -(magnitude / 3));

                case CustomPolicyBenefitLever.SocialMobility:
                    return new PolicyEffects(
                        socialMobilityBp: magnitude,
                        qolBp: magnitude / 3,
                        unrestBp: -(magnitude / 4));

                case CustomPolicyBenefitLever.Security:
                    return new PolicyEffects(
                        securityBp: magnitude,
                        unrestBp: -(magnitude / 2),
                        landValueBp: magnitude / 4);

                case CustomPolicyBenefitLever.BusinessGrowth:
                    return new PolicyEffects(
                        businessDemandBp: magnitude,
                        productivityBp: magnitude / 2,
                        taxRevenueBp: magnitude / 3);

                case CustomPolicyBenefitLever.LandValue:
                    return new PolicyEffects(
                        landValueBp: magnitude,
                        residentialDemandBp: magnitude / 3,
                        taxRevenueBp: magnitude / 4);

                default:
                    return PolicyEffects.Zero;
            }
        }

        private static PolicyEffects BuildCostEffects(CustomPolicyCostLever lever, int bp)
        {
            int magnitude = Math.Max(0, bp);
            switch (lever)
            {
                case CustomPolicyCostLever.MunicipalUpkeep:
                    // Each 100 bp of upkeep cost adds 150 minor units ($1.50) per capita/month
                    long upkeepMinor = ((long)magnitude * 3L) / 2L;
                    return new PolicyEffects(
                        upkeepPerCapitaMinor: upkeepMinor,
                        economicFreedomBp: -(magnitude / 4));

                case CustomPolicyCostLever.EconomicFreedom:
                    return new PolicyEffects(
                        economicFreedomBp: -(magnitude * 2),
                        businessDemandBp: -(magnitude / 2),
                        taxRevenueBp: -(magnitude / 5));

                case CustomPolicyCostLever.CivilLiberties:
                    return new PolicyEffects(
                        civilLibertiesBp: -(magnitude * 2),
                        unrestBp: magnitude / 3,
                        residentialDemandBp: -(magnitude / 4));

                default:
                    return PolicyEffects.Zero;
            }
        }
    }

    /// <summary>
    /// Capitol Custom Policy Creator inspired by Citystate II:
    /// allows authoring up to 8 balanced city laws with bounded integer bp trade-offs.
    /// </summary>
    public static class CustomPolicyCreator
    {
        public const int MaxCustomPolicies = 8;
        public const int MinBenefitBp = 100;
        public const int MaxPrimaryBenefitBp = 600;
        public const int MaxSecondaryBenefitBp = 400;
        public const int MaxTotalBenefitBp = 800;
        public const int MaxCostBp = 1200;
        public const int MaxNameLength = 64;

        /// <summary>
        /// Minimum mandatory balancing cost in basis points (80% of total positive benefit bp).
        /// </summary>
        public static int ComputeMinimumRequiredCostBp(int totalBenefitBp)
        {
            int clamped = Math.Max(MinBenefitBp, totalBenefitBp);
            return Math.Max(MinBenefitBp, (clamped * 80) / 100);
        }

        public static bool TryValidate(CustomPolicySpec? spec, out string? error)
        {
            if (spec == null)
            {
                error = "Custom policy specification is required.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(spec.Id))
            {
                error = "Custom policy id is required.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(spec.Name) || spec.Name.Trim().Length > MaxNameLength)
            {
                error = $"Custom policy name must be 1..{MaxNameLength} characters.";
                return false;
            }

            if (!Enum.IsDefined(typeof(CustomPolicyBenefitLever), spec.PrimaryBenefit))
            {
                error = "Invalid primary benefit lever.";
                return false;
            }

            if (spec.PrimaryBenefitBp < MinBenefitBp || spec.PrimaryBenefitBp > MaxPrimaryBenefitBp)
            {
                error = $"Primary benefit must be between {MinBenefitBp} and {MaxPrimaryBenefitBp} bp.";
                return false;
            }

            if (spec.SecondaryBenefit.HasValue)
            {
                if (!Enum.IsDefined(typeof(CustomPolicyBenefitLever), spec.SecondaryBenefit.Value))
                {
                    error = "Invalid secondary benefit lever.";
                    return false;
                }

                if (spec.SecondaryBenefit.Value == spec.PrimaryBenefit)
                {
                    error = "Secondary benefit lever must differ from primary benefit lever.";
                    return false;
                }

                if (spec.SecondaryBenefitBp < MinBenefitBp || spec.SecondaryBenefitBp > MaxSecondaryBenefitBp)
                {
                    error = $"Secondary benefit must be between {MinBenefitBp} and {MaxSecondaryBenefitBp} bp.";
                    return false;
                }
            }
            else if (spec.SecondaryBenefitBp != 0)
            {
                error = "Secondary benefit bp must be 0 when no secondary lever is selected.";
                return false;
            }

            if (spec.TotalBenefitBp > MaxTotalBenefitBp)
            {
                error = $"Combined benefit ({spec.TotalBenefitBp} bp) exceeds maximum {MaxTotalBenefitBp} bp.";
                return false;
            }

            if (!Enum.IsDefined(typeof(CustomPolicyCostLever), spec.CostLever))
            {
                error = "Invalid balancing cost lever.";
                return false;
            }

            int minCost = ComputeMinimumRequiredCostBp(spec.TotalBenefitBp);
            if (spec.CostMagnitudeBp < minCost)
            {
                error = $"Mandatory balancing cost ({spec.CostMagnitudeBp} bp) must be at least {minCost} bp.";
                return false;
            }

            if (spec.CostMagnitudeBp > MaxCostBp)
            {
                error = $"Balancing cost ({spec.CostMagnitudeBp} bp) exceeds maximum {MaxCostBp} bp.";
                return false;
            }

            error = null;
            return true;
        }

        public static CustomPolicySpec CreateBalanced(
            string id,
            string name,
            CustomPolicyBenefitLever primaryBenefit,
            int primaryBenefitBp,
            CustomPolicyBenefitLever? secondaryBenefit,
            int secondaryBenefitBp,
            CustomPolicyCostLever costLever,
            int costMagnitudeBp,
            bool enabled = true)
        {
            var spec = new CustomPolicySpec(
                id: id,
                name: name,
                primaryBenefit: primaryBenefit,
                primaryBenefitBp: primaryBenefitBp,
                secondaryBenefit: secondaryBenefit,
                secondaryBenefitBp: secondaryBenefitBp,
                costLever: costLever,
                costMagnitudeBp: costMagnitudeBp,
                enabled: enabled);

            if (!TryValidate(spec, out string? error))
            {
                throw new ArgumentException(error ?? "Invalid custom policy specification.");
            }

            return spec;
        }

        public static PolicyEffects AggregateEffects(IReadOnlyList<CustomPolicySpec>? customPolicies)
        {
            if (customPolicies == null || customPolicies.Count == 0)
            {
                return PolicyEffects.Zero;
            }

            PolicyEffects sum = PolicyEffects.Zero;
            for (int i = 0; i < customPolicies.Count; i++)
            {
                CustomPolicySpec spec = customPolicies[i];
                if (spec != null && spec.Enabled)
                {
                    sum = sum + spec.ComputeEffects();
                }
            }

            return sum;
        }

        public static string GetBenefitLabel(CustomPolicyBenefitLever lever)
        {
            switch (lever)
            {
                case CustomPolicyBenefitLever.Education: return "Education";
                case CustomPolicyBenefitLever.QualityOfLife: return "Quality of Life";
                case CustomPolicyBenefitLever.SocialMobility: return "Social Mobility";
                case CustomPolicyBenefitLever.Security: return "Public Security";
                case CustomPolicyBenefitLever.BusinessGrowth: return "Business Growth";
                case CustomPolicyBenefitLever.LandValue: return "Land Value";
                default: return lever.ToString();
            }
        }

        public static string GetCostLabel(CustomPolicyCostLever lever)
        {
            switch (lever)
            {
                case CustomPolicyCostLever.MunicipalUpkeep: return "Municipal Upkeep";
                case CustomPolicyCostLever.EconomicFreedom: return "Economic Freedom Cost";
                case CustomPolicyCostLever.CivilLiberties: return "Civil Liberties Cost";
                default: return lever.ToString();
            }
        }
    }
}
