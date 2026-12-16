using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class CoalitionAndCustomPolicyTests
    {
        private static CityMacroInput MakeHealthyCity(int month = 1, int year = 2025)
        {
            return new CityMacroInput(
                population: 25000,
                lowClassCount: 8000,
                middleClassCount: 13000,
                upperClassCount: 4000,
                unemploymentBp: 450,
                averageTaxBp: 1800,
                debtToGdpBp: 2200,
                reservesMinor: 50_000_000L,
                gdpMinor: 200_000_000L,
                averageQoLBp: 6800,
                educationBp: 6500,
                securityBp: 7200,
                rentAffordabilityBp: 6400,
                monthIndex: month,
                year: year);
        }

        private static CityMacroInput MakeCrisisCity(int month = 1, int year = 2025)
        {
            return new CityMacroInput(
                population: 25000,
                lowClassCount: 18000,
                middleClassCount: 5000,
                upperClassCount: 2000,
                unemploymentBp: 2400,
                averageTaxBp: 4800,
                debtToGdpBp: 9500,
                reservesMinor: -25_000_000L,
                gdpMinor: 90_000_000L,
                averageQoLBp: 1500,
                educationBp: 2000,
                securityBp: 2000,
                rentAffordabilityBp: 1500,
                monthIndex: month,
                year: year);
        }

        [Theory]
        [InlineData(2200, 3200, 2200, 1400, 1000)]
        [InlineData(3333, 3333, 3334, 0, 0)]
        [InlineData(1999, 2001, 2000, 2000, 2000)]
        [InlineData(10000, 0, 0, 0, 0)]
        [InlineData(1, 1, 1, 1, 9996)]
        public void AllocateSeats_StrictlyConserves100Seats_Deterministic(
            int left, int center, int right, int lib, int auth)
        {
            var blocs = new VoterBlocShares(left, center, right, lib, auth);
            int[] seatsA = CoalitionParliament.AllocateSeats(blocs);
            int[] seatsB = CoalitionParliament.AllocateSeats(blocs);

            Assert.Equal(5, seatsA.Length);
            Assert.Equal(seatsA, seatsB);

            int sum = 0;
            for (int i = 0; i < seatsA.Length; i++)
            {
                Assert.True(seatsA[i] >= 0);
                sum += seatsA[i];
            }

            Assert.Equal(CoalitionParliament.TotalSeats, sum);
        }

        [Fact]
        public void Evaluate_MajorityCoalition_HasNoVoteOfNoConfidenceWhenHealthy()
        {
            var blocs = new VoterBlocShares(2000, 3600, 2200, 1200, 1000);
            ParliamentSnapshot snap = CoalitionParliament.Evaluate(
                blocs,
                RulingCoalition.CenterCoalition,
                approvalBp: 6500,
                unrestScoreBp: 200,
                isAutocracy: false);

            Assert.Equal(100, snap.TotalAllocatedSeats);
            Assert.True(snap.HasMajority);
            Assert.True(snap.RulingCoalitionSeats >= CoalitionParliament.MajorityThreshold);
            Assert.InRange(snap.CoalitionStabilityBp, 0, 10000);
            Assert.False(snap.VoteOfNoConfidenceTriggered);
        }

        [Fact]
        public void Evaluate_VoteOfNoConfidence_TriggersWhenApprovalBelow30AndMinorityOrFractured()
        {
            // Fragmented chamber where Libertarians (18) + LiberalCenter (25) = 43 seats (< 51 minority)
            var blocs = new VoterBlocShares(2800, 2500, 2100, 1800, 800);
            ParliamentSnapshot minorityCrisis = CoalitionParliament.Evaluate(
                blocs,
                RulingCoalition.LibertarianCoalition,
                approvalBp: 2400,
                unrestScoreBp: 5500,
                isAutocracy: false);

            Assert.Equal(100, minorityCrisis.TotalAllocatedSeats);
            Assert.False(minorityCrisis.HasMajority);
            Assert.True(minorityCrisis.VoteOfNoConfidenceTriggered);

            // Autocracy suppresses Vote of No Confidence even under identical crisis metrics
            ParliamentSnapshot autocracyCrisis = CoalitionParliament.Evaluate(
                blocs,
                RulingCoalition.LibertarianCoalition,
                approvalBp: 2400,
                unrestScoreBp: 5500,
                isAutocracy: true);

            Assert.False(autocracyCrisis.VoteOfNoConfidenceTriggered);
        }

        [Fact]
        public void StatecraftEngine_VoteOfNoConfidence_And_SnapElection_WorkDeterministically()
        {
            var engine = new StatecraftEngine(worldSeed: 77UL);
            engine.State.RulingCoalition = RulingCoalition.LibertarianCoalition;

            // Step in severe crisis until approval < 30% and no-confidence triggers
            bool sawNoConfidence = false;
            for (int m = 1; m <= 6; m++)
            {
                StatecraftTickResult res = engine.StepMonth(MakeCrisisCity(m, 2025));
                for (int i = 0; i < res.GeneratedNews.Count; i++)
                {
                    if (res.GeneratedNews[i].Category == NewsEventCategory.VoteOfNoConfidence)
                    {
                        sawNoConfidence = true;
                    }
                }
            }

            Assert.True(sawNoConfidence);
            Assert.True(engine.State.NoConfidenceVotesTriggered >= 1);
            Assert.True(engine.State.ElectionsHeld >= 1);
            Assert.Equal(100, engine.State.Parliament.TotalAllocatedSeats);

            // Explicit Snap Election action increments counters and resets election cycle
            int electionsBefore = engine.State.ElectionsHeld;
            int snapsBefore = engine.State.SnapElectionsCalled;
            NewsEvent? snapEv = engine.CallSnapElection(MakeHealthyCity(10, 2025));

            Assert.NotNull(snapEv);
            Assert.Equal(NewsEventCategory.ElectionHeld, snapEv!.Category);
            Assert.Equal(electionsBefore + 1, engine.State.ElectionsHeld);
            Assert.Equal(snapsBefore + 1, engine.State.SnapElectionsCalled);
            Assert.Equal(engine.State.ElectionCycleMonths, engine.State.MonthsUntilElection);
        }

        [Fact]
        public void PolicySupportPreview_Conserves100Seats_AndReflectsIdeology()
        {
            var leftDominated = new VoterBlocShares(5800, 1800, 1000, 800, 600);
            ParliamentSnapshot parl = CoalitionParliament.Evaluate(
                leftDominated,
                RulingCoalition.LeftCoalition,
                approvalBp: 6200,
                unrestScoreBp: 100,
                isAutocracy: false);

            var progressiveEffects = new PolicyEffects(
                economicFreedomBp: -400,
                socialMobilityBp: 500,
                qolBp: 400,
                taxRevenueBp: 200);
            PolicySupportPreview preview = CoalitionParliament.PreviewPolicySupport(parl, progressiveEffects, isAutocracy: false);

            Assert.Equal(100, preview.YesSeats + preview.NoSeats + preview.AbstainSeats);
            Assert.True(preview.WillPass);
        }

        [Fact]
        public void CustomPolicyCreator_EnforcesBalanceBounds_AndMax8Cap()
        {
            // Free-lunch policy with insufficient balancing cost must be rejected
            var unbalanced = new CustomPolicySpec(
                id: "free_lunch",
                name: "Free Lunch Act",
                primaryBenefit: CustomPolicyBenefitLever.Education,
                primaryBenefitBp: 500,
                secondaryBenefit: null,
                secondaryBenefitBp: 0,
                costLever: CustomPolicyCostLever.MunicipalUpkeep,
                costMagnitudeBp: 100);
            Assert.False(CustomPolicyCreator.TryValidate(unbalanced, out string? err));
            Assert.False(string.IsNullOrEmpty(err));

            // Duplicate primary/secondary benefit lever must be rejected
            var duplicateLever = new CustomPolicySpec(
                id: "dup_lever",
                name: "Duplicate Lever Act",
                primaryBenefit: CustomPolicyBenefitLever.QualityOfLife,
                primaryBenefitBp: 300,
                secondaryBenefit: CustomPolicyBenefitLever.QualityOfLife,
                secondaryBenefitBp: 200,
                costLever: CustomPolicyCostLever.EconomicFreedom,
                costMagnitudeBp: 500);
            Assert.False(CustomPolicyCreator.TryValidate(duplicateLever, out _));

            // Up to 8 balanced custom policies succeed; 9th is rejected
            var engine = new StatecraftEngine(worldSeed: 99UL);
            for (int i = 0; i < CustomPolicyCreator.MaxCustomPolicies; i++)
            {
                var spec = CustomPolicyCreator.CreateBalanced(
                    id: $"law_{i}",
                    name: $"Civic Act #{i + 1}",
                    primaryBenefit: CustomPolicyBenefitLever.Education,
                    primaryBenefitBp: 200,
                    secondaryBenefit: CustomPolicyBenefitLever.QualityOfLife,
                    secondaryBenefitBp: 100,
                    costLever: CustomPolicyCostLever.MunicipalUpkeep,
                    costMagnitudeBp: CustomPolicyCreator.ComputeMinimumRequiredCostBp(300));
                Assert.True(engine.TryAddOrUpdateCustomPolicy(spec, out string? addErr), addErr);
            }

            var ninth = CustomPolicyCreator.CreateBalanced(
                id: "law_9",
                name: "Ninth Act",
                primaryBenefit: CustomPolicyBenefitLever.Security,
                primaryBenefitBp: 200,
                secondaryBenefit: null,
                secondaryBenefitBp: 0,
                costLever: CustomPolicyCostLever.CivilLiberties,
                costMagnitudeBp: 200);
            Assert.False(engine.TryAddOrUpdateCustomPolicy(ninth, out string? capErr));
            Assert.Contains("8", capErr ?? string.Empty, StringComparison.Ordinal);
        }

        [Fact]
        public void KeyedSaveCodec_RoundtripsCustomPoliciesAndParliament_AndLoadsLegacySavesCleanly()
        {
            var engine = new StatecraftEngine(worldSeed: 12345UL);
            var law1 = CustomPolicyCreator.CreateBalanced(
                id: "civic_stem",
                name: "Metro STEM Initiative",
                primaryBenefit: CustomPolicyBenefitLever.Education,
                primaryBenefitBp: 400,
                secondaryBenefit: CustomPolicyBenefitLever.SocialMobility,
                secondaryBenefitBp: 200,
                costLever: CustomPolicyCostLever.MunicipalUpkeep,
                costMagnitudeBp: 500,
                enabled: true);
            var law2 = CustomPolicyCreator.CreateBalanced(
                id: "night_watch",
                name: "Safe Streets Compact",
                primaryBenefit: CustomPolicyBenefitLever.Security,
                primaryBenefitBp: 300,
                secondaryBenefit: null,
                secondaryBenefitBp: 0,
                costLever: CustomPolicyCostLever.CivilLiberties,
                costMagnitudeBp: 250,
                enabled: false);

            Assert.True(engine.TryAddOrUpdateCustomPolicy(law1, out _));
            Assert.True(engine.TryAddOrUpdateCustomPolicy(law2, out _));
            engine.CallSnapElection(MakeHealthyCity(2, 2026));

            // Binary roundtrip via KeyedSaveCodec in StrictTest mode
            byte[] encoded = KeyedSaveCodec.Encode(engine.SaveToBlock());
            KeyedSaveBlock decoded = KeyedSaveCodec.Decode(encoded, SaveReadMode.StrictTagMismatch);

            var restored = new StatecraftEngine(worldSeed: 1UL);
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.Equal(2, restored.State.CustomPolicies.Count);
            Assert.Equal("civic_stem", restored.State.CustomPolicies[0].Id);
            Assert.Equal("Metro STEM Initiative", restored.State.CustomPolicies[0].Name);
            Assert.Equal(CustomPolicyBenefitLever.SocialMobility, restored.State.CustomPolicies[0].SecondaryBenefit);
            Assert.True(restored.State.CustomPolicies[0].Enabled);
            Assert.Equal("night_watch", restored.State.CustomPolicies[1].Id);
            Assert.False(restored.State.CustomPolicies[1].Enabled);
            Assert.Equal(1, restored.State.SnapElectionsCalled);
            Assert.Equal(100, restored.State.Parliament.TotalAllocatedSeats);

            // Backward-compatibility: strip all new optional keys (simulating pre-W4 legacy save)
            KeyedSaveBlock legacyBlock = engine.SaveToBlock();
            var filtered = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            foreach (KeyValuePair<string, KeyedValue> kv in legacyBlock.Entries)
            {
                if (kv.Key == KeyedSaveBlock.VersionKey ||
                    kv.Key.StartsWith("custom_policy.", StringComparison.Ordinal) ||
                    kv.Key == "statecraft.no_confidence_count" ||
                    kv.Key == "statecraft.snap_elections_called")
                {
                    continue;
                }

                switch (kv.Value.Kind)
                {
                    case KeyedValueKind.Int32: filtered.SetInt32(kv.Key, kv.Value.Int32Value); break;
                    case KeyedValueKind.Int64: filtered.SetInt64(kv.Key, kv.Value.Int64Value); break;
                    case KeyedValueKind.Bool: filtered.SetBool(kv.Key, kv.Value.BoolValue); break;
                    case KeyedValueKind.String: filtered.SetString(kv.Key, kv.Value.StringValue ?? string.Empty); break;
                }
            }

            var fromLegacy = new StatecraftEngine(worldSeed: 1UL);
            fromLegacy.LoadFromBlock(filtered, SaveReadMode.StrictTagMismatch);

            Assert.Empty(fromLegacy.State.CustomPolicies);
            Assert.Equal(0, fromLegacy.State.NoConfidenceVotesTriggered);
            Assert.Equal(0, fromLegacy.State.SnapElectionsCalled);
            Assert.Equal(100, fromLegacy.State.Parliament.TotalAllocatedSeats);
        }
    }
}
