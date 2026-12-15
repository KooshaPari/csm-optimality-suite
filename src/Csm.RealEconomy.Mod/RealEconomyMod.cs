using System;
using System.Collections.Generic;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.RealEconomy;
using Csm.Optimality.Shared;
using Csm.RealEconomy.Mod.HarmonyShims;
using Csm.RealEconomy.Mod.UI;
using UnityEngine;
namespace Csm.RealEconomy.Mod
{
    /// <summary>
    /// Mod 4: CSM: Real Economy & Lifelines ΓÇö 6-good Supply Chain, Customs & Guest Workers,
    /// Burst-safe TrafficUpdated Freight Congestion Sampler, Infrastructure Lifelines, and CrossModBus Causal Alerts.
    /// </summary>
    public sealed class RealEconomyMod : SGCodeMod
    {
        private const string SaveFileName = "realeconomy.csmopt";
        private const string CoreDistrictId = "metro_core";
        private const int TrafficSampleFrameStride = 30;
        public static RealEconomyMod? Instance { get; private set; }
        public RealEconomySettings Settings { get; private set; } = new RealEconomySettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public SupplyChainEngine SupplyEngine { get; private set; } = CreateDefaultSupplyEngine();
        public CustomsAndCommutingEngine CustomsEngine { get; private set; } = new CustomsAndCommutingEngine();
        public InfrastructureLifelineEngine LifelineEngine { get; private set; } = new InfrastructureLifelineEngine();
        public SupplyTickResult? LatestSupplyResult { get; private set; }
        public CustomsTickResult? LatestCustomsResult { get; private set; }
        public LifelineTickResult? LatestLifelineResult { get; private set; }
        public IReadOnlyList<CausalChain> LatestPublishedAlerts { get; private set; } = Array.Empty<CausalChain>();
        public int LatestCongestionBp { get; private set; }
        public long LatestMonthlyRevenueMinor { get; private set; }
        public long LatestMonthlyExpenseMinor { get; private set; }
        private SGModKey? _rebindableKey;
        private RealEconomyUI? _ui;
        private GameObject? _runnerHost;
        private RealEconomySceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private int _trafficFrameCounter;
        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<RealEconomySettings>(this) ?? new RealEconomySettings();
            Settings.PublicWorksFundingBp = Math.Clamp(Settings.PublicWorksFundingBp, 5000, 15000);
            SafeHarmony = new SafeHarmony(this);
            RealEconomyPatches.RegisterAll(SafeHarmony);
            Playset = PlaysetDetector.Detect();
            _rebindableKey = SGModAPI.RegisterKey(this, "real_economy_toggle", "Real Economy Window", KeyCode.None);
            if (!_eventsSubscribed)
            {
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.TrafficUpdated += OnTrafficUpdated;
                _eventsSubscribed = true;
            }
            string sha = ModBuildInfo.ResolveGitSha(typeof(RealEconomyMod).Assembly);
            Log($"{ModBuildInfo.RealEconomyTitle} v{ModBuildInfo.Version} ({sha}) loaded. {SafeHarmony.GetSummaryLine()}. {Playset.SummaryLine}");
        }
        public override void OnSceneReady()
        {
            SupplyEngine = CreateDefaultSupplyEngine();
            CustomsEngine = new CustomsAndCommutingEngine();
            LifelineEngine = new InfrastructureLifelineEngine();
            LatestSupplyResult = null;
            LatestCustomsResult = null;
            LatestLifelineResult = null;
            LatestPublishedAlerts = Array.Empty<CausalChain>();
            LatestCongestionBp = 0;
            LatestMonthlyRevenueMinor = 0L;
            LatestMonthlyExpenseMinor = 0L;
            _trafficFrameCounter = 0;
            CrossModBus.ClearCityRealEconomy();
            DisposeSceneResources();
            _ui = new RealEconomyUI(this);
            _runnerHost = new GameObject("CsmRealEconomySceneRunner");
            _runner = _runnerHost.AddComponent<RealEconomySceneRunner>();
            _runner.Bind(this);
            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.86f, 0.50f, 0.16f, 1f),
                new Color(1.00f, 0.86f, 0.44f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Real Economy & Lifelines (Ctrl+Shift+4)", ToggleWindow);
        }
        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? container = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (container != null)
                {
                    if (container.TryGetBytes("supply_block", out byte[] supplyBytes) && supplyBytes.Length > 0)
                    {
                        SupplyEngine.LoadFromBlock(KeyedSaveCodec.Decode(supplyBytes, SaveReadMode.LenientProduction), SaveReadMode.LenientProduction);
                    }
                    if (container.TryGetBytes("customs_block", out byte[] customsBytes) && customsBytes.Length > 0)
                    {
                        CustomsEngine.LoadFromBlock(KeyedSaveCodec.Decode(customsBytes, SaveReadMode.LenientProduction), SaveReadMode.LenientProduction);
                    }
                    if (container.TryGetBytes("lifeline_block", out byte[] lifelineBytes) && lifelineBytes.Length > 0)
                    {
                        LifelineEngine.LoadFromBlock(KeyedSaveCodec.Decode(lifelineBytes, SaveReadMode.LenientProduction), SaveReadMode.LenientProduction);
                    }
                    Log($"Loaded Real Economy save (Conservation={SupplyEngine.VerifyAllConservation()}, Tariff={CustomsEngine.Policy.ImportTariffRateBp / 100.0:0.0}%, Districts={LifelineEngine.Districts.Count}).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Real Economy save data (falling back to fresh state): {ex.Message}");
                SupplyEngine = CreateDefaultSupplyEngine();
                CustomsEngine = new CustomsAndCommutingEngine();
                LifelineEngine = new InfrastructureLifelineEngine();
            }
        }
        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            StepMonthlyEconomy();
            Log($"City ready (loadedFromSave={loadedFromSave}, {ModBuildInfo.FormatMapSummary(MapInfo)}).");
        }
        public override void OnSave(string folder)
        {
            try
            {
                var container = new KeyedSaveBlock();
                container.SetBytes("supply_block", KeyedSaveCodec.Encode(SupplyEngine.SaveToBlock()));
                container.SetBytes("customs_block", KeyedSaveCodec.Encode(CustomsEngine.SaveToBlock()));
                container.SetBytes("lifeline_block", KeyedSaveCodec.Encode(LifelineEngine.SaveToBlock()));
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, container);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Real Economy data: {ex.Message}");
            }
        }
        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityRealEconomy();
            DisposeSceneResources();
        }
        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(RealEconomyMod).Assembly);
            ui.AddHeader($"{ModBuildInfo.RealEconomyTitle} v{ModBuildInfo.Version} (git {sha}) ΓÇö Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+4  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} ΓÇö {r.StatusMessage}");
                }
            }
            ui.AddHeader("Subsystem Toggles");
            ui.AddToggle("Enable Additive Budget Cashflow Postfix (Tariffs, Imports, Lifelines)", Settings.EnableFiscalBudgetPatch, v =>
            {
                Settings.EnableFiscalBudgetPatch = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable 6-Good Supply Chain & Auto-Import Surcharges", Settings.EnableSupplyChainEngine, v =>
            {
                Settings.EnableSupplyChainEngine = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Customs Tariffs, Guest Worker Visas & Freight Delays", Settings.EnableCustomsAndGuestWorkers, v =>
            {
                Settings.EnableCustomsAndGuestWorkers = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Seasonal Utility Lifelines, Waste Sorting & Public Works", Settings.EnableInfrastructureLifelines, v =>
            {
                Settings.EnableInfrastructureLifelines = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Publish Causal Alerts to CrossModBus (Civic Pulse Inspector)", Settings.PublishCausalAlertsToCivicPulse, v =>
            {
                Settings.PublishCausalAlertsToCivicPulse = v;
                SGModSettings.Save(this, Settings);
                if (!v)
                {
                    CrossModBus.ClearExternalCausalAlerts("RealEconomy");
                }
            });
            ui.AddSlider("Public Works Maintenance Funding (%)", 50f, 150f, Settings.PublicWorksFundingBp / 100f, v =>
            {
                Settings.PublicWorksFundingBp = Math.Clamp((int)Math.Round(v * 100f), 5000, 15000);
                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);
        }
        public void ToggleWindow()
        {
            _ui?.Toggle();
        }
        public void UpdateCustomsPolicy(int tariffBp, int visaQuota, int remittanceShareBp)
        {
            var policy = new CustomsPolicy(
                importTariffRateBp: Math.Clamp(tariffBp, 0, 3500),
                guestWorkerVisaQuota: Math.Clamp(visaQuota, 0, 50000),
                guestWorkerMonthlyWageMinor: CustomsEngine.Policy.GuestWorkerMonthlyWageMinor,
                remittanceShareBp: Math.Clamp(remittanceShareBp, 1000, 6000));
            CustomsEngine.SetPolicy(policy);
            StepMonthlyEconomy();
        }
        public void SetDistrictWasteStrategy(string districtId, WasteStrategy strategy)
        {
            if (LifelineEngine.TryGetDistrict(districtId, out DistrictLifelineState? district) && district != null)
            {
                district.WasteStrategy = strategy;
                StepMonthlyEconomy();
            }
        }
        public void SetPublicWorksFundingBp(int fundingBp)
        {
            Settings.PublicWorksFundingBp = Math.Clamp(fundingBp, 5000, 15000);
            SGModSettings.Save(this, Settings);
            StepMonthlyEconomy();
        }
        public void RunManualTick()
        {
            StepMonthlyEconomy();
            SGModAPI.Notify("[Real Economy] Recalculated supply chain, customs, and lifeline telemetry.", 3.5f);
        }
        internal void OnFrameUpdate()
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha4);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }
        }
        /// <summary>
        /// Burst-safe main-thread traffic congestion sampler (runs strictly inside SGModAPI.TrafficUpdated).
        /// </summary>
        private void OnTrafficUpdated()
        {
            _trafficFrameCounter++;
            if ((_trafficFrameCounter % TrafficSampleFrameStride) != 0)
            {
                return;
            }
            try
            {
                float[]? congestion = TrafficManager.allNodeCongestion;
                if (congestion == null || congestion.Length == 0)
                {
                    return;
                }
                float sum = 0f;
                int count = 0;
                int stride = congestion.Length > 4096 ? (congestion.Length / 2048) : 1;
                for (int i = 0; i < congestion.Length; i += stride)
                {
                    float c = congestion[i];
                    if (float.IsNaN(c) || float.IsInfinity(c) || c <= 0f)
                    {
                        continue;
                    }
                    float pct = c <= 1.0f ? c * 100f : Math.Min(100f, c);
                    sum += pct;
                    count++;
                }
                float avgPct = count > 0 ? (sum / count) : 0f;
                LatestCongestionBp = Math.Clamp((int)Math.Round(avgPct * 100.0), 0, 10000);
            }
            catch
            {
                // Never throw inside TrafficUpdated.
            }
        }
        private void OnMonthStarted()
        {
            StepMonthlyEconomy();
        }
        private void StepMonthlyEconomy()
        {
            try
            {
                ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
                LivingBlocksBusSnapshot lbBus = CrossModBus.GetLivingBlocksSnapshot();
                DynamicWorldBusSnapshot dwBus = CrossModBus.GetDynamicWorldSnapshot();
                int pop = Math.Max(100, telemetry.Macro.Population);
                int scale = Math.Max(1, pop / 500);
                // 1. Infrastructure Lifelines
                EnsureCoreAndStatecraftDistricts(telemetry);
                if (Settings.EnableInfrastructureLifelines)
                {
                    var lifelineInput = new LifelineTickInput(
                        seasonalPowerLoadMultiplierBp: dwBus.SeasonalPowerLoadMultiplierBp,
                        seasonalWaterLoadMultiplierBp: dwBus.SeasonalWaterLoadMultiplierBp,
                        distributedPowerOffsetBp: lbBus.DistributedSolarOffsetBp + (lbBus.PowerEfficiencyBp / 2),
                        publicWorksFundingBp: Settings.PublicWorksFundingBp,
                        trafficWearBp: Math.Clamp(1500 + (LatestCongestionBp / 2), 1000, 9000),
                        weatherWearBp: dwBus.WeatherWearBp,
                        recyclingTechBonusBp: lbBus.RecyclingBonusBp,
                        maintenanceEfficiencyBonusBp: lbBus.MaintenanceSavingsBp);
                    LatestLifelineResult = LifelineEngine.StepMonth(lifelineInput);
                }
                int recyclingSavingsBp = LatestLifelineResult != null ? LatestLifelineResult.CityRawInputSavingsBp : 0;
                // 2. Supply Chain Engine (6 goods, 6 recipes, FIFO conservation)
                long importValueMinor = 0L;
                long importSurchargeMinor = 0L;
                long exportRevenueMinor = 0L;
                if (Settings.EnableSupplyChainEngine)
                {
                    int industryJobs = Math.Max(1, telemetry.BusinessJobs / 3);
                    long prodFactor = Math.Max(1L, industryJobs / 150L);
                    var baseProduction = new GoodQuantities(
                        food: Math.Max(20L, prodFactor * 16L),
                        fuel: Math.Max(15L, prodFactor * 14L),
                        constructionMaterials: Math.Max(20L, prodFactor * 18L),
                        consumerGoods: Math.Max(15L, prodFactor * 14L),
                        industrialInputs: Math.Max(25L, prodFactor * 22L),
                        powerReserve: Math.Max(20L, (long)Math.Round(Math.Max(100f, telemetry.PowerCapacity) / 100.0)));
                    var cityDemand = new GoodQuantities(
                        food: scale * 22L,
                        fuel: scale * 18L,
                        constructionMaterials: scale * 20L,
                        consumerGoods: scale * 24L,
                        industrialInputs: scale * 20L,
                        powerReserve: Math.Max(10L, (long)Math.Round(Math.Max(50f, telemetry.PowerConsumption) / 100.0)));
                    var recipes = new Dictionary<SupplyRecipeId, long>
                    {
                        [SupplyRecipeId.AgriProcessing] = Math.Max(1L, prodFactor / 2L),
                        [SupplyRecipeId.RefineryDistillation] = Math.Max(1L, prodFactor / 3L),
                        [SupplyRecipeId.PrefabMaterials] = Math.Max(1L, prodFactor / 2L),
                        [SupplyRecipeId.LightManufacturing] = Math.Max(1L, prodFactor / 2L),
                        [SupplyRecipeId.HeavyExtraction] = Math.Max(1L, prodFactor / 3L),
                        [SupplyRecipeId.ThermalGridGeneration] = Math.Max(1L, prodFactor / 3L)
                    };
                    var supplyInput = new SupplyTickInput(
                        baseDomesticProduction: baseProduction,
                        cityDemand: cityDemand,
                        desiredExports: GoodQuantities.Zero,
                        recipeBatchRequests: recipes,
                        borderCongestionBp: LatestCongestionBp,
                        recyclingInputSavingsBp: recyclingSavingsBp);
                    LatestSupplyResult = SupplyEngine.StepTick(supplyInput);
                    importValueMinor = LatestSupplyResult.TotalImportSpendMinor;
                    importSurchargeMinor = LatestSupplyResult.TotalImportSurchargeMinor;
                    exportRevenueMinor = LatestSupplyResult.TotalExportRevenueMinor;
                }
                // 3. Customs & Guest Workers
                if (Settings.EnableCustomsAndGuestWorkers)
                {
                    var customsInput = new CustomsTickInput(
                        totalImportValueMinor: importValueMinor,
                        totalImportSurchargeMinor: importSurchargeMinor,
                        requiredJobs: Math.Max(telemetry.BusinessJobs, telemetry.BusinessWorkers),
                        availableDomesticWorkers: telemetry.ActiveWorkforce,
                        roadCongestionBp: LatestCongestionBp,
                        autonomousFreightBonusBp: lbBus.AutonomousFreightBonusBp);
                    LatestCustomsResult = CustomsEngine.StepMonth(customsInput);
                }
                // 4. Aggregate net fiscal impact (scaled cleanly for CSM monthly cashflow)
                long revMinor = 0L;
                long expMinor = 0L;
                if (LatestCustomsResult != null)
                {
                    revMinor += LatestCustomsResult.CustomsTariffRevenueMinor + LatestCustomsResult.GuestWorkerPayrollTaxMinor;
                }
                if (LatestSupplyResult != null)
                {
                    revMinor += exportRevenueMinor / 10L;
                    expMinor += importSurchargeMinor / 10L;
                }
                if (LatestLifelineResult != null)
                {
                    expMinor += LatestLifelineResult.TotalWasteOperatingCostMinor;
                }
                LatestMonthlyRevenueMinor = revMinor;
                LatestMonthlyExpenseMinor = expMinor;
                // 5. Publish CrossModBus telemetry & Causal Alerts for Civic Pulse
                long materialsStock = SupplyEngine.GetLedger(PhysicalGood.ConstructionMaterials).CurrentStock;
                int avgRoadCond = LatestLifelineResult != null ? LatestLifelineResult.CityAverageRoadConditionBp : 10000;
                CrossModBus.PublishRealEconomy(new RealEconomyBusSnapshot(
                    constructionMaterialsStock: materialsStock,
                    monthlyNetFiscalDeltaMinor: revMinor - expMinor,
                    cityAverageRoadConditionBp: avgRoadCond));
                PublishCausalAlerts();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Real Economy monthly tick warning: {ex.Message}");
            }
        }
        private void EnsureCoreAndStatecraftDistricts(ExtendedCityTelemetry telemetry)
        {
            long powerCap = Math.Max(1000L, (long)Math.Round(telemetry.PowerCapacity));
            long powerLoad = Math.Max(200L, (long)Math.Round(telemetry.PowerConsumption));
            long waterCap = Math.Max(1000L, (long)Math.Round(telemetry.WaterCapacity));
            long waterLoad = Math.Max(200L, (long)Math.Round(telemetry.WaterConsumption));
            long wasteTonnes = Math.Max(50L, (long)Math.Round(telemetry.WasteConsumption / 10.0));
            if (!LifelineEngine.TryGetDistrict(CoreDistrictId, out DistrictLifelineState? core) || core == null)
            {
                LifelineEngine.AddOrUpdateDistrict(new DistrictLifelineState(
                    CoreDistrictId, powerCap, waterCap, powerLoad, waterLoad, wasteTonnes, WasteStrategy.Recycling));
            }
            else
            {
                core.PowerCapacityKw = powerCap;
                core.WaterCapacityM3 = waterCap;
                core.BasePowerLoadKw = powerLoad;
                core.BaseWaterLoadM3 = waterLoad;
                core.MonthlyWasteTonnes = wasteTonnes;
            }
            StatecraftBusSnapshot? statecraft = CrossModBus.TryGetStatecraftSnapshot();
            if (statecraft != null && statecraft.Districts.Count > 0)
            {
                int count = statecraft.Districts.Count;
                for (int i = 0; i < count; i++)
                {
                    string dId = statecraft.Districts[i].Name;
                    if (!LifelineEngine.TryGetDistrict(dId, out DistrictLifelineState? dState) || dState == null)
                    {
                        LifelineEngine.AddOrUpdateDistrict(new DistrictLifelineState(
                            dId,
                            Math.Max(500L, powerCap / (count + 1)),
                            Math.Max(500L, waterCap / (count + 1)),
                            Math.Max(100L, powerLoad / (count + 1)),
                            Math.Max(100L, waterLoad / (count + 1)),
                            Math.Max(25L, wasteTonnes / (count + 1)),
                            WasteStrategy.Landfill));
                    }
                }
            }
        }
        private void PublishCausalAlerts()
        {
            var alerts = new List<CausalChain>();
            if (LatestCustomsResult != null)
            {
                for (int i = 0; i < LatestCustomsResult.CausalChains.Count; i++)
                {
                    alerts.Add(LatestCustomsResult.CausalChains[i]);
                }
            }
            if (LatestSupplyResult != null && LatestSupplyResult.TotalImportSurchargeMinor > 0L)
            {
                alerts.Add(new CausalChain(
                    id: "real_econ_import_surcharge",
                    title: "Domestic Supply Shortfall Driving Auto-Import Surcharges",
                    severity: LatestSupplyResult.TotalImportSurchargeMinor > 20_000_00L ? CausalSeverity.Warning : CausalSeverity.Info,
                    rootCause: $"Auto-import surcharges reached {ModUiHelpers.FormatMinorCurrency(LatestSupplyResult.TotalImportSurchargeMinor)}/mo.",
                    chainSteps: new[]
                    {
                        "Local demand exceeded domestic output across one or more physical goods.",
                        "Auto-imports filled shortfalls at +20% to +60% landed cost surcharge.",
                        "Elevated landed input costs pressure household budgets and treasury."
                    },
                    suggestedAction: "Expand domestic industry or lower border road congestion to reduce surcharges.",
                    impactScoreBp: 3500));
            }
            if (LatestLifelineResult != null && LatestLifelineResult.OverloadedDistrictCount > 0)
            {
                alerts.Add(new CausalChain(
                    id: "real_econ_utility_overload",
                    title: $"Seasonal Grid Overload in {LatestLifelineResult.OverloadedDistrictCount} District(s)",
                    severity: CausalSeverity.Critical,
                    rootCause: "Peak seasonal power demand exceeded local grid capacity.",
                    chainSteps: new[]
                    {
                        "Seasonal weather multipliers surged electricity demand.",
                        $"{LatestLifelineResult.OverloadedDistrictCount} district lifeline(s) exceeded 100% power load.",
                        "Brownout risk increases industrial downtime and citizen discontent."
                    },
                    suggestedAction: "Add generation capacity, enable Waste-to-Energy, or install Rooftop Solar extensions.",
                    impactScoreBp: 6200));
            }
            if (LatestLifelineResult != null && LatestLifelineResult.CityAverageRoadConditionBp < 7000)
            {
                alerts.Add(new CausalChain(
                    id: "real_econ_road_decay",
                    title: "Public Works Road Deterioration",
                    severity: CausalSeverity.Warning,
                    rootCause: $"City average road condition fell to {ModUiHelpers.FormatBpPercent(LatestLifelineResult.CityAverageRoadConditionBp)}.",
                    chainSteps: new[]
                    {
                        "Traffic and weather wear outpaced Public Works maintenance funding.",
                        "Degraded road surfaces reduce effective speed and raise freight delays."
                    },
                    suggestedAction: "Raise Public Works funding in Real Economy or schedule Road Works in Signal Control.",
                    impactScoreBp: 4200));
            }
            LatestPublishedAlerts = Array.AsReadOnly(alerts.ToArray());
            if (Settings.PublishCausalAlertsToCivicPulse)
            {
                CrossModBus.PublishExternalCausalAlerts("RealEconomy", LatestPublishedAlerts);
            }
        }
        private static SupplyChainEngine CreateDefaultSupplyEngine()
        {
            return new SupplyChainEngine(new GoodQuantities(
                food: 500,
                fuel: 500,
                constructionMaterials: 600,
                consumerGoods: 500,
                industrialInputs: 600,
                powerReserve: 400));
        }
        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;
            if (_runnerHost != null)
            {
                UnityEngine.Object.Destroy(_runnerHost);
                _runnerHost = null;
                _runner = null;
            }
            if (_generatedIconTexture != null)
            {
                UnityEngine.Object.Destroy(_generatedIconTexture);
                _generatedIconTexture = null;
            }
        }
    }
    internal sealed class RealEconomySceneRunner : MonoBehaviour
    {
        private RealEconomyMod? _mod;
        public void Bind(RealEconomyMod mod) => _mod = mod;
        private void Update() => _mod?.OnFrameUpdate();
    }
}