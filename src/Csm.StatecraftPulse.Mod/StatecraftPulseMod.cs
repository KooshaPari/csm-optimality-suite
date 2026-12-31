using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using Csm.StatecraftPulse.Mod.Bridge;
using Csm.StatecraftPulse.Mod.HarmonyShims;
using Csm.StatecraftPulse.Mod.NativeUI;
using Csm.StatecraftPulse.Mod.UI;
using Csm.StatecraftPulse.Mod.Visuals;
using HarmonyLib;
using UnityEngine;

namespace Csm.StatecraftPulse.Mod
{
    /// <summary>
    /// DLC 2 fused module: CSM: Statecraft, Central Bank &amp; Civic Pulse.
    /// - Native build-bar Civic buildings (logical ids 27, 28, 30, dynamically allocated ServiceType slots)
    /// - Native CsmStatecraft InfoView (Indicator 101): 3D building bars + 256x256 terrain heatmap + active-only district polylines
    /// - Native Census / CensusAgent / BudgetUI / News / Fireworks inspector &amp; event hooks
    /// - Diegetic Smoke + VPIGPropManager rallies &amp; festivals (zero billboard marker spam)
    /// - Read-only Sun._.hour 4-season curves (auto-yielding HDRP visuals to Weather Effects / Vibrancy)
    /// - Loopback-only 127.0.0.1:18642 HTTP/1.1 + JSON-RPC 2.0 /mcp bridge
    /// - Compact optional Ctrl+Shift+1 diagnostics fallback
    /// </summary>
    public sealed class StatecraftPulseMod : SGCodeMod
    {
        private const string SaveFileName = "statecraftpulse.csmopt";
        private const int MaxHistoryMonths = 120;
        private const string CivicToolId = "StatecraftCivic";
        private GameObject? _nativeCivicSubBar;

        public static StatecraftPulseMod? Instance { get; private set; }

        public StatecraftPulseSettings Settings { get; private set; } = new StatecraftPulseSettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<DetectedModInfo>(), false, false, false, true, true, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;

        public StatecraftEngine Engine { get; private set; } = new StatecraftEngine(1UL);
        public DynamicWorldEngine WorldEngine { get; private set; } = new DynamicWorldEngine(1UL, disastersEnabled: false);
        public StatecraftServiceRegistrar Services { get; } = new StatecraftServiceRegistrar();
        public DiegeticCivicVisuals Visuals { get; } = new DiegeticCivicVisuals();
        public HeadlineIngressQueue HeadlineQueue { get; } = new HeadlineIngressQueue();
        public CivicPulseTcpServer? BridgeServer { get; private set; }
        public string LastBridgeError { get; private set; } = string.Empty;

        public StatecraftTickResult? LatestTickResult { get; private set; }
        public CityMacroInput LatestMacro { get; private set; }
        public ExtendedCityTelemetry LatestTelemetry { get; private set; }
        public IReadOnlyList<CausalChain> LatestCausalAlerts { get; private set; } = Array.Empty<CausalChain>();
        public CityPulseSnapshot? LatestSnapshot { get; private set; }
        public HourlyScheduleProfile LatestSchedule { get; private set; } = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(900);
        public DynamicWorldDayResult? LatestDayResult { get; private set; }
        public int LastMoneyPrintMonthCredited { get; internal set; } = -1;

        public bool IsComplementModeActive => Settings.YieldFlatTaxMultipliers;
        public bool IsHdrpVisualYielded => Playset.HasWeatherVisualMods || !Settings.EnableHdrpAtmosphereSync;

        private readonly List<string> _historySummary = new List<string>();
        private StatecraftPulseDiagnosticsUI? _diagnosticsUi;
        private GameObject? _runnerHost;
        private StatecraftPulseSceneRunner? _runner;
        private bool _eventsSubscribed;
        private float _secondsSinceRefresh;
        private string _lastFestivalKey = string.Empty;
        private GovernmentType _lastGovernmentType;
        private int _lastElectionCount;
        private long _lastCrossDlcHeadlineMs;
        private ShortageSeverity _lastCrossDlcSeverity = ShortageSeverity.None;
        private int _lastCivisWarfareSeverityBp;
        private long _lastCivisWarfareHeadlineMs;

