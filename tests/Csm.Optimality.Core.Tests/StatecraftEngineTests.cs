using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class StatecraftEngineTests
    {
        private static CityMacroInput HealthyMacro(int monthIndex = 1, int year = 2026)
        {
            return new CityMacroInput(
                population: 100_000,
                lowClassCount: 25_000,
                middleClassCount: 55_000,
                upperClassCount: 20_000,
                unemploymentBp: 550,        // 5.50%
                averageTaxBp: 1900,         // 19.00%
                debtToGdpBp: 3000,          // 30.00%
                reservesMinor: 250_000_000L,
                gdpMinor: 5_000_000_000L,
                averageQoLBp: 7200,
                educationBp: 7000,
                securityBp: 7500,
                rentAffordabilityBp: 6800,
                monthIndex: monthIndex,
                year: year);
        }

        private static CityMacroInput CrisisMacro(int monthIndex = 1, int year = 2026)
        {
            return new CityMacroInput(
                population: 100_000,
                lowClassCount: 72_000,
                middleClassCount: 16_000,
                upperClassCount: 12_000,
                unemploymentBp: 1850,       // 18.50%
                averageTaxBp: 4200,         // 42.00%
                debtToGdpBp: 14500,         // 145.00%
                reservesMinor: -900_000_000L,
                gdpMinor: 3_000_000_000L,
                averageQoLBp: 2200,
                educationBp: 3000,
                securityBp: 2800,
                rentAffordabilityBp: 1800,
                monthIndex: monthIndex,
                year: year);
        }

        [Fact]
        public void VoterBlocs_AlwaysSumToExactly10000Bp()
        {
            var engine = new StatecraftEngine(77UL);
            CityMacroInput[] scenarios = new CityMacroInput[]
            {
                HealthyMacro(1, 2026),
                CrisisMacro(2, 2026),
                new CityMacroInput(50000, 49999, 1, 0, 2500, 5000, 10000, -100, 1000000, 1000, 1000, 1000, 1000, 3, 2026),
                new CityMacroInput(50000, 0, 0, 50000, 100, 500, 0, 99999999, 99999999, 9900, 9900, 9900, 9900, 4, 2026),
                new CityMacroInput(0, 0, 0, 0, 0, 0, 0, 0, 0, 5000, 5000, 5000, 5000, 5, 2026)
            };

            foreach (CityMacroInput macro in scenarios)
            {
                StatecraftTickResult tick = engine.StepMonth(macro);
                Assert.True(tick.VoterBlocs.IsValid);
                Assert.Equal(10000, tick.VoterBlocs.SumBp);
            }
        }

        [Fact]
        public void ApprovalBreakdown_ConservesExact8Factors()
        {
            var engine = new StatecraftEngine(101UL);
            StatecraftTickResult healthy = engine.StepMonth(HealthyMacro(1, 2026));
            Assert.True(healthy.Approval.VerifyConservation());
            Assert.Equal(8, healthy.Approval.GetNamedFactors().Count);
            Assert.Equal(
                healthy.Approval.BaseApprovalBp + healthy.Approval.FactorsSumBp,
                healthy.Approval.UnclampedTotalBp);
            Assert.InRange(healthy.Approval.TotalApprovalBp, 0, 10000);
            Assert.True(healthy.Approval.TotalApprovalBp > 5500);

            StatecraftTickResult crisis = engine.StepMonth(CrisisMacro(2, 2026));
            Assert.True(crisis.Approval.VerifyConservation());
            Assert.True(crisis.Approval.TotalApprovalBp < 3500);
        }

        [Fact]
        public void ElectionCycle_TriggersElectionAndCanChangeRulingCoalition()
        {
            var engine = new StatecraftEngine(202UL);
            engine.State.ElectionCycleMonths = 6;
            engine.State.MonthsUntilElection = 6;
            engine.State.RulingCoalition = RulingCoalition.RightCoalition;

            // Low-income heavy electorate with low approval should unseat RightCoalition
            var popPressureMacro = new CityMacroInput(
                population: 120_000,
                lowClassCount: 85_000,
                middleClassCount: 25_000,
                upperClassCount: 10_000,
                unemploymentBp: 1400,
                averageTaxBp: 2800,
                debtToGdpBp: 5000,
                reservesMinor: 10_000_000L,
                gdpMinor: 4_000_000_000L,
                averageQoLBp: 3500,
                educationBp: 5000,
                securityBp: 5500,
                rentAffordabilityBp: 2800,
                monthIndex: 1,
                year: 2026);

            bool electionFired = false;
            for (int m = 1; m <= 6; m++)
            {
                var input = new CityMacroInput(
                    popPressureMacro.Population,
                    popPressureMacro.LowClassCount,
                    popPressureMacro.MiddleClassCount,
                    popPressureMacro.UpperClassCount,
                    popPressureMacro.UnemploymentBp,
                    popPressureMacro.AverageTaxBp,
                    popPressureMacro.DebtToGdpBp,
                    popPressureMacro.ReservesMinor,
                    popPressureMacro.GdpMinor,
                    popPressureMacro.AverageQoLBp,
                    popPressureMacro.EducationBp,
                    popPressureMacro.SecurityBp,
                    popPressureMacro.RentAffordabilityBp,
                    m,
                    2026);

                StatecraftTickResult tick = engine.StepMonth(input);
                foreach (NewsEvent ev in tick.GeneratedNews)
                {
                    if (ev.Category == NewsEventCategory.ElectionHeld)
                    {
                        electionFired = true;
                    }
                }
            }

            Assert.True(electionFired);
            Assert.Equal(1, engine.State.ElectionsHeld);
            Assert.Equal(6, engine.State.MonthsUntilElection);
            Assert.NotEqual(RulingCoalition.RightCoalition, engine.State.RulingCoalition);
        }

        [Fact]
        public void CentralBank_MoneyPrintingAndPhillipsCurve_DriveInflationHigher()
        {
            // Compare tight labor market (< 6% unemployment) vs slack labor market (9% unemployment)
            var tightEngine = new StatecraftEngine(303UL);
            var slackEngine = new StatecraftEngine(303UL);

            for (int m = 1; m <= 6; m++)
            {
                tightEngine.StepMonth(new CityMacroInput(
                    100_000, 30_000, 50_000, 20_000,
                    unemploymentBp: 150, // 1.50% < 6% -> strong Phillips curve pressure
                    averageTaxBp: 2000, debtToGdpBp: 3000, reservesMinor: 100_000_000L, gdpMinor: 4_800_000_000L,
                    averageQoLBp: 6500, educationBp: 6500, securityBp: 6500, rentAffordabilityBp: 6000,
                    monthIndex: m, year: 2026));

                slackEngine.StepMonth(new CityMacroInput(
                    100_000, 30_000, 50_000, 20_000,
                    unemploymentBp: 950, // 9.50% > 6% -> disinflationary slack
                    averageTaxBp: 2000, debtToGdpBp: 3000, reservesMinor: 100_000_000L, gdpMinor: 4_800_000_000L,
                    averageQoLBp: 6500, educationBp: 6500, securityBp: 6500, rentAffordabilityBp: 6000,
                    monthIndex: m, year: 2026));
            }

            Assert.True(
                tightEngine.State.CentralBank.AnnualizedInflationBp > slackEngine.State.CentralBank.AnnualizedInflationBp + 250,
                $"Expected Phillips-curve inflation ({tightEngine.State.CentralBank.AnnualizedInflationBp}) to exceed slack inflation ({slackEngine.State.CentralBank.AnnualizedInflationBp}).");

            // Now turn on money printing and verify sharp inflation jump & cumulative tracking
            int beforePrintInflation = slackEngine.State.CentralBank.AnnualizedInflationBp;
            slackEngine.SetMonthlyMoneyPrint(40_000_000L); // 10% of 400M monthly GDP

            for (int m = 7; m <= 10; m++)
            {
                slackEngine.StepMonth(HealthyMacro(m, 2026));
            }

            Assert.Equal(160_000_000L, slackEngine.State.CentralBank.CumulativePrintedMinor);
            Assert.True(slackEngine.State.CentralBank.AnnualizedInflationBp > beforePrintInflation + 800);
        }

        [Fact]
        public void CreditRating_DowngradesUnderHighDebtAndRecoversOnConsolidation()
        {
            var engine = new StatecraftEngine(404UL);
            engine.StepMonth(HealthyMacro(1, 2026));
            Assert.Equal(CreditRating.AAA, engine.State.CentralBank.CreditRating);

            // Surge debt/GDP to 145% with deep negative reserves
            StatecraftTickResult downgradeTick = engine.StepMonth(CrisisMacro(2, 2026));
            Assert.True(downgradeTick.CreditRating >= CreditRating.B);
            Assert.Contains(downgradeTick.GeneratedNews, n => n.Category == NewsEventCategory.CreditRatingChanged);
            Assert.True(downgradeTick.BondInterestSpreadBp > 0);

            // Fiscal consolidation back to healthy macro recovers AAA
            StatecraftTickResult recoveryTick = engine.StepMonth(HealthyMacro(3, 2026));
            Assert.True(recoveryTick.CreditRating < downgradeTick.CreditRating);
        }

        [Fact]
        public void Gini_IsStrictlyMonotonicWithInequalityAndOverflowSafe()
        {
            int equalGini = StatecraftEngine.ComputeGiniBp(0, 100_000, 0, PolicyEffects.Zero);
            int moderateGini = StatecraftEngine.ComputeGiniBp(20_000, 70_000, 10_000, PolicyEffects.Zero);
            int polarizedGini = StatecraftEngine.ComputeGiniBp(75_000, 10_000, 15_000, PolicyEffects.Zero);
            int megaCityGini = StatecraftEngine.ComputeGiniBp(75_000_000, 10_000_000, 15_000_000, PolicyEffects.Zero);

            Assert.Equal(0, equalGini);
            Assert.True(moderateGini > equalGini);
            Assert.True(polarizedGini > moderateGini);
            Assert.Equal(polarizedGini, megaCityGini); // scale invariant & overflow safe
        }

        [Fact]
        public void Unrest_EscalatesThroughStagesAndDeescalatesUnderRecovery()
        {
            var engine = new StatecraftEngine(505UL);
            var observedLevels = new HashSet<UnrestLevel> { engine.State.UnrestLevel };
            bool sawUnrestNews = false;

            for (int m = 1; m <= 12; m++)
            {
                StatecraftTickResult tick = engine.StepMonth(CrisisMacro(m, 2026));
                observedLevels.Add(tick.UnrestLevel);
                foreach (NewsEvent ev in tick.GeneratedNews)
                {
                    if (ev.Category == NewsEventCategory.UnrestChanged) sawUnrestNews = true;
                }
            }

            Assert.Equal(UnrestLevel.Riot, engine.State.UnrestLevel);
            Assert.True(sawUnrestNews);
            Assert.Contains(UnrestLevel.Calm, observedLevels);
            Assert.Contains(UnrestLevel.Riot, observedLevels);

            // Now apply strong recovery macro and verify de-escalation back to Calm
            for (int m = 13; m <= 30; m++)
            {
                engine.StepMonth(HealthyMacro(m, 2027));
            }

            Assert.Equal(UnrestLevel.Calm, engine.State.UnrestLevel);
        }

        [Fact]
        public void Districts_PointInPolygonAndOrdinanceStacking_WorkDeterministically()
        {
            var engine = new StatecraftEngine(606UL);

            // Concave L-shaped Old Town district
            var oldTown = new DistrictDefinition(
                id: "old_town",
                name: "Old Town",
                polygon: new Vec2[]
                {
                    new Vec2(0f, 0f),
                    new Vec2(100f, 0f),
                    new Vec2(100f, 40f),
                    new Vec2(40f, 40f),
                    new Vec2(40f, 100f),
                    new Vec2(0f, 100f)
                },
                ordinances: new DistrictOrdinances
                {
                    TaxSurchargeBp = 250,
                    RentControl = true,
                    HistoricPreservation = true,
                    QuietPolicingOrdinance = true
                });

            // Overlapping Harbor SEZ covering [0..60] x [0..30]
            var harborSez = new DistrictDefinition(
                id: "harbor_sez",
                name: "Harbor SEZ",
                polygon: new Vec2[]
                {
                    new Vec2(0f, 0f),
                    new Vec2(60f, 0f),
                    new Vec2(60f, 30f),
                    new Vec2(0f, 30f)
                },
                ordinances: new DistrictOrdinances
                {
                    SpecialEconomicZone = true
                });

            engine.AddOrReplaceDistrict(oldTown);
            engine.AddOrReplaceDistrict(harborSez);

            // Inside both Old Town and Harbor SEZ
            DistrictModifiers overlapMods = engine.GetDistrictModifiersAt(20f, 15f);
            Assert.Equal(2, overlapMods.MatchingDistrictCount);
            Assert.Equal(250 - 300, overlapMods.TaxDeltaBp); // Old Town +250, SEZ -300
            Assert.Equal(2500, overlapMods.RentCapBp);

            // Inside Old Town upper arm only
            DistrictModifiers oldTownOnly = engine.GetDistrictModifiersAt(20f, 80f);
            Assert.Equal(1, oldTownOnly.MatchingDistrictCount);
            Assert.Equal(250, oldTownOnly.TaxDeltaBp);

            // In the concave cutout of Old Town (75, 75) -> strictly outside both!
            DistrictModifiers cutoutMods = engine.GetDistrictModifiersAt(75f, 75f);
            Assert.Equal(0, cutoutMods.MatchingDistrictCount);

            // On boundary edge (0, 50) -> inside Old Town
            Assert.True(oldTown.ContainsPoint(0f, 50f));

            // Census policy summary includes district and ordinances
            string summary = engine.FormatCensusPolicySummary(20f, 15f);
            Assert.Contains("Old Town", summary);
            Assert.Contains("Harbor SEZ", summary);
            Assert.Contains("Rent Control", summary);
            Assert.Contains("SEZ", summary);
        }

        [Fact]
        public void CitizenPoliticalVoice_IsDeterministicAndContextAware()
        {
            var engine = new StatecraftEngine(707UL);
            engine.StepMonth(HealthyMacro(1, 2026));

            string voice1 = engine.DescribeCitizenPoliticalVoice(agentId: 42, classTier: 1, educationBp: 7200);
            string voice2 = engine.DescribeCitizenPoliticalVoice(agentId: 42, classTier: 1, educationBp: 7200);
            Assert.Equal(voice1, voice2);
            Assert.Contains("voter:", voice1);
        }

        [Fact]
        public void StatecraftEngine_SaveLoadRoundTrip_PreservesFullStateInStrictMode()
        {
            var original = new StatecraftEngine(909UL);
            original.EnactPolicy("fiscal_land_value_tax", 2);
            original.EnactPolicy("housing_zoning", 1);
            original.SetCentralBankPolicyRate(525);
            original.SetMonthlyMoneyPrint(12_500_000L);
            original.AddOrReplaceDistrict(new DistrictDefinition(
                "midtown",
                "Midtown",
                new Vec2[] { new Vec2(0f, 0f), new Vec2(50f, 0f), new Vec2(50f, 50f), new Vec2(0f, 50f) },
                new DistrictOrdinances { TaxSurchargeBp = 150, SpecialEconomicZone = true }));
            original.StepMonth(HealthyMacro(4, 2027));

            KeyedSaveBlock block = original.SaveToBlock();
            byte[] encoded = KeyedSaveCodec.Encode(block);
            KeyedSaveBlock decoded = KeyedSaveCodec.Decode(encoded, SaveReadMode.StrictTagMismatch);

            var restored = new StatecraftEngine(1UL);
            restored.LoadFromBlock(decoded, SaveReadMode.StrictTagMismatch);

            Assert.Equal(original.State.WorldSeed, restored.State.WorldSeed);
            Assert.Equal(original.State.LastMonthIndex, restored.State.LastMonthIndex);
            Assert.Equal(original.State.CentralBank.PolicyRateBp, restored.State.CentralBank.PolicyRateBp);
            Assert.Equal(original.State.CentralBank.CumulativePrintedMinor, restored.State.CentralBank.CumulativePrintedMinor);
            Assert.Equal(original.State.CentralBank.AnnualizedInflationBp, restored.State.CentralBank.AnnualizedInflationBp);
            Assert.Equal(original.State.Compass.GovernmentType, restored.State.Compass.GovernmentType);
            Assert.Equal(2, restored.State.GetPolicyStance("fiscal_land_value_tax"));
            Assert.Equal(1, restored.State.GetPolicyStance("housing_zoning"));
            Assert.Single(restored.State.Districts);
            Assert.Equal("midtown", restored.State.Districts[0].Id);
            Assert.Equal(150, restored.State.Districts[0].Ordinances.TaxSurchargeBp);
            Assert.True(restored.State.Districts[0].Ordinances.SpecialEconomicZone);
        }
    }
}
