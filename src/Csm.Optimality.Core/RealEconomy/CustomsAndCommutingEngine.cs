using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Persistence;

namespace Csm.Optimality.Core.RealEconomy
{
    public readonly struct CustomsPolicy
    {
        /// <summary>Border customs tariff rate in basis points [0, 4_000] (0%..40%).</summary>
        public int ImportTariffRateBp { get; }
        /// <summary>Maximum active foreign guest worker visas allowed.</summary>
        public int GuestWorkerVisaQuota { get; }
        /// <summary>Monthly wage paid per active guest worker (minor units).</summary>
        public long GuestWorkerMonthlyWageMinor { get; }
        /// <summary>Share of guest worker wages remitted abroad in bp [0, 8_000].</summary>
        public int RemittanceShareBp { get; }

        public CustomsPolicy(
            int importTariffRateBp = 500,
            int guestWorkerVisaQuota = 0,
            long guestWorkerMonthlyWageMinor = 2_400_00L,
            int remittanceShareBp = 3500)
        {
            ImportTariffRateBp = Math.Clamp(importTariffRateBp, 0, 4000);
            GuestWorkerVisaQuota = Math.Max(0, guestWorkerVisaQuota);
            GuestWorkerMonthlyWageMinor = Math.Max(0L, guestWorkerMonthlyWageMinor);
            RemittanceShareBp = Math.Clamp(remittanceShareBp, 0, 8000);
        }
    }

    public readonly struct CustomsTickInput
    {
        public long TotalImportValueMinor { get; }
        public long TotalImportSurchargeMinor { get; }
        public int RequiredJobs { get; }
        public int AvailableDomesticWorkers { get; }
        public int RoadCongestionBp { get; }
        public int AutonomousFreightBonusBp { get; }

        public CustomsTickInput(
            long totalImportValueMinor,
            long totalImportSurchargeMinor,
            int requiredJobs,
            int availableDomesticWorkers,
            int roadCongestionBp,
            int autonomousFreightBonusBp = 0)
        {
            TotalImportValueMinor = Math.Max(0L, totalImportValueMinor);
            TotalImportSurchargeMinor = Math.Max(0L, totalImportSurchargeMinor);
            RequiredJobs = Math.Max(0, requiredJobs);
            AvailableDomesticWorkers = Math.Max(0, availableDomesticWorkers);
            RoadCongestionBp = Math.Clamp(roadCongestionBp, 0, 10000);
            AutonomousFreightBonusBp = Math.Clamp(autonomousFreightBonusBp, 0, 4000);
        }
    }

    public sealed class CustomsTickResult
    {
        public long CustomsTariffRevenueMinor { get; }
        public int TariffInflationPressureBp { get; }
        public int InitialLaborDeficit { get; }
        public int ActiveGuestWorkers { get; }
        public int RemainingLaborDeficit { get; }
        public long GuestWorkerRemittanceOutflowMinor { get; }
        public long GuestWorkerPayrollTaxMinor { get; }
        /// <summary>Signed political tradeoff in bp (negative = nativist/political friction from high visa share).</summary>
        public int PoliticalTradeoffBp { get; }
        /// <summary>Freight delivery time multiplier in bp (10_000 = 1.0x normal, up to 25_000 = 2.5x gridlock).</summary>
        public int FreightDelayMultiplierBp { get; }
        /// <summary>Additional freight delivery cost surcharge in bp [0, 5_000].</summary>
        public int FreightCostSurchargeBp { get; }
        public int EffectiveCongestionBp { get; }
        public IReadOnlyList<CausalChain> CausalChains { get; }

        public CustomsTickResult(
            long customsTariffRevenueMinor,
            int tariffInflationPressureBp,
            int initialLaborDeficit,
            int activeGuestWorkers,
            int remainingLaborDeficit,
            long guestWorkerRemittanceOutflowMinor,
            long guestWorkerPayrollTaxMinor,
            int politicalTradeoffBp,
            int freightDelayMultiplierBp,
            int freightCostSurchargeBp,
            int effectiveCongestionBp,
            IReadOnlyList<CausalChain> causalChains)
        {
            CustomsTariffRevenueMinor = customsTariffRevenueMinor;
            TariffInflationPressureBp = tariffInflationPressureBp;
            InitialLaborDeficit = initialLaborDeficit;
            ActiveGuestWorkers = activeGuestWorkers;
            RemainingLaborDeficit = remainingLaborDeficit;
            GuestWorkerRemittanceOutflowMinor = guestWorkerRemittanceOutflowMinor;
            GuestWorkerPayrollTaxMinor = guestWorkerPayrollTaxMinor;
            PoliticalTradeoffBp = politicalTradeoffBp;
            FreightDelayMultiplierBp = freightDelayMultiplierBp;
            FreightCostSurchargeBp = freightCostSurchargeBp;
            EffectiveCongestionBp = effectiveCongestionBp;
            CausalChains = causalChains ?? Array.Empty<CausalChain>();
        }
    }