        /// <summary>
        /// Collects verified DLC 2 Pack A civic prop ids from SGModManager.propIDs. Falls back to an
        /// empty set (vanilla templates) when the pack is absent or the probe faults.
        /// </summary>
        private IReadOnlyCollection<string> CollectStatecraftLoadedPropIds()
        {
            StatecraftServiceRegistrar.TryCollectLoadedPropIds(
                msg => Log(msg),
                out IReadOnlyCollection<string> loadedPropIds);
            return loadedPropIds;
        }

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<StatecraftPulseSettings>(this) ?? new StatecraftPulseSettings();
            Settings.BridgePort = Math.Clamp(Settings.BridgePort, 1024, 65535);
            string? portOverride = Environment.GetEnvironmentVariable("CSM_CIVIC_PULSE_PORT");
            if (portOverride != null)
            {
                if (!int.TryParse(portOverride, out int port) || port < 1024 || port > 65535)
                    throw new InvalidOperationException("CSM_CIVIC_PULSE_PORT must be 1024..65535");
                Settings.BridgePort = port;
            }
            AutomatedPlaytest.Install();
            SafeHarmony = new SafeHarmony(this);

            StatecraftNativeInspectorPatches.RegisterAll(this, SafeHarmony);
            Playset = PlaysetDetector.Detect();
            if (Playset.HasExternalPolicyOrTaxOverhaul)
            {
                Settings.YieldFlatTaxMultipliers = true;
            }

            CrossModBus.RegisterStatecraftLoaded();

            // Like DLC 1, wait for OnSceneReady: OnLoad precedes asset loading and
            // LotDesigner initialization, and other mods still need to claim their services.

            if (!_eventsSubscribed)
            {
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.LotBuilt += OnLotBuilt;
                SGModAPI.LotRemoved += OnLotRemoved;
                _eventsSubscribed = true;
            }

            StartBridgeIfEnabled();
            Log($"DLC 2 (CSM: Statecraft, Central Bank & Civic Pulse) loaded. {SafeHarmony.GetSummaryLine()}. ComplementMode={Settings.YieldFlatTaxMultipliers}. HdrpYielded={IsHdrpVisualYielded}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            AutomatedPlaytest.SceneReady();
            ulong seed = ComputeInitialSeed();
            Engine = new StatecraftEngine(seed);
            WorldEngine = new DynamicWorldEngine(seed, disastersEnabled: false);
            LatestTickResult = null;
            LatestMacro = default;
            LatestTelemetry = default;
            LatestCausalAlerts = Array.Empty<CausalChain>();
            LatestSnapshot = null;
            LatestDayResult = null;
            LatestSchedule = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(ReadSunHourHundredths());
            LastMoneyPrintMonthCredited = -1;
            _lastFestivalKey = string.Empty;
            _lastGovernmentType = Engine.State.Compass.GovernmentType;
            _lastElectionCount = Engine.State.ElectionsHeld;
            _historySummary.Clear();

            Services.ClearTrackedLots();
            StatecraftOverlayRegistrar.ClearAllScoresAndScene();
            Visuals.ClearAll();
            CrossModBus.ClearCityStatecraft();
            CrossModBus.ClearCityDynamicWorld();
            CrossModBus.ClearCityStatecraftGovernance();
            _lastCrossDlcHeadlineMs = 0L;
            _lastCrossDlcSeverity = ShortageSeverity.None;
            _lastCivisWarfareSeverityBp = 0;
            _lastCivisWarfareHeadlineMs = 0L;
            CrossModBus.ClearCityCivisWarfare();

            DisposeSceneRunner();
            _diagnosticsUi?.Dispose();
            _diagnosticsUi = new StatecraftPulseDiagnosticsUI(this);

            _runnerHost = new GameObject("CsmStatecraftPulseSceneRunner");
            _runner = _runnerHost.AddComponent<StatecraftPulseSceneRunner>();
            _runner.Bind(this);

            if (Settings.EnableBuildBar)
            {
                Services.TryRegisterServiceDataAndPresets(
                    msg => Log(msg),
                    CollectStatecraftLoadedPropIds());
                Services.TryRegisterBuildBarButtons(msg => Log(msg));
                TryInstallNativeCivicBar();
            }

            if (Settings.EnableOverlay)
            {
                StatecraftOverlayRegistrar.TryRegisterOverlayButton(msg => Log(msg));
            }
        }

