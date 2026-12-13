using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    /// <summary>
    /// Authoritative catalog of 36 modern civic-economic policies across 6 domains (6 per domain).
    /// Stance index 0 is always the neutral baseline (PolicyEffects.Zero) so existing saves start with zero shock.
    /// </summary>
    public static class PolicyCatalog
    {
        private static readonly IReadOnlyList<PolicyDefinition> AllPolicies;
        private static readonly Dictionary<string, PolicyDefinition> PoliciesById;

        static PolicyCatalog()
        {
            var list = BuildPolicies();
            AllPolicies = list.AsReadOnly();
            PoliciesById = new Dictionary<string, PolicyDefinition>(list.Count, StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                PoliciesById.Add(list[i].Id, list[i]);
            }
        }

        public static IReadOnlyList<PolicyDefinition> All => AllPolicies;

        public static PolicyDefinition GetById(string policyId)
        {
            if (policyId == null) throw new ArgumentNullException(nameof(policyId));
            if (!PoliciesById.TryGetValue(policyId, out PolicyDefinition? def))
            {
                throw new KeyNotFoundException($"Unknown policy id: '{policyId}'.");
            }

            return def;
        }

        public static bool TryGetById(string policyId, out PolicyDefinition? definition)
        {
            if (string.IsNullOrEmpty(policyId))
            {
                definition = null;
                return false;
            }

            return PoliciesById.TryGetValue(policyId, out definition);
        }

        public static IReadOnlyList<PolicyDefinition> GetByDomain(PolicyDomain domain)
        {
            var result = new List<PolicyDefinition>(6);
            for (int i = 0; i < AllPolicies.Count; i++)
            {
                if (AllPolicies[i].Domain == domain)
                {
                    result.Add(AllPolicies[i]);
                }
            }

            return result;
        }

        public static PolicyEffects AggregateEffects(IReadOnlyDictionary<string, int> activeStances)
        {
            if (activeStances == null) throw new ArgumentNullException(nameof(activeStances));

            PolicyEffects total = PolicyEffects.Zero;
            for (int i = 0; i < AllPolicies.Count; i++)
            {
                PolicyDefinition policy = AllPolicies[i];
                if (activeStances.TryGetValue(policy.Id, out int stanceIdx) &&
                    stanceIdx > 0 &&
                    stanceIdx < policy.Stances.Count)
                {
                    total = total + policy.Stances[stanceIdx].Effects;
                }
            }

            return total;
        }

        private static PolicyDefinition Define(
            string id,
            string name,
            PolicyDomain domain,
            string description,
            params PolicyStance[] stances)
        {
            return new PolicyDefinition(id, name, domain, description, Array.AsReadOnly(stances));
        }

        private static PolicyStance Neutral(string id, string name, string summary)
        {
            return new PolicyStance(0, id, name, summary, PolicyEffects.Zero);
        }

        private static List<PolicyDefinition> BuildPolicies()
        {
            return new List<PolicyDefinition>(36)
            {
                // =====================================================================
                // DOMAIN 0: FISCAL & TAX (6 policies)
                // =====================================================================
                Define(
                    "fiscal_income_tax",
                    "Income Tax Structure",
                    PolicyDomain.FiscalAndTax,
                    "Sets the progressivity and top marginal burden of municipal personal income taxes.",
                    Neutral("balanced", "Balanced Brackets", "Standard progressive brackets matching baseline city expectations."),
                    new PolicyStance(1, "flat_low", "Flat Low Tax", "Low uniform rate attracting high earners and business founders.",
                        new PolicyEffects(economicFreedomBp: 750, civilLibertiesBp: 100, taxRevenueBp: -600, residentialDemandBp: 150, businessDemandBp: 350, socialMobilityBp: -150, landValueBp: 200, unrestBp: 100)),
                    new PolicyStance(2, "progressive_surtax", "Progressive High-Earner Surtax", "Steep top brackets funding mobility and social investment.",
                        new PolicyEffects(economicFreedomBp: -700, civilLibertiesBp: 0, taxRevenueBp: 800, residentialDemandBp: -100, businessDemandBp: -250, socialMobilityBp: 350, qolBp: 150, unrestBp: -100)),
                    new PolicyStance(3, "zero_income_consumption", "Zero Income Tax", "Eliminates personal income tax entirely in favor of consumption and fees.",
                        new PolicyEffects(economicFreedomBp: 950, civilLibertiesBp: 250, taxRevenueBp: -1100, residentialDemandBp: 250, businessDemandBp: 500, socialMobilityBp: -300, inflationBp: 150, landValueBp: 300, unrestBp: 200))
                ),

                Define(
                    "fiscal_corporate_tax",
                    "Corporate Taxation",
                    PolicyDomain.FiscalAndTax,
                    "Determines business profit taxation and public equity participation.",
                    Neutral("standard", "Standard Corporate Rate", "Baseline municipal business profit tax."),
                    new PolicyStance(1, "business_haven", "Low-Tax Business Haven", "Aggressive corporate tax cuts to draw headquarters and capital.",
                        new PolicyEffects(economicFreedomBp: 850, taxRevenueBp: -700, businessDemandBp: 600, socialMobilityBp: -100, landValueBp: 200, productivityBp: 250, unrestBp: 120)),
                    new PolicyStance(2, "windfall_tax", "Windfall & Excess Profit Tax", "Surcharge on outsized corporate margins and monopoly rents.",
                        new PolicyEffects(economicFreedomBp: -650, taxRevenueBp: 750, businessDemandBp: -350, socialMobilityBp: 200, inflationBp: -50, unrestBp: -120)),
                    new PolicyStance(3, "sovereign_equity", "Sovereign Equity Co-Ownership", "Requires public equity stakes in major regulated municipal enterprises.",
                        new PolicyEffects(economicFreedomBp: -1000, civilLibertiesBp: -250, taxRevenueBp: 500, upkeepPerCapitaMinor: 80, businessDemandBp: -550, socialMobilityBp: 150, productivityBp: -150, unrestBp: 150))
                ),

                Define(
                    "fiscal_land_value_tax",
                    "Land Value Taxation",
                    PolicyDomain.FiscalAndTax,
                    "Shifts property taxation between unimproved land value and built structures.",
                    Neutral("standard_property", "Standard Property Tax", "Baseline combined tax on land and improvements."),
                    new PolicyStance(1, "split_rate_lvt", "Split-Rate Land Value Tax", "Taxes unimproved land higher than buildings to reward infill construction.",
                        new PolicyEffects(economicFreedomBp: 200, taxRevenueBp: 250, residentialDemandBp: 200, businessDemandBp: 200, socialMobilityBp: 150, landValueBp: -100, productivityBp: 150)),
                    new PolicyStance(2, "georgist_lvt", "Full Georgist LVT", "Captures the majority of unimproved land rent while untaxing construction.",
                        new PolicyEffects(economicFreedomBp: 300, civilLibertiesBp: 100, taxRevenueBp: 450, residentialDemandBp: 350, businessDemandBp: 300, socialMobilityBp: 300, landValueBp: -350, productivityBp: 250, unrestBp: -50)),
                    new PolicyStance(3, "property_tax_cap", "Property Tax Cap", "Caps annual property assessment growth for incumbent landowners.",
                        new PolicyEffects(economicFreedomBp: 450, taxRevenueBp: -500, residentialDemandBp: -150, socialMobilityBp: -250, landValueBp: 400, unrestBp: 100))
                ),

                Define(
                    "fiscal_sales_vat",
                    "Consumption & VAT",
                    PolicyDomain.FiscalAndTax,
                    "Regulates municipal sales taxes, value-added taxes, and luxury excises.",
                    Neutral("moderate_sales", "Moderate Sales Tax", "Balanced municipal retail sales tax."),
                    new PolicyStance(1, "broad_high_vat", "Broad High VAT", "High general consumption tax raising broad revenue at higher living costs.",
                        new PolicyEffects(economicFreedomBp: -250, taxRevenueBp: 850, residentialDemandBp: -200, businessDemandBp: -150, socialMobilityBp: -200, inflationBp: 250, qolBp: -150, unrestBp: 250)),
                    new PolicyStance(2, "zero_essentials", "Zero Essential Goods Tax", "Exempts groceries, medicine, and transit passes from sales tax.",
                        new PolicyEffects(economicFreedomBp: -200, taxRevenueBp: -350, residentialDemandBp: 200, socialMobilityBp: 200, inflationBp: -150, qolBp: 200, unrestBp: -180)),
                    new PolicyStance(3, "luxury_excise", "Luxury Goods Excise", "Targets high-end consumption with a dedicated municipal excise.",
                        new PolicyEffects(economicFreedomBp: -400, taxRevenueBp: 350, businessDemandBp: -100, socialMobilityBp: 100, landValueBp: -50, unrestBp: -80))
                ),

                Define(
                    "fiscal_sovereign_debt",
                    "Fiscal Rule & Debt Cap",
                    PolicyDomain.FiscalAndTax,
                    "Governs municipal borrowing limits, deficit buffers, and rainy-day reserves.",
                    Neutral("pragmatic", "Pragmatic Balanced Budget", "Flexible budget management without statutory austerity or stimulus mandates."),
                    new PolicyStance(1, "debt_brake", "Constitutional Debt Brake", "Strict statutory spending ceiling preserving AAA solvency at the cost of services.",
                        new PolicyEffects(economicFreedomBp: 600, taxRevenueBp: 100, upkeepPerCapitaMinor: -120, residentialDemandBp: -100, businessDemandBp: 150, inflationBp: -150, qolBp: -150, unrestBp: 150)),
                    new PolicyStance(2, "keynesian_stimulus", "Counter-Cyclical Stimulus", "Authorizes deficit-financed public works to sustain demand and jobs.",
                        new PolicyEffects(economicFreedomBp: -550, taxRevenueBp: -100, upkeepPerCapitaMinor: 220, residentialDemandBp: 200, businessDemandBp: 250, socialMobilityBp: 150, inflationBp: 200, qolBp: 150, productivityBp: 100, unrestBp: -150)),
                    new PolicyStance(3, "sovereign_reserve", "Sovereign Wealth Reserve Mandate", "Channels surpluses into a long-term endowment fund.",
                        new PolicyEffects(economicFreedomBp: -150, taxRevenueBp: 250, upkeepPerCapitaMinor: 60, businessDemandBp: 100, inflationBp: -100, landValueBp: 150))
                ),

                Define(
                    "fiscal_central_bank_mandate",
                    "Central Bank Independence",
                    PolicyDomain.FiscalAndTax,
                    "Defines the monetary authority's independence and inflation versus growth priority.",
                    Neutral("dual_mandate", "Dual Mandate Independent", "Balanced independent central bank targeting low inflation and stable jobs."),
                    new PolicyStance(1, "inflation_hawk", "Strict Inflation Hawk", "Prioritizes price stability and currency credibility above short-term growth.",
                        new PolicyEffects(economicFreedomBp: 450, businessDemandBp: -100, inflationBp: -300, landValueBp: 100, productivityBp: 50, unrestBp: 80)),
                    new PolicyStance(2, "growth_accommodative", "Growth-First Accommodative", "Keeps credit loose to drive expansion even under rising prices.",
                        new PolicyEffects(economicFreedomBp: -150, residentialDemandBp: 150, businessDemandBp: 350, inflationBp: 300, productivityBp: 100)),
                    new PolicyStance(3, "monetary_financing", "State-Directed Monetary Financing", "Subordinates the central bank to treasury spending priorities.",
                        new PolicyEffects(economicFreedomBp: -850, civilLibertiesBp: -450, taxRevenueBp: 200, businessDemandBp: -250, inflationBp: 600, landValueBp: -200, unrestBp: 250))
                ),

                // =====================================================================
                // DOMAIN 1: HOUSING & URBANISM (6 policies)
                // =====================================================================
                Define(
                    "housing_zoning",
                    "Zoning & Land Use",
                    PolicyDomain.HousingAndUrbanism,
                    "Controls allowable building density, mixed-use development, and approval rules.",
                    Neutral("mixed_municipal", "Mixed Municipal Zoning", "Conventional Euclidean and mixed-use zoning districts."),
                    new PolicyStance(1, "by_right_upzoning", "By-Right Upzoning (YIMBY)", "Allows multi-family housing and corner retail by right across neighborhoods.",
                        new PolicyEffects(economicFreedomBp: 550, civilLibertiesBp: 200, residentialDemandBp: 450, businessDemandBp: 250, socialMobilityBp: 250, inflationBp: -150, landValueBp: -150, productivityBp: 200, unrestBp: -100)),
                    new PolicyStance(2, "single_family_only", "Strict Single-Family Preservation", "Restricts residential lots to low-density detached homes.",
                        new PolicyEffects(economicFreedomBp: -300, civilLibertiesBp: -200, residentialDemandBp: -300, businessDemandBp: -150, socialMobilityBp: -300, inflationBp: 200, landValueBp: 450, qolBp: 100, unrestBp: 150)),
                    new PolicyStance(3, "transit_oriented", "Transit-Oriented Form Code", "Concentrates high-density mixed-use towers along transit corridors.",
                        new PolicyEffects(economicFreedomBp: -100, upkeepPerCapitaMinor: 50, residentialDemandBp: 300, businessDemandBp: 200, socialMobilityBp: 200, inflationBp: -80, landValueBp: 150, qolBp: 200, productivityBp: 200))
                ),

                Define(
                    "housing_rent_regulation",
                    "Rent Regulation",
                    PolicyDomain.HousingAndUrbanism,
                    "Regulates residential lease caps, eviction notice periods, and renewal terms.",
                    Neutral("market_notice", "Market Leases with Notice", "Standard market rent setting with statutory tenant notice periods."),
                    new PolicyStance(1, "strict_rent_freeze", "Strict Rent Freeze", "Freezes existing rents at zero increase; protects incumbents but chills new supply.",
                        new PolicyEffects(economicFreedomBp: -800, civilLibertiesBp: -100, residentialDemandBp: -250, businessDemandBp: -150, socialMobilityBp: 100, inflationBp: -150, landValueBp: -400, qolBp: 150, unrestBp: -200)),
                    new PolicyStance(2, "indexed_stabilization", "Inflation-Indexed Stabilization", "Caps annual rent increases to CPI plus a modest maintenance margin.",
                        new PolicyEffects(economicFreedomBp: -350, residentialDemandBp: 50, socialMobilityBp: 150, inflationBp: -80, landValueBp: -100, qolBp: 150, unrestBp: -120)),
                    new PolicyStance(3, "deregulated_leases", "Deregulated Market Leases", "Removes municipal rent and lease caps to maximize developer yield.",
                        new PolicyEffects(economicFreedomBp: 700, civilLibertiesBp: 150, residentialDemandBp: 150, businessDemandBp: 200, socialMobilityBp: -200, inflationBp: 150, landValueBp: 350, qolBp: -150, unrestBp: 200))
                ),

                Define(
                    "housing_public_housing",
                    "Public & Social Housing",
                    PolicyDomain.HousingAndUrbanism,
                    "Sets municipal investment in non-market and mixed-income housing.",
                    Neutral("targeted_vouchers", "Targeted Vouchers", "Modest housing vouchers for acute low-income households."),
                    new PolicyStance(1, "vienna_social", "Vienna-Model Universal Social Housing", "Broad city-owned mixed-income housing estates with permanent affordability.",
                        new PolicyEffects(economicFreedomBp: -750, upkeepPerCapitaMinor: 280, residentialDemandBp: 350, socialMobilityBp: 400, inflationBp: -200, landValueBp: -200, qolBp: 350, unrestBp: -300)),
                    new PolicyStance(2, "inclusionary_zoning", "Inclusionary Zoning Mandate", "Requires private developments to set aside affordable units.",
                        new PolicyEffects(economicFreedomBp: -350, upkeepPerCapitaMinor: 40, residentialDemandBp: -50, socialMobilityBp: 200, landValueBp: -100, qolBp: 150, unrestBp: -100)),
                    new PolicyStance(3, "private_only", "Private-Only Housing Market", "Liquidates public housing programs in favor of private supply.",
                        new PolicyEffects(economicFreedomBp: 750, upkeepPerCapitaMinor: -120, residentialDemandBp: -100, businessDemandBp: 150, socialMobilityBp: -300, landValueBp: 200, qolBp: -200, unrestBp: 250))
                ),

                Define(
                    "housing_transit_priority",
                    "Mobility & Transit Priority",
                    PolicyDomain.HousingAndUrbanism,
                    "Balances street space and capital budgets between mass transit, pedestrians, and automobiles.",
                    Neutral("multimodal", "Balanced Multimodal Streets", "Baseline mix of arterial roads, buses, and sidewalks."),
                    new PolicyStance(1, "fare_free_transit", "Fare-Free Transit & Congestion Pricing", "Reinvests congestion tolls into free, high-frequency public transit.",
                        new PolicyEffects(economicFreedomBp: -350, taxRevenueBp: 150, upkeepPerCapitaMinor: 180, residentialDemandBp: 250, businessDemandBp: 100, socialMobilityBp: 300, qolBp: 350, productivityBp: 250, unrestBp: -120)),
                    new PolicyStance(2, "highway_expansion", "Highway & Parking Expansion", "Prioritizes urban expressways and ample surface/structured parking.",
                        new PolicyEffects(economicFreedomBp: 350, upkeepPerCapitaMinor: 140, residentialDemandBp: 50, businessDemandBp: 200, landValueBp: -100, qolBp: -150, productivityBp: 100)),
                    new PolicyStance(3, "superblocks", "Pedestrianized Superblocks", "Reclaims neighborhood interiors for parks, cycling, and foot traffic.",
                        new PolicyEffects(economicFreedomBp: -200, civilLibertiesBp: 100, upkeepPerCapitaMinor: 90, residentialDemandBp: 250, landValueBp: 250, qolBp: 400, securityBp: 100, unrestBp: -100))
                ),

                Define(
                    "housing_heritage_preservation",
                    "Heritage & Skyline Rules",
                    PolicyDomain.HousingAndUrbanism,
                    "Determines historic district protections versus skyline height liberalization.",
                    Neutral("selective_landmarks", "Selective Landmarking", "Protects designated architectural landmarks without citywide caps."),
                    new PolicyStance(1, "strict_heritage", "Strict Historic Conservation", "Enforces strict facade and height caps across historic districts.",
                        new PolicyEffects(economicFreedomBp: -300, residentialDemandBp: -150, businessDemandBp: -100, landValueBp: 350, qolBp: 200, productivityBp: -100)),
                    new PolicyStance(2, "skyline_liberalization", "High-Rise Vertical Liberalization", "Abolishes height ceilings and shadow caps to maximize urban density.",
                        new PolicyEffects(economicFreedomBp: 550, residentialDemandBp: 300, businessDemandBp: 350, landValueBp: 100, qolBp: -100, productivityBp: 300)),
                    new PolicyStance(3, "adaptive_reuse", "Adaptive Reuse Tax Credits", "Incentivizes converting obsolete offices and warehouses into housing.",
                        new PolicyEffects(economicFreedomBp: 100, taxRevenueBp: -120, residentialDemandBp: 250, socialMobilityBp: 100, landValueBp: 150, qolBp: 150, productivityBp: 100))
                ),

                Define(
                    "housing_short_term_rentals",
                    "Short-Term Rentals & Vacancy",
                    PolicyDomain.HousingAndUrbanism,
                    "Regulates tourist apartment platforms and vacant speculative residential units.",
                    Neutral("registration", "Standard Registration", "Basic municipal host registry with normal lodging taxes."),
                    new PolicyStance(1, "vacancy_tax_str_ban", "Vacancy Tax & STR Ban", "Taxes empty units and restricts whole-home tourist rentals.",
                        new PolicyEffects(economicFreedomBp: -500, civilLibertiesBp: -100, taxRevenueBp: 200, residentialDemandBp: 250, businessDemandBp: -150, socialMobilityBp: 150, inflationBp: -100, landValueBp: -150, unrestBp: -120)),
                    new PolicyStance(2, "open_tourism_rentals", "Open Tourism Rental Market", "Removes municipal limits on short-term residential vacation lets.",
                        new PolicyEffects(economicFreedomBp: 600, civilLibertiesBp: 200, taxRevenueBp: 150, residentialDemandBp: -200, businessDemandBp: 300, inflationBp: 120, landValueBp: 250, unrestBp: 180)),
                    new PolicyStance(3, "seasonal_cap_levy", "Seasonal Cap with Local Levy", "Caps rentals to 90 nights/year and directs levy into housing trusts.",
                        new PolicyEffects(economicFreedomBp: -150, taxRevenueBp: 120, residentialDemandBp: 100, businessDemandBp: 50, qolBp: 80, unrestBp: -50))
                ),

                // =====================================================================
                // DOMAIN 2: LABOR & WELFARE (6 policies)
                // =====================================================================
                Define(
                    "labor_minimum_wage",
                    "Wage Floor Policy",
                    PolicyDomain.LaborAndWelfare,
                    "Sets statutory municipal wage floors and collective wage bargaining norms.",
                    Neutral("indexed_baseline", "Indexed Baseline Wage", "Moderate statutory wage floor indexed to baseline productivity."),
                    new PolicyStance(1, "living_wage", "High Living Wage Mandate", "Raises minimum wages substantially for all urban workers.",
                        new PolicyEffects(economicFreedomBp: -600, businessDemandBp: -250, socialMobilityBp: 350, inflationBp: 200, qolBp: 250, unrestBp: -250)),
                    new PolicyStance(2, "sectoral_bargaining", "Sectoral Collective Bargaining", "Industry-wide tripartite wage boards balancing wages and productivity.",
                        new PolicyEffects(economicFreedomBp: -400, civilLibertiesBp: 100, businessDemandBp: -100, socialMobilityBp: 300, inflationBp: 100, qolBp: 200, productivityBp: 150, unrestBp: -200)),
                    new PolicyStance(3, "market_wages", "Market-Determined Wages", "Abolishes statutory municipal wage floors.",
                        new PolicyEffects(economicFreedomBp: 800, civilLibertiesBp: 150, businessDemandBp: 400, socialMobilityBp: -300, inflationBp: -150, qolBp: -250, productivityBp: 100, unrestBp: 300))
                ),

                Define(
                    "labor_unions",
                    "Labor Organization Rights",
                    PolicyDomain.LaborAndWelfare,
                    "Defines union recognition, workplace codetermination, and strike protections.",
                    Neutral("standard_unions", "Standard Union Recognition", "Conventional collective bargaining and workplace representation."),
                    new PolicyStance(1, "codetermination", "Codetermination & Board Seats", "Mandates worker representatives on major corporate boards.",
                        new PolicyEffects(economicFreedomBp: -650, civilLibertiesBp: 250, businessDemandBp: -200, socialMobilityBp: 300, qolBp: 250, productivityBp: 100, unrestBp: -250)),
                    new PolicyStance(2, "right_to_work", "Right-to-Work Open Shop", "Limits mandatory union dues and simplifies labor contracting.",
                        new PolicyEffects(economicFreedomBp: 700, civilLibertiesBp: 100, businessDemandBp: 350, socialMobilityBp: -200, productivityBp: 150, unrestBp: 200)),
                    new PolicyStance(3, "state_guilds", "State-Controlled Guilds", "Replaces independent unions with state-supervised labor syndicates.",
                        new PolicyEffects(economicFreedomBp: -700, civilLibertiesBp: -850, businessDemandBp: -200, socialMobilityBp: -150, securityBp: 150, unrestBp: 250))
                ),

                Define(
                    "labor_healthcare",
                    "Healthcare System",
                    PolicyDomain.LaborAndWelfare,
                    "Structures hospital funding, medical coverage, and preventive public health.",
                    Neutral("mixed_coverage", "Mixed Public-Private Coverage", "Baseline employer and municipal health coverage."),
                    new PolicyStance(1, "universal_single_payer", "Universal Single-Payer", "Tax-funded universal healthcare free at point of service.",
                        new PolicyEffects(economicFreedomBp: -750, upkeepPerCapitaMinor: 360, residentialDemandBp: 300, socialMobilityBp: 350, qolBp: 450, productivityBp: 200, unrestBp: -300)),
                    new PolicyStance(2, "competitive_private", "Competitive Private Insurance", "Market-driven private health exchanges with minimal municipal outlays.",
                        new PolicyEffects(economicFreedomBp: 750, civilLibertiesBp: 150, upkeepPerCapitaMinor: -180, businessDemandBp: 200, socialMobilityBp: -250, qolBp: -250, unrestBp: 250)),
                    new PolicyStance(3, "catastrophic_safety_net", "Public Catastrophic Safety Net", "Covers emergency and severe care publicly while keeping routine care private.",
                        new PolicyEffects(economicFreedomBp: 250, upkeepPerCapitaMinor: 80, residentialDemandBp: 100, socialMobilityBp: 100, qolBp: 150, unrestBp: -80))
                ),

                Define(
                    "labor_education",
                    "Education & Skills",
                    PolicyDomain.LaborAndWelfare,
                    "Sets funding and structure for schools, universities, and vocational apprenticeships.",
                    Neutral("public_k12_mixed", "Public K-12 & Mixed Higher Ed", "Baseline public schooling with tuition-bearing universities."),
                    new PolicyStance(1, "tuition_free_uni", "Tuition-Free University & Vocational", "Universal public higher education and adult reskilling.",
                        new PolicyEffects(economicFreedomBp: -500, civilLibertiesBp: 150, upkeepPerCapitaMinor: 260, residentialDemandBp: 250, socialMobilityBp: 500, qolBp: 300, productivityBp: 350, unrestBp: -200)),
                    new PolicyStance(2, "vouchers_charter", "School Vouchers & Private Charter", "Redirects public per-pupil funding into competitive school vouchers.",
                        new PolicyEffects(economicFreedomBp: 600, civilLibertiesBp: 200, upkeepPerCapitaMinor: -60, residentialDemandBp: 100, socialMobilityBp: -100, landValueBp: 150, productivityBp: 100, unrestBp: 100)),
                    new PolicyStance(3, "stem_apprenticeship", "STEM & Apprenticeship Fast-Track", "Pairs municipal technical colleges with industry employers.",
                        new PolicyEffects(economicFreedomBp: 150, upkeepPerCapitaMinor: 140, businessDemandBp: 250, socialMobilityBp: 350, productivityBp: 400, unrestBp: -100))
                ),

                Define(
                    "labor_social_safety_net",
                    "Income Security & Welfare",
                    PolicyDomain.LaborAndWelfare,
                    "Defines unemployment protection, poverty alleviation, and cash transfer programs.",
                    Neutral("means_tested", "Means-Tested Safety Net", "Targeted baseline assistance for unemployed and low-income residents."),
                    new PolicyStance(1, "ubi", "Universal Basic Income", "Unconditional monthly cash dividend paid to every adult citizen.",
                        new PolicyEffects(economicFreedomBp: -550, civilLibertiesBp: 350, upkeepPerCapitaMinor: 450, residentialDemandBp: 350, socialMobilityBp: 450, inflationBp: 250, qolBp: 400, unrestBp: -350)),
                    new PolicyStance(2, "negative_income_tax", "Negative Income Tax", "Automatic refundable tax credit smoothly topping up low earners without welfare cliffs.",
                        new PolicyEffects(economicFreedomBp: 150, civilLibertiesBp: 200, upkeepPerCapitaMinor: 220, residentialDemandBp: 200, socialMobilityBp: 400, qolBp: 250, productivityBp: 150, unrestBp: -220)),
                    new PolicyStance(3, "minimal_workfare", "Minimal Workfare Assistance", "Time-limited aid requiring mandatory work placement.",
                        new PolicyEffects(economicFreedomBp: 700, civilLibertiesBp: -200, upkeepPerCapitaMinor: -160, businessDemandBp: 150, socialMobilityBp: -300, qolBp: -250, unrestBp: 300))
                ),

                Define(
                    "labor_pensions_workweek",
                    "Workweek & Retirement",
                    PolicyDomain.LaborAndWelfare,
                    "Regulates standard working hours, childcare support, and municipal pension systems.",
                    Neutral("standard_40h", "Standard 40h & Contributory Pension", "Conventional workweek and balanced pension contributions."),
                    new PolicyStance(1, "four_day_week", "4-Day Workweek & Generous Pension", "Shortens full-time work hours with strong public retirement guarantees.",
                        new PolicyEffects(economicFreedomBp: -500, civilLibertiesBp: 150, upkeepPerCapitaMinor: 200, residentialDemandBp: 300, businessDemandBp: -200, qolBp: 400, productivityBp: -100, unrestBp: -250)),
                    new PolicyStance(2, "flexible_gig_401k", "Flexible Gig Hours & Private Savings", "Deregulates scheduling with individual private retirement accounts.",
                        new PolicyEffects(economicFreedomBp: 650, civilLibertiesBp: 200, upkeepPerCapitaMinor: -120, businessDemandBp: 300, socialMobilityBp: -150, qolBp: -150, productivityBp: 200, unrestBp: 150)),
                    new PolicyStance(3, "childcare_phased", "Universal Childcare & Phased Retirement", "Expands affordable childcare to boost workforce participation.",
                        new PolicyEffects(economicFreedomBp: -250, upkeepPerCapitaMinor: 160, residentialDemandBp: 250, businessDemandBp: 150, socialMobilityBp: 300, qolBp: 300, productivityBp: 250, unrestBp: -150))
                ),

                // =====================================================================
                // DOMAIN 3: CIVIL LIBERTIES & JUSTICE (6 policies)
                // =====================================================================
                Define(
                    "civil_policing",
                    "Policing Model",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Determines municipal law enforcement doctrine, accountability, and patrol intensity.",
                    Neutral("standard_police", "Standard Municipal Police", "Conventional district policing with standard oversight."),
                    new PolicyStance(1, "community_policing", "Community Policing & De-Escalation", "Emphasizes neighborhood liaisons, mental-health responders, and civilian review.",
                        new PolicyEffects(civilLibertiesBp: 650, upkeepPerCapitaMinor: 80, qolBp: 200, securityBp: 100, unrestBp: -250)),
                    new PolicyStance(2, "heavy_enforcement", "Broken-Windows Heavy Enforcement", "Aggressive street enforcement and zero-tolerance misdemeanor patrols.",
                        new PolicyEffects(civilLibertiesBp: -700, upkeepPerCapitaMinor: 140, landValueBp: 150, qolBp: -150, securityBp: 450, unrestBp: 250)),
                    new PolicyStance(3, "predictive_surveillance", "Predictive Surveillance Policing", "Automated license-plate, drone, and algorithmic policing grid.",
                        new PolicyEffects(economicFreedomBp: -150, civilLibertiesBp: -1100, upkeepPerCapitaMinor: 160, qolBp: -250, securityBp: 600, unrestBp: 350))
                ),

                Define(
                    "civil_speech_press",
                    "Speech & Press Freedom",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Protects or restricts journalism, public broadcasting, and civic expression.",
                    Neutral("constitutional_press", "Constitutional Free Press", "Standard legal protections for independent media and speech."),
                    new PolicyStance(1, "absolute_expression", "Absolute Free Expression & Shield Laws", "Maximal journalist shield protections and open public-records transparency.",
                        new PolicyEffects(economicFreedomBp: 150, civilLibertiesBp: 950, businessDemandBp: 100, qolBp: 200, productivityBp: 100, unrestBp: -150)),
                    new PolicyStance(2, "content_board", "Anti-Disinformation Content Board", "Administrative licensing and fines for designated civic falsehoods.",
                        new PolicyEffects(civilLibertiesBp: -750, upkeepPerCapitaMinor: 50, securityBp: 100, unrestBp: 200)),
                    new PolicyStance(3, "state_media_monopoly", "State Media Monopoly", "Brings municipal broadcast and news outlets under direct executive control.",
                        new PolicyEffects(economicFreedomBp: -450, civilLibertiesBp: -1250, upkeepPerCapitaMinor: 90, businessDemandBp: -200, qolBp: -300, securityBp: 200, unrestBp: 300))
                ),

                Define(
                    "civil_privacy_data",
                    "Digital Privacy & Surveillance",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Governs biometric monitoring, encryption rights, and civic data stewardship.",
                    Neutral("warrant_privacy", "Warrant-Based Privacy", "Judicial warrants required for targeted searches and wiretaps."),
                    new PolicyStance(1, "strong_encryption", "Strong Encryption & Zero Mass Surveillance", "Bans municipal facial recognition and protects end-to-end citizen privacy.",
                        new PolicyEffects(economicFreedomBp: 150, civilLibertiesBp: 950, businessDemandBp: 150, qolBp: 200, securityBp: -100, unrestBp: -150)),
                    new PolicyStance(2, "biometric_cctv", "Smart-City Biometric CCTV Grid", "Citywide camera and biometric analytics linked to dispatch centers.",
                        new PolicyEffects(civilLibertiesBp: -1150, upkeepPerCapitaMinor: 120, qolBp: -200, securityBp: 550, unrestBp: 250)),
                    new PolicyStance(3, "open_data_brokerage", "Open Commercial Data Brokerage", "Permits unrestricted commercial monetization of smart-city sensor feeds.",
                        new PolicyEffects(economicFreedomBp: 550, civilLibertiesBp: -500, taxRevenueBp: 150, businessDemandBp: 250, qolBp: -150, unrestBp: 150))
                ),

                Define(
                    "civil_assembly_protest",
                    "Public Assembly & Protest",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Defines legal space for marches, picket lines, curfews, and civic demonstrations.",
                    Neutral("permit_assembly", "Permit-Based Peaceful Assembly", "Standard municipal permits for demonstrations and parades."),
                    new PolicyStance(1, "broad_protest_rights", "Broad Right to Strike & Protest", "Protects spontaneous peaceful assembly and public-square demonstrations.",
                        new PolicyEffects(civilLibertiesBp: 900, socialMobilityBp: 100, qolBp: 150, securityBp: -100, unrestBp: -200)),
                    new PolicyStance(2, "strict_curfews", "Strict Public Order Curfews", "Authorizes rapid curfews and exclusion zones around civic centers.",
                        new PolicyEffects(civilLibertiesBp: -850, businessDemandBp: -100, qolBp: -200, securityBp: 350, unrestBp: 250)),
                    new PolicyStance(3, "rally_ban", "Emergency Ban on Unauthorized Rallies", "Outlaws unapproved political gatherings under emergency statutes.",
                        new PolicyEffects(economicFreedomBp: -250, civilLibertiesBp: -1300, businessDemandBp: -200, qolBp: -350, securityBp: 450, unrestBp: 400))
                ),

                Define(
                    "civil_justice_sentencing",
                    "Criminal Justice & Sentencing",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Shapes judicial discretion, rehabilitation investment, and procedural due process.",
                    Neutral("proportional", "Proportional Sentencing", "Independent courts with balanced sentencing guidelines."),
                    new PolicyStance(1, "restorative_justice", "Rehabilitative & Restorative Justice", "Invests in diversion, re-entry training, and bail reform.",
                        new PolicyEffects(civilLibertiesBp: 700, upkeepPerCapitaMinor: 70, socialMobilityBp: 250, qolBp: 200, securityBp: 50, unrestBp: -200)),
                    new PolicyStance(2, "mandatory_minimums", "Mandatory Minimums & Strict Deterrence", "Long fixed custodial sentences with expanded detention capacity.",
                        new PolicyEffects(civilLibertiesBp: -750, upkeepPerCapitaMinor: 160, socialMobilityBp: -200, qolBp: -150, securityBp: 400, unrestBp: 200)),
                    new PolicyStance(3, "admin_tribunals", "Expedited Administrative Tribunals", "Bypasses jury trials for rapid executive-appointed adjudication.",
                        new PolicyEffects(economicFreedomBp: -200, civilLibertiesBp: -1200, upkeepPerCapitaMinor: -40, businessDemandBp: -150, qolBp: -300, securityBp: 350, unrestBp: 350))
                ),

                Define(
                    "civil_civic_governance",
                    "Democratic & Civic Institutions",
                    PolicyDomain.CivilLibertiesAndJustice,
                    "Defines citizen participation, council checks, and executive decree authority.",
                    Neutral("representative", "Representative Council", "Elected municipal assembly with standard checks and balances."),
                    new PolicyStance(1, "direct_referenda", "Direct Referenda & Participatory Budgets", "Citizens vote directly on major ordinances and capital allocations.",
                        new PolicyEffects(civilLibertiesBp: 1050, upkeepPerCapitaMinor: 60, socialMobilityBp: 150, qolBp: 250, productivityBp: -50, unrestBp: -300)),
                    new PolicyStance(2, "technocratic_commission", "Technocratic Expert Commission", "Delegates urban planning and budgets to appointed specialist boards.",
                        new PolicyEffects(economicFreedomBp: 100, civilLibertiesBp: -650, businessDemandBp: 150, productivityBp: 300, unrestBp: 150)),
                    new PolicyStance(3, "executive_decree", "Executive Decree Authority", "Concentrates legislative and fiscal powers in the executive office.",
                        new PolicyEffects(economicFreedomBp: -350, civilLibertiesBp: -1350, businessDemandBp: -150, qolBp: -250, securityBp: 200, unrestBp: 400))
                ),

                // =====================================================================
                // DOMAIN 4: ENERGY, CLIMATE & INDUSTRY (6 policies)
                // =====================================================================
                Define(
                    "energy_power_mix",
                    "Electricity Generation Mix",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Guides grid capital toward renewables, nuclear baseload, or deregulated fossil power.",
                    Neutral("diversified_grid", "Diversified Grid", "Baseline mix of thermal, hydro, and renewable generation."),
                    new PolicyStance(1, "rapid_renewables", "Rapid Renewables & Storage Mandate", "Accelerates solar, wind, and grid-scale battery rollout.",
                        new PolicyEffects(economicFreedomBp: -350, upkeepPerCapitaMinor: 140, residentialDemandBp: 150, inflationBp: 100, landValueBp: 200, qolBp: 300, productivityBp: 100, unrestBp: -100)),
                    new PolicyStance(2, "nuclear_baseload", "Nuclear Baseload Expansion", "Funds clean high-density nuclear plants for abundant low-cost power.",
                        new PolicyEffects(economicFreedomBp: -200, upkeepPerCapitaMinor: 180, businessDemandBp: 300, inflationBp: -150, qolBp: 200, productivityBp: 350)),
                    new PolicyStance(3, "fossil_deregulation", "Cheap Fossil Fuel Deregulation", "Lifts emissions caps on gas and coal generation to minimize near-term bills.",
                        new PolicyEffects(economicFreedomBp: 700, upkeepPerCapitaMinor: -80, businessDemandBp: 300, inflationBp: -150, landValueBp: -200, qolBp: -350, productivityBp: 150, unrestBp: 200))
                ),

                Define(
                    "energy_carbon_pricing",
                    "Carbon & Emissions Pricing",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Sets pricing mechanisms for industrial and transport greenhouse emissions.",
                    Neutral("efficiency_standards", "Sectoral Efficiency Standards", "Baseline building and fleet efficiency rules without explicit carbon levies."),
                    new PolicyStance(1, "carbon_fee_dividend", "Carbon Tax with Citizen Dividend", "Taxes emissions at source and rebates revenue equally to residents.",
                        new PolicyEffects(economicFreedomBp: -200, civilLibertiesBp: 100, taxRevenueBp: 200, residentialDemandBp: 150, businessDemandBp: -150, socialMobilityBp: 200, inflationBp: 100, qolBp: 300, unrestBp: -100)),
                    new PolicyStance(2, "cap_and_trade", "Cap-and-Trade Emissions Market", "Tradable emissions permits letting firms cut carbon at lowest cost.",
                        new PolicyEffects(economicFreedomBp: 150, taxRevenueBp: 250, businessDemandBp: -50, qolBp: 200, productivityBp: 100)),
                    new PolicyStance(3, "no_carbon_pricing", "No Carbon Pricing", "Repeals emissions charges and energy compliance fees.",
                        new PolicyEffects(economicFreedomBp: 650, taxRevenueBp: -150, businessDemandBp: 250, inflationBp: -100, landValueBp: -150, qolBp: -250, unrestBp: 100))
                ),

                Define(
                    "energy_industrial_policy",
                    "Industrial & Innovation Policy",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Determines how the city supports high-tech clusters, green manufacturing, and startups.",
                    Neutral("neutral_market", "Neutral Market Framework", "Uniform rules without sector-specific industrial subsidies."),
                    new PolicyStance(1, "green_tech_subsidies", "Strategic Green & Tech Subsidies", "Targets R&D grants and clean manufacturing credits.",
                        new PolicyEffects(economicFreedomBp: -450, upkeepPerCapitaMinor: 160, businessDemandBp: 300, socialMobilityBp: 150, qolBp: 150, productivityBp: 350)),
                    new PolicyStance(2, "deregulated_zones", "Special Deregulated Innovation Zones", "Creates light-touch regulatory sandboxes for rapid commercial experimentation.",
                        new PolicyEffects(economicFreedomBp: 750, civilLibertiesBp: 150, taxRevenueBp: -200, businessDemandBp: 500, landValueBp: 150, productivityBp: 350, unrestBp: 100)),
                    new PolicyStance(3, "state_champions", "State-Owned Strategic Champions", "Builds municipally owned industrial conglomerates.",
                        new PolicyEffects(economicFreedomBp: -950, civilLibertiesBp: -300, upkeepPerCapitaMinor: 220, businessDemandBp: -300, socialMobilityBp: 100, productivityBp: -100, unrestBp: 100))
                ),

                Define(
                    "energy_environmental_permitting",
                    "Environmental Permitting",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Balances ecological conservation reviews against infrastructure build speed.",
                    Neutral("standard_review", "Standard Impact Review", "Conventional environmental review timelines for major projects."),
                    new PolicyStance(1, "strict_greenbelt", "Strict Ecological Protection & Greenbelt", "Preserves wetlands, forests, and urban greenbelts under strict review.",
                        new PolicyEffects(economicFreedomBp: -450, residentialDemandBp: -100, businessDemandBp: -200, landValueBp: 300, qolBp: 350, productivityBp: -150, unrestBp: -80)),
                    new PolicyStance(2, "fast_track_permitting", "Fast-Track Permitting Reform", "Time-boxed approvals for clean infrastructure, housing, and factories.",
                        new PolicyEffects(economicFreedomBp: 450, residentialDemandBp: 250, businessDemandBp: 350, inflationBp: -100, productivityBp: 300)),
                    new PolicyStance(3, "minimal_oversight", "Minimal Environmental Oversight", "Waives most local environmental assessments to accelerate heavy industry.",
                        new PolicyEffects(economicFreedomBp: 800, businessDemandBp: 400, landValueBp: -250, qolBp: -400, productivityBp: 200, unrestBp: 250))
                ),

                Define(
                    "energy_utilities_ownership",
                    "Municipal Utilities Ownership",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Sets ownership model for water, power distribution, district heating, and fiber.",
                    Neutral("regulated_concessions", "Regulated Utility Concessions", "Private operators under rate-of-return municipal regulation."),
                    new PolicyStance(1, "public_utilities", "Full Municipal Public Ownership", "City-owned utility agencies reinvesting surpluses into reliability.",
                        new PolicyEffects(economicFreedomBp: -700, taxRevenueBp: 150, upkeepPerCapitaMinor: 120, inflationBp: -100, qolBp: 200, unrestBp: -120)),
                    new PolicyStance(2, "privatized_utilities", "Competitive Privatized Utilities", "Divests municipal networks to competing private infrastructure firms.",
                        new PolicyEffects(economicFreedomBp: 800, upkeepPerCapitaMinor: -140, businessDemandBp: 250, inflationBp: 120, qolBp: -150, productivityBp: 150, unrestBp: 180)),
                    new PolicyStance(3, "citizen_coops", "Cooperative Citizen Energy Grids", "Resident-owned microgrids and municipal broadband cooperatives.",
                        new PolicyEffects(economicFreedomBp: -150, civilLibertiesBp: 350, upkeepPerCapitaMinor: 60, residentialDemandBp: 150, qolBp: 250, productivityBp: 100, unrestBp: -150))
                ),

                Define(
                    "energy_waste_circular",
                    "Circular Economy & Waste",
                    PolicyDomain.EnergyClimateAndIndustry,
                    "Determines recycling mandates, composting, and waste-to-energy infrastructure.",
                    Neutral("standard_recycling", "Standard Recycling & Landfill", "Conventional curbside sorting and sanitary landfill."),
                    new PolicyStance(1, "zero_waste_epr", "Zero-Waste & Producer Responsibility", "Mandates compost diversion and manufacturer packaging take-back.",
                        new PolicyEffects(economicFreedomBp: -300, upkeepPerCapitaMinor: 90, businessDemandBp: -100, landValueBp: 150, qolBp: 300, unrestBp: -80)),
                    new PolicyStance(2, "waste_to_energy", "Waste-to-Energy Incineration", "Converts municipal solid waste into district heating and electricity.",
                        new PolicyEffects(economicFreedomBp: 50, taxRevenueBp: 100, upkeepPerCapitaMinor: 40, landValueBp: -50, qolBp: 100, productivityBp: 150)),
                    new PolicyStance(3, "private_hauling", "Low-Cost Private Hauling", "Minimizes sorting rules with competitive private disposal contracts.",
                        new PolicyEffects(economicFreedomBp: 500, upkeepPerCapitaMinor: -80, businessDemandBp: 150, landValueBp: -150, qolBp: -200, unrestBp: 100))
                ),

                // =====================================================================
                // DOMAIN 5: EXTERNAL TRADE & SECURITY (6 policies)
                // =====================================================================
                Define(
                    "external_trade_tariffs",
                    "Trade & Tariff Policy",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Sets customs duties, port openness, and import substitution strategy.",
                    Neutral("open_standard", "Open Standard Tariffs", "Conventional low trade barriers aligned with regional norms."),
                    new PolicyStance(1, "free_port", "Free Port & Zero Tariffs", "Eliminates customs duties to become a premier global entrepot.",
                        new PolicyEffects(economicFreedomBp: 900, civilLibertiesBp: 200, taxRevenueBp: -250, businessDemandBp: 500, inflationBp: -200, productivityBp: 300)),
                    new PolicyStance(2, "protective_tariffs", "Protective Industrial Tariffs", "Shields local manufacturers with targeted import duties.",
                        new PolicyEffects(economicFreedomBp: -600, taxRevenueBp: 350, businessDemandBp: -150, inflationBp: 250, productivityBp: -100, unrestBp: 80)),
                    new PolicyStance(3, "autarky", "Autarkic Import Substitution", "Heavy trade barriers prioritizing domestic self-sufficiency.",
                        new PolicyEffects(economicFreedomBp: -1050, civilLibertiesBp: -400, taxRevenueBp: 150, residentialDemandBp: -200, businessDemandBp: -450, inflationBp: 450, qolBp: -250, productivityBp: -300, unrestBp: 250))
                ),

                Define(
                    "external_immigration",
                    "Migration & Talent Policy",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Sets residency openness for international workers, students, and families.",
                    Neutral("balanced_visas", "Balanced Work & Family Visas", "Standard municipal residency and work-permit quotas."),
                    new PolicyStance(1, "open_welcome", "Open Skilled & Humanitarian Welcome", "Streamlined residency welcoming newcomers and global talent.",
                        new PolicyEffects(economicFreedomBp: 350, civilLibertiesBp: 600, upkeepPerCapitaMinor: 60, residentialDemandBp: 400, businessDemandBp: 300, socialMobilityBp: 200, inflationBp: -100, productivityBp: 250, unrestBp: 80)),
                    new PolicyStance(2, "points_high_skill", "Points-Based High-Skill Fast Track", "Prioritizes engineers, physicians, and founders with rapid permits.",
                        new PolicyEffects(economicFreedomBp: 400, civilLibertiesBp: 150, taxRevenueBp: 250, residentialDemandBp: 200, businessDemandBp: 400, productivityBp: 400)),
                    new PolicyStance(3, "strict_quotas", "Strict Border & Residency Quotas", "Tightly caps new residency permits and foreign labor.",
                        new PolicyEffects(economicFreedomBp: -450, civilLibertiesBp: -650, residentialDemandBp: -350, businessDemandBp: -300, inflationBp: 200, securityBp: 200, productivityBp: -200, unrestBp: 150))
                ),

                Define(
                    "external_foreign_investment",
                    "Foreign Capital & FDI",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Regulates cross-border capital inflows, real-estate purchases, and sector ownership.",
                    Neutral("standard_screening", "Standard FDI Screening", "Open investment with routine national-security review."),
                    new PolicyStance(1, "global_capital_hub", "Open Global Capital Hub", "Unrestricted capital mobility and streamlined international banking.",
                        new PolicyEffects(economicFreedomBp: 850, civilLibertiesBp: 150, taxRevenueBp: 200, businessDemandBp: 500, landValueBp: 350, productivityBp: 250, unrestBp: 120)),
                    new PolicyStance(2, "strategic_caps", "Strategic Sector Ownership Caps", "Limits foreign stakes in housing, ports, and utilities.",
                        new PolicyEffects(economicFreedomBp: -350, residentialDemandBp: 100, businessDemandBp: -150, landValueBp: -100, securityBp: 150, unrestBp: -80)),
                    new PolicyStance(3, "capital_controls", "Capital Controls & Domestic Preference", "Restricts capital outflows and mandates domestic majority ownership.",
                        new PolicyEffects(economicFreedomBp: -900, civilLibertiesBp: -450, businessDemandBp: -450, inflationBp: 200, landValueBp: -250, productivityBp: -250, unrestBp: 200))
                ),

                Define(
                    "external_tourism_culture",
                    "Cultural Diplomacy & Tourism",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Shapes international visitor promotion, museums, festivals, and cultural exchange.",
                    Neutral("standard_promotion", "Standard Visitor Promotion", "Baseline civic tourism office and cultural venues."),
                    new PolicyStance(1, "global_expo", "Global Culture & Expo Investment", "Funds world-class museums, festivals, and international conventions.",
                        new PolicyEffects(economicFreedomBp: 100, civilLibertiesBp: 300, taxRevenueBp: 250, upkeepPerCapitaMinor: 90, businessDemandBp: 250, landValueBp: 200, qolBp: 300, unrestBp: -100)),
                    new PolicyStance(2, "sustainable_cap", "Sustainable Tourism Cap & Bed Tax", "Caps peak cruise/visitor volume and levies a dedicated heritage fee.",
                        new PolicyEffects(economicFreedomBp: -200, taxRevenueBp: 200, residentialDemandBp: 100, businessDemandBp: -100, qolBp: 200, unrestBp: -100)),
                    new PolicyStance(3, "insular_culture", "Closed Insular Cultural Policy", "Curtails foreign cultural exchange and international events.",
                        new PolicyEffects(economicFreedomBp: -450, civilLibertiesBp: -700, taxRevenueBp: -200, businessDemandBp: -250, qolBp: -250, securityBp: 100, unrestBp: 150))
                ),

                Define(
                    "external_cyber_resilience",
                    "Infrastructure & Cyber Defense",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Sets cybersecurity mandates for grids, finance, transit, and civic networks.",
                    Neutral("baseline_cyber", "Baseline Security Standards", "Standard compliance audits for public agencies and utilities."),
                    new PolicyStance(1, "sovereign_shield", "Hardened Sovereign Cyber Shield", "Dedicated municipal cyber command with mandatory zero-trust standards.",
                        new PolicyEffects(economicFreedomBp: -200, civilLibertiesBp: -200, upkeepPerCapitaMinor: 110, businessDemandBp: 100, securityBp: 450, productivityBp: 100)),
                    new PolicyStance(2, "threat_sharing", "Public-Private Threat Sharing", "Voluntary collaborative threat intelligence hub with tech firms.",
                        new PolicyEffects(economicFreedomBp: 200, civilLibertiesBp: 150, upkeepPerCapitaMinor: 50, businessDemandBp: 200, securityBp: 250, productivityBp: 150)),
                    new PolicyStance(3, "minimal_compliance", "Minimal Compliance Burden", "Drops municipal cybersecurity mandates to reduce operator overhead.",
                        new PolicyEffects(economicFreedomBp: 550, civilLibertiesBp: 100, upkeepPerCapitaMinor: -60, businessDemandBp: 150, securityBp: -350, unrestBp: 100))
                ),

                Define(
                    "external_emergency_preparedness",
                    "Civil Defense & Emergency Readiness",
                    PolicyDomain.ExternalTradeAndSecurity,
                    "Determines disaster reserves, emergency response staffing, and civil defense structure.",
                    Neutral("standard_emergency", "Standard Municipal Emergency Services", "Baseline fire, EMS, and disaster coordination."),
                    new PolicyStance(1, "high_readiness", "High-Readiness Reserves & Shelters", "Maintains strategic supply depots, hardened clinics, and rapid rescue teams.",
                        new PolicyEffects(economicFreedomBp: -200, upkeepPerCapitaMinor: 140, residentialDemandBp: 150, landValueBp: 100, qolBp: 250, securityBp: 400, unrestBp: -150)),
                    new PolicyStance(2, "volunteer_corps", "Volunteer Civil Defense Corps", "Trains neighborhood resilience brigades backed by civic micro-grants.",
                        new PolicyEffects(civilLibertiesBp: 300, upkeepPerCapitaMinor: 50, qolBp: 150, securityBp: 250, unrestBp: -150)),
                    new PolicyStance(3, "lean_outsourced", "Lean Outsourced Disaster Response", "Contracts surge emergency services privately to trim standing budgets.",
                        new PolicyEffects(economicFreedomBp: 500, upkeepPerCapitaMinor: -90, businessDemandBp: 100, qolBp: -150, securityBp: -250, unrestBp: 150))
                )
            };
        }
    }
}