    /// <summary>
    /// Border customs tariff revenue, foreign guest worker visa management, road-congestion freight
    /// delay/cost multipliers, and CivicPulse CausalChain diagnostics.
    /// </summary>
    public sealed class CustomsAndCommutingEngine
    {
        public CustomsPolicy Policy { get; private set; }
        public long CumulativeTariffRevenueMinor { get; private set; }
        public long CumulativeRemittanceOutflowMinor { get; private set; }
        public int LastActiveGuestWorkers { get; private set; }
        public int LastFreightDelayMultiplierBp { get; private set; } = 10000;

        public CustomsAndCommutingEngine(CustomsPolicy? initialPolicy = null)
        {
            Policy = initialPolicy ?? new CustomsPolicy();
        }

        public void SetPolicy(CustomsPolicy policy)
        {
            Policy = policy;
        }

        /// <summary>
        /// Maps road congestion [0, 10_000] bp to freight delay multiplier [10_000, 25_000] bp
        /// (1.0x free-flow to 2.5x severe gridlock) using convex integer curve.
        /// </summary>
        public static int ComputeFreightDelayMultiplierBp(int congestionBp, int autonomousFreightBonusBp = 0)
        {
            int effectiveCongestion = ComputeEffectiveCongestionBp(congestionBp, autonomousFreightBonusBp);
            // Convex integer response: linear 7_000 + quadratic 8_000 -> +15_000 bp at 10_000 congestion
            long linear = ((long)effectiveCongestion * 7000L) / 10000L;
            long quad = ((long)effectiveCongestion * effectiveCongestion * 8000L) / 100_000_000L;
            return Math.Clamp((int)(10000L + linear + quad), 10000, 25000);
        }

        public static int ComputeFreightCostSurchargeBp(int congestionBp, int autonomousFreightBonusBp = 0)
        {
            int delayBp = ComputeFreightDelayMultiplierBp(congestionBp, autonomousFreightBonusBp);
            // Every +3 bp of delay above 10_000 adds +1 bp of freight delivery cost surcharge (max 5_000 bp)
            return Math.Clamp((delayBp - 10000) / 3, 0, 5000);
        }

        public static int ComputeEffectiveCongestionBp(int congestionBp, int autonomousFreightBonusBp)
        {
            int c = Math.Clamp(congestionBp, 0, 10000);
            int bonus = Math.Clamp(autonomousFreightBonusBp, 0, 4000);
            return (int)(((long)c * (10000L - bonus)) / 10000L);
        }

        public CustomsTickResult StepMonth(CustomsTickInput input)
        {
            // 1. Border customs tariff revenue & inflation pass-through
            long tariffRevenue = (input.TotalImportValueMinor * Policy.ImportTariffRateBp) / 10000L;
            int tariffInflationBp = Policy.ImportTariffRateBp / 4; // 20% tariff -> +500 bp price pressure

            // 2. Foreign Guest Worker Visas closing domestic labor deficit
            int initialDeficit = Math.Max(0, input.RequiredJobs - input.AvailableDomesticWorkers);
            int activeGuestWorkers = Math.Min(initialDeficit, Policy.GuestWorkerVisaQuota);
            int remainingDeficit = Math.Max(0, initialDeficit - activeGuestWorkers);

            long grossGuestWages = (long)activeGuestWorkers * Policy.GuestWorkerMonthlyWageMinor;
            long remittanceOutflow = (grossGuestWages * Policy.RemittanceShareBp) / 10000L;
            // Guest workers still pay ~12% local payroll/consumption tax (1200 bp)
            long payrollTax = (grossGuestWages * 1200L) / 10000L;

            // Political tradeoff: share of guest workers relative to total employed workforce
            int totalWorkforce = Math.Max(1, input.AvailableDomesticWorkers + activeGuestWorkers);
            int guestShareBp = (int)(((long)activeGuestWorkers * 10000L) / totalWorkforce);
            // Up to 5% guest share is politically benign; beyond that incurs progressive political friction
            int politicalTradeoffBp = guestShareBp <= 500
                ? 0
                : -Math.Min(1500, ((guestShareBp - 500) * 60) / 100);

            // 3. Road congestion freight delay & cost surcharge
            int effectiveCongestion = ComputeEffectiveCongestionBp(input.RoadCongestionBp, input.AutonomousFreightBonusBp);
            int delayMultiplierBp = ComputeFreightDelayMultiplierBp(input.RoadCongestionBp, input.AutonomousFreightBonusBp);
            int costSurchargeBp = ComputeFreightCostSurchargeBp(input.RoadCongestionBp, input.AutonomousFreightBonusBp);

            CumulativeTariffRevenueMinor += tariffRevenue;
            CumulativeRemittanceOutflowMinor += remittanceOutflow;
            LastActiveGuestWorkers = activeGuestWorkers;
            LastFreightDelayMultiplierBp = delayMultiplierBp;

            // 4. Emit CivicPulse CausalChains
            IReadOnlyList<CausalChain> chains = BuildCausalChains(
                input,
                tariffRevenue,
                initialDeficit,
                activeGuestWorkers,
                remainingDeficit,
                guestShareBp,
                politicalTradeoffBp,
                effectiveCongestion,
                delayMultiplierBp,
                costSurchargeBp);

            return new CustomsTickResult(
                customsTariffRevenueMinor: tariffRevenue,
                tariffInflationPressureBp: tariffInflationBp,
                initialLaborDeficit: initialDeficit,
                activeGuestWorkers: activeGuestWorkers,
                remainingLaborDeficit: remainingDeficit,
                guestWorkerRemittanceOutflowMinor: remittanceOutflow,
                guestWorkerPayrollTaxMinor: payrollTax,
                politicalTradeoffBp: politicalTradeoffBp,
                freightDelayMultiplierBp: delayMultiplierBp,
                freightCostSurchargeBp: costSurchargeBp,
                effectiveCongestionBp: effectiveCongestion,
                causalChains: chains);
        }