        /// <summary>
        /// Installs the native bottom-bar entry plus a three-button civic sub-bar. If native UI
        /// resolution fails, the compact IMGUI diagnostics panel remains the fallback surface.
        /// </summary>
        private void TryInstallNativeCivicBar()
        {
            try
            {
                if (_nativeCivicSubBar != null) return;
                Action<string> log = msg => Log(msg);
                bool installed = NativeBottomBarKit.InstallBottomBarButton(
                    CivicToolId, null!, "Statecraft Civic", log, slot: 1);
                if (!installed)
                {
                    log("[StatecraftNativeBar] native bottom-bar unavailable; IMGUI diagnostics fallback stays active.");
                    return;
                }

                GameObject? subBar = NativeBottomBarKit.CreateSubBar("CsmStatecraftCivicBar", log);
                if (subBar == null) return;
                EraProgressionControls.Install(subBar.transform, log);
                for (int i = 0; i < StatecraftServiceRegistrar.OwnedSlots.Length; i++)
                {
                    int slot = StatecraftServiceRegistrar.OwnedSlots[i];
                    int captured = slot;
                    NativeBottomBarKit.AddClonedButton(
                        subBar.transform,
                        "CivicSlot" + slot,
                        StatecraftServiceRegistrar.GetSlotLabel(slot),
                        180f,
                        () => Services.ApplyPresetForSlot(captured, log),
                        log);
                }

                NativeBottomBarKit.RegisterToolHooks(
                    Harmony, CivicToolId, subBar, null, log);
                _nativeCivicSubBar = subBar;
            }
            catch (Exception ex)
            {
                LogWarning($"[StatecraftNativeBar] install failed: {ex.Message}; IMGUI fallback remains.");
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            AutomatedPlaytest.CityReady();
            MapInfo = MapBoundsResolver.ReadLive();
            ScanExistingCivicLots();
            EvaluateMonthAndTelemetry(isMonthTick: false);
            RefreshVisualsAndOverlay();
        }

        public override void OnSave(string folder)
        {
            try
            {
                CrossModBus.SaveCityEra(folder);
                KeyedSaveBlock block = Engine.SaveToBlock();
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogWarning($"[Save] failed: {ex.Message}");
            }
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                CrossModBus.LoadCityEra(folder);
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    Engine.LoadFromBlock(block, SaveReadMode.LenientProduction);
                }

                _lastGovernmentType = Engine.State.Compass.GovernmentType;
                _lastElectionCount = Engine.State.ElectionsHeld;
            }
            catch (Exception ex)
            {
                LogWarning($"[Load] failed (falling back to fresh state): {ex.Message}");
                Engine = new StatecraftEngine(ComputeInitialSeed());
            }
        }

        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityEraProgression();
            Visuals.ClearAll();
            StatecraftOverlayRegistrar.ClearAllScoresAndScene();
            StatecraftOverlayRegistrar.DisposeTextures();
            Services.ClearTrackedLots();
            _diagnosticsUi?.Dispose();
            _diagnosticsUi = null;
            DisposeSceneRunner();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string hdrpNote = Playset.HasWeatherVisualMods
                ? "Auto-Yielded (Weather Effects / Vibrancy detected)"
                : (Settings.EnableHdrpAtmosphereSync ? "Active (read-only Sun._.hour)" : "Disabled by user");

            string taxNote = Settings.YieldFlatTaxMultipliers
                ? (Playset.HasExternalPolicyOrTaxOverhaul ? "Complement Mode (Auto-yielded flat tax multipliers)" : "Complement Mode (User-enabled)")
                : "Full Fiscal Mode";

            string bridgeNote = BridgeServer != null && BridgeServer.IsRunning
                ? $"Listening 127.0.0.1:{BridgeServer.BoundPort} ({BridgeServer.TotalRequests} requests)"
                : (string.IsNullOrEmpty(LastBridgeError) ? "Stopped" : $"Stopped ({LastBridgeError})");

            ui.AddHeader("DLC 2: Statecraft, Central Bank & Civic Pulse — Load Proof");
            ui.AddText($"Playset: {Playset.SummaryLine}");
            ui.AddText($"Harmony: {SafeHarmony?.GetSummaryLine() ?? "Not initialized"}");
            ui.AddText($"Fiscal Mode: {taxNote}");
            ui.AddText($"Build Bar (dynamic physical slots; 29/30 reserved): {Services.RegisteredButtons}/3 buttons | {Services.CustomLotSlots.Count} civic lots placed");
            ui.AddText($"Overlay (Indicator {StatecraftOverlayRegistrar.ModIndicatorValue}): Active={StatecraftOverlayRegistrar.IsModOverlayActive} | Lot Scores={StatecraftOverlayRegistrar.ScoreCount}");
            ui.AddText($"Seasonal Engine: {LatestSchedule.Phase} (Sun {LatestSchedule.SunHourHundredths / 100.0:0.0}h) | HDRP: {hdrpNote}");
            ui.AddText($"MCP Bridge: {bridgeNote}");
            ui.AddText("Diagnostics Hotkey: Ctrl+Shift+1 (optional fallback window)");

