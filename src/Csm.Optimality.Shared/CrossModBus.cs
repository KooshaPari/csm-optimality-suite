using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
namespace Csm.Optimality.Shared
{
    /// <summary>
    /// Immutable snapshot published by Csm.Statecraft.Mod for Csm.CivicPulse.Mod (and any companion mod).
    /// </summary>
    public sealed class StatecraftBusSnapshot
    {
        public StatecraftState StateCopy { get; }
        public ApprovalBreakdown Approval { get; }
        public StatecraftTickResult? LastTickResult { get; }
        public IReadOnlyList<DistrictDefinition> Districts { get; }
        public CityMacroInput LastMacro { get; }
        public long UpdatedAtUnixMs { get; }
        public StatecraftBusSnapshot(
            StatecraftState stateCopy,
            ApprovalBreakdown approval,
            StatecraftTickResult? lastTickResult,
            IReadOnlyList<DistrictDefinition> districts,
            CityMacroInput lastMacro,
            long updatedAtUnixMs)
        {
            StateCopy = stateCopy;
            Approval = approval;
            LastTickResult = lastTickResult;
            Districts = districts;
            LastMacro = lastMacro;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }
    }
    public readonly struct LivingBlocksBusSnapshot
    {
        public int PowerEfficiencyBp { get; }
        public int RecyclingBonusBp { get; }
        public int MaintenanceSavingsBp { get; }
        public int TaxYieldBonusBp { get; }
        public int PrestigeBonusBp { get; }
        public int DistributedSolarOffsetBp { get; }
        public int AutonomousFreightBonusBp { get; }
        public LivingBlocksBusSnapshot(
            int powerEfficiencyBp,
            int recyclingBonusBp,
            int maintenanceSavingsBp,
            int taxYieldBonusBp,
            int prestigeBonusBp,
            int distributedSolarOffsetBp,
            int autonomousFreightBonusBp)
        {
            PowerEfficiencyBp = powerEfficiencyBp;
            RecyclingBonusBp = recyclingBonusBp;
            MaintenanceSavingsBp = maintenanceSavingsBp;
            TaxYieldBonusBp = taxYieldBonusBp;
            PrestigeBonusBp = prestigeBonusBp;
            DistributedSolarOffsetBp = distributedSolarOffsetBp;
            AutonomousFreightBonusBp = autonomousFreightBonusBp;
        }
    }
    public readonly struct DynamicWorldBusSnapshot
    {
        public int SeasonalPowerLoadMultiplierBp { get; }
        public int SeasonalWaterLoadMultiplierBp { get; }
        public int WeatherRoadSpeedMultiplierBp { get; }
        public int WeatherWearBp { get; }
        public DynamicWorldBusSnapshot(
            int seasonalPowerLoadMultiplierBp,
            int seasonalWaterLoadMultiplierBp,
            int weatherRoadSpeedMultiplierBp,
            int weatherWearBp)
        {
            SeasonalPowerLoadMultiplierBp = seasonalPowerLoadMultiplierBp;
            SeasonalWaterLoadMultiplierBp = seasonalWaterLoadMultiplierBp;
            WeatherRoadSpeedMultiplierBp = weatherRoadSpeedMultiplierBp;
            WeatherWearBp = weatherWearBp;
        }
        public static DynamicWorldBusSnapshot Neutral => new DynamicWorldBusSnapshot(10000, 10000, 10000, 2000);
    }
    public readonly struct RealEconomyBusSnapshot
    {
        public long ConstructionMaterialsStock { get; }
        public long MonthlyNetFiscalDeltaMinor { get; }
        public int CityAverageRoadConditionBp { get; }
        public RealEconomyBusSnapshot(
            long constructionMaterialsStock,
            long monthlyNetFiscalDeltaMinor,
            int cityAverageRoadConditionBp)
        {
            ConstructionMaterialsStock = constructionMaterialsStock;
            MonthlyNetFiscalDeltaMinor = monthlyNetFiscalDeltaMinor;
            CityAverageRoadConditionBp = cityAverageRoadConditionBp;
        }
        public static RealEconomyBusSnapshot Neutral => new RealEconomyBusSnapshot(500L, 0L, 10000);
    }
    /// <summary>
    /// Additive cross-DLC warfare/diplomacy snapshot published for Civis Metropolis consumers.
    /// All fields are neutral by default; this type is purely additive and never changes existing
    /// snapshot shapes or publisher cadence. Basis-point fields are bounded to [0, 10000].
    /// </summary>
    public readonly struct CivisWarfareBusSnapshot
    {
        public int ActiveConflictSeverityBp { get; }
        public long SupplyDemandUnits { get; }
        public int MobilizedRatioBp { get; }
        public string DiplomacyState { get; }
        public long UpdatedAtUnixMs { get; }

        public CivisWarfareBusSnapshot(
            int activeConflictSeverityBp,
            long supplyDemandUnits,
            int mobilizedRatioBp,
            string diplomacyState,
            long updatedAtUnixMs)
        {
            ActiveConflictSeverityBp = Math.Min(10000, Math.Max(0, activeConflictSeverityBp));
            SupplyDemandUnits = supplyDemandUnits;
            MobilizedRatioBp = Math.Min(10000, Math.Max(0, mobilizedRatioBp));
            DiplomacyState = string.IsNullOrEmpty(diplomacyState) ? "Peace" : diplomacyState;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }

        public static CivisWarfareBusSnapshot Neutral =>
            new CivisWarfareBusSnapshot(0, 0L, 0, "Peace", 0L);

        /// <summary>
        /// Implicit projection into the pure-Core DTO consumed by CrossDlcFeedbackEngine.ComputeWarfareImpact.
        /// Keeps Core Unity/Shared-free while allowing direct call sites on the bus snapshot.
        /// </summary>
        public static implicit operator WarfareBusInput(CivisWarfareBusSnapshot snapshot) =>
            new WarfareBusInput(
                snapshot.ActiveConflictSeverityBp,
                snapshot.SupplyDemandUnits,
                snapshot.MobilizedRatioBp,
                snapshot.DiplomacyState,
                snapshot.UpdatedAtUnixMs);
    }

