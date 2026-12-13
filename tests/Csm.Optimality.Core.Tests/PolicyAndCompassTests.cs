using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class PolicyAndCompassTests
    {
        [Fact]
        public void PolicyCatalog_HasExactly36UniquePolicies_SixPerDomain_NeutralBaselineZeroDelta()
        {
            IReadOnlyList<PolicyDefinition> all = PolicyCatalog.All;
            Assert.Equal(36, all.Count);

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var domainCounts = new Dictionary<PolicyDomain, int>();

            foreach (PolicyDefinition policy in all)
            {
                Assert.True(ids.Add(policy.Id), $"Duplicate policy id: {policy.Id}");
                Assert.InRange(policy.Stances.Count, 3, 4);

                domainCounts.TryGetValue(policy.Domain, out int count);
                domainCounts[policy.Domain] = count + 1;

                // Stance 0 must be strictly neutral (zero delta on every field)
                PolicyStance baseline = policy.Stances[0];
                Assert.Equal(0, baseline.Index);
                Assert.True(baseline.Effects.IsZero, $"Policy '{policy.Id}' stance 0 must have zero effects.");

                var stanceIds = new HashSet<string>(StringComparer.Ordinal) { baseline.Id };
                for (int i = 1; i < policy.Stances.Count; i++)
                {
                    PolicyStance stance = policy.Stances[i];
                    Assert.Equal(i, stance.Index);
                    Assert.True(stanceIds.Add(stance.Id), $"Duplicate stance id '{stance.Id}' in '{policy.Id}'.");
                    Assert.False(stance.Effects.IsZero, $"Non-neutral stance '{stance.Id}' in '{policy.Id}' must have non-zero effects.");
                }
            }

            Assert.Equal(6, domainCounts.Count);
            foreach (PolicyDomain domain in (PolicyDomain[])Enum.GetValues(typeof(PolicyDomain)))
            {
                Assert.Equal(6, domainCounts[domain]);
                Assert.Equal(6, PolicyCatalog.GetByDomain(domain).Count);
            }
        }

        [Fact]
        public void PolicyCatalog_AllDefaultZeroStances_ProduceZeroAggregateEffectsAndCivicRepublic()
        {
            var stances = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (PolicyDefinition policy in PolicyCatalog.All)
            {
                stances[policy.Id] = 0;
            }

            PolicyEffects agg = PolicyCatalog.AggregateEffects(stances);
            Assert.True(agg.IsZero);

            PoliticalCompassPoint point = PoliticalCompass.Evaluate(agg);
            Assert.Equal(0, point.EconomicAxisBp);
            Assert.Equal(0, point.CivilLibertiesAxisBp);
            Assert.Equal(GovernmentType.CivicRepublic, point.GovernmentType);
        }

        [Fact]
        public void PoliticalCompass_CoversAll25DistinctGovernmentTypes()
        {
            int[] sampleCoords = new int[] { -8000, -4000, 0, 4000, 8000 };
            var seen = new HashSet<GovernmentType>();

            for (int c = 0; c < sampleCoords.Length; c++)
            {
                for (int e = 0; e < sampleCoords.Length; e++)
                {
                    GovernmentType gov = PoliticalCompass.Classify(sampleCoords[e], sampleCoords[c]);
                    Assert.True(seen.Add(gov), $"Duplicate government type {gov} in 5x5 grid.");
                    Assert.False(string.IsNullOrWhiteSpace(PoliticalCompass.GetDisplayName(gov)));
                }
            }

            Assert.Equal(25, seen.Count);
            Assert.Equal(25, Enum.GetValues(typeof(GovernmentType)).Length);
        }

        [Theory]
        [InlineData(-8500, -8500, GovernmentType.CommandEconomy, true)]
        [InlineData(0, -8000, GovernmentType.PoliceState, true)]
        [InlineData(8000, -8000, GovernmentType.CorporateOligarchy, true)]
        [InlineData(-4000, -4000, GovernmentType.PopulistAutocracy, true)]
        [InlineData(0, -4000, GovernmentType.Technocracy, false)]
        [InlineData(-4000, 0, GovernmentType.WelfareState, false)]
        [InlineData(8000, 0, GovernmentType.FreeMarketRepublic, false)]
        [InlineData(-4000, 4000, GovernmentType.SocialDemocracy, false)]
        [InlineData(0, 4000, GovernmentType.LiberalRepublic, false)]
        [InlineData(8000, 8000, GovernmentType.LibertarianMinarchy, false)]
        public void PoliticalCompass_RepresentativeTypesAndAutocracyFlags(
            int econBp,
            int civilBp,
            GovernmentType expected,
            bool expectedAutocracy)
        {
            GovernmentType actual = PoliticalCompass.Classify(econBp, civilBp);
            Assert.Equal(expected, actual);
            Assert.Equal(expectedAutocracy, PoliticalCompass.IsAutocratic(actual, civilBp));
        }

        [Fact]
        public void PoliticalCompass_CoordinatedPolicyPackages_ReachDistinctIdeologicalRegimes()
        {
            // Libertarian Free-Market package
            var minarchyEngine = new StatecraftEngine(42UL);
            minarchyEngine.EnactPolicy("fiscal_income_tax", 3);
            minarchyEngine.EnactPolicy("fiscal_corporate_tax", 1);
            minarchyEngine.EnactPolicy("labor_minimum_wage", 3);
            minarchyEngine.EnactPolicy("labor_healthcare", 2);
            minarchyEngine.EnactPolicy("external_trade_tariffs", 1);
            minarchyEngine.EnactPolicy("external_foreign_investment", 1);
            minarchyEngine.EnactPolicy("energy_utilities_ownership", 2);
            minarchyEngine.EnactPolicy("civil_speech_press", 1);
            minarchyEngine.EnactPolicy("civil_privacy_data", 1);
            minarchyEngine.EnactPolicy("civil_assembly_protest", 1);
            minarchyEngine.EnactPolicy("civil_civic_governance", 1);
            minarchyEngine.EnactPolicy("civil_policing", 1);
            minarchyEngine.EnactPolicy("civil_justice_sentencing", 1);

            Assert.True(minarchyEngine.State.Compass.EconomicAxisBp > 6000);
            Assert.True(minarchyEngine.State.Compass.CivilLibertiesAxisBp > 6000);
            Assert.Equal(GovernmentType.LibertarianMinarchy, minarchyEngine.State.Compass.GovernmentType);
            Assert.False(minarchyEngine.State.IsAutocracy);

            // Command Economy / Authoritarian package
            var commandEngine = new StatecraftEngine(42UL);
            commandEngine.EnactPolicy("fiscal_corporate_tax", 3);
            commandEngine.EnactPolicy("fiscal_central_bank_mandate", 3);
            commandEngine.EnactPolicy("housing_rent_regulation", 1);
            commandEngine.EnactPolicy("housing_public_housing", 1);
            commandEngine.EnactPolicy("labor_unions", 3);
            commandEngine.EnactPolicy("energy_industrial_policy", 3);
            commandEngine.EnactPolicy("external_trade_tariffs", 3);
            commandEngine.EnactPolicy("external_foreign_investment", 3);
            commandEngine.EnactPolicy("civil_policing", 3);
            commandEngine.EnactPolicy("civil_speech_press", 3);
            commandEngine.EnactPolicy("civil_privacy_data", 2);
            commandEngine.EnactPolicy("civil_assembly_protest", 3);
            commandEngine.EnactPolicy("civil_civic_governance", 3);

            Assert.True(commandEngine.State.Compass.EconomicAxisBp < -6000);
            Assert.True(commandEngine.State.Compass.CivilLibertiesAxisBp < -6000);
            Assert.Equal(GovernmentType.CommandEconomy, commandEngine.State.Compass.GovernmentType);
            Assert.True(commandEngine.State.IsAutocracy);
        }

        [Fact]
        public void SplitMix64_IsDeterministicAndDomainSeparated()
        {
            var a1 = SplitMix64.Create(12345UL, 1UL, 10L, 99L);
            var a2 = SplitMix64.Create(12345UL, 1UL, 10L, 99L);
            var diffDomain = SplitMix64.Create(12345UL, 2UL, 10L, 99L);
            var diffTick = SplitMix64.Create(12345UL, 1UL, 11L, 99L);
            var diffEntity = SplitMix64.Create(12345UL, 1UL, 10L, 100L);

            ulong v1 = a1.NextUInt64();
            ulong v2 = a2.NextUInt64();
            Assert.Equal(v1, v2);
            Assert.NotEqual(v1, diffDomain.NextUInt64());
            Assert.NotEqual(v1, diffTick.NextUInt64());
            Assert.NotEqual(v1, diffEntity.NextUInt64());

            for (int i = 0; i < 100; i++)
            {
                int bp = a1.NextBp();
                Assert.InRange(bp, 0, 10000);
                int sbp = a1.NextSignedBp();
                Assert.InRange(sbp, -10000, 10000);
            }

            Assert.Equal(SplitMix64.HashString64("statecraft"), SplitMix64.HashString64("statecraft"));
            Assert.NotEqual(SplitMix64.HashString64("statecraft"), SplitMix64.HashString64("civic_pulse"));
        }

        [Fact]
        public void CoreAssembly_HasZeroExternalOrUnityOrHarmonyDependencies()
        {
            System.Reflection.AssemblyName[] refs = typeof(StatecraftEngine).Assembly.GetReferencedAssemblies();
            foreach (System.Reflection.AssemblyName asm in refs)
            {
                string name = asm.Name ?? string.Empty;
                bool isBcl = name.StartsWith("System.", StringComparison.Ordinal) ||
                             string.Equals(name, "netstandard", StringComparison.Ordinal) ||
                             string.Equals(name, "mscorlib", StringComparison.Ordinal);
                Assert.True(isBcl, $"Unexpected non-BCL reference in Csm.Optimality.Core: {name}");
            }
        }
    }
}
