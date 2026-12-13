using System;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Shared
{
    public readonly struct ExtendedCityTelemetry
    {
        public CityMacroInput Macro { get; }
        public double Balance { get; }
        public double MonthlyCashFlow { get; }
        public double TotalTaxRevenue { get; }
        public double TotalExpenses { get; }
        public double DebtTotal { get; }
        public double ReservesTotal { get; }
        public float InflationRatePercent { get; }
        public int ActiveWorkforce { get; }
        public int UnemployedWorkforce { get; }
        public int BusinessJobs { get; }
        public int BusinessWorkers { get; }
        public float TrafficHoursLost { get; }
        public float PowerCapacity { get; }
        public float PowerConsumption { get; }
        public float PowerReliability { get; }
        public float WaterCapacity { get; }
        public float WaterConsumption { get; }
        public float WaterReliability { get; }
        public float WasteCapacity { get; }
        public float WasteConsumption { get; }
        public float WasteReliability { get; }
        public int TrashPileCount { get; }
        public float LandfillFill { get; }
        public int ActiveBuiltLots { get; }
        public int DayOfMonth { get; }
        public int TotalMonths { get; }

        public ExtendedCityTelemetry(
            CityMacroInput macro,
            double balance,
            double monthlyCashFlow,
            double totalTaxRevenue,
            double totalExpenses,
            double debtTotal,
            double reservesTotal,
            float inflationRatePercent,
            int activeWorkforce,
            int unemployedWorkforce,
            int businessJobs,
            int businessWorkers,
            float trafficHoursLost,
            float powerCapacity,
            float powerConsumption,
            float powerReliability,
            float waterCapacity,
            float waterConsumption,
            float waterReliability,
            float wasteCapacity,
            float wasteConsumption,
            float wasteReliability,
            int trashPileCount,
            float landfillFill,
            int activeBuiltLots,
            int dayOfMonth,
            int totalMonths)
        {
            Macro = macro;
            Balance = balance;
            MonthlyCashFlow = monthlyCashFlow;
            TotalTaxRevenue = totalTaxRevenue;
            TotalExpenses = totalExpenses;
            DebtTotal = debtTotal;
            ReservesTotal = reservesTotal;
            InflationRatePercent = inflationRatePercent;
            ActiveWorkforce = activeWorkforce;
            UnemployedWorkforce = unemployedWorkforce;
            BusinessJobs = businessJobs;
            BusinessWorkers = businessWorkers;
            TrafficHoursLost = trafficHoursLost;
            PowerCapacity = powerCapacity;
            PowerConsumption = powerConsumption;
            PowerReliability = powerReliability;
            WaterCapacity = waterCapacity;
            WaterConsumption = waterConsumption;
            WaterReliability = waterReliability;
            WasteCapacity = wasteCapacity;
            WasteConsumption = wasteConsumption;
            WasteReliability = wasteReliability;
            TrashPileCount = trashPileCount;
            LandfillFill = landfillFill;
            ActiveBuiltLots = activeBuiltLots;
            DayOfMonth = dayOfMonth;
            TotalMonths = totalMonths;
        }
    }

    /// <summary>
    /// Reads live managed simulation state from World._, Budget._, Economy, EstateManager, LotManager.lots,
    /// and PowerWaterWaste on the Unity main thread. Never touches Burst native traffic containers.
    /// </summary>
    public static class CityMacroCollector
    {
        public static ExtendedCityTelemetry Collect()
        {
            World? world = World._;
            Budget? budget = Budget._ ?? world?.budget;
            Economy? economy = world?.economy;
            EstateManager? estateManager = world?.estateManager ?? Economy.EM;

            int population = world != null ? Math.Max(0, world.population) : 0;
            int activeWorkforce = world != null ? Math.Max(0, world.activeWorkforce) : 0;
            int unemployedWorkforce = world != null ? Math.Max(0, world.unemployedWorkforce) : 0;
            int businessJobs = world != null ? Math.Max(0, world.businessJobs) : 0;
            int businessWorkers = world != null ? Math.Max(0, world.businessWorkers) : 0;
            float trafficHoursLost = world != null ? Math.Max(0f, world.trafficHoursLost) : 0f;
            int day = world != null ? Math.Clamp(world.day, 0, 29) : 0;
            int totalMonths = world != null ? Math.Max(0, world.totalMonths) : 0;
            int year = 2025 + (totalMonths / 12);

            int lcCount = 0;
            int mcCount = 0;
            int ucCount = 0;
            double avgTaxSum = 0.0;
            int avgTaxSamples = 0;

            if (estateManager != null && estateManager.estates != null)
            {
                Estate? lc = SafeGetEstate(estateManager, EstateType.LC);
                Estate? mc = SafeGetEstate(estateManager, EstateType.MC);
                Estate? uc = SafeGetEstate(estateManager, EstateType.UC);
                if (lc != null) lcCount = Math.Max(0, lc.population);
                if (mc != null) mcCount = Math.Max(0, mc.population);
                if (uc != null) ucCount = Math.Max(0, uc.population);

                EstateType[] taxedTypes = new EstateType[]
                {
                    EstateType.LC, EstateType.MC, EstateType.UC,
                    EstateType.BO, EstateType.AO, EstateType.BR,
                    EstateType.AR, EstateType.BI, EstateType.AI
                };

                for (int i = 0; i < taxedTypes.Length; i++)
                {
                    Estate? e = SafeGetEstate(estateManager, taxedTypes[i]);
                    if (e != null)
                    {
                        avgTaxSum += Math.Max(0f, e.taxRate);
                        avgTaxSamples++;
                    }
                }
            }

            // Aggregate lot-level averages (QoL, Education, Security, Rent Affordability) & fallback class counts
            double qolWeighted = 0.0;
            double eduWeighted = 0.0;
            double secWeighted = 0.0;
            double rentAffordWeighted = 0.0;
            long resWeightTotal = 0L;
            int builtLots = 0;
            int lotLc = 0;
            int lotMc = 0;
            int lotUc = 0;

            LotUnit[]? lots = LotManager.lots;
            int limit = lots != null ? lots.Length : 0;
            if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
            {
                limit = LotManager._.nextAvailableIndex;
            }

            if (lots != null)
            {
                for (int i = 0; i < limit; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null)
                    {
                        continue;
                    }

                    LotData ld = lot.data;
                    if (ld.state != LotState.Built && ld.state != LotState.Upgrading)
                    {
                        continue;
                    }

                    builtLots++;
                    int residents = Math.Max(0, ld.residents);
                    if (residents <= 0)
                    {
                        continue;
                    }

                    EstateType est = (EstateType)ld.estate;
                    if (est == EstateType.LC || est == EstateType.INF) lotLc += residents;
                    else if (est == EstateType.MC) lotMc += residents;
                    else if (est == EstateType.UC) lotUc += residents;

                    LotRealtime rt = lot.realtime;
                    qolWeighted += ClampScore(rt.qualityOfLife) * residents;
                    eduWeighted += ClampScore(ld.education) * residents;
                    secWeighted += ClampScore(rt.security) * residents;
                    float afford = (ClampScore(rt.landAffordable) + ClampScore(rt.buildingAffordable)) * 0.5f;
                    rentAffordWeighted += afford * residents;
                    resWeightTotal += residents;
                }
            }

            if (lcCount == 0 && mcCount == 0 && ucCount == 0 && (lotLc + lotMc + lotUc) > 0)
            {
                lcCount = lotLc;
                mcCount = lotMc;
                ucCount = lotUc;
            }

            if (population == 0)
            {
                population = lcCount + mcCount + ucCount;
            }

            // Unemployment in basis points
            int unemploymentBp = 400;
            if (economy != null && !float.IsNaN(economy.unemployment) && !float.IsInfinity(economy.unemployment))
            {
                float u = economy.unemployment;
                // Economy.unemployment is typically percentage 0..100 (or 0..1); handle both safely
                unemploymentBp = u <= 1.0f && u > 0f && activeWorkforce > 0 && unemployedWorkforce > activeWorkforce / 100
                    ? (int)Math.Round(u * 10000.0)
                    : (int)Math.Round(u * 100.0);
            }
            else if (activeWorkforce > 0)
            {
                unemploymentBp = (int)((unemployedWorkforce * 10000L) / activeWorkforce);
            }

            unemploymentBp = Math.Clamp(unemploymentBp, 0, 10000);

            int averageTaxBp = avgTaxSamples > 0
                ? Math.Clamp((int)Math.Round((avgTaxSum / avgTaxSamples) * 100.0), 0, 10000)
                : 1200;

            double balance = budget != null ? SafeDouble(budget.balance) : 0.0;
            double monthlyCashFlow = budget != null ? SafeDouble(budget.monthlyCashFlow) : 0.0;
            double totalTaxRevenue = budget != null ? SafeDouble(budget.totalTaxRevenue) : 0.0;
            double totalExpenses = budget != null ? SafeDouble(budget.totalExpenses) : 0.0;
            double debtTotal = budget != null ? SafeDouble(budget.debtTotal) : 0.0;
            double reservesTotal = budget != null ? SafeDouble(budget.reservesTotal) : 0.0;
            double gdp = budget != null ? Math.Max(0.0, SafeDouble(budget.modeledCityGDP > 0.0 ? budget.modeledCityGDP : budget.gdp)) : 0.0;
            float inflationRate = budget != null ? SafeFloat(budget.inflationRate) : 2.0f;

            int debtToGdpBp = 0;
            if (budget != null)
            {
                double ratio = SafeDouble(budget.debtToGdpRatio);
                if (ratio > 0.0)
                {
                    debtToGdpBp = ratio <= 2.5 ? (int)Math.Round(ratio * 10000.0) : (int)Math.Round(ratio * 100.0);
                }
                else if (gdp > 1.0 && debtTotal > 0.0)
                {
                    debtToGdpBp = (int)Math.Round((debtTotal / gdp) * 10000.0);
                }
            }

            debtToGdpBp = Math.Clamp(debtToGdpBp, 0, 100000);

            int qolBp = resWeightTotal > 0
                ? ScoreToBp((float)(qolWeighted / resWeightTotal))
                : IndicatorToBp(Indicator.QoL, 6200);
            int eduBp = resWeightTotal > 0
                ? ScoreToBp((float)(eduWeighted / resWeightTotal))
                : IndicatorToBp(Indicator.Education, 5500);
            int secBp = resWeightTotal > 0
                ? ScoreToBp((float)(secWeighted / resWeightTotal))
                : IndicatorToBp(Indicator.Security, 6500);
            int rentAffordBp = resWeightTotal > 0
                ? ScoreToBp((float)(rentAffordWeighted / resWeightTotal))
                : 6000;

            var macro = new CityMacroInput(
                population: population,
                lowClassCount: lcCount,
                middleClassCount: mcCount,
                upperClassCount: ucCount,
                unemploymentBp: unemploymentBp,
                averageTaxBp: averageTaxBp,
                debtToGdpBp: debtToGdpBp,
                reservesMinor: DollarsToMinor(reservesTotal),
                gdpMinor: DollarsToMinor(gdp),
                averageQoLBp: qolBp,
                educationBp: eduBp,
                securityBp: secBp,
                rentAffordabilityBp: rentAffordBp,
                monthIndex: totalMonths,
                year: year);

            return new ExtendedCityTelemetry(
                macro: macro,
                balance: balance,
                monthlyCashFlow: monthlyCashFlow,
                totalTaxRevenue: totalTaxRevenue,
                totalExpenses: totalExpenses,
                debtTotal: debtTotal,
                reservesTotal: reservesTotal,
                inflationRatePercent: inflationRate,
                activeWorkforce: activeWorkforce,
                unemployedWorkforce: unemployedWorkforce,
                businessJobs: businessJobs,
                businessWorkers: businessWorkers,
                trafficHoursLost: trafficHoursLost,
                powerCapacity: SafeFloat(PowerWaterWaste.power_Capacity),
                powerConsumption: SafeFloat(PowerWaterWaste.power_Consumption),
                powerReliability: SafeFloat(PowerWaterWaste.powerReliability),
                waterCapacity: SafeFloat(PowerWaterWaste.water_Capacity),
                waterConsumption: SafeFloat(PowerWaterWaste.water_Consumption),
                waterReliability: SafeFloat(PowerWaterWaste.waterReliability),
                wasteCapacity: SafeFloat(PowerWaterWaste.waste_Capacity),
                wasteConsumption: SafeFloat(PowerWaterWaste.waste_Consumption),
                wasteReliability: SafeFloat(PowerWaterWaste.wasteReliability),
                trashPileCount: Math.Max(0, PowerWaterWaste.trashPileCount),
                landfillFill: SafeFloat(PowerWaterWaste.landfillFill),
                activeBuiltLots: builtLots,
                dayOfMonth: day,
                totalMonths: totalMonths);
        }

        private static Estate? SafeGetEstate(EstateManager em, EstateType type)
        {
            try
            {
                return em.Get(type);
            }
            catch
            {
                return null;
            }
        }

        private static int IndicatorToBp(Indicator indicator, int fallbackBp)
        {
            try
            {
                float v = World.GetIndicator(indicator);
                if (float.IsNaN(v) || float.IsInfinity(v) || v <= 0f)
                {
                    return fallbackBp;
                }

                return ScoreToBp(v);
            }
            catch
            {
                return fallbackBp;
            }
        }

        private static float ClampScore(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0f;
            return Math.Clamp(v, 0f, 100f);
        }

        private static int ScoreToBp(float score)
        {
            if (float.IsNaN(score) || float.IsInfinity(score)) return 5000;
            if (score <= 1.0f && score >= 0f)
            {
                return Math.Clamp((int)Math.Round(score * 10000.0), 0, 10000);
            }

            return Math.Clamp((int)Math.Round(score * 100.0), 0, 10000);
        }

        private static long DollarsToMinor(double dollars)
        {
            if (double.IsNaN(dollars) || double.IsInfinity(dollars)) return 0L;
            double scaled = dollars * 100.0;
            if (scaled > long.MaxValue * 0.5) return long.MaxValue / 2;
            if (scaled < long.MinValue * 0.5) return long.MinValue / 2;
            return (long)Math.Round(scaled);
        }

        private static double SafeDouble(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : v;
        private static float SafeFloat(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;
    }
}
