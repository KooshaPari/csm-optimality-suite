using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Core.DynamicWorld
{
    public enum DayPhase
    {
        OvernightFreight = 0,
        MorningRush = 1,
        WorkdayPeak = 2,
        EveningRush = 3,
        Nightlife = 4
    }

    public enum Season
    {
        Spring = 0,
        Summer = 1,
        Autumn = 2,
        Winter = 3
    }

    public enum WeatherState
    {
        Clear = 0,
        Overcast = 1,
        Rain = 2,
        Storm = 3,
        Heatwave = 4,
        Blizzard = 5,
        Drought = 6
    }

    public enum CivicFestivalType
    {
        AnnualCulturalFestival = 0,
        CityMarathon = 1,
        TechExpo = 2,
        SportsCup = 3
    }

    public enum UrbanDisasterType
    {
        HeatwaveBlackout = 0,
        FlashFlood = 1,
        StructuralFireCluster = 2,
        StormWindDamage = 3
    }

    /// <summary>
    /// 24-hour demand and traffic multipliers in basis points (10_000 = 1.0x baseline).
    /// Consumes read-only sunHour (0..24) encoded as integer SunHourHundredths (0..2400) or MinuteOfDay (0..1439).
    /// </summary>
    public readonly struct HourlyScheduleProfile
    {
        public int MinuteOfDay { get; }
        public int SunHourHundredths { get; }
        public DayPhase Phase { get; }
        public int CommuterTrafficMultiplierBp { get; }
        public int FreightTrafficMultiplierBp { get; }
        public int CommercialDemandMultiplierBp { get; }
        public int PowerDemandMultiplierBp { get; }
        public int TransitRidershipMultiplierBp { get; }

        public HourlyScheduleProfile(
            int minuteOfDay,
            int sunHourHundredths,
            DayPhase phase,
            int commuterTrafficMultiplierBp,
            int freightTrafficMultiplierBp,
            int commercialDemandMultiplierBp,
            int powerDemandMultiplierBp,
            int transitRidershipMultiplierBp)
        {
            MinuteOfDay = minuteOfDay;
            SunHourHundredths = sunHourHundredths;
            Phase = phase;
            CommuterTrafficMultiplierBp = commuterTrafficMultiplierBp;
            FreightTrafficMultiplierBp = freightTrafficMultiplierBp;
            CommercialDemandMultiplierBp = commercialDemandMultiplierBp;
            PowerDemandMultiplierBp = powerDemandMultiplierBp;
            TransitRidershipMultiplierBp = transitRidershipMultiplierBp;
        }
    }

    /// <summary>
    /// Deterministic weather effects in integer basis points and tenths of degrees Celsius.
    /// Visual cloud/fog/precipitation parameters are exposed in [0, 10_000] bp for Unity/Meridian adapters.
    /// </summary>
    public readonly struct WeatherEffects
    {
        public Season Season { get; }
        public WeatherState State { get; }
        /// <summary>Ambient temperature in integer tenths of degrees C (e.g. 225 = 22.5 C, -85 = -8.5 C).</summary>
        public int TemperatureTenthsC { get; }
        public int HeatingLoadMultiplierBp { get; }
        public int CoolingLoadMultiplierBp { get; }
        public int CombinedUtilityLoadMultiplierBp { get; }
        public int RoadSpeedMultiplierBp { get; }
        public int CloudCoverBp { get; }
        public int FogDensityBp { get; }
        public int PrecipitationIntensityBp { get; }

        public WeatherEffects(
            Season season,
            WeatherState state,
            int temperatureTenthsC,
            int heatingLoadMultiplierBp,
            int coolingLoadMultiplierBp,
            int roadSpeedMultiplierBp,
            int cloudCoverBp,
            int fogDensityBp,
            int precipitationIntensityBp)
        {
            Season = season;
            State = state;
            TemperatureTenthsC = temperatureTenthsC;
            HeatingLoadMultiplierBp = heatingLoadMultiplierBp;
            CoolingLoadMultiplierBp = coolingLoadMultiplierBp;
            CombinedUtilityLoadMultiplierBp = Math.Max(heatingLoadMultiplierBp, coolingLoadMultiplierBp);
            RoadSpeedMultiplierBp = Math.Clamp(roadSpeedMultiplierBp, 4000, 10000);
            CloudCoverBp = Math.Clamp(cloudCoverBp, 0, 10000);
            FogDensityBp = Math.Clamp(fogDensityBp, 0, 10000);
            PrecipitationIntensityBp = Math.Clamp(precipitationIntensityBp, 0, 10000);
        }
    }

    public sealed class CivicFestivalDefinition
    {
        public CivicFestivalType Type { get; }
        public string Id { get; }
        public string Name { get; }
        public int ScheduledMonth1To12 { get; }
        public int StartDayOfMonth { get; }
        public int DurationDays { get; }
        public long BaseTourismPerCapitaMinor { get; }
        public int TransitLoadSpikeBp { get; }
        public int RoadClosureImpactBp { get; }
        public int QoLBoostBp { get; }

        public CivicFestivalDefinition(
            CivicFestivalType type,
            string id,
            string name,
            int scheduledMonth1To12,
            int startDayOfMonth,
            int durationDays,
            long baseTourismPerCapitaMinor,
            int transitLoadSpikeBp,
            int roadClosureImpactBp,
            int qolBoostBp)
        {
            Type = type;
            Id = id;
            Name = name;
            ScheduledMonth1To12 = Math.Clamp(scheduledMonth1To12, 1, 12);
            StartDayOfMonth = Math.Clamp(startDayOfMonth, 1, 28);
            DurationDays = Math.Clamp(durationDays, 1, 14);
            BaseTourismPerCapitaMinor = Math.Max(0L, baseTourismPerCapitaMinor);
            TransitLoadSpikeBp = Math.Clamp(transitLoadSpikeBp, 0, 10000);
            RoadClosureImpactBp = Math.Clamp(roadClosureImpactBp, 0, 10000);
            QoLBoostBp = Math.Clamp(qolBoostBp, 0, 2500);
        }
    }

    public sealed class ActiveFestivalEvent
    {
        public CivicFestivalType Type { get; }
        public string Name { get; }
        public int DayNumber { get; }
        public int DurationDays { get; }
        public long DailyTourismRevenueBurstMinor { get; }
        public int TransitLoadSpikeBp { get; }
        public int RoadClosureImpactBp { get; }
        public int QoLBoostBp { get; }
        public NewsEvent? OpeningHeadline { get; }

        public ActiveFestivalEvent(
            CivicFestivalType type,
            string name,
            int dayNumber,
            int durationDays,
            long dailyTourismRevenueBurstMinor,
            int transitLoadSpikeBp,
            int roadClosureImpactBp,
            int qolBoostBp,
            NewsEvent? openingHeadline)
        {
            Type = type;
            Name = name;
            DayNumber = dayNumber;
            DurationDays = durationDays;
            DailyTourismRevenueBurstMinor = dailyTourismRevenueBurstMinor;
            TransitLoadSpikeBp = transitLoadSpikeBp;
            RoadClosureImpactBp = roadClosureImpactBp;
            QoLBoostBp = qolBoostBp;
            OpeningHeadline = openingHeadline;
        }
    }

    public sealed class UrbanDisasterEvent
    {
        public string EventId { get; }
        public UrbanDisasterType Type { get; }
        public int SeverityBp { get; }
        public IReadOnlyList<Vec2> AffectedCoordinates { get; }
        public long EstimatedRepairCostMinor { get; }
        public long RepairMaterialsUnits { get; }
        public int RoadDamageBp { get; }
        public int BuildingDamageBp { get; }
        public int PowerOutageBp { get; }
        public NewsEvent Headline { get; }

        public UrbanDisasterEvent(
            string eventId,
            UrbanDisasterType type,
            int severityBp,
            IReadOnlyList<Vec2> affectedCoordinates,
            long estimatedRepairCostMinor,
            long repairMaterialsUnits,
            int roadDamageBp,
            int buildingDamageBp,
            int powerOutageBp,
            NewsEvent headline)
        {
            EventId = eventId;
            Type = type;
            SeverityBp = Math.Clamp(severityBp, 1000, 10000);
            AffectedCoordinates = affectedCoordinates ?? Array.Empty<Vec2>();
            EstimatedRepairCostMinor = Math.Max(0L, estimatedRepairCostMinor);
            RepairMaterialsUnits = Math.Max(0L, repairMaterialsUnits);
            RoadDamageBp = Math.Clamp(roadDamageBp, 0, 6000);
            BuildingDamageBp = Math.Clamp(buildingDamageBp, 0, 6000);
            PowerOutageBp = Math.Clamp(powerOutageBp, 0, 10000);
            Headline = headline ?? throw new ArgumentNullException(nameof(headline));
        }
    }

    public readonly struct HdrpVisualPolicy
    {
        public bool ShouldApplyHdrpOverrides { get; }
        public bool AutoYieldedToCompanionMods { get; }
        public string StatusReason { get; }
        public HdrpVisualPolicy(bool shouldApplyHdrpOverrides, bool autoYieldedToCompanionMods, string statusReason)
        {
            ShouldApplyHdrpOverrides = shouldApplyHdrpOverrides;
            AutoYieldedToCompanionMods = autoYieldedToCompanionMods;
            StatusReason = statusReason;
        }
    }
    public sealed class DynamicWorldDayResult
    {
        public int Year { get; }
        public int Month1To12 { get; }
        public int DayOfMonth { get; }
        public long TotalDayIndex { get; }
        public Season Season { get; }
        public WeatherEffects Weather { get; }
        public ActiveFestivalEvent? ActiveFestival { get; }
        public UrbanDisasterEvent? TriggeredDisaster { get; }
        public IReadOnlyList<NewsEvent> GeneratedNews { get; }

        public DynamicWorldDayResult(
            int year,
            int month1To12,
            int dayOfMonth,
            long totalDayIndex,
            Season season,
            WeatherEffects weather,
            ActiveFestivalEvent? activeFestival,
            UrbanDisasterEvent? triggeredDisaster,
            IReadOnlyList<NewsEvent> generatedNews)
        {
            Year = year;
            Month1To12 = month1To12;
            DayOfMonth = dayOfMonth;
            TotalDayIndex = totalDayIndex;
            Season = season;
            Weather = weather;
            ActiveFestival = activeFestival;
            TriggeredDisaster = triggeredDisaster;
            GeneratedNews = generatedNews ?? Array.Empty<NewsEvent>();
        }
    }

    /// <summary>
    /// Mod 6 (Dynamic World) pure deterministic simulation engine:
    /// 24-hour rush-hour/freight/nightlife schedule curves, 4-season SplitMix64 weather engine,
    /// annual civic festivals, and opt-in urban disasters (disabled by default).
    /// </summary>
    public sealed class DynamicWorldEngine
    {
        private const ulong WeatherDomainId = 0x5745415448455201UL;
        private const ulong DisasterDomainId = 0x4449534153544552UL;

        // 24 hourly anchor rows (0..23): [CommuterBp, FreightBp, CommercialBp, PowerBp, TransitBp]
        private static readonly int[] HourlyCommuterBp = new int[]
        {
            4200, 3800, 3500, 3600, 4400, 6200,
            9500, 14200, 15800, 13200, 10500, 10800,
            11600, 11000, 10600, 11800, 14400, 16200,
            14800, 11800, 9600, 8200, 6800, 5200
        };

        private static readonly int[] HourlyFreightBp = new int[]
        {
            13800, 14200, 14500, 14000, 13200, 11500,
            9200, 7400, 7000, 8200, 10200, 10800,
            10400, 10600, 10500, 9600, 7800, 7200,
            7800, 9000, 10400, 11800, 12800, 13400
        };

        private static readonly int[] HourlyCommercialBp = new int[]
        {
            4800, 3600, 3000, 2800, 3200, 4500,
            6500, 8500, 10200, 11500, 12200, 12800,
            13500, 13200, 12600, 12400, 12800, 13400,
            13800, 13600, 13000, 11800, 9800, 7200
        };

        private static readonly int[] HourlyPowerBp = new int[]
        {
            7200, 6800, 6500, 6400, 6800, 7800,
            9400, 11200, 12200, 12000, 11800, 12000,
            12200, 12400, 12500, 12800, 13600, 14400,
            14800, 14200, 13000, 11500, 9800, 8400
        };

        private static readonly int[] HourlyTransitBp = new int[]
        {
            3500, 3000, 2800, 3000, 4200, 6800,
            10600, 15200, 16500, 13000, 10200, 10600,
            11400, 10800, 10500, 12000, 15000, 16800,
            15200, 12200, 10400, 8800, 7200, 5000
        };

        private static readonly CivicFestivalDefinition[] Festivals = new CivicFestivalDefinition[]
        {
            new CivicFestivalDefinition(
                CivicFestivalType.CityMarathon,
                "city_marathon",
                "Annual City Marathon",
                scheduledMonth1To12: 4,
                startDayOfMonth: 12,
                durationDays: 2,
                baseTourismPerCapitaMinor: 85L,
                transitLoadSpikeBp: 3200,
                roadClosureImpactBp: 2800,
                qolBoostBp: 550),

            new CivicFestivalDefinition(
                CivicFestivalType.AnnualCulturalFestival,
                "annual_cultural_festival",
                "Annual Cultural Festival",
                scheduledMonth1To12: 6,
                startDayOfMonth: 15,
                durationDays: 4,
                baseTourismPerCapitaMinor: 140L,
                transitLoadSpikeBp: 4200,
                roadClosureImpactBp: 1800,
                qolBoostBp: 850),

            new CivicFestivalDefinition(
                CivicFestivalType.TechExpo,
                "tech_expo",
                "Civic Innovation & Tech Expo",
                scheduledMonth1To12: 9,
                startDayOfMonth: 18,
                durationDays: 3,
                baseTourismPerCapitaMinor: 165L,
                transitLoadSpikeBp: 3800,
                roadClosureImpactBp: 1200,
                qolBoostBp: 650),

            new CivicFestivalDefinition(
                CivicFestivalType.SportsCup,
                "sports_cup",
                "Metropolitan Sports Cup",
                scheduledMonth1To12: 11,
                startDayOfMonth: 8,
                durationDays: 3,
                baseTourismPerCapitaMinor: 180L,
                transitLoadSpikeBp: 5000,
                roadClosureImpactBp: 2200,
                qolBoostBp: 750)
        };

        public static IReadOnlyList<CivicFestivalDefinition> FestivalCatalog => Festivals;

        public ulong WorldSeed { get; private set; }
        /// <summary>Opt-in urban disasters toggle. Strictly disabled (false) by default.</summary>
        public bool DisastersEnabled { get; set; }
        public long TotalDaysElapsed { get; private set; }
        public WeatherState CurrentWeather { get; private set; } = WeatherState.Clear;
        public Season CurrentSeason { get; private set; } = Season.Spring;
        public int DisastersTriggeredCount { get; private set; }
        public int FestivalsHostedCount { get; private set; }

        public DynamicWorldEngine(ulong worldSeed = 1UL, bool disastersEnabled = false)
        {
            WorldSeed = worldSeed;
            DisastersEnabled = disastersEnabled;
        }

        public static HdrpVisualPolicy ResolveHdrpVisualPolicy(bool hasWeatherVisualMods, bool userHdrpSyncEnabled)
        {
            if (hasWeatherVisualMods)
            {
                return new HdrpVisualPolicy(
                    shouldApplyHdrpOverrides: false,
                    autoYieldedToCompanionMods: true,
                    statusReason: "Auto-Yielded (Weather Effects / Vibrancy detected; simulation curves active)");
            }
            if (!userHdrpSyncEnabled)
            {
                return new HdrpVisualPolicy(
                    shouldApplyHdrpOverrides: false,
                    autoYieldedToCompanionMods: false,
                    statusReason: "Disabled in Settings");
            }
            return new HdrpVisualPolicy(
                shouldApplyHdrpOverrides: true,
                autoYieldedToCompanionMods: false,
                statusReason: "Enabled");
        }
        public static bool IsMeridianFullDaySpan(int minHourHundredths, int maxHourHundredths)
        {
            return minHourHundredths <= 100 && maxHourHundredths >= 2200;
        }
        public static Season GetSeasonForMonth(int month1To12)
        {
            int m = ((month1To12 - 1) % 12 + 12) % 12 + 1;
            if (m >= 3 && m <= 5) return Season.Spring;
            if (m >= 6 && m <= 8) return Season.Summer;
            if (m >= 9 && m <= 11) return Season.Autumn;
            return Season.Winter;
        }

        /// <summary>
        /// Evaluates the 24-hour rush/workday/nightlife/freight schedule curve at an exact
        /// integer sunHour in hundredths [0, 2400] (e.g., 850 = 08:30, 1725 = 17:15).
        /// </summary>
        public static HourlyScheduleProfile EvaluateScheduleAtSunHourHundredths(int sunHourHundredths)
        {
            int normalized = sunHourHundredths % 2400;
            if (normalized < 0) normalized += 2400;
            int minuteOfDay = (normalized * 60) / 100;
            return EvaluateScheduleAtMinute(minuteOfDay);
        }

        /// <summary>
        /// Evaluates the 24-hour rush/workday/nightlife/freight schedule curve at an exact
        /// integer minute of day [0, 1439] using piecewise-linear integer interpolation.
        /// </summary>
        public static HourlyScheduleProfile EvaluateScheduleAtMinute(int minuteOfDay)
        {
            int m = minuteOfDay % 1440;
            if (m < 0) m += 1440;

            int hour = m / 60;
            int nextHour = (hour + 1) % 24;
            int remMin = m % 60;

            int sunHundredths = (m * 100) / 60;
            DayPhase phase = ClassifyDayPhase(hour);

            return new HourlyScheduleProfile(
                minuteOfDay: m,
                sunHourHundredths: sunHundredths,
                phase: phase,
                commuterTrafficMultiplierBp: LerpMinute(HourlyCommuterBp[hour], HourlyCommuterBp[nextHour], remMin),
                freightTrafficMultiplierBp: LerpMinute(HourlyFreightBp[hour], HourlyFreightBp[nextHour], remMin),
                commercialDemandMultiplierBp: LerpMinute(HourlyCommercialBp[hour], HourlyCommercialBp[nextHour], remMin),
                powerDemandMultiplierBp: LerpMinute(HourlyPowerBp[hour], HourlyPowerBp[nextHour], remMin),
                transitRidershipMultiplierBp: LerpMinute(HourlyTransitBp[hour], HourlyTransitBp[nextHour], remMin));
        }

        public static DayPhase ClassifyDayPhase(int hour0To23)
        {
            int h = ((hour0To23 % 24) + 24) % 24;
            if (h >= 7 && h <= 9) return DayPhase.MorningRush;
            if (h >= 10 && h <= 15) return DayPhase.WorkdayPeak;
            if (h >= 16 && h <= 19) return DayPhase.EveningRush;
            if (h >= 20 && h <= 23) return DayPhase.Nightlife;
            return DayPhase.OvernightFreight;
        }

        public static WeatherEffects ComputeWeatherEffects(Season season, WeatherState state)
        {
            int baseTemp = season switch
            {
                Season.Spring => 150, // 15.0 C
                Season.Summer => 270, // 27.0 C
                Season.Autumn => 135, // 13.5 C
                Season.Winter => 10,  //  1.0 C
                _ => 150
            };

            switch (state)
            {
                case WeatherState.Clear:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp + 20,
                        heatingLoadMultiplierBp: season == Season.Winter ? 12800 : 10000,
                        coolingLoadMultiplierBp: season == Season.Summer ? 12000 : 10000,
                        roadSpeedMultiplierBp: 10000,
                        cloudCoverBp: 1200,
                        fogDensityBp: 300,
                        precipitationIntensityBp: 0);

                case WeatherState.Overcast:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp - 15,
                        heatingLoadMultiplierBp: season == Season.Winter ? 13200 : 10400,
                        coolingLoadMultiplierBp: season == Season.Summer ? 10800 : 10000,
                        roadSpeedMultiplierBp: 9700,
                        cloudCoverBp: 7800,
                        fogDensityBp: 2200,
                        precipitationIntensityBp: 0);

                case WeatherState.Rain:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp - 30,
                        heatingLoadMultiplierBp: season == Season.Winter ? 13800 : 10800,
                        coolingLoadMultiplierBp: 10000,
                        roadSpeedMultiplierBp: 8500,
                        cloudCoverBp: 8800,
                        fogDensityBp: 3800,
                        precipitationIntensityBp: 5500);

                case WeatherState.Storm:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp - 45,
                        heatingLoadMultiplierBp: season == Season.Winter ? 14800 : 11400,
                        coolingLoadMultiplierBp: 10200,
                        roadSpeedMultiplierBp: 7000,
                        cloudCoverBp: 9800,
                        fogDensityBp: 5800,
                        precipitationIntensityBp: 9200);

                case WeatherState.Heatwave:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp + 115,
                        heatingLoadMultiplierBp: 10000,
                        coolingLoadMultiplierBp: 17500,
                        roadSpeedMultiplierBp: 9400,
                        cloudCoverBp: 800,
                        fogDensityBp: 600,
                        precipitationIntensityBp: 0);

                case WeatherState.Blizzard:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp - 135,
                        heatingLoadMultiplierBp: 18000,
                        coolingLoadMultiplierBp: 10000,
                        roadSpeedMultiplierBp: 5500,
                        cloudCoverBp: 10000,
                        fogDensityBp: 8600,
                        precipitationIntensityBp: 9600);

                case WeatherState.Drought:
                    return new WeatherEffects(
                        season, state,
                        temperatureTenthsC: baseTemp + 85,
                        heatingLoadMultiplierBp: 10000,
                        coolingLoadMultiplierBp: 15200,
                        roadSpeedMultiplierBp: 9800,
                        cloudCoverBp: 500,
                        fogDensityBp: 900,
                        precipitationIntensityBp: 0);

                default:
                    throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        public DynamicWorldDayResult StepDay(
            int year,
            int month1To12,
            int dayOfMonth,
            int population,
            MapBounds mapBounds,
            int megaprojectPrestigeBp = 0)
        {
            int clampedMonth = ((month1To12 - 1) % 12 + 12) % 12 + 1;
            int clampedDay = Math.Clamp(dayOfMonth, 1, 31);
            int clampedPop = Math.Max(0, population);

            TotalDaysElapsed++;
            Season season = GetSeasonForMonth(clampedMonth);
            CurrentSeason = season;

            // 1. Deterministic SplitMix64 weather transition
            WeatherState nextWeather = RollDeterministicWeather(season, TotalDaysElapsed, CurrentWeather);
            CurrentWeather = nextWeather;
            WeatherEffects weatherEffects = ComputeWeatherEffects(season, nextWeather);

            var news = new List<NewsEvent>();

            // 2. Civic Calendar & Festivals
            ActiveFestivalEvent? activeFestival = EvaluateFestival(
                year, clampedMonth, clampedDay, clampedPop, megaprojectPrestigeBp);
            if (activeFestival != null && activeFestival.OpeningHeadline != null)
            {
                FestivalsHostedCount++;
                news.Add(activeFestival.OpeningHeadline);
            }

            // 3. Opt-in Urban Disasters (strictly skipped when DisastersEnabled == false)
            UrbanDisasterEvent? disaster = null;
            if (DisastersEnabled)
            {
                disaster = TryRollDisaster(year, clampedMonth, TotalDaysElapsed, nextWeather, clampedPop, mapBounds);
                if (disaster != null)
                {
                    DisastersTriggeredCount++;
                    news.Add(disaster.Headline);
                }
            }

            return new DynamicWorldDayResult(
                year: year,
                month1To12: clampedMonth,
                dayOfMonth: clampedDay,
                totalDayIndex: TotalDaysElapsed,
                season: season,
                weather: weatherEffects,
                activeFestival: activeFestival,
                triggeredDisaster: disaster,
                generatedNews: news);
        }

        /// <summary>
        /// Explicitly generates a deterministic disaster event (for scenarios/testing) if DisastersEnabled is true,
        /// or returns null if disasters are disabled.
        /// </summary>
        public UrbanDisasterEvent? TriggerDisaster(
            UrbanDisasterType type,
            int severityBp,
            int year,
            int month1To12,
            int population,
            MapBounds mapBounds)
        {
            if (!DisastersEnabled)
            {
                return null;
            }

            SplitMix64 rng = SplitMix64.Create(WorldSeed, DisasterDomainId, TotalDaysElapsed + 1L, (long)type + 100L);
            UrbanDisasterEvent evt = BuildDisasterEvent(type, severityBp, year, month1To12, population, mapBounds, ref rng);
            DisastersTriggeredCount++;
            return evt;
        }

        private WeatherState RollDeterministicWeather(Season season, long dayIndex, WeatherState previous)
        {
            SplitMix64 rng = SplitMix64.Create(WorldSeed, WeatherDomainId, dayIndex, (long)season);

            // 45% persistence if previous state is seasonally valid
            if (IsSeasonallyValid(season, previous) && rng.NextBp() < 4500)
            {
                return previous;
            }

            int roll = rng.NextBp();
            switch (season)
            {
                case Season.Spring:
                    if (roll < 3400) return WeatherState.Clear;
                    if (roll < 6200) return WeatherState.Overcast;
                    if (roll < 9000) return WeatherState.Rain;
                    return WeatherState.Storm;

                case Season.Summer:
                    if (roll < 4200) return WeatherState.Clear;
                    if (roll < 5600) return WeatherState.Overcast;
                    if (roll < 6800) return WeatherState.Rain;
                    if (roll < 7700) return WeatherState.Storm;
                    if (roll < 9100) return WeatherState.Heatwave;
                    return WeatherState.Drought;

                case Season.Autumn:
                    if (roll < 3000) return WeatherState.Clear;
                    if (roll < 6200) return WeatherState.Overcast;
                    if (roll < 8900) return WeatherState.Rain;
                    return WeatherState.Storm;

                case Season.Winter:
                    if (roll < 2600) return WeatherState.Clear;
                    if (roll < 5600) return WeatherState.Overcast;
                    if (roll < 7000) return WeatherState.Rain;
                    if (roll < 8300) return WeatherState.Storm;
                    return WeatherState.Blizzard;

                default:
                    return WeatherState.Clear;
            }
        }

        private static bool IsSeasonallyValid(Season season, WeatherState state)
        {
            switch (state)
            {
                case WeatherState.Blizzard:
                    return season == Season.Winter;
                case WeatherState.Heatwave:
                case WeatherState.Drought:
                    return season == Season.Summer;
                default:
                    return true;
            }
        }

        private static ActiveFestivalEvent? EvaluateFestival(
            int year,
            int month1To12,
            int dayOfMonth,
            int population,
            int megaprojectPrestigeBp)
        {
            for (int i = 0; i < Festivals.Length; i++)
            {
                CivicFestivalDefinition f = Festivals[i];
                if (f.ScheduledMonth1To12 != month1To12) continue;
                int endDay = f.StartDayOfMonth + f.DurationDays - 1;
                if (dayOfMonth < f.StartDayOfMonth || dayOfMonth > endDay) continue;

                int dayNum = dayOfMonth - f.StartDayOfMonth + 1;
                long prestigeScaleBp = 10000L + Math.Clamp(megaprojectPrestigeBp, 0, 10000);
                long baseRev = (long)Math.Max(1000, population) * f.BaseTourismPerCapitaMinor;
                long dailyRev = (baseRev * prestigeScaleBp) / (10000L * f.DurationDays);

                NewsEvent? headline = null;
                if (dayNum == 1)
                {
                    headline = new NewsEvent(
                        id: $"festival.{f.Id}.{year}.{month1To12}",
                        category: NewsEventCategory.PolicyEnacted,
                        monthIndex: month1To12,
                        year: year,
                        title: $"{f.Name} Opens Across the City",
                        body: $"{f.Name} runs for {f.DurationDays} days, driving +{f.TransitLoadSpikeBp / 100}% transit demand and major tourism inflows.");
                }

                return new ActiveFestivalEvent(
                    type: f.Type,
                    name: f.Name,
                    dayNumber: dayNum,
                    durationDays: f.DurationDays,
                    dailyTourismRevenueBurstMinor: dailyRev,
                    transitLoadSpikeBp: f.TransitLoadSpikeBp,
                    roadClosureImpactBp: f.RoadClosureImpactBp,
                    qolBoostBp: f.QoLBoostBp,
                    openingHeadline: headline);
            }

            return null;
        }

        private UrbanDisasterEvent? TryRollDisaster(
            int year,
            int month1To12,
            long dayIndex,
            WeatherState weather,
            int population,
            MapBounds mapBounds)
        {
            SplitMix64 rng = SplitMix64.Create(WorldSeed, DisasterDomainId, dayIndex, (long)weather);

            int triggerChanceBp;
            UrbanDisasterType candidateType;

            switch (weather)
            {
                case WeatherState.Heatwave:
                    triggerChanceBp = 1600;
                    candidateType = UrbanDisasterType.HeatwaveBlackout;
                    break;
                case WeatherState.Storm:
                    triggerChanceBp = 1500;
                    candidateType = rng.NextBp() < 5500
                        ? UrbanDisasterType.FlashFlood
                        : UrbanDisasterType.StormWindDamage;
                    break;
                case WeatherState.Drought:
                    triggerChanceBp = 1400;
                    candidateType = UrbanDisasterType.StructuralFireCluster;
                    break;
                case WeatherState.Blizzard:
                    triggerChanceBp = 1200;
                    candidateType = UrbanDisasterType.StormWindDamage;
                    break;
                default:
                    return null;
            }

            if (rng.NextBp() >= triggerChanceBp)
            {
                return null;
            }

            int severityBp = rng.NextInt(3500, 9201);
            return BuildDisasterEvent(candidateType, severityBp, year, month1To12, population, mapBounds, ref rng);
        }

        private UrbanDisasterEvent BuildDisasterEvent(
            UrbanDisasterType type,
            int severityBp,
            int year,
            int month1To12,
            int population,
            MapBounds mapBounds,
            ref SplitMix64 rng)
        {
            int clampedSeverity = Math.Clamp(severityBp, 1000, 10000);
            int clusterCount = 2 + (clampedSeverity / 2500); // 2..6 exact affected coordinates
            var coords = new List<Vec2>(clusterCount);

            float spanX = mapBounds.MaxX - mapBounds.MinX;
            float spanZ = mapBounds.MaxZ - mapBounds.MinZ;

            for (int i = 0; i < clusterCount; i++)
            {
                int fxBp = rng.NextBp();
                int fzBp = rng.NextBp();
                // Float strictly for 2D map coordinates inside MapBounds
                float x = mapBounds.MinX + (spanX * (fxBp / 10000f));
                float z = mapBounds.MinZ + (spanZ * (fzBp / 10000f));
                coords.Add(new Vec2(x, z));
            }

            long popFactor = Math.Max(1000L, population);
            long baseCostMinor = (popFactor * 45L * clampedSeverity) / 10000L;
            long materialsNeeded = Math.Max(50L, (popFactor * clampedSeverity) / 250_000L);

            int roadDamageBp;
            int bldgDamageBp;
            int powerOutageBp;
            string title;
            string body;

            switch (type)
            {
                case UrbanDisasterType.HeatwaveBlackout:
                    roadDamageBp = 250;
                    bldgDamageBp = 400;
                    powerOutageBp = Math.Clamp(clampedSeverity, 2500, 9000);
                    title = "Heatwave Rolling Blackout Hits Grid";
                    body = $"Extreme cooling surge tripped substations across {clusterCount} zones, causing {powerOutageBp / 100}% outage severity.";
                    break;

                case UrbanDisasterType.FlashFlood:
                    roadDamageBp = Math.Clamp(clampedSeverity / 2, 1000, 5000);
                    bldgDamageBp = Math.Clamp(clampedSeverity / 3, 600, 3500);
                    powerOutageBp = 1500;
                    title = "Flash Flood Submerges Low-Lying Corridors";
                    body = $"Torrential rain overwhelmed storm drains across {clusterCount} sites, requiring urgent road and drainage repairs.";
                    break;

                case UrbanDisasterType.StructuralFireCluster:
                    roadDamageBp = 500;
                    bldgDamageBp = Math.Clamp((clampedSeverity * 55) / 100, 1200, 5500);
                    powerOutageBp = 1200;
                    title = "Multi-Alarm Structural Fire Cluster Reported";
                    body = $"Dry conditions ignited {clusterCount} urban hotspots, demanding emergency reconstruction materials.";
                    break;

                case UrbanDisasterType.StormWindDamage:
                    roadDamageBp = Math.Clamp(clampedSeverity / 3, 800, 3500);
                    bldgDamageBp = Math.Clamp(clampedSeverity / 3, 800, 3500);
                    powerOutageBp = Math.Clamp(clampedSeverity / 2, 1500, 5500);
                    title = "Severe Windstorm Damages Power & Street Trees";
                    body = $"Gale-force gusts downed lines and blocked streets across {clusterCount} coordinates.";
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }

            string eventId = $"disaster.{type}.{year}.{month1To12}.{TotalDaysElapsed}";
            var headline = new NewsEvent(
                id: eventId,
                category: NewsEventCategory.UnrestChanged,
                monthIndex: month1To12,
                year: year,
                title: title,
                body: body);

            return new UrbanDisasterEvent(
                eventId: eventId,
                type: type,
                severityBp: clampedSeverity,
                affectedCoordinates: coords,
                estimatedRepairCostMinor: baseCostMinor,
                repairMaterialsUnits: materialsNeeded,
                roadDamageBp: roadDamageBp,
                buildingDamageBp: bldgDamageBp,
                powerOutageBp: powerOutageBp,
                headline: headline);
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt64("dw.world_seed", unchecked((long)WorldSeed));
            block.SetBool("dw.disasters_enabled", DisastersEnabled);
            block.SetInt64("dw.days_elapsed", TotalDaysElapsed);
            block.SetInt32("dw.weather", (int)CurrentWeather);
            block.SetInt32("dw.season", (int)CurrentSeason);
            block.SetInt32("dw.disasters_count", DisastersTriggeredCount);
            block.SetInt32("dw.festivals_count", FestivalsHostedCount);
            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                "dw.world_seed",
                "dw.disasters_enabled",
                "dw.days_elapsed",
                "dw.weather",
                "dw.season",
                "dw.disasters_count",
                "dw.festivals_count"
            };
            block.ValidateKnownKeys(knownExactKeys, null, mode);

            if (block.TryGetInt64("dw.world_seed", out long seed, mode)) WorldSeed = unchecked((ulong)seed);
            if (block.TryGetBool("dw.disasters_enabled", out bool dis, mode)) DisastersEnabled = dis;
            if (block.TryGetInt64("dw.days_elapsed", out long days, mode)) TotalDaysElapsed = Math.Max(0L, days);
            if (block.TryGetInt32("dw.weather", out int wRaw, mode) && Enum.IsDefined(typeof(WeatherState), wRaw))
            {
                CurrentWeather = (WeatherState)wRaw;
            }
            if (block.TryGetInt32("dw.season", out int sRaw, mode) && Enum.IsDefined(typeof(Season), sRaw))
            {
                CurrentSeason = (Season)sRaw;
            }
            if (block.TryGetInt32("dw.disasters_count", out int dCnt, mode)) DisastersTriggeredCount = Math.Max(0, dCnt);
            if (block.TryGetInt32("dw.festivals_count", out int fCnt, mode)) FestivalsHostedCount = Math.Max(0, fCnt);
        }

        private static int LerpMinute(int v0, int v1, int minuteInHour)
        {
            return v0 + (((v1 - v0) * minuteInHour) / 60);
        }
    }
}
