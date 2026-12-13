using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.RealEconomy
{
    public enum WasteStrategy
    {
        Landfill = 0,
        WasteToEnergy = 1,
        Recycling = 2
    }

    public sealed class DistrictLifelineState
    {
        public string DistrictId { get; }
        public long PowerCapacityKw { get; set; }
        public long WaterCapacityM3 { get; set; }
        public long BasePowerLoadKw { get; set; }
        public long BaseWaterLoadM3 { get; set; }
        public long MonthlyWasteTonnes { get; set; }
        public WasteStrategy WasteStrategy { get; set; }
        /// <summary>Road structural condition in [0, 10_000] bp.</summary>
        public int RoadConditionBp { get; set; } = 10000;
        /// <summary>Building structural condition in [0, 10_000] bp.</summary>
        public int BuildingConditionBp { get; set; } = 10000;

        public DistrictLifelineState(
            string districtId,
            long powerCapacityKw,
            long waterCapacityM3,
            long basePowerLoadKw,
            long baseWaterLoadM3,
            long monthlyWasteTonnes = 100L,
            WasteStrategy wasteStrategy = WasteStrategy.Landfill,
            int roadConditionBp = 10000,
            int buildingConditionBp = 10000)
        {
            DistrictId = string.IsNullOrWhiteSpace(districtId)
                ? throw new ArgumentException("DistrictId must be non-empty.", nameof(districtId))
                : districtId;
            PowerCapacityKw = Math.Max(0L, powerCapacityKw);
            WaterCapacityM3 = Math.Max(0L, waterCapacityM3);
            BasePowerLoadKw = Math.Max(0L, basePowerLoadKw);
            BaseWaterLoadM3 = Math.Max(0L, baseWaterLoadM3);
            MonthlyWasteTonnes = Math.Max(0L, monthlyWasteTonnes);
            WasteStrategy = wasteStrategy;
            RoadConditionBp = Math.Clamp(roadConditionBp, 0, 10000);
            BuildingConditionBp = Math.Clamp(buildingConditionBp, 0, 10000);
        }
    }

    public readonly struct LifelineTickInput
    {
        /// <summary>Seasonal power load multiplier in bp (10_000 = normal, e.g. 14_500 cold snap / 15_500 heatwave).</summary>
        public int SeasonalPowerLoadMultiplierBp { get; }
        /// <summary>Seasonal water load multiplier in bp (10_000 = normal, e.g. 13_500 drought/heatwave).</summary>
        public int SeasonalWaterLoadMultiplierBp { get; }
        /// <summary>Distributed power offset from RooftopSolar / SmartGrid in bp [0, 5_000].</summary>
        public int DistributedPowerOffsetBp { get; }
        /// <summary>Public Works maintenance funding in bp [0, 15_000] (10_000 = 100% baseline funding).</summary>
        public int PublicWorksFundingBp { get; }
        /// <summary>Traffic wear stress in bp [0, 10_000].</summary>
        public int TrafficWearBp { get; }
        /// <summary>Weather freeze-thaw/storm wear stress in bp [0, 10_000].</summary>
        public int WeatherWearBp { get; }
        /// <summary>Bonus recycling recovery efficiency from AutomatedRecycling tech in bp [0, 2_500].</summary>
        public int RecyclingTechBonusBp { get; }
        /// <summary>Maintenance wear reduction from CivicDigitalTwin tech in bp [0, 3_000].</summary>
        public int MaintenanceEfficiencyBonusBp { get; }

        public LifelineTickInput(
            int seasonalPowerLoadMultiplierBp = 10000,
            int seasonalWaterLoadMultiplierBp = 10000,
            int distributedPowerOffsetBp = 0,
            int publicWorksFundingBp = 10000,
            int trafficWearBp = 3000,
            int weatherWearBp = 2000,
            int recyclingTechBonusBp = 0,
            int maintenanceEfficiencyBonusBp = 0)
        {
            SeasonalPowerLoadMultiplierBp = Math.Clamp(seasonalPowerLoadMultiplierBp, 5000, 25000);
            SeasonalWaterLoadMultiplierBp = Math.Clamp(seasonalWaterLoadMultiplierBp, 5000, 25000);
            DistributedPowerOffsetBp = Math.Clamp(distributedPowerOffsetBp, 0, 5000);
            PublicWorksFundingBp = Math.Clamp(publicWorksFundingBp, 0, 15000);
            TrafficWearBp = Math.Clamp(trafficWearBp, 0, 10000);
            WeatherWearBp = Math.Clamp(weatherWearBp, 0, 10000);
            RecyclingTechBonusBp = Math.Clamp(recyclingTechBonusBp, 0, 2500);
            MaintenanceEfficiencyBonusBp = Math.Clamp(maintenanceEfficiencyBonusBp, 0, 3000);
        }
    }

    public sealed class DistrictLifelineReport
    {
        public string DistrictId { get; }
        public long EffectivePowerLoadKw { get; }
        public long EffectivePowerCapacityKw { get; }
        public int PowerLoadRatioBp { get; }
        public bool IsPowerOverloaded { get; }
        public int BrownoutRiskBp { get; }
        public long EffectiveWaterLoadM3 { get; }
        public int WaterLoadRatioBp { get; }
        public long WasteToEnergyBonusKw { get; }
        public int RawInputSavingsBp { get; }
        public long WasteOperatingCostMinor { get; }
        public int WastePollutionPenaltyBp { get; }
        public int RoadConditionBp { get; }
        public int BuildingConditionBp { get; }

        public DistrictLifelineReport(
            string districtId,
            long effectivePowerLoadKw,
            long effectivePowerCapacityKw,
            int powerLoadRatioBp,
            bool isPowerOverloaded,
            int brownoutRiskBp,
            long effectiveWaterLoadM3,
            int waterLoadRatioBp,
            long wasteToEnergyBonusKw,
            int rawInputSavingsBp,
            long wasteOperatingCostMinor,
            int wastePollutionPenaltyBp,
            int roadConditionBp,
            int buildingConditionBp)
        {
            DistrictId = districtId;
            EffectivePowerLoadKw = effectivePowerLoadKw;
            EffectivePowerCapacityKw = effectivePowerCapacityKw;
            PowerLoadRatioBp = powerLoadRatioBp;
            IsPowerOverloaded = isPowerOverloaded;
            BrownoutRiskBp = brownoutRiskBp;
            EffectiveWaterLoadM3 = effectiveWaterLoadM3;
            WaterLoadRatioBp = waterLoadRatioBp;
            WasteToEnergyBonusKw = wasteToEnergyBonusKw;
            RawInputSavingsBp = rawInputSavingsBp;
            WasteOperatingCostMinor = wasteOperatingCostMinor;
            WastePollutionPenaltyBp = wastePollutionPenaltyBp;
            RoadConditionBp = roadConditionBp;
            BuildingConditionBp = buildingConditionBp;
        }
    }

    public sealed class LifelineTickResult
    {
        public IReadOnlyList<DistrictLifelineReport> DistrictReports { get; }
        public int CityAverageRoadConditionBp { get; }
        public int CityAverageBuildingConditionBp { get; }
        public int CityRawInputSavingsBp { get; }
        public long TotalWasteOperatingCostMinor { get; }
        public long TotalWasteToEnergyKw { get; }
        public int OverloadedDistrictCount { get; }

        public LifelineTickResult(
            IReadOnlyList<DistrictLifelineReport> districtReports,
            int cityAverageRoadConditionBp,
            int cityAverageBuildingConditionBp,
            int cityRawInputSavingsBp,
            long totalWasteOperatingCostMinor,
            long totalWasteToEnergyKw,
            int overloadedDistrictCount)
        {
            DistrictReports = districtReports;
            CityAverageRoadConditionBp = cityAverageRoadConditionBp;
            CityAverageBuildingConditionBp = cityAverageBuildingConditionBp;
            CityRawInputSavingsBp = cityRawInputSavingsBp;
            TotalWasteOperatingCostMinor = totalWasteOperatingCostMinor;
            TotalWasteToEnergyKw = totalWasteToEnergyKw;
            OverloadedDistrictCount = overloadedDistrictCount;
        }
    }

    /// <summary>
    /// Tracks district utility loads under seasonal peaks, circular waste sorting
    /// (Landfill vs WasteToEnergy vs Recycling raw-input savings), and road/building structural
    /// wear-and-tear (ConditionBp 0..10_000) tied to Public Works maintenance funding.
    /// </summary>
    public sealed class InfrastructureLifelineEngine
    {
        private readonly Dictionary<string, DistrictLifelineState> _districts =
            new Dictionary<string, DistrictLifelineState>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, DistrictLifelineState> Districts => _districts;

        public void AddOrUpdateDistrict(DistrictLifelineState district)
        {
            if (district == null) throw new ArgumentNullException(nameof(district));
            _districts[district.DistrictId] = district;
        }

        public bool RemoveDistrict(string districtId)
        {
            return _districts.Remove(districtId);
        }

        public bool TryGetDistrict(string districtId, out DistrictLifelineState? district)
        {
            return _districts.TryGetValue(districtId, out district);
        }

        public LifelineTickResult StepMonth(LifelineTickInput input)
        {
            var sortedIds = new List<string>(_districts.Keys);
            sortedIds.Sort(StringComparer.Ordinal);

            var reports = new List<DistrictLifelineReport>(sortedIds.Count);
            long sumRoadCond = 0L;
            long sumBldgCond = 0L;
            long sumSavingsBp = 0L;
            long totalWasteCost = 0L;
            long totalWteKw = 0L;
            int overloadedCount = 0;

            for (int i = 0; i < sortedIds.Count; i++)
            {
                DistrictLifelineState d = _districts[sortedIds[i]];

                // 1. Circular Waste Sorting
                long wteBonusKw = 0L;
                int rawSavingsBp = 0;
                long wasteCostMinor;
                int pollutionPenaltyBp;

                switch (d.WasteStrategy)
                {
                    case WasteStrategy.Landfill:
                        wasteCostMinor = d.MonthlyWasteTonnes * 35_00L;
                        pollutionPenaltyBp = 800;
                        break;

                    case WasteStrategy.WasteToEnergy:
                        wasteCostMinor = d.MonthlyWasteTonnes * 55_00L;
                        wteBonusKw = d.MonthlyWasteTonnes * 6L;
                        rawSavingsBp = 300;
                        pollutionPenaltyBp = 350;
                        break;

                    case WasteStrategy.Recycling:
                        wasteCostMinor = d.MonthlyWasteTonnes * 70_00L;
                        rawSavingsBp = Math.Clamp(2200 + input.RecyclingTechBonusBp, 0, 4500);
                        pollutionPenaltyBp = 100;
                        break;

                    default:
                        throw new ArgumentOutOfRangeException();
                }

                // 2. Utility Load under Seasonal Peaks + Distributed Solar Offset + WTE
                long seasonalPowerLoad = (d.BasePowerLoadKw * input.SeasonalPowerLoadMultiplierBp) / 10000L;
                long effectivePowerLoad = (seasonalPowerLoad * (10000L - input.DistributedPowerOffsetBp)) / 10000L;
                long effectivePowerCapacity = d.PowerCapacityKw + wteBonusKw;

                int powerRatioBp = effectivePowerCapacity <= 0L
                    ? (effectivePowerLoad > 0L ? 20000 : 0)
                    : (int)Math.Min(30000L, (effectivePowerLoad * 10000L) / effectivePowerCapacity);

                bool powerOverloaded = effectivePowerLoad > effectivePowerCapacity;
                int brownoutRiskBp = powerRatioBp <= 8500
                    ? 0
                    : Math.Clamp((powerRatioBp - 8500) * 3, 0, 10000);

                if (powerOverloaded) overloadedCount++;

                long effectiveWaterLoad = (d.BaseWaterLoadM3 * input.SeasonalWaterLoadMultiplierBp) / 10000L;
                int waterRatioBp = d.WaterCapacityM3 <= 0L
                    ? (effectiveWaterLoad > 0L ? 20000 : 0)
                    : (int)Math.Min(30000L, (effectiveWaterLoad * 10000L) / d.WaterCapacityM3);

                // 3. Road & Building Structural Wear-and-Tear tied to Public Works Funding
                // Base monthly gross road wear: 60..360 bp based on traffic + weather
                int grossRoadWear = 60 + ((input.TrafficWearBp * 200) / 10000) + ((input.WeatherWearBp * 120) / 10000);
                int grossBuildingWear = 40 + ((input.WeatherWearBp * 110) / 10000) + (powerOverloaded ? 60 : 0);

                // Digital Twin / maintenance efficiency reduces gross wear
                grossRoadWear = (int)(((long)grossRoadWear * (10000L - input.MaintenanceEfficiencyBonusBp)) / 10000L);
                grossBuildingWear = (int)(((long)grossBuildingWear * (10000L - input.MaintenanceEfficiencyBonusBp)) / 10000L);

                // Maintenance restoration proportional to PublicWorksFundingBp (10_000 = offsets standard wear + gentle repair)
                int roadMaint = (int)(((long)input.PublicWorksFundingBp * 220L) / 10000L);
                int bldgMaint = (int)(((long)input.PublicWorksFundingBp * 150L) / 10000L);

                d.RoadConditionBp = Math.Clamp(d.RoadConditionBp - grossRoadWear + roadMaint, 0, 10000);
                d.BuildingConditionBp = Math.Clamp(d.BuildingConditionBp - grossBuildingWear + bldgMaint, 0, 10000);

                sumRoadCond += d.RoadConditionBp;
                sumBldgCond += d.BuildingConditionBp;
                sumSavingsBp += rawSavingsBp;
                totalWasteCost += wasteCostMinor;
                totalWteKw += wteBonusKw;

                reports.Add(new DistrictLifelineReport(
                    districtId: d.DistrictId,
                    effectivePowerLoadKw: effectivePowerLoad,
                    effectivePowerCapacityKw: effectivePowerCapacity,
                    powerLoadRatioBp: powerRatioBp,
                    isPowerOverloaded: powerOverloaded,
                    brownoutRiskBp: brownoutRiskBp,
                    effectiveWaterLoadM3: effectiveWaterLoad,
                    waterLoadRatioBp: waterRatioBp,
                    wasteToEnergyBonusKw: wteBonusKw,
                    rawInputSavingsBp: rawSavingsBp,
                    wasteOperatingCostMinor: wasteCostMinor,
                    wastePollutionPenaltyBp: pollutionPenaltyBp,
                    roadConditionBp: d.RoadConditionBp,
                    buildingConditionBp: d.BuildingConditionBp));
            }

            int count = reports.Count;
            return new LifelineTickResult(
                districtReports: reports,
                cityAverageRoadConditionBp: count > 0 ? (int)(sumRoadCond / count) : 10000,
                cityAverageBuildingConditionBp: count > 0 ? (int)(sumBldgCond / count) : 10000,
                cityRawInputSavingsBp: count > 0 ? (int)(sumSavingsBp / count) : 0,
                totalWasteOperatingCostMinor: totalWasteCost,
                totalWasteToEnergyKw: totalWteKw,
                overloadedDistrictCount: overloadedCount);
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            var sortedIds = new List<string>(_districts.Keys);
            sortedIds.Sort(StringComparer.Ordinal);

            block.SetInt32("lifeline.count", sortedIds.Count);
            for (int i = 0; i < sortedIds.Count; i++)
            {
                DistrictLifelineState d = _districts[sortedIds[i]];
                string p = "lifeline.d." + i.ToString(CultureInfo.InvariantCulture) + ".";
                block.SetString(p + "id", d.DistrictId);
                block.SetInt64(p + "pwr_cap", d.PowerCapacityKw);
                block.SetInt64(p + "wtr_cap", d.WaterCapacityM3);
                block.SetInt64(p + "pwr_load", d.BasePowerLoadKw);
                block.SetInt64(p + "wtr_load", d.BaseWaterLoadM3);
                block.SetInt64(p + "waste_t", d.MonthlyWasteTonnes);
                block.SetInt32(p + "waste_strat", (int)d.WasteStrategy);
                block.SetInt32(p + "road_cond", d.RoadConditionBp);
                block.SetInt32(p + "bldg_cond", d.BuildingConditionBp);
            }

            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal) { "lifeline.count" };
            block.ValidateKnownKeys(knownExactKeys, new string[] { "lifeline.d." }, mode);

            _districts.Clear();
            if (block.TryGetInt32("lifeline.count", out int count, mode) && count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    string p = "lifeline.d." + i.ToString(CultureInfo.InvariantCulture) + ".";
                    if (!block.TryGetString(p + "id", out string id, mode) || string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    block.TryGetInt64(p + "pwr_cap", out long pwrCap, mode);
                    block.TryGetInt64(p + "wtr_cap", out long wtrCap, mode);
                    block.TryGetInt64(p + "pwr_load", out long pwrLoad, mode);
                    block.TryGetInt64(p + "wtr_load", out long wtrLoad, mode);
                    block.TryGetInt64(p + "waste_t", out long wasteT, mode);
                    block.TryGetInt32(p + "waste_strat", out int stratRaw, mode);
                    if (!block.TryGetInt32(p + "road_cond", out int roadCond, mode)) roadCond = 10000;
                    if (!block.TryGetInt32(p + "bldg_cond", out int bldgCond, mode)) bldgCond = 10000;

                    WasteStrategy strat = Enum.IsDefined(typeof(WasteStrategy), stratRaw)
                        ? (WasteStrategy)stratRaw
                        : WasteStrategy.Landfill;

                    _districts[id] = new DistrictLifelineState(
                        id, pwrCap, wtrCap, pwrLoad, wtrLoad, wasteT, strat, roadCond, bldgCond);
                }
            }
        }
    }
}
