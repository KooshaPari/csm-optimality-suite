using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Statecraft
{
    /// <summary>
    /// 25 distinct dynamic government types mapped across a 5x5 grid of
    /// Economic Axis (-10_000..+10_000 bp) x Civil Liberties Axis (-10_000..+10_000 bp).
    /// </summary>
    public enum GovernmentType
    {
        // Civil Band 0: Authoritarian (CivilLibertiesAxisBp < -6000)
        CommandEconomy = 0,
        StateSocialism = 1,
        PoliceState = 2,
        StateCapitalism = 3,
        CorporateOligarchy = 4,

        // Civil Band 1: Statist / Paternalist (-6000..-2001)
        PlannedSyndicate = 5,
        PopulistAutocracy = 6,
        Technocracy = 7,
        DevelopmentalState = 8,
        PlutocraticRepublic = 9,

        // Civil Band 2: Constitutional / Balanced (-2000..+2000)
        DemocraticSocialism = 10,
        WelfareState = 11,
        CivicRepublic = 12,
        ConservativeRepublic = 13,
        FreeMarketRepublic = 14,

        // Civil Band 3: Liberal / Pluralist (+2001..+6000)
        EcoSocialistCommonwealth = 15,
        SocialDemocracy = 16,
        LiberalRepublic = 17,
        ClassicalLiberalState = 18,
        CommercialCommonwealth = 19,

        // Civil Band 4: Libertarian / Decentralized (> +6000)
        LibertarianCommune = 20,
        CooperativeFederation = 21,
        DirectDemocracy = 22,
        CivicLibertarianism = 23,
        LibertarianMinarchy = 24
    }

    public readonly struct PoliticalCompassPoint
    {
        /// <summary>
        /// Economic axis in basis points: -10_000 (Planned/Interventionist) to +10_000 (Laissez-Faire/Free-Market).
        /// </summary>
        public int EconomicAxisBp { get; }

        /// <summary>
        /// Civil liberties axis in basis points: -10_000 (Authoritarian) to +10_000 (Libertarian).
        /// </summary>
        public int CivilLibertiesAxisBp { get; }

        public GovernmentType GovernmentType { get; }

        public PoliticalCompassPoint(int economicAxisBp, int civilLibertiesAxisBp, GovernmentType governmentType)
        {
            EconomicAxisBp = Math.Clamp(economicAxisBp, -10000, 10000);
            CivilLibertiesAxisBp = Math.Clamp(civilLibertiesAxisBp, -10000, 10000);
            GovernmentType = governmentType;
        }
    }

    /// <summary>
    /// Computes 2D political compass coordinates and classifies into 25 distinct government types.
    /// Pure integer basis-point math.
    /// </summary>
    public static class PoliticalCompass
    {
        private static readonly GovernmentType[,] Grid = new GovernmentType[5, 5]
        {
            // Civil Band 0 (< -6000)
            {
                GovernmentType.CommandEconomy,
                GovernmentType.StateSocialism,
                GovernmentType.PoliceState,
                GovernmentType.StateCapitalism,
                GovernmentType.CorporateOligarchy
            },
            // Civil Band 1 (-6000..-2001)
            {
                GovernmentType.PlannedSyndicate,
                GovernmentType.PopulistAutocracy,
                GovernmentType.Technocracy,
                GovernmentType.DevelopmentalState,
                GovernmentType.PlutocraticRepublic
            },
            // Civil Band 2 (-2000..+2000)
            {
                GovernmentType.DemocraticSocialism,
                GovernmentType.WelfareState,
                GovernmentType.CivicRepublic,
                GovernmentType.ConservativeRepublic,
                GovernmentType.FreeMarketRepublic
            },
            // Civil Band 3 (+2001..+6000)
            {
                GovernmentType.EcoSocialistCommonwealth,
                GovernmentType.SocialDemocracy,
                GovernmentType.LiberalRepublic,
                GovernmentType.ClassicalLiberalState,
                GovernmentType.CommercialCommonwealth
            },
            // Civil Band 4 (> +6000)
            {
                GovernmentType.LibertarianCommune,
                GovernmentType.CooperativeFederation,
                GovernmentType.DirectDemocracy,
                GovernmentType.CivicLibertarianism,
                GovernmentType.LibertarianMinarchy
            }
        };

        public static PoliticalCompassPoint Evaluate(PolicyEffects aggregatedEffects)
        {
            // Scale raw policy axis sums into [-10_000, +10_000] bp with full dynamic range across policies.
            // A typical coordinated ideological package of ~10-12 policies (~600-800 bp each) reaches the outer bands.
            int econ = Math.Clamp((aggregatedEffects.EconomicFreedomBp * 12) / 10, -10000, 10000);
            int civil = Math.Clamp((aggregatedEffects.CivilLibertiesBp * 12) / 10, -10000, 10000);
            GovernmentType gov = Classify(econ, civil);
            return new PoliticalCompassPoint(econ, civil, gov);
        }

        public static PoliticalCompassPoint EvaluateFromStances(IReadOnlyDictionary<string, int> activeStances)
        {
            PolicyEffects total = PolicyCatalog.AggregateEffects(activeStances);
            return Evaluate(total);
        }

        public static GovernmentType Classify(int economicAxisBp, int civilLibertiesAxisBp)
        {
            int econBand = ToBandIndex(Math.Clamp(economicAxisBp, -10000, 10000));
            int civilBand = ToBandIndex(Math.Clamp(civilLibertiesAxisBp, -10000, 10000));
            return Grid[civilBand, econBand];
        }

        public static bool IsAutocratic(GovernmentType governmentType, int civilLibertiesAxisBp)
        {
            if (civilLibertiesAxisBp <= -5500)
            {
                return true;
            }

            switch (governmentType)
            {
                case GovernmentType.CommandEconomy:
                case GovernmentType.StateSocialism:
                case GovernmentType.PoliceState:
                case GovernmentType.StateCapitalism:
                case GovernmentType.CorporateOligarchy:
                case GovernmentType.PopulistAutocracy:
                    return true;
                default:
                    return false;
            }
        }

        public static string GetDisplayName(GovernmentType type)
        {
            switch (type)
            {
                case GovernmentType.CommandEconomy: return "Command Economy";
                case GovernmentType.StateSocialism: return "State Socialist Directorate";
                case GovernmentType.PoliceState: return "Police State";
                case GovernmentType.StateCapitalism: return "State Capitalist Autocracy";
                case GovernmentType.CorporateOligarchy: return "Corporate Oligarchy";
                case GovernmentType.PlannedSyndicate: return "Planned Syndicate";
                case GovernmentType.PopulistAutocracy: return "Populist Autocracy";
                case GovernmentType.Technocracy: return "Technocracy";
                case GovernmentType.DevelopmentalState: return "Developmental State";
                case GovernmentType.PlutocraticRepublic: return "Plutocratic Republic";
                case GovernmentType.DemocraticSocialism: return "Democratic Socialism";
                case GovernmentType.WelfareState: return "Welfare State";
                case GovernmentType.CivicRepublic: return "Civic Republic";
                case GovernmentType.ConservativeRepublic: return "Conservative Republic";
                case GovernmentType.FreeMarketRepublic: return "Free-Market Republic";
                case GovernmentType.EcoSocialistCommonwealth: return "Eco-Socialist Commonwealth";
                case GovernmentType.SocialDemocracy: return "Social Democracy";
                case GovernmentType.LiberalRepublic: return "Liberal Republic";
                case GovernmentType.ClassicalLiberalState: return "Classical Liberal State";
                case GovernmentType.CommercialCommonwealth: return "Commercial Commonwealth";
                case GovernmentType.LibertarianCommune: return "Libertarian Commune";
                case GovernmentType.CooperativeFederation: return "Cooperative Federation";
                case GovernmentType.DirectDemocracy: return "Direct Democracy";
                case GovernmentType.CivicLibertarianism: return "Civic Libertarianism";
                case GovernmentType.LibertarianMinarchy: return "Libertarian Minarchy";
                default: return type.ToString();
            }
        }

        private static int ToBandIndex(int axisBp)
        {
            if (axisBp < -6000) return 0;
            if (axisBp < -2000) return 1;
            if (axisBp <= 2000) return 2;
            if (axisBp <= 6000) return 3;
            return 4;
        }
    }
}