        private IReadOnlyList<CausalChain> BuildCausalChains(
            CustomsTickInput input,
            long tariffRevenue,
            int initialDeficit,
            int activeGuestWorkers,
            int remainingDeficit,
            int guestShareBp,
            int politicalTradeoffBp,
            int effectiveCongestionBp,
            int delayMultiplierBp,
            int costSurchargeBp)
        {
            var chains = new List<CausalChain>();

            if (effectiveCongestionBp >= 5000)
            {
                CausalSeverity sev = effectiveCongestionBp >= 8000 ? CausalSeverity.Critical : CausalSeverity.Warning;
                chains.Add(new CausalChain(
                    id: "realecon.freight_congestion",
                    title: "Arterial Congestion Inflating Freight Costs",
                    severity: sev,
                    rootCause: $"Effective road congestion reached {effectiveCongestionBp / 100}%.",
                    chainSteps: new string[]
                    {
                        $"Congestion ({effectiveCongestionBp} bp) pushed freight delay multiplier to {delayMultiplierBp} bp.",
                        $"Delivery cost surcharge rose by +{costSurchargeBp} bp across city supply routes.",
                        "Border/port queues compound domestic import surcharges."
                    },
                    suggestedAction: "Synchronize arterial Green Waves (Mod 5), restrict peak heavy trucks, or unlock Autonomous Night Freight.",
                    impactScoreBp: Math.Clamp(effectiveCongestionBp, 0, 10000)));
            }

            if (input.TotalImportSurchargeMinor > 0L && input.TotalImportValueMinor > 0L)
            {
                int surchargeShareBp = (int)Math.Min(10000L, (input.TotalImportSurchargeMinor * 10000L) / input.TotalImportValueMinor);
                if (surchargeShareBp >= 1500)
                {
                    CausalSeverity sev = surchargeShareBp >= 3000 ? CausalSeverity.Warning : CausalSeverity.Watch;
                    chains.Add(new CausalChain(
                        id: "realecon.import_surcharge_shock",
                        title: "Emergency Border Import Surcharges Draining Treasury",
                        severity: sev,
                        rootCause: "Domestic 2-step supply chains fell short of city demand.",
                        chainSteps: new string[]
                        {
                            $"Automatic border/port imports averted hard-lock but incurred {input.TotalImportSurchargeMinor} minor units in surcharges.",
                            $"Customs collected {tariffRevenue} minor units at {Policy.ImportTariffRateBp} bp tariff rate.",
                            "Elevated landed input prices weigh on industrial margins."
                        },
                        suggestedAction: "Expand domestic production recipes or raise circular recycling input savings.",
                        impactScoreBp: Math.Clamp(surchargeShareBp * 2, 0, 10000)));
                }
            }

            if (remainingDeficit > 0 && input.RequiredJobs > 0)
            {
                int unfilledBp = (int)Math.Min(10000L, ((long)remainingDeficit * 10000L) / input.RequiredJobs);
                if (unfilledBp >= 800)
                {
                    chains.Add(new CausalChain(
                        id: "realecon.labor_deficit",
                        title: "Unfilled Labor Deficit Constraining Production",
                        severity: unfilledBp >= 2000 ? CausalSeverity.Warning : CausalSeverity.Watch,
                        rootCause: $"{remainingDeficit} jobs remain unfilled after {activeGuestWorkers} guest worker visas.",
                        chainSteps: new string[]
                        {
                            $"Domestic labor shortage started at {initialDeficit} workers.",
                            $"Guest worker quota ({Policy.GuestWorkerVisaQuota}) capped visa intake at {activeGuestWorkers}.",
                            "Understaffed plants fall back on costly border imports."
                        },
                        suggestedAction: "Expand housing via ADU Annexes or raise the Foreign Guest Worker Visa quota.",
                        impactScoreBp: Math.Clamp(unfilledBp * 3, 0, 10000)));
                }
            }

            if (politicalTradeoffBp <= -300)
            {
                chains.Add(new CausalChain(
                    id: "realecon.guest_worker_political_strain",
                    title: "High Guest Worker Share Creating Political Friction",
                    severity: politicalTradeoffBp <= -900 ? CausalSeverity.Warning : CausalSeverity.Watch,
                    rootCause: $"Foreign guest workers comprise {guestShareBp / 100}% of the active workforce.",
                    chainSteps: new string[]
                    {
                        $"{activeGuestWorkers} active visas offset industrial vacancies.",
                        $"Political approval friction reached {politicalTradeoffBp} bp while wages remit abroad."
                    },
                    suggestedAction: "Invest in domestic housing and university education to taper guest-worker reliance.",
                    impactScoreBp: Math.Clamp(-politicalTradeoffBp * 5, 0, 10000)));
            }

            return chains;
        }

        public KeyedSaveBlock SaveToBlock()
        {
            var block = new KeyedSaveBlock(KeyedSaveBlock.CurrentVersion);
            block.SetInt32("customs.tariff_bp", Policy.ImportTariffRateBp);
            block.SetInt32("customs.visa_quota", Policy.GuestWorkerVisaQuota);
            block.SetInt64("customs.visa_wage_minor", Policy.GuestWorkerMonthlyWageMinor);
            block.SetInt32("customs.remittance_bp", Policy.RemittanceShareBp);
            block.SetInt64("customs.cum_tariff_minor", CumulativeTariffRevenueMinor);
            block.SetInt64("customs.cum_remittance_minor", CumulativeRemittanceOutflowMinor);
            block.SetInt32("customs.last_guest_workers", LastActiveGuestWorkers);
            block.SetInt32("customs.last_freight_delay_bp", LastFreightDelayMultiplierBp);
            return block;
        }

        public void LoadFromBlock(KeyedSaveBlock block, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            var knownExactKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                "customs.tariff_bp",
                "customs.visa_quota",
                "customs.visa_wage_minor",
                "customs.remittance_bp",
                "customs.cum_tariff_minor",
                "customs.cum_remittance_minor",
                "customs.last_guest_workers",
                "customs.last_freight_delay_bp"
            };
            block.ValidateKnownKeys(knownExactKeys, null, mode);

            int tariff = Policy.ImportTariffRateBp;
            int quota = Policy.GuestWorkerVisaQuota;
            long wage = Policy.GuestWorkerMonthlyWageMinor;
            int remit = Policy.RemittanceShareBp;

            if (block.TryGetInt32("customs.tariff_bp", out int t, mode)) tariff = t;
            if (block.TryGetInt32("customs.visa_quota", out int q, mode)) quota = q;
            if (block.TryGetInt64("customs.visa_wage_minor", out long w, mode)) wage = w;
            if (block.TryGetInt32("customs.remittance_bp", out int r, mode)) remit = r;
            Policy = new CustomsPolicy(tariff, quota, wage, remit);

            if (block.TryGetInt64("customs.cum_tariff_minor", out long ct, mode)) CumulativeTariffRevenueMinor = Math.Max(0L, ct);
            if (block.TryGetInt64("customs.cum_remittance_minor", out long cr, mode)) CumulativeRemittanceOutflowMinor = Math.Max(0L, cr);
            if (block.TryGetInt32("customs.last_guest_workers", out int lg, mode)) LastActiveGuestWorkers = Math.Max(0, lg);
            if (block.TryGetInt32("customs.last_freight_delay_bp", out int ld, mode)) LastFreightDelayMultiplierBp = Math.Clamp(ld, 10000, 25000);
        }
    }
}