    /// <summary>Cross-DLC era logistics snapshot published by DLC 1 for DLC 2/3.</summary>
    public readonly struct EraLogisticsBusSnapshot
    {
        public EraId Era { get; }
        public int DeferredLotCount { get; }
        public int ActiveShortageGoodsCount { get; }
        public long DeficitUnits { get; }
        public int UnrestDeltaBp { get; }
        public int ApprovalDeltaBp { get; }
        public ShortageSeverity Severity { get; }
        public string Headline { get; }
        public string Recommendation { get; }
        public long UpdatedAtUnixMs { get; }

        public EraLogisticsBusSnapshot(
            EraId era,
            int deferredLotCount,
            int activeShortageGoodsCount,
            long deficitUnits,
            int unrestDeltaBp,
            int approvalDeltaBp,
            ShortageSeverity severity,
            string headline,
            string recommendation,
            long updatedAtUnixMs)
        {
            Era = era;
            DeferredLotCount = deferredLotCount;
            ActiveShortageGoodsCount = activeShortageGoodsCount;
            DeficitUnits = deficitUnits;
            UnrestDeltaBp = unrestDeltaBp;
            ApprovalDeltaBp = approvalDeltaBp;
            Severity = severity;
            Headline = headline ?? string.Empty;
            Recommendation = recommendation ?? string.Empty;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }
    }

