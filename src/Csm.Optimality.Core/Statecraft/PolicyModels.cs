using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    public enum PolicyDomain
    {
        FiscalAndTax = 0,
        HousingAndUrbanism = 1,
        LaborAndWelfare = 2,
        CivilLibertiesAndJustice = 3,
        EnergyClimateAndIndustry = 4,
        ExternalTradeAndSecurity = 5
    }

    /// <summary>
    /// Integer fixed-point policy effect deltas.
    /// All rates/modifiers are signed basis points (100 bp = 1.00%); upkeep is signed minor units (cents) per citizen per month.
    /// Zero floating-point math.
    /// </summary>
    public readonly struct PolicyEffects
    {
        public static readonly PolicyEffects Zero = new PolicyEffects();

        public int EconomicFreedomBp { get; }
        public int CivilLibertiesBp { get; }
        public int TaxRevenueBp { get; }
        public long UpkeepPerCapitaMinor { get; }
        public int ResidentialDemandBp { get; }
        public int BusinessDemandBp { get; }
        public int SocialMobilityBp { get; }
        public int InflationBp { get; }
        public int LandValueBp { get; }
        public int QoLBp { get; }
        public int ProductivityBp { get; }
        public int SecurityBp { get; }
        public int UnrestBp { get; }

        public PolicyEffects(
            int economicFreedomBp = 0,
            int civilLibertiesBp = 0,
            int taxRevenueBp = 0,
            long upkeepPerCapitaMinor = 0L,
            int residentialDemandBp = 0,
            int businessDemandBp = 0,
            int socialMobilityBp = 0,
            int inflationBp = 0,
            int landValueBp = 0,
            int qolBp = 0,
            int productivityBp = 0,
            int securityBp = 0,
            int unrestBp = 0)
        {
            EconomicFreedomBp = economicFreedomBp;
            CivilLibertiesBp = civilLibertiesBp;
            TaxRevenueBp = taxRevenueBp;
            UpkeepPerCapitaMinor = upkeepPerCapitaMinor;
            ResidentialDemandBp = residentialDemandBp;
            BusinessDemandBp = businessDemandBp;
            SocialMobilityBp = socialMobilityBp;
            InflationBp = inflationBp;
            LandValueBp = landValueBp;
            QoLBp = qolBp;
            ProductivityBp = productivityBp;
            SecurityBp = securityBp;
            UnrestBp = unrestBp;
        }

        public bool IsZero =>
            EconomicFreedomBp == 0 &&
            CivilLibertiesBp == 0 &&
            TaxRevenueBp == 0 &&
            UpkeepPerCapitaMinor == 0L &&
            ResidentialDemandBp == 0 &&
            BusinessDemandBp == 0 &&
            SocialMobilityBp == 0 &&
            InflationBp == 0 &&
            LandValueBp == 0 &&
            QoLBp == 0 &&
            ProductivityBp == 0 &&
            SecurityBp == 0 &&
            UnrestBp == 0;

        public static PolicyEffects operator +(PolicyEffects a, PolicyEffects b)
        {
            return new PolicyEffects(
                economicFreedomBp: a.EconomicFreedomBp + b.EconomicFreedomBp,
                civilLibertiesBp: a.CivilLibertiesBp + b.CivilLibertiesBp,
                taxRevenueBp: a.TaxRevenueBp + b.TaxRevenueBp,
                upkeepPerCapitaMinor: a.UpkeepPerCapitaMinor + b.UpkeepPerCapitaMinor,
                residentialDemandBp: a.ResidentialDemandBp + b.ResidentialDemandBp,
                businessDemandBp: a.BusinessDemandBp + b.BusinessDemandBp,
                socialMobilityBp: a.SocialMobilityBp + b.SocialMobilityBp,
                inflationBp: a.InflationBp + b.InflationBp,
                landValueBp: a.LandValueBp + b.LandValueBp,
                qolBp: a.QoLBp + b.QoLBp,
                productivityBp: a.ProductivityBp + b.ProductivityBp,
                securityBp: a.SecurityBp + b.SecurityBp,
                unrestBp: a.UnrestBp + b.UnrestBp);
        }
    }

    public sealed class PolicyStance
    {
        public int Index { get; }
        public string Id { get; }
        public string Name { get; }
        public string Summary { get; }
        public PolicyEffects Effects { get; }

        public PolicyStance(int index, string id, string name, string summary, PolicyEffects effects)
        {
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Stance id required.", nameof(id));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Stance name required.", nameof(name));
            if (string.IsNullOrWhiteSpace(summary)) throw new ArgumentException("Stance summary required.", nameof(summary));

            Index = index;
            Id = id;
            Name = name;
            Summary = summary;
            Effects = effects;
        }
    }

    public sealed class PolicyDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public PolicyDomain Domain { get; }
        public string Description { get; }
        public IReadOnlyList<PolicyStance> Stances { get; }

        public PolicyDefinition(
            string id,
            string name,
            PolicyDomain domain,
            string description,
            IReadOnlyList<PolicyStance> stances)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Policy id required.", nameof(id));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Policy name required.", nameof(name));
            if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Policy description required.", nameof(description));
            if (stances == null || stances.Count < 3 || stances.Count > 4)
            {
                throw new ArgumentException("Policy must define 3 to 4 stances.", nameof(stances));
            }

            Id = id;
            Name = name;
            Domain = domain;
            Description = description;
            Stances = stances;
        }
    }
}
