using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Core.Persistence;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class DynamicWorldTests
    {
        [Fact]
        public void ScheduleCurve_24HourRushHoursNightlifeAndOvernightFreight_AreSmoothAndMonotonic()
        {
            HourlyScheduleProfile overnight = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(200);   // 02:00
            HourlyScheduleProfile morningRush = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(800); // 08:00
            HourlyScheduleProfile morningHalf = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(850); // 08:30
            HourlyScheduleProfile workday = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(1200);    // 12:00
            HourlyScheduleProfile eveningRush = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(1700);// 17:00
            HourlyScheduleProfile nightlife = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(2100);  // 21:00

            Assert.Equal(DayPhase.OvernightFreight, overnight.Phase);
            Assert.Equal(DayPhase.MorningRush, morningRush.Phase);
            Assert.Equal(DayPhase.WorkdayPeak, workday.Phase);
            Assert.Equal(DayPhase.EveningRush, eveningRush.Phase);
            Assert.Equal(DayPhase.Nightlife, nightlife.Phase);

            // Commuter traffic peaks sharply at morning and evening rush hours
            Assert.True(morningRush.CommuterTrafficMultiplierBp >= 15000);
            Assert.True(eveningRush.CommuterTrafficMultiplierBp >= 15000);
            Assert.True(morningRush.CommuterTrafficMultiplierBp > workday.CommuterTrafficMultiplierBp);
            Assert.True(workday.CommuterTrafficMultiplierBp > overnight.CommuterTrafficMultiplierBp);

            // Freight peaks overnight and dips during commuter rush hours
            Assert.True(overnight.FreightTrafficMultiplierBp > 13000);
            Assert.True(overnight.FreightTrafficMultiplierBp > morningRush.FreightTrafficMultiplierBp);
            Assert.True(overnight.FreightTrafficMultiplierBp > eveningRush.FreightTrafficMultiplierBp);

            // 08:30 interpolates cleanly between 08:00 and 09:00
            HourlyScheduleProfile nineAm = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(900);
            Assert.InRange(
                morningHalf.CommuterTrafficMultiplierBp,
                Math.Min(morningRush.CommuterTrafficMultiplierBp, nineAm.CommuterTrafficMultiplierBp),
                Math.Max(morningRush.CommuterTrafficMultiplierBp, nineAm.CommuterTrafficMultiplierBp));
        }

        [Fact]
        public void HdrpVisualPolicy_AutoYieldsWhenWeatherEffectsOrVibrancyLoaded_AndClassifiesMeridianSpan()
        {
            // When Weather Effects / Vibrancy are detected, HDRP overrides MUST auto-yield even if setting is enabled
            HdrpVisualPolicy yielded = DynamicWorldEngine.ResolveHdrpVisualPolicy(hasWeatherVisualMods: true, userHdrpSyncEnabled: true);
            Assert.False(yielded.ShouldApplyHdrpOverrides);
            Assert.True(yielded.AutoYieldedToCompanionMods);
            Assert.Contains("Auto-Yielded", yielded.StatusReason, StringComparison.Ordinal);

            HdrpVisualPolicy yieldedOff = DynamicWorldEngine.ResolveHdrpVisualPolicy(hasWeatherVisualMods: true, userHdrpSyncEnabled: false);
            Assert.False(yieldedOff.ShouldApplyHdrpOverrides);
            Assert.True(yieldedOff.AutoYieldedToCompanionMods);

            // Without Weather Effects / Vibrancy, user setting controls HDRP overrides
            HdrpVisualPolicy active = DynamicWorldEngine.ResolveHdrpVisualPolicy(hasWeatherVisualMods: false, userHdrpSyncEnabled: true);
            Assert.True(active.ShouldApplyHdrpOverrides);
            Assert.False(active.AutoYieldedToCompanionMods);

            HdrpVisualPolicy disabled = DynamicWorldEngine.ResolveHdrpVisualPolicy(hasWeatherVisualMods: false, userHdrpSyncEnabled: false);
            Assert.False(disabled.ShouldApplyHdrpOverrides);
            Assert.False(disabled.AutoYieldedToCompanionMods);

            // Read-only Sun._.minHour/maxHour span classification: Vanilla 9..17.15 vs Meridian 0..24
            Assert.False(DynamicWorldEngine.IsMeridianFullDaySpan(900, 1715));
            Assert.True(DynamicWorldEngine.IsMeridianFullDaySpan(0, 2400));
            Assert.True(DynamicWorldEngine.IsMeridianFullDaySpan(50, 2350));
        }

        [Fact]
        public void SeasonalWeatherEngine_IsDeterministicAcrossSeeds_AndEnforcesSeasonalValidity()
        {
            Assert.Equal(Season.Winter, DynamicWorldEngine.GetSeasonForMonth(1));
            Assert.Equal(Season.Spring, DynamicWorldEngine.GetSeasonForMonth(4));
            Assert.Equal(Season.Summer, DynamicWorldEngine.GetSeasonForMonth(7));
            Assert.Equal(Season.Autumn, DynamicWorldEngine.GetSeasonForMonth(10));
            Assert.Equal(Season.Winter, DynamicWorldEngine.GetSeasonForMonth(12));

            var bounds = new MapBounds(-1000f, 1000f, -1000f, 1000f);
            var engineA = new DynamicWorldEngine(worldSeed: 77777UL, disastersEnabled: false);
            var engineB = new DynamicWorldEngine(worldSeed: 77777UL, disastersEnabled: false);

            var observedWeather = new HashSet<WeatherState>();

            for (int month = 1; month <= 12; month++)
            {
                for (int day = 1; day <= 30; day++)
                {
                    DynamicWorldDayResult a = engineA.StepDay(2026, month, day, population: 45_000, mapBounds: bounds);
                    DynamicWorldDayResult b = engineB.StepDay(2026, month, day, population: 45_000, mapBounds: bounds);

                    // Byte-for-byte deterministic across independent instances with same seed
                    Assert.Equal(a.Weather.State, b.Weather.State);
                    Assert.Equal(a.Weather.TemperatureTenthsC, b.Weather.TemperatureTenthsC);
                    Assert.Equal(a.Weather.CombinedUtilityLoadMultiplierBp, b.Weather.CombinedUtilityLoadMultiplierBp);
                    Assert.Equal(a.Weather.RoadSpeedMultiplierBp, b.Weather.RoadSpeedMultiplierBp);

                    observedWeather.Add(a.Weather.State);

                    // Seasonal weather invariants
                    if (a.Weather.State == WeatherState.Blizzard)
                    {
                        Assert.Equal(Season.Winter, a.Season);
                        Assert.True(a.Weather.HeatingLoadMultiplierBp >= 17000);
                        Assert.True(a.Weather.RoadSpeedMultiplierBp <= 6000);
                    }
                    if (a.Weather.State == WeatherState.Heatwave || a.Weather.State == WeatherState.Drought)
                    {
                        Assert.Equal(Season.Summer, a.Season);
                        Assert.True(a.Weather.CoolingLoadMultiplierBp >= 15000);
                    }

                    // Disasters disabled by default -> ZERO disasters ever triggered!
                    Assert.Null(a.TriggeredDisaster);
                }
            }

            Assert.Equal(0, engineA.DisastersTriggeredCount);
            Assert.True(observedWeather.Count >= 5);
        }

        [Fact]
        public void CivicCalendar_TriggersAll4AnnualFestivalsWithRevenueTransitSpikesAndNewsHeadlines()
        {
            Assert.Equal(4, DynamicWorldEngine.FestivalCatalog.Count);

            var engine = new DynamicWorldEngine(worldSeed: 99UL, disastersEnabled: false);
            var bounds = new MapBounds(0f, 2000f, 0f, 2000f);
            var hostedTypes = new HashSet<CivicFestivalType>();
            int headlinesCount = 0;

            for (int month = 1; month <= 12; month++)
            {
                for (int day = 1; day <= 28; day++)
                {
                    DynamicWorldDayResult res = engine.StepDay(2027, month, day, population: 60_000, mapBounds: bounds, megaprojectPrestigeBp: 2500);
                    if (res.ActiveFestival != null)
                    {
                        hostedTypes.Add(res.ActiveFestival.Type);
                        Assert.True(res.ActiveFestival.DailyTourismRevenueBurstMinor > 0L);
                        Assert.True(res.ActiveFestival.TransitLoadSpikeBp >= 3000);
                        if (res.ActiveFestival.DayNumber == 1)
                        {
                            Assert.NotNull(res.ActiveFestival.OpeningHeadline);
                            Assert.Single(res.GeneratedNews);
                            headlinesCount++;
                        }
                        else
                        {
                            Assert.Null(res.ActiveFestival.OpeningHeadline);
                        }
                    }
                }
            }

            Assert.Equal(4, hostedTypes.Count);
            Assert.Equal(4, headlinesCount);
            Assert.Equal(4, engine.FestivalsHostedCount);
        }

        [Fact]
        public void UrbanDisasters_DisabledByDefault_AndWhenOptedInEmitsBoundedCoordinatesAndRepairDemands()
        {
            var bounds = new MapBounds(-500f, 1500f, -200f, 800f);

            // Default constructor disables disasters
            var safeEngine = new DynamicWorldEngine(worldSeed: 42UL);
            Assert.False(safeEngine.DisastersEnabled);
            Assert.Null(safeEngine.TriggerDisaster(UrbanDisasterType.FlashFlood, 7500, 2028, 7, 50_000, bounds));

            // Opted-in engine triggers deterministic disasters with coordinates strictly inside MapBounds
            var hazardEngine = new DynamicWorldEngine(worldSeed: 42UL, disastersEnabled: true);
            UrbanDisasterEvent? flood = hazardEngine.TriggerDisaster(
                UrbanDisasterType.FlashFlood, 8000, 2028, 7, 80_000, bounds);

            Assert.NotNull(flood);
            Assert.True(flood!.AffectedCoordinates.Count >= 2);
            foreach (var pt in flood.AffectedCoordinates)
            {
                Assert.InRange(pt.X, bounds.MinX, bounds.MaxX);
                Assert.InRange(pt.Z, bounds.MinZ, bounds.MaxZ);
            }

            Assert.True(flood.EstimatedRepairCostMinor > 0L);
            Assert.True(flood.RepairMaterialsUnits > 0L);
            Assert.True(flood.RoadDamageBp > 0);
            Assert.False(string.IsNullOrWhiteSpace(flood.Headline.Title));

            // Multi-year opted-in run triggers at least one natural extreme-weather disaster
            int naturalDisasters = 0;
            for (int y = 2028; y <= 2030; y++)
            {
                for (int m = 1; m <= 12; m++)
                {
                    for (int d = 1; d <= 28; d++)
                    {
                        DynamicWorldDayResult dayRes = hazardEngine.StepDay(y, m, d, 80_000, bounds);
                        if (dayRes.TriggeredDisaster != null)
                        {
                            naturalDisasters++;
                            foreach (var pt in dayRes.TriggeredDisaster.AffectedCoordinates)
                            {
                                Assert.InRange(pt.X, bounds.MinX, bounds.MaxX);
                                Assert.InRange(pt.Z, bounds.MinZ, bounds.MaxZ);
                            }
                        }
                    }
                }
            }

            Assert.True(naturalDisasters > 0);
        }

        [Fact]
        public void DynamicWorldEngine_KeyedSaveCodecStrictRoundtrip_PreservesExactReplayState()
        {
            var bounds = new MapBounds(0f, 1000f, 0f, 1000f);
            var original = new DynamicWorldEngine(worldSeed: 123456UL, disastersEnabled: true);
            for (int d = 1; d <= 20; d++)
            {
                original.StepDay(2026, 6, d, 50_000, bounds);
            }

            byte[] encoded = KeyedSaveCodec.Encode(original.SaveToBlock());
            string hash = KeyedSaveCodec.ComputeSha256Hex(encoded);

            var restored = new DynamicWorldEngine();
            restored.LoadFromBlock(KeyedSaveCodec.Decode(encoded, SaveReadMode.StrictTagMismatch), SaveReadMode.StrictTagMismatch);

            Assert.Equal(original.WorldSeed, restored.WorldSeed);
            Assert.Equal(original.DisastersEnabled, restored.DisastersEnabled);
            Assert.Equal(original.TotalDaysElapsed, restored.TotalDaysElapsed);
            Assert.Equal(original.CurrentWeather, restored.CurrentWeather);
            Assert.Equal(original.CurrentSeason, restored.CurrentSeason);
            Assert.Equal(original.FestivalsHostedCount, restored.FestivalsHostedCount);
            Assert.Equal(hash, KeyedSaveCodec.ComputeBlockSha256Hex(restored.SaveToBlock()));

            // Advancing both after restore yields identical next-day weather!
            DynamicWorldDayResult nextOrig = original.StepDay(2026, 6, 21, 50_000, bounds);
            DynamicWorldDayResult nextRest = restored.StepDay(2026, 6, 21, 50_000, bounds);
            Assert.Equal(nextOrig.Weather.State, nextRest.Weather.State);
            Assert.Equal(nextOrig.Weather.TemperatureTenthsC, nextRest.Weather.TemperatureTenthsC);
        }
    }
}