    /// <summary>Cross-DLC governance snapshot published by DLC 2 for DLC 3.</summary>
    public readonly struct StatecraftGovernanceBusSnapshot
    {
        public int ApprovalBp { get; }
        public int UnrestScoreBp { get; }
        public EraId ActiveEra { get; }
        public int MaturityPressureBp { get; }
        public bool HighUnrestGrowthThrottle { get; }
        public long UpdatedAtUnixMs { get; }

        public StatecraftGovernanceBusSnapshot(
            int approvalBp,
            int unrestScoreBp,
            EraId activeEra,
            int maturityPressureBp,
            bool highUnrestGrowthThrottle,
            long updatedAtUnixMs)
        {
            ApprovalBp = approvalBp;
            UnrestScoreBp = unrestScoreBp;
            ActiveEra = activeEra;
            MaturityPressureBp = maturityPressureBp;
            HighUnrestGrowthThrottle = highUnrestGrowthThrottle;
            UpdatedAtUnixMs = updatedAtUnixMs;
        }
    }
    /// <summary>
    /// Static thread-safe bridge allowing Optimality Suite mods to exchange immutable telemetry snapshots
    /// and causal alerts while remaining 100% standalone when companion mods are absent.
    /// </summary>
    public static class CrossModBus
    {
        private static readonly object Gate = new object();
        private static long _eraRevision;
        public static long EraRevision { get { lock (Gate) { return _eraRevision; } } }

        public static KeyedSaveBlock SaveEraProgression()
        {
            lock (Gate)
            {
                var block = new KeyedSaveBlock();
                block.SetInt32("EraMode", (int)_latestEraProgression.Mode);
                block.SetInt32("ActiveEra", (int)_latestEraProgression.ActiveEra);
                block.SetInt32("SettlementLevel", (int)_latestEraProgression.SettlementLevel);
                return block;
            }
        }

        public static bool RestoreEraProgression(KeyedSaveBlock block)
        {
            if (!block.TryGetInt32("EraMode", out int mode) ||
                !block.TryGetInt32("ActiveEra", out int era) ||
                !block.TryGetInt32("SettlementLevel", out int level) ||
                !Enum.IsDefined(typeof(EraProgressionMode), mode) ||
                !Enum.IsDefined(typeof(EraId), era) ||
                !Enum.IsDefined(typeof(SettlementLevel), level)) return false;
            PublishEraProgression(new EraProgressionSnapshot((EraProgressionMode)mode, (EraId)era, (SettlementLevel)level));
            return true;
        }

        public static void SaveCityEra(string folder) =>
            ModSaveStore.WriteSaveBlockAtomic(folder, "city-era.csmopt", SaveEraProgression());

        public static bool LoadCityEra(string folder)
        {
            var block = ModSaveStore.ReadSaveBlockOrNull(folder, "city-era.csmopt", SaveReadMode.LenientProduction);
            return block != null && RestoreEraProgression(block);
        }

        private static EraProgressionSnapshot _latestEraProgression = EraProgressionSnapshot.LegacyUnlocked;

        /// <summary>Publishes all era-dependent gates atomically, without coupling DLC lifetimes.</summary>
        public static void PublishEraProgression(EraProgressionSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            lock (Gate) { _latestEraProgression = snapshot; _eraRevision++; }
        }

        public static EraProgressionSnapshot GetEraProgressionSnapshot()
        {
            lock (Gate) { return _latestEraProgression; }
        }

        /// <summary>Retains all seven levels under a single read/evaluate/publish lock.</summary>
        public static EraProgressionSnapshot AdvanceEraProgression(
            int population, int maturityTier, int unlockedIndustriesCount)
        {
            lock (Gate)
            {
                _latestEraProgression = _latestEraProgression.Advance(
                    population, maturityTier, unlockedIndustriesCount);
                _eraRevision++;
                return _latestEraProgression;
            }
        }

        public static void ClearCityEraProgression()
        {
            lock (Gate) { _latestEraProgression = EraProgressionSnapshot.LegacyUnlocked; _eraRevision++; }
        }