            ui.AddToggle("Enable Native Build-Bar Civic Buildings (27-30, 29 reserved)", Settings.EnableBuildBar, v =>
            {
                Settings.EnableBuildBar = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Native Statecraft Overlay (Bars + 256x256 Heatmap)", Settings.EnableOverlay, v =>
            {
                Settings.EnableOverlay = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Show District Outlines When Overlay Active", Settings.ShowDistrictOutlinesInOverlay, v =>
            {
                Settings.ShowDistrictOutlinesInOverlay = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Native Census / BudgetUI / News Injections", Settings.EnableNativeInspectors, v =>
            {
                Settings.EnableNativeInspectors = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Yield Flat Tax Multipliers (Complement Mode)", Settings.YieldFlatTaxMultipliers, v =>
            {
                Settings.YieldFlatTaxMultipliers = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Diegetic Rallies & Festivals (Smoke/VPIGPropManager)", Settings.EnableDiegeticVisuals, v =>
            {
                Settings.EnableDiegeticVisuals = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Loopback MCP Bridge (127.0.0.1:18642)", Settings.EnableBridgeServer, v =>
            {
                Settings.EnableBridgeServer = v;
                SGModSettings.Save(this, Settings);
                if (v) StartBridgeIfEnabled();
                else BridgeServer?.Stop();
            });
        }

        internal void OnFrameUpdate(float dt)
        {
            // Optional compact Ctrl+Shift+1 diagnostics fallback
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
                Input.GetKeyDown(KeyCode.Alpha1))
            {
                _diagnosticsUi?.Toggle();
            }

            DrainIngressHeadlines();

            _secondsSinceRefresh += dt;
            if (_secondsSinceRefresh >= 2.0f)
            {
                _secondsSinceRefresh = 0f;
                LatestSchedule = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(ReadSunHourHundredths());
                EvaluateMonthAndTelemetry(isMonthTick: false);
                _diagnosticsUi?.Refresh();
            }
        }

        private void OnMonthStarted()
        {
            EvaluateMonthAndTelemetry(isMonthTick: true);
            RefreshVisualsAndOverlay();
        }

        private void OnDayPassed()
        {
            if (Settings.EnableDynamicSeasonCurves)
            {
                int sunHundredths = ReadSunHourHundredths();
                int year = Math.Max(1, LatestMacro.Year);
                int month1To12 = ((Math.Max(0, LatestMacro.MonthIndex)) % 12) + 1;
                int dayOfMonth = (int)Math.Clamp((WorldEngine.TotalDaysElapsed % 30) + 1, 1, 30);
                LatestDayResult = WorldEngine.StepDay(
                    year: year,
                    month1To12: month1To12,
                    dayOfMonth: dayOfMonth,
                    population: LatestMacro.Population,
                    mapBounds: MapInfo.Bounds,
                    megaprojectPrestigeBp: CrossModBus.GetLivingBlocksSnapshot().PrestigeBonusBp);
                LatestSchedule = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(sunHundredths);

                if (LatestDayResult.ActiveFestival != null)
                {
                    string festKey = $"mod.statecraft.festival.{LatestMacro.MonthIndex}.{LatestDayResult.ActiveFestival.Type}";
                    if (!string.Equals(_lastFestivalKey, festKey, StringComparison.Ordinal))
                    {
                        _lastFestivalKey = festKey;
                        StatecraftNativeInspectorPatches.PublishNewsStory(
                            festKey,
                            $"Civic Festival Underway: {LatestDayResult.ActiveFestival.Name} Boosts City Morale");
                        StatecraftNativeInspectorPatches.LaunchCivicFireworks(10);
                    }
                }
            }

            RefreshVisualsAndOverlay();
        }

        private void OnLotBuilt(LotUnit lot)
        {
            if (lot == null || lot.data == null) return;
            int slot = lot.data.service;
            if (Services.LogicalSlotFor(slot) >= 0)
            {
                Services.TrackLot(lot.data.lotIndex, Services.LogicalSlotFor(slot));
            }

            PublishLotOverlayScore(lot);
        }

        private void OnLotRemoved(LotUnit lot)
        {
            if (lot == null || lot.data == null) return;
            Services.UntrackLot(lot.data.lotIndex);
            StatecraftOverlayRegistrar.RemoveLotScore(lot.data.lotIndex);
        }

        private void EvaluateMonthAndTelemetry(bool isMonthTick)
        {
            try
            {
                ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
                CityMacroInput macro = telemetry.Macro;
                LatestMacro = macro;
                LatestTelemetry = telemetry;

                if (isMonthTick)
                {
                    if (!StatecraftServiceRegistrar.IsEraAllowed(StatecraftServiceRegistrar.CentralBankSlot))
                        Engine.State.CentralBank.MonthlyMoneyPrintMinor = 0L;
                    LatestTickResult = Engine.StepMonth(macro);

                    if (Engine.State.ElectionsHeld > _lastElectionCount)
                    {
                        _lastElectionCount = Engine.State.ElectionsHeld;
                        string key = $"mod.statecraft.election.{Engine.State.ElectionsHeld}";
                        StatecraftNativeInspectorPatches.PublishNewsStory(
                            key,
                            $"Election Certified: {Engine.State.RulingCoalition} Coalition Forms Government ({Engine.State.Approval.TotalApprovalBp / 100.0:0.0}% Approval)");
                        StatecraftNativeInspectorPatches.LaunchCivicFireworks(12);
                    }

                    if (Engine.State.Compass.GovernmentType != _lastGovernmentType)
                    {
                        _lastGovernmentType = Engine.State.Compass.GovernmentType;
                        string key = $"mod.statecraft.regime.{macro.MonthIndex}";
                        StatecraftNativeInspectorPatches.PublishNewsStory(
                            key,
                            $"Regime Shift: City Enters {PoliticalCompass.GetDisplayName(Engine.State.Compass.GovernmentType)} Era");
                    }

                    string histEntry = $"{{\"month\":{macro.MonthIndex},\"pop\":{macro.Population},\"approvalBp\":{Engine.State.Approval.TotalApprovalBp}}}";
                    _historySummary.Add(histEntry);
                    if (_historySummary.Count > MaxHistoryMonths)
                    {
                        _historySummary.RemoveAt(0);
                    }
                }

                ApplyCrossDlcLogisticsFeedback(isMonthTick);
                ApplyCivisWarfareFeedback(isMonthTick);
                LatestCausalAlerts = CausalAnalyzer.Analyze(macro, Engine.State);
                LatestSnapshot = new CityPulseSnapshot(
                    macro,
                    Engine.State,
                    MapInfo.Bounds,
                    Playset.DetectedMods,
                    LatestCausalAlerts);

                PublishCrossDlcGovernanceSnapshot();
                UpdateBridgeSnapshots();
            }
            catch (Exception ex)
            {
                SafeHarmony?.ThrottledLogError("StatecraftPulse.EvaluateMonth", ex);
            }
        }

        private void RefreshVisualsAndOverlay()
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots != null)
            {
                for (int i = 0; i < lots.Length; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot != null && lot.data != null && lot.data.state == LotState.Built)
                    {
                        PublishLotOverlayScore(lot);
                    }
                }
            }

            if (Settings.EnableOverlay)
            {
                StatecraftOverlayRegistrar.UpdateHeatmapAndDistricts(
                    Engine.State,
                    lots,
                    MapInfo.WidthMeters > 1f ? MapInfo.WidthMeters : SG.WORLD_SIZE,
                    Settings.ShowDistrictOutlinesInOverlay);
            }

            Visuals.Sync(Engine.State, LatestDayResult, Services, lots, Settings.EnableDiegeticVisuals);
        }

        private void PublishLotOverlayScore(LotUnit lot)
        {
            if (lot.data == null || lot.data.state != LotState.Built)
            {
                return;
            }

            float baseApproval = Engine.State.Approval.TotalApprovalBp / 100f;
            DistrictModifiers dist = Engine.GetDistrictModifiersAt(lot.data.center.x, lot.data.center.z);
            float score = Mathf.Clamp(baseApproval + (dist.QoLBp / 100f) - (Engine.State.UnrestScoreBp / 400f), 0f, 100f);
            int occ = Math.Max(1, lot.rci == RCI.R ? lot.data.residents : lot.data.jobs);
            StatecraftOverlayRegistrar.SetLotScore(lot.data.lotIndex, score, occ);
        }

        private void ScanExistingCivicLots()
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null) return;
            for (int i = 0; i < lots.Length; i++)
            {
                LotUnit? lot = lots[i];
                if (lot != null && lot.data != null &&
                    Services.LogicalSlotFor(lot.data.service) >= 0)
                {
                    Services.TrackLot(lot.data.lotIndex, Services.LogicalSlotFor(lot.data.service));
                }
            }
        }

        private void StartBridgeIfEnabled()
        {
            if (!Settings.EnableBridgeServer)
            {
                return;
            }

            BridgeServer ??= new CivicPulseTcpServer(HeadlineQueue, msg => Log(msg));
            BridgeServer.AllowHeadlineInjection = Settings.AllowHeadlineInjection;
            if (!BridgeServer.IsRunning)
            {
                if (!BridgeServer.Start(Settings.BridgePort, out string err))
                {
                    LastBridgeError = err;
                    LogWarning($"[MCPBridge] Failed to bind 127.0.0.1:{Settings.BridgePort}: {err}");
                }
                else
                {
                    LastBridgeError = string.Empty;
                }
            }
        }

        private void DrainIngressHeadlines()
        {
            if (!Settings.AllowHeadlineInjection)
            {
                return;
            }

            int drained = 0;
            while (drained < 4 && HeadlineQueue.TryDequeue(out IngressHeadline headline))
            {
                drained++;
                string key = $"mod.statecraft.mcp.{headline.EnqueuedAtUnixMs}.{drained}";
                StatecraftNativeInspectorPatches.PublishNewsStory(key, headline.Title);
            }
        }

        /// <summary>
        /// DLC 1 -&gt; DLC 2 closed loop. Reads the era logistics snapshot, applies bounded unrest
        /// pressure and approval adjustment to live Statecraft state, and pushes a cooldown-throttled
        /// causal headline into News._ / RecentNews only on severity escalation or after cooldown.
        /// </summary>
        private void ApplyCrossDlcLogisticsFeedback(bool isMonthTick)
        {
            EraLogisticsBusSnapshot? snap = CrossModBus.GetEraLogisticsSnapshot();
            if (!snap.HasValue || snap.Value.Severity == ShortageSeverity.None || Engine == null || !isMonthTick)
            {
                return;
            }

            EraLogisticsBusSnapshot logistics = snap.Value;
            int unrestBefore = Engine.State.UnrestScoreBp;
            int unrestAfter = Math.Clamp(unrestBefore + logistics.UnrestDeltaBp, 0, 10000);
            Engine.State.UnrestScoreBp = unrestAfter;
            Engine.State.UnrestLevel = StatecraftEngine.ClassifyUnrest(unrestAfter);

            ApprovalBreakdown current = Engine.State.Approval;
            int approvalAfter = Math.Clamp(current.TotalApprovalBp + logistics.ApprovalDeltaBp, 0, 10000);
            int approvalShift = approvalAfter - current.TotalApprovalBp;
            if (approvalShift != 0)
            {
                Engine.State.Approval = new ApprovalBreakdown(
                    current.BaseApprovalBp,
                    current.EconomyFactorBp,
                    current.TaxBurdenFactorBp,
                    current.InflationFactorBp,
                    current.QualityOfLifeFactorBp,
                    current.HousingAffordabilityFactorBp + approvalShift,
                    current.SecurityFactorBp,
                    current.InequalityFactorBp,
                    current.PolicyAlignmentFactorBp);
            }

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (CrossDlcFeedbackEngine.ShouldPublishSeverityHeadline(
                    _lastCrossDlcSeverity, logistics.Severity, nowMs, _lastCrossDlcHeadlineMs, 300000L))
            {
                string key = $"mod.statecraft.crossdlc.logistics.{logistics.UpdatedAtUnixMs}";
                StatecraftNativeInspectorPatches.PublishNewsStory(key, logistics.Headline);
                _lastCrossDlcHeadlineMs = nowMs;
            }
            _lastCrossDlcSeverity = logistics.Severity;
        }

        /// <summary>
        /// Civis warfare -&gt; DLC 2 monthly feedback. Applies bounded unrest/approval deltas from
        /// ComputeWarfareImpact and publishes a cooldown-throttled mobilization headline only when
        /// conflict severity reaches the war threshold. Neutral snapshots are strict no-ops.
        /// </summary>
        private void ApplyCivisWarfareFeedback(bool isMonthTick)
        {
            if (!isMonthTick || Engine == null) return;
            CivisWarfareBusSnapshot warfare = CrossModBus.GetCivisWarfareSnapshot();
            WarfareCivicImpact impact = CrossDlcFeedbackEngine.ComputeWarfareImpact(warfare);
            if (impact.UnrestDeltaBp == 0 && impact.ApprovalDeltaBp == 0)
            {
                _lastCivisWarfareSeverityBp = warfare.ActiveConflictSeverityBp;
                return;
            }

            int unrestAfter = Math.Clamp(Engine.State.UnrestScoreBp + impact.UnrestDeltaBp, 0, 10000);
            Engine.State.UnrestScoreBp = unrestAfter;
            Engine.State.UnrestLevel = StatecraftEngine.ClassifyUnrest(unrestAfter);

            ApprovalBreakdown current = Engine.State.Approval;
            int approvalAfter = Math.Clamp(current.TotalApprovalBp + impact.ApprovalDeltaBp, 0, 10000);
            int approvalShift = approvalAfter - current.TotalApprovalBp;
            if (approvalShift != 0)
            {
                Engine.State.Approval = new ApprovalBreakdown(
                    current.BaseApprovalBp,
                    current.EconomyFactorBp,
                    current.TaxBurdenFactorBp,
                    current.InflationFactorBp,
                    current.QualityOfLifeFactorBp,
                    current.HousingAffordabilityFactorBp + approvalShift,
                    current.SecurityFactorBp,
                    current.InequalityFactorBp,
                    current.PolicyAlignmentFactorBp);
            }

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (CrossDlcFeedbackEngine.ShouldPublishWarfareHeadline(
                    _lastCivisWarfareSeverityBp, warfare.ActiveConflictSeverityBp,
                    nowMs, _lastCivisWarfareHeadlineMs, 300000L))
            {
                string key = $"mod.statecraft.crossdlc.civiswarfare.{warfare.UpdatedAtUnixMs}";
                StatecraftNativeInspectorPatches.PublishNewsStory(key, impact.Headline);
                _lastCivisWarfareHeadlineMs = nowMs;
            }
            _lastCivisWarfareSeverityBp = warfare.ActiveConflictSeverityBp;
        }

        /// <summary>
        /// DLC 2 -&gt; DLC 3 governance publication: approval, unrest, active era, and the bounded
        /// maturity growth impact derived by the pure CrossDlcFeedbackEngine.
        /// </summary>
        private void PublishCrossDlcGovernanceSnapshot()
        {
            if (Engine == null) return;
            EraLogisticsBusSnapshot? logistics = CrossModBus.GetEraLogisticsSnapshot();
            EraId activeEra = CrossModBus.GetEraProgressionSnapshot().ActiveEra;
            GovernanceMaturityImpact impact = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                Engine.State.Approval.TotalApprovalBp,
                Engine.State.UnrestScoreBp,
                activeEra);
            var snapshot = new StatecraftGovernanceBusSnapshot(
                Engine.State.Approval.TotalApprovalBp,
                Engine.State.UnrestScoreBp,
                activeEra,
                impact.MaturityPressureBp,
                impact.HighUnrestGrowthThrottle,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            CrossModBus.PublishStatecraftGovernance(snapshot);
        }
        private void UpdateBridgeSnapshots()
        {
            if (BridgeServer == null) return;

            string crossDlcJson = BuildCrossDlcJson();
            string eraJson = BuildEraFieldsJson();
            string snapshotJson = LatestSnapshot != null
                ? $"{{{eraJson},\"population\":{LatestSnapshot.Macro.Population},\"approvalBp\":{Engine.State.Approval.TotalApprovalBp},\"unrest\":\"{Engine.State.UnrestLevel}\",\"creditRating\":\"{Engine.State.CentralBank.CreditRating}\",\"crossDlc\":{crossDlcJson}}}"
                : "{" + eraJson + ",\"status\":\"warming_up\"}";
            string causalJson = BuildCausalJson(LatestCausalAlerts);
            string historyJson = "{\"months\":[" + string.Join(",", _historySummary) + "]}";
            string statecraftJson = BuildStatecraftSummaryJson(Engine.State);
            BridgeServer.UpdateSnapshots(snapshotJson, causalJson, historyJson, statecraftJson, crossDlcJson, statecraftLinked: true);
        }

        private static string BuildEraFieldsJson()
        {
            var era = CrossModBus.GetEraProgressionSnapshot();
            return $"\"activeEra\":{(int)era.ActiveEra},\"settlementLevel\":{(int)era.SettlementLevel}," +
                $"\"eraMode\":\"{era.Mode}\",\"maturityCeiling\":{era.DistrictMaturityTierCap}";
        }

        private string BuildCrossDlcJson()
        {
            EraLogisticsBusSnapshot? logistics = CrossModBus.GetEraLogisticsSnapshot();
            StatecraftGovernanceBusSnapshot? governance = CrossModBus.GetStatecraftGovernanceSnapshot();
            string logisticsJson = logistics.HasValue
                ? $"{{\"era\":{(int)logistics.Value.Era},\"severity\":\"{logistics.Value.Severity}\",\"unrestDeltaBp\":{logistics.Value.UnrestDeltaBp},\"approvalDeltaBp\":{logistics.Value.ApprovalDeltaBp},\"headline\":{CivicPulseTcpServer.JsonEscape(logistics.Value.Headline)},\"recommendation\":{CivicPulseTcpServer.JsonEscape(logistics.Value.Recommendation)}}}"
                : "null";
            string governanceJson = governance.HasValue
                ? $"{{\"approvalBp\":{governance.Value.ApprovalBp},\"unrestScoreBp\":{governance.Value.UnrestScoreBp},\"activeEra\":{(int)governance.Value.ActiveEra},\"maturityPressureBp\":{governance.Value.MaturityPressureBp},\"growthThrottled\":{(governance.Value.HighUnrestGrowthThrottle ? "true" : "false")}}}"
                : "null";
            CivisWarfareBusSnapshot warfare = CrossModBus.GetCivisWarfareSnapshot();
            string warfareJson = $"{{\"diplomacyState\":{CivicPulseTcpServer.JsonEscape(warfare.DiplomacyState)}," +
                $"\"conflictSeverityBp\":{warfare.ActiveConflictSeverityBp.ToString(CultureInfo.InvariantCulture)}," +
                $"\"supplyDemandUnits\":{warfare.SupplyDemandUnits.ToString(CultureInfo.InvariantCulture)}," +
                $"\"mobilizedRatioBp\":{warfare.MobilizedRatioBp.ToString(CultureInfo.InvariantCulture)}}}";
            return $"{{{BuildEraFieldsJson()},\"logistics\":{logisticsJson},\"governance\":{governanceJson},\"civisWarfare\":{warfareJson}}}";
        }
        private static string BuildCausalJson(IReadOnlyList<CausalChain> chains)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"count\":").Append(chains.Count.ToString(CultureInfo.InvariantCulture)).Append(",\"alerts\":[");
            for (int i = 0; i < chains.Count; i++)
            {
                if (i > 0) sb.Append(',');
                CausalChain c = chains[i];
                sb.Append('{');
                sb.Append("\"id\":").Append(CivicPulseTcpServer.JsonEscape(c.Id));
                sb.Append(",\"title\":").Append(CivicPulseTcpServer.JsonEscape(c.Title));
                sb.Append(",\"severity\":").Append(CivicPulseTcpServer.JsonEscape(c.Severity.ToString()));
                sb.Append(",\"rootCause\":").Append(CivicPulseTcpServer.JsonEscape(c.RootCause));
                sb.Append(",\"suggestedAction\":").Append(CivicPulseTcpServer.JsonEscape(c.SuggestedAction));
                sb.Append(",\"impactScoreBp\":").Append(c.ImpactScoreBp.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static string BuildStatecraftSummaryJson(StatecraftState state)
        {
            var sb = new StringBuilder(256);
            sb.Append('{');
            sb.Append("\"linked\":true");
            sb.Append(",\"governmentType\":").Append(CivicPulseTcpServer.JsonEscape(PoliticalCompass.GetDisplayName(state.Compass.GovernmentType)));
            sb.Append(",\"approvalBp\":").Append(state.Approval.TotalApprovalBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rulingCoalition\":").Append(CivicPulseTcpServer.JsonEscape(state.RulingCoalition.ToString()));
            sb.Append(",\"creditRating\":").Append(CivicPulseTcpServer.JsonEscape(state.CentralBank.CreditRating.ToString()));
            sb.Append(",\"annualizedInflationBp\":").Append(state.CentralBank.AnnualizedInflationBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"giniBp\":").Append(state.GiniBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"unrestLevel\":").Append(CivicPulseTcpServer.JsonEscape(state.UnrestLevel.ToString()));
            sb.Append('}');
            return sb.ToString();
        }

        private static int ReadSunHourHundredths()
        {
            try
            {
                if (Sun._ != null)
                {
                    return Math.Clamp((int)Math.Round(Sun._.hour * 100f), 0, 2400);
                }
            }
            catch
            {
                // Ignore if Sun._ is not active.
            }

            return 900;
        }

        private static ulong ComputeInitialSeed()
        {
            try
            {
                return (ulong)Math.Max(1, Environment.TickCount);
            }
            catch
            {
                return 1UL;
            }
        }

        private void DisposeSceneRunner()
        {
            if (_runnerHost != null)
            {
                UnityEngine.Object.Destroy(_runnerHost);
                _runnerHost = null;
                _runner = null;
            }
        }
    }

    internal sealed class StatecraftPulseSceneRunner : MonoBehaviour
    {
        private StatecraftPulseMod? _mod;

        public void Bind(StatecraftPulseMod mod)
        {
            _mod = mod;
        }

        private void Update()
        {
            if (_mod == null) return;
            try
            {
                _mod.OnFrameUpdate(Time.unscaledDeltaTime);
            }
            catch
            {
                // Keep Unity frame loop safe.
            }
        }
    }
}