        private static bool _statecraftLoaded;
        private static StatecraftBusSnapshot? _latestStatecraft;
        private static LivingBlocksBusSnapshot _latestLivingBlocks;
        private static DynamicWorldBusSnapshot _latestDynamicWorld = DynamicWorldBusSnapshot.Neutral;
        private static RealEconomyBusSnapshot _latestRealEconomy = RealEconomyBusSnapshot.Neutral;
        private static EraLogisticsBusSnapshot? _latestEraLogistics;
        private static StatecraftGovernanceBusSnapshot? _latestStatecraftGovernance;
        private static CivisWarfareBusSnapshot _latestCivisWarfare = CivisWarfareBusSnapshot.Neutral;
        private static readonly Dictionary<string, IReadOnlyList<CausalChain>> ExternalCausalAlerts =
            new Dictionary<string, IReadOnlyList<CausalChain>>(StringComparer.Ordinal);
        public static bool IsStatecraftLoaded
        {
            get
            {
                lock (Gate)
                {
                    return _statecraftLoaded;
                }
            }
        }
        public static void RegisterStatecraftLoaded()
        {
            lock (Gate)
            {
                _statecraftLoaded = true;
            }
        }
        public static void PublishStatecraft(
            StatecraftState liveState,
            StatecraftTickResult? lastTickResult,
            CityMacroInput lastMacro)
        {
            if (liveState == null)
            {
                return;
            }
            StatecraftState clone = CloneState(liveState);
            var snapshot = new StatecraftBusSnapshot(
                clone,
                clone.Approval,
                lastTickResult,
                Array.AsReadOnly(clone.Districts.ToArray()),
                lastMacro,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            lock (Gate)
            {
                _statecraftLoaded = true;
                _latestStatecraft = snapshot;
            }
        }
        public static void ClearCityStatecraft()
        {
            lock (Gate)
            {
                _latestStatecraft = null;
            }
        }
        public static StatecraftBusSnapshot? TryGetStatecraftSnapshot()
        {
            lock (Gate)
            {
                return _latestStatecraft;
            }
        }
        public static void PublishLivingBlocks(LivingBlocksBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestLivingBlocks = snapshot;
            }
        }
        public static LivingBlocksBusSnapshot GetLivingBlocksSnapshot()
        {
            lock (Gate)
            {
                return _latestLivingBlocks;
            }
        }
        public static void ClearCityLivingBlocks()
        {
            lock (Gate)
            {
                _latestLivingBlocks = default;
            }
        }
        public static void PublishDynamicWorld(DynamicWorldBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestDynamicWorld = snapshot;
            }
        }
        public static DynamicWorldBusSnapshot GetDynamicWorldSnapshot()
        {
            lock (Gate)
            {
                return _latestDynamicWorld;
            }
        }
        public static void ClearCityDynamicWorld()
        {
            lock (Gate)
            {
                _latestDynamicWorld = DynamicWorldBusSnapshot.Neutral;
            }
        }
        public static void PublishRealEconomy(RealEconomyBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestRealEconomy = snapshot;
            }
        }
        public static RealEconomyBusSnapshot GetRealEconomySnapshot()
        {
            lock (Gate)
            {
                return _latestRealEconomy;
            }
        }
        public static void ClearCityRealEconomy()
        {
            lock (Gate)
            {
                _latestRealEconomy = RealEconomyBusSnapshot.Neutral;
                ExternalCausalAlerts.Remove("RealEconomy");
            }
        }
        public static void PublishEraLogistics(EraLogisticsBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestEraLogistics = snapshot;
            }
        }

        public static EraLogisticsBusSnapshot? GetEraLogisticsSnapshot()
        {
            lock (Gate)
            {
                return _latestEraLogistics;
            }
        }

        public static void ClearCityEraLogistics()
        {
            lock (Gate)
            {
                _latestEraLogistics = null;
                ExternalCausalAlerts.Remove("LogisticsShortage");
            }
        }

        public static void PublishStatecraftGovernance(StatecraftGovernanceBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestStatecraftGovernance = snapshot;
            }
        }

        public static StatecraftGovernanceBusSnapshot? GetStatecraftGovernanceSnapshot()
        {
            lock (Gate)
            {
                return _latestStatecraftGovernance;
            }
        }

        public static void ClearCityStatecraftGovernance()
        {
            lock (Gate)
            {
                _latestStatecraftGovernance = null;
            }
        }
        public static void PublishCivisWarfare(CivisWarfareBusSnapshot snapshot)
        {
            lock (Gate)
            {
                _latestCivisWarfare = snapshot;
            }
        }

        public static CivisWarfareBusSnapshot GetCivisWarfareSnapshot()
        {
            lock (Gate)
            {
                return _latestCivisWarfare;
            }
        }

        public static void ClearCityCivisWarfare()
        {
            lock (Gate)
            {
                _latestCivisWarfare = CivisWarfareBusSnapshot.Neutral;
            }
        }

        public static void PublishExternalCausalAlerts(string sourceKey, IReadOnlyList<CausalChain> alerts)
        {
            if (string.IsNullOrWhiteSpace(sourceKey))
            {
                return;
            }
            var copy = alerts != null && alerts.Count > 0
                ? Array.AsReadOnly(new List<CausalChain>(alerts).ToArray())
                : (IReadOnlyList<CausalChain>)Array.Empty<CausalChain>();
            lock (Gate)
            {
                ExternalCausalAlerts[sourceKey] = copy;
            }
        }
        public static void ClearExternalCausalAlerts(string sourceKey)
        {
            if (string.IsNullOrWhiteSpace(sourceKey))
            {
                return;
            }
            lock (Gate)
            {
                ExternalCausalAlerts.Remove(sourceKey);
            }
        }
        public static IReadOnlyList<CausalChain> GetExternalCausalAlerts()
        {
            lock (Gate)
            {
                if (ExternalCausalAlerts.Count == 0)
                {
                    return Array.Empty<CausalChain>();
                }
                var merged = new List<CausalChain>();
                foreach (IReadOnlyList<CausalChain> list in ExternalCausalAlerts.Values)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        merged.Add(list[i]);
                    }
                }
                return Array.AsReadOnly(merged.ToArray());
            }
        }
        private static StatecraftState CloneState(StatecraftState src)
        {
            var dst = new StatecraftState
            {
                WorldSeed = src.WorldSeed,
                LastMonthIndex = src.LastMonthIndex,
                LastYear = src.LastYear,
                Compass = src.Compass,
                VoterBlocs = src.VoterBlocs,
                Approval = src.Approval,
                ElectionCycleMonths = src.ElectionCycleMonths,
                MonthsUntilElection = src.MonthsUntilElection,
                ElectionsHeld = src.ElectionsHeld,
                RulingCoalition = src.RulingCoalition,
                IsAutocracy = src.IsAutocracy,
                PolicyShockCooldownMonths = src.PolicyShockCooldownMonths,
                PolicyShockBp = src.PolicyShockBp,
                GiniBp = src.GiniBp,
                UnrestScoreBp = src.UnrestScoreBp,
                UnrestLevel = src.UnrestLevel
            };
            dst.CentralBank.PolicyRateBp = src.CentralBank.PolicyRateBp;
            dst.CentralBank.MonthlyMoneyPrintMinor = src.CentralBank.MonthlyMoneyPrintMinor;
            dst.CentralBank.CumulativePrintedMinor = src.CentralBank.CumulativePrintedMinor;
            dst.CentralBank.AnnualizedInflationBp = src.CentralBank.AnnualizedInflationBp;
            dst.CentralBank.CreditRating = src.CentralBank.CreditRating;
            foreach (KeyValuePair<string, int> kv in src.ActivePolicyStances)
            {
                dst.ActivePolicyStances[kv.Key] = kv.Value;
            }
            for (int i = 0; i < src.Districts.Count; i++)
            {
                DistrictDefinition d = src.Districts[i];
                var ord = new DistrictOrdinances
                {
                    TaxSurchargeBp = d.Ordinances.TaxSurchargeBp,
                    RentControl = d.Ordinances.RentControl,
                    HistoricPreservation = d.Ordinances.HistoricPreservation,
                    SpecialEconomicZone = d.Ordinances.SpecialEconomicZone,
                    QuietPolicingOrdinance = d.Ordinances.QuietPolicingOrdinance
                };
                dst.Districts.Add(new DistrictDefinition(d.Id, d.Name, d.Polygon, ord));
            }
            for (int i = 0; i < src.RecentNews.Count; i++)
            {
                dst.RecentNews.Add(src.RecentNews[i]);
            }
            return dst;
        }
    }
}