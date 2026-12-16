using System;
using System.Collections.Generic;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.RealEconomy;
using Csm.Optimality.Shared;
using Csm.RealEconomy.Mod.HarmonyShims;
using Csm.RealEconomy.Mod.UI;
using UnityEngine;

namespace Csm.RealEconomy.Mod
{
    /// <summary>
    /// Mod 4: CSM: Anno/W&amp;R Logistics &amp; Ant-Hill Agents (Ctrl+Shift+4).
    /// - Spatial 6-resource deposit grid over dynamic MapBounds
    /// - 17-good 3-tier physical lot production, FIFO inventories, Anno LC/MC/UC needs, DOs &amp; Border Customs
    /// - Hybrid Ant-Hill spline-routed FreightTrucks (cargo in escrow), 24h PersistentCommuters, ServiceDispatches
    /// - Pooled HDRP cloned-material 3D vehicle silhouettes + SGModDraw overlays + Raycaster click inspector
    /// </summary>
    public sealed class RealEconomyMod : SGCodeMod
    {
        public const string DisplayTitle = "CSM: Anno/W&R Logistics & Ant-Hill Agents";
        private const string SaveFileName = "realeconomy.csmopt";
        private const string CoreDistrictId = "metro_core";
        private const int TrafficSampleFrameStride = 20;
        private const float ProductionStepIntervalSeconds = 4.5f;

        public static RealEconomyMod? Instance { get; private set; }

        public RealEconomySettings Settings { get; private set; } = new RealEconomySettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;

        public LogisticsAntHillState LogisticsState { get; private set; } = new LogisticsAntHillState();
        public AnnoWrProductionEngine Production => LogisticsState.Production;
        public AntHillAgentEngine Agents => LogisticsState.Agents;
        public SplineRoadGraph RoadGraph { get; } = new SplineRoadGraph();
        public ResourceDepositGrid? DepositGrid { get; private set; }
        public InfrastructureLifelineEngine LifelineEngine { get; private set; } = new InfrastructureLifelineEngine();

        public ProductionTickSummary? LatestProductionSummary { get; private set; }
        public LifelineTickResult? LatestLifelineResult { get; private set; }
        public IReadOnlyList<CausalChain> LatestPublishedAlerts { get; private set; } = Array.Empty<CausalChain>();

        public int LatestCongestionBp { get; private set; }
        public long LatestMonthlyRevenueMinor { get; private set; }
        public long LatestMonthlyExpenseMinor { get; private set; }
        public int RoadSlotsBuilt { get; private set; }
        public int JunctionSlotsBuilt { get; private set; }
        public bool RuralIndustriesDetected { get; private set; }
        public int RuralLotCount { get; private set; }
        public int SelectedAgentId { get; private set; } = -1;
        public int SelectedLotId { get; private set; } = -1;
        public int CurrentSunMinuteOfDay { get; private set; } = 570;
        public bool IsMeridianClock { get; private set; }

        private SGModKey? _rebindableKey;
        private RealEconomyUI? _ui;
        private PooledLogisticsRenderer? _renderer;
        private GameObject? _runnerHost;
        private RealEconomySceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private int _trafficFrameCounter;
        private float _prodStepAccumulator;
        private int _lastOverlayRedrawTick;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<RealEconomySettings>(this) ?? new RealEconomySettings();
            Settings.PublicWorksFundingBp = Math.Clamp(Settings.PublicWorksFundingBp, 5000, 15000);
            Settings.DefaultImportTariffBp = Math.Clamp(Settings.DefaultImportTariffBp, 0, 4000);
            Settings.DefaultGuestWorkerQuota = Math.Clamp(Settings.DefaultGuestWorkerQuota, 0, 50000);

            SafeHarmony = new SafeHarmony(this);
            RealEconomyPatches.RegisterAll(SafeHarmony);
            Playset = PlaysetDetector.Detect();
            _rebindableKey = SGModAPI.RegisterKey(this, "real_economy_toggle", "Anno/W&R Logistics Window", KeyCode.None);

            if (!_eventsSubscribed)
            {
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.TrafficUpdated += OnTrafficUpdated;
                SGModAPI.RoadNetworkChanged += OnRoadNetworkChanged;
                SGModAPI.LotBuilt += OnLotBuilt;
                SGModAPI.LotRemoved += OnLotRemoved;
                _eventsSubscribed = true;
            }

            string sha = ModBuildInfo.ResolveGitSha(typeof(RealEconomyMod).Assembly);
            Log($"{DisplayTitle} v{ModBuildInfo.Version} ({sha}) loaded. {SafeHarmony.GetSummaryLine()}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            LogisticsState = new LogisticsAntHillState();
            RoadGraph.Clear();
            DepositGrid = null;
            LifelineEngine = new InfrastructureLifelineEngine();
            LatestProductionSummary = null;
            LatestLifelineResult = null;
            LatestPublishedAlerts = Array.Empty<CausalChain>();
            LatestCongestionBp = 0;
            LatestMonthlyRevenueMinor = 0L;
            LatestMonthlyExpenseMinor = 0L;
            RoadSlotsBuilt = 0;
            JunctionSlotsBuilt = 0;
            RuralIndustriesDetected = false;
            RuralLotCount = 0;
            SelectedAgentId = -1;
            SelectedLotId = -1;
            _trafficFrameCounter = 0;
            _prodStepAccumulator = 0f;
            _lastOverlayRedrawTick = 0;

            CrossModBus.ClearCityRealEconomy();
            DisposeSceneResources();

            _renderer = new PooledLogisticsRenderer();
            _ui = new RealEconomyUI(this);
            _runnerHost = new GameObject("CsmRealEconomySceneRunner");
            _runner = _runnerHost.AddComponent<RealEconomySceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.86f, 0.50f, 0.16f, 1f),
                new Color(1.00f, 0.86f, 0.44f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, $"{DisplayTitle} (Ctrl+Shift+4)", ToggleWindow);
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? container = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (container != null)
                {
                    if (container.TryGetBytes("logistics_anthill_block", out byte[] lhBytes) && lhBytes.Length > 0)
                    {
                        LogisticsState.LoadFromBlock(
                            KeyedSaveCodec.Decode(lhBytes, SaveReadMode.LenientProduction),
                            SaveReadMode.LenientProduction);
                    }

                    if (container.TryGetBytes("lifeline_block", out byte[] lifelineBytes) && lifelineBytes.Length > 0)
                    {
                        LifelineEngine.LoadFromBlock(
                            KeyedSaveCodec.Decode(lifelineBytes, SaveReadMode.LenientProduction),
                            SaveReadMode.LenientProduction);
                    }

                    bool ok = Production.VerifyAllConservation(Agents.GetInTransitEscrowUnits);
                    Log($"Loaded Anno/W&R Logistics save (Facilities={Production.Facilities.Count}, Trucks={Agents.ActiveFreightCount}, Commuters={Agents.Commuters.Count}, Conservation={ok}).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Logistics save data (starting fresh): {ex.Message}");
                LogisticsState = new LogisticsAntHillState();
                LifelineEngine = new InfrastructureLifelineEngine();
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();

            ulong seed = LogisticsState.WorldSeed > 1UL ? LogisticsState.WorldSeed : ComputeCitySeed();
            LogisticsState.WorldSeed = seed;
            LogisticsState.Bounds = MapInfo.Bounds;
            DepositGrid = new ResourceDepositGrid(seed, MapInfo.Bounds, 48, SampleTerrainHeightSafe);

            SplineGraphBuilder.RebuildRoadGraph(RoadGraph, out int roads, out int junctions);
            RoadSlotsBuilt = roads;
            JunctionSlotsBuilt = junctions;

            SplineGraphBuilder.SyncCityLotsToFacilities(
                Production,
                DepositGrid,
                RoadGraph,
                Settings.DefaultImportTariffBp,
                Settings.DefaultGuestWorkerQuota,
                out bool ruralDetected,
                out int ruralCount);
            RuralIndustriesDetected = ruralDetected;
            RuralLotCount = ruralCount;

            if (!loadedFromSave || Production.TickIndex == 0L)
            {
                SeedInitialBuffersIfEmpty();
            }

            SplineGraphBuilder.ReadSunClockInfo(out int sunMin, out bool isMeridian);
            CurrentSunMinuteOfDay = sunMin;
            IsMeridianClock = isMeridian;
            SplineGraphBuilder.SyncPersistentCommuters(Agents, Production, RoadGraph, seed, isMeridian);

            StepMonthlyLifelines();
            StepProductionAndDispatch(dispatchNewOrders: Settings.EnableAntHillAgents);
            RefreshAllOverlays();

            Log($"City ready (loadedFromSave={loadedFromSave}, Graph={RoadGraph.NodeCount} nodes / {RoadGraph.EdgeCount} dir-edges, Facilities={Production.Facilities.Count}, Rural={RuralLotCount}, {ModBuildInfo.FormatMapSummary(MapInfo)}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                var container = new KeyedSaveBlock();
                container.SetBytes("logistics_anthill_block", KeyedSaveCodec.Encode(LogisticsState.SaveToBlock()));
                container.SetBytes("lifeline_block", KeyedSaveCodec.Encode(LifelineEngine.SaveToBlock()));
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, container);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Logistics & Ant-Hill data: {ex.Message}");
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
            ui.AddHeader($"{DisplayTitle} v{ModBuildInfo.Version} (git {sha})");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+4  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Graph: {RoadGraph.NodeCount} nodes, {RoadGraph.EdgeCount} directed edges | Rural Industries: {(RuralIndustriesDetected ? $"Detected ({RuralLotCount} lots)" : "None")}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} — {r.StatusMessage}");
                }
            }

            ui.AddHeader("Logistics & Visual Toggles");
            ui.AddToggle("Enable Additive Budget Cashflow Postfix (Tariffs, Exports, Imports, Lifelines)", Settings.EnableFiscalBudgetPatch, v =>
            {
                Settings.EnableFiscalBudgetPatch = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable 17-Good 3-Tier Anno/W&R Production & Distribution Offices", Settings.EnableLogisticsProduction, v =>
            {
                Settings.EnableLogisticsProduction = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Enable Hybrid Ant-Hill Spline Freight, 24h Commuters & Service Dispatches", Settings.EnableAntHillAgents, v =>
            {
                Settings.EnableAntHillAgents = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Render Pooled HDRP 3D Vehicle Silhouettes", Settings.Enable3DVehicleMeshes, v =>
            {
                Settings.Enable3DVehicleMeshes = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("SGModDraw: Resource Deposit Hotspots", Settings.ShowResourceDepositOverlay, v =>
            {
                Settings.ShowResourceDepositOverlay = v;
                SGModSettings.Save(this, Settings);
                RefreshAllOverlays();
            });
            ui.AddToggle("SGModDraw: Active Freight Supply Routes", Settings.ShowSupplyRouteOverlay, v =>
            {
                Settings.ShowSupplyRouteOverlay = v;
                SGModSettings.Save(this, Settings);
                RefreshAllOverlays();
            });
            ui.AddToggle("SGModDraw: Selected Agent Glowing A* Path", Settings.ShowSelectedAgentPathOverlay, v =>
            {
                Settings.ShowSelectedAgentPathOverlay = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("SGModDraw: Causal Shortage Markers", Settings.ShowShortageMarkersOverlay, v =>
            {
                Settings.ShowShortageMarkersOverlay = v;
                SGModSettings.Save(this, Settings);
                RefreshAllOverlays();
            });
            ui.AddToggle("Publish Multi-Hop Causal Alerts to CrossModBus (Civic Pulse)", Settings.PublishCausalAlertsToCivicPulse, v =>
            {
                Settings.PublishCausalAlertsToCivicPulse = v;
                SGModSettings.Save(this, Settings);
                if (!v) CrossModBus.ClearExternalCausalAlerts("RealEconomy");
            });
            ui.AddSlider("Public Works Maintenance Funding (%)", 50f, 150f, Settings.PublicWorksFundingBp / 100f, v =>
            {
                Settings.PublicWorksFundingBp = Math.Clamp((int)Math.Round(v * 100f), 5000, 15000);
                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);
        }

        public void ToggleWindow() => _ui?.Toggle();

        public void SetOverlayOption(Action<RealEconomySettings> mutator)
        {
            mutator(Settings);
            SGModSettings.Save(this, Settings);
            RefreshAllOverlays();
            _ui?.RefreshIfOpen();
        }

        public void DesignateFacilityRole(int lotId, FacilityRole role, LogisticsGood primaryGood)
        {
            if (Production.SetPlayerDesignatedRole(lotId, role, primaryGood))
            {
                SelectedLotId = lotId;
                StepProductionAndDispatch(dispatchNewOrders: Settings.EnableAntHillAgents);
                RefreshAllOverlays();
                SGModAPI.Notify($"[Logistics] Lot #{lotId} designated as {role} ({LogisticsCatalog.GetSpec(primaryGood).DisplayName}).", 3.5f);
                _ui?.RefreshIfOpen();
            }
        }

        public void UpdateBorderPolicy(int tariffBp, int guestWorkerQuota)
        {
            Settings.DefaultImportTariffBp = Math.Clamp(tariffBp, 0, 4000);
            Settings.DefaultGuestWorkerQuota = Math.Clamp(guestWorkerQuota, 0, 50000);
            SGModSettings.Save(this, Settings);
            Production.SetGlobalBorderPolicy(Settings.DefaultImportTariffBp, Settings.DefaultGuestWorkerQuota);
            StepProductionAndDispatch(dispatchNewOrders: false);
            _ui?.RefreshIfOpen();
        }

        public void SetDistrictWasteStrategy(string districtId, WasteStrategy strategy)
        {
            if (LifelineEngine.TryGetDistrict(districtId, out DistrictLifelineState? d) && d != null)
            {
                d.WasteStrategy = strategy;
                StepMonthlyLifelines();
                _ui?.RefreshIfOpen();
            }
        }

        public void SetPublicWorksFundingBp(int fundingBp)
        {
            Settings.PublicWorksFundingBp = Math.Clamp(fundingBp, 5000, 15000);
            SGModSettings.Save(this, Settings);
            StepMonthlyLifelines();
            _ui?.RefreshIfOpen();
        }

        public void SelectAgentForInspection(int agentId)
        {
            SelectedAgentId = agentId;
            _ui?.FocusInspectorTab();
        }

        public void ClearSelection()
        {
            SelectedAgentId = -1;
            SelectedLotId = -1;
            _ui?.RefreshIfOpen();
        }

        public void TriggerGuestWorkerBusDispatch()
        {
            if (RoadGraph.NodeCount < 2) return;
            FacilityNode? customs = null;
            FacilityNode? workplace = null;
            foreach (FacilityNode f in Production.Facilities.Values)
            {
                if (f.Role == FacilityRole.BorderCustoms && customs == null) customs = f;
                if ((f.Role == FacilityRole.Factory || f.Role == FacilityRole.Refinery || f.Role == FacilityRole.Extractor) && workplace == null)
                {
                    workplace = f;
                }
            }

            if (customs != null && workplace != null)
            {
                ServiceDispatch? svc = Agents.TryDispatchService(
                    ServiceDispatchKind.GuestWorkerBus,
                    $"Guest-Worker Shuttle -> {workplace.Label}",
                    customs,
                    workplace,
                    RoadGraph);
                if (svc != null)
                {
                    SelectedAgentId = svc.AgentId;
                    SGModAPI.Notify($"[Ant-Hill] Dispatched {svc.Label} along road splines.", 3.5f);
                    _ui?.RefreshIfOpen();
                }
            }
        }

        public void RunManualTick()
        {
            if (DepositGrid != null)
            {
                SplineGraphBuilder.SyncCityLotsToFacilities(
                    Production,
                    DepositGrid,
                    RoadGraph,
                    Settings.DefaultImportTariffBp,
                    Settings.DefaultGuestWorkerQuota,
                    out bool rural,
                    out int ruralCount);
                RuralIndustriesDetected = rural;
                RuralLotCount = ruralCount;
            }

            StepProductionAndDispatch(dispatchNewOrders: Settings.EnableAntHillAgents);
            StepMonthlyLifelines();
            RefreshAllOverlays();
            SGModAPI.Notify("[Anno/W&R Logistics] Stepped 17-good production, DO dispatch, and causal traces.", 3.5f);
            _ui?.RefreshIfOpen();
        }

        public void RefreshAllOverlays()
        {
            if (_renderer == null) return;
            _renderer.RedrawDeposits(DepositGrid, Settings.ShowResourceDepositOverlay);
            _renderer.RedrawRoutesAndShortages(
                Production,
                Agents,
                RoadGraph,
                Settings.ShowSupplyRouteOverlay,
                Settings.ShowShortageMarkersOverlay);
        }

        internal void OnFrameUpdate(float unscaledDt)
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha4);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }

            HandleRaycasterWorldClick();

            float simDt = Time.timeScale > 0.001f ? Math.Min(0.1f, Time.deltaTime) : 0f;
            if (Settings.EnableAntHillAgents && simDt > 0f && RoadGraph.NodeCount > 0)
            {
                SplineGraphBuilder.ReadSunClockInfo(out int sunMin, out bool isMeridian);
                CurrentSunMinuteOfDay = sunMin;
                IsMeridianClock = isMeridian;

                IReadOnlyList<FreightTruck> completed = Agents.StepFrame(simDt, sunMin, RoadGraph, Production);
                if (completed.Count > 0)
                {
                    _renderer?.RedrawRoutesAndShortages(
                        Production,
                        Agents,
                        RoadGraph,
                        Settings.ShowSupplyRouteOverlay,
                        Settings.ShowShortageMarkersOverlay);
                }

                _prodStepAccumulator += simDt;
                if (_prodStepAccumulator >= ProductionStepIntervalSeconds)
                {
                    _prodStepAccumulator = 0f;
                    StepProductionAndDispatch(dispatchNewOrders: true);
                    _renderer?.RedrawRoutesAndShortages(
                        Production,
                        Agents,
                        RoadGraph,
                        Settings.ShowSupplyRouteOverlay,
                        Settings.ShowShortageMarkersOverlay);
                    _ui?.RefreshIfOpen();
                }
            }

            _renderer?.UpdateFrame(
                Agents,
                RoadGraph,
                SelectedAgentId,
                SelectedLotId,
                Production,
                Settings.Enable3DVehicleMeshes,
                Settings.ShowSelectedAgentPathOverlay);
        }

        private void HandleRaycasterWorldClick()
        {
            try
            {
                if (!Input.GetMouseButtonDown(0) || Raycaster.overUI)
                {
                    return;
                }

                Vector3 pickPoint = Raycaster.hit.point;
                if (pickPoint.sqrMagnitude < 0.01f && Raycaster.mainCamera != null)
                {
                    Ray ray = Raycaster.mainCamera.ScreenPointToRay(Input.mousePosition);
                    if (Physics.Raycast(ray, out RaycastHit hit, 5000f))
                    {
                        pickPoint = hit.point;
                    }
                }

                if (pickPoint.sqrMagnitude > 0.01f)
                {
                    int hitAgent = Agents.PickNearestAgentId(pickPoint.x, pickPoint.z, maxRadiusMeters: 38f);
                    if (hitAgent > 0)
                    {
                        SelectedAgentId = hitAgent;
                        AgentInspectionReport? rep = Agents.InspectAgent(hitAgent, RoadGraph);
                        if (rep != null)
                        {
                            SGModAPI.Notify($"[Inspector] {rep.Title} — {rep.CargoOrScheduleSummary}", 3.5f);
                        }

                        if (_ui != null && _ui.IsOpen)
                        {
                            _ui.FocusInspectorTab();
                        }
                        return;
                    }
                }

                if (Raycaster.targetLot != null && Raycaster.targetLot.data != null)
                {
                    SelectedLotId = Raycaster.targetLot.data.lotIndex;
                    _ui?.RefreshIfOpen();
                }
            }
            catch
            {
                // Raycaster click inspection must never disrupt frame updates.
            }
        }

        /// <summary>
        /// Burst-safe main-thread congestion sampler (runs strictly inside SGModAPI.TrafficUpdated).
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
                LatestCongestionBp = SplineGraphBuilder.SampleCongestionIntoGraph(RoadGraph);
            }
            catch
            {
                // Never throw inside TrafficUpdated.
            }
        }

        private void OnRoadNetworkChanged()
        {
            try
            {
                SplineGraphBuilder.RebuildRoadGraph(RoadGraph, out int roads, out int junctions);
                RoadSlotsBuilt = roads;
                JunctionSlotsBuilt = junctions;

                if (DepositGrid != null)
                {
                    SplineGraphBuilder.SyncCityLotsToFacilities(
                        Production,
                        DepositGrid,
                        RoadGraph,
                        Settings.DefaultImportTariffBp,
                        Settings.DefaultGuestWorkerQuota,
                        out bool rural,
                        out int ruralCount);
                    RuralIndustriesDetected = rural;
                    RuralLotCount = ruralCount;
                }

                Agents.RerouteActiveAgents(RoadGraph);
                RefreshAllOverlays();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"RoadNetworkChanged sync warning: {ex.Message}");
            }
        }

        private void OnLotBuilt(LotUnit lot)
        {
            try
            {
                if (DepositGrid == null) return;
                SplineGraphBuilder.SyncCityLotsToFacilities(
                    Production,
                    DepositGrid,
                    RoadGraph,
                    Settings.DefaultImportTariffBp,
                    Settings.DefaultGuestWorkerQuota,
                    out bool rural,
                    out int ruralCount);
                RuralIndustriesDetected = rural;
                RuralLotCount = ruralCount;
                SplineGraphBuilder.SyncPersistentCommuters(Agents, Production, RoadGraph, LogisticsState.WorldSeed, IsMeridianClock);
                RefreshAllOverlays();
            }
            catch
            {
                // Non-fatal lot sync guard
            }
        }

        private void OnLotRemoved(LotUnit lot)
        {
            try
            {
                if (lot != null && lot.data != null)
                {
                    Production.RemoveFacility(lot.data.lotIndex);
                    if (SelectedLotId == lot.data.lotIndex) SelectedLotId = -1;
                    RefreshAllOverlays();
                }
            }
            catch
            {
                // Non-fatal lot removal guard
            }
        }

        private void OnDayPassed()
        {
            try
            {
                StepProductionAndDispatch(dispatchNewOrders: Settings.EnableAntHillAgents);
                if (Agents.ActiveServiceDispatchCount < 4 && Production.Facilities.Count > 4)
                {
                    TriggerGuestWorkerBusDispatchQuiet();
                }

                if ((Production.TickIndex - _lastOverlayRedrawTick) >= 1)
                {
                    _lastOverlayRedrawTick = (int)Production.TickIndex;
                    RefreshAllOverlays();
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Logistics daily step warning: {ex.Message}");
            }
        }

        private void OnMonthStarted()
        {
            try
            {
                if (DepositGrid != null)
                {
                    SplineGraphBuilder.SyncCityLotsToFacilities(
                        Production,
                        DepositGrid,
                        RoadGraph,
                        Settings.DefaultImportTariffBp,
                        Settings.DefaultGuestWorkerQuota,
                        out bool rural,
                        out int ruralCount);
                    RuralIndustriesDetected = rural;
                    RuralLotCount = ruralCount;
                }

                SplineGraphBuilder.SyncPersistentCommuters(Agents, Production, RoadGraph, LogisticsState.WorldSeed, IsMeridianClock);
                StepMonthlyLifelines();
                StepProductionAndDispatch(dispatchNewOrders: Settings.EnableAntHillAgents);
                RefreshAllOverlays();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Logistics monthly step warning: {ex.Message}");
            }
        }

        private void StepProductionAndDispatch(bool dispatchNewOrders)
        {
            if (!Settings.EnableLogisticsProduction)
            {
                return;
            }

            ProductionTickSummary summary = Production.StepTick(
                delayedTruckLookup: Agents.FindMostDelayedTruckForGood,
                maxDispatchesPerTick: Settings.EnableBorderCustomsTrade ? 16 : 8,
                marketReachMeters: 1100f);
            LatestProductionSummary = summary;

            if (dispatchNewOrders && RoadGraph.NodeCount > 0)
            {
                for (int i = 0; i < summary.PendingDispatches.Count; i++)
                {
                    FreightDispatchOrder order = summary.PendingDispatches[i];
                    if (!Settings.EnableBorderCustomsTrade && (order.IsImportFromCustoms || order.IsExportToCustoms))
                    {
                        Production.AbortDispatch(order);
                        continue;
                    }

                    Agents.TryDispatchFreight(order, RoadGraph, Production);
                }
            }
            else if (summary.PendingDispatches.Count > 0)
            {
                for (int i = 0; i < summary.PendingDispatches.Count; i++)
                {
                    Production.AbortDispatch(summary.PendingDispatches[i]);
                }
            }

            UpdateMonthlyFiscalSnapshot(summary);
            PublishCrossModBus(summary);
        }

        private void StepMonthlyLifelines()
        {
            if (!Settings.EnableInfrastructureLifelines)
            {
                return;
            }

            ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
            LivingBlocksBusSnapshot lbBus = CrossModBus.GetLivingBlocksSnapshot();
            DynamicWorldBusSnapshot dwBus = CrossModBus.GetDynamicWorldSnapshot();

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

            LatestLifelineResult = LifelineEngine.StepMonth(new LifelineTickInput(
                seasonalPowerLoadMultiplierBp: dwBus.SeasonalPowerLoadMultiplierBp,
                seasonalWaterLoadMultiplierBp: dwBus.SeasonalWaterLoadMultiplierBp,
                distributedPowerOffsetBp: lbBus.DistributedSolarOffsetBp + (lbBus.PowerEfficiencyBp / 2),
                publicWorksFundingBp: Settings.PublicWorksFundingBp,
                trafficWearBp: Math.Clamp(1500 + (LatestCongestionBp / 2), 1000, 9000),
                weatherWearBp: dwBus.WeatherWearBp,
                recyclingTechBonusBp: lbBus.RecyclingBonusBp,
                maintenanceEfficiencyBonusBp: lbBus.MaintenanceSavingsBp));
        }

        private void UpdateMonthlyFiscalSnapshot(ProductionTickSummary summary)
        {
            long revMinor = summary.ImportTariffRevenueMinor + summary.ExportRevenueMinor;
            long expMinor = summary.ImportSpendMinor + summary.ImportFreightSurchargeMinor;
            if (LatestLifelineResult != null)
            {
                expMinor += LatestLifelineResult.TotalWasteOperatingCostMinor / 10L;
            }

            LatestMonthlyRevenueMinor = revMinor;
            LatestMonthlyExpenseMinor = expMinor;
        }

        private void PublishCrossModBus(ProductionTickSummary summary)
        {
            long[] stock = summary.DomesticStockByGood;
            long buildStock = stock[(int)LogisticsGood.ConstructionPrefabs]
                            + stock[(int)LogisticsGood.Concrete]
                            + stock[(int)LogisticsGood.Steel]
                            + stock[(int)LogisticsGood.Lumber];

            int roadCond = LatestLifelineResult != null ? LatestLifelineResult.CityAverageRoadConditionBp : Math.Clamp(10000 - (LatestCongestionBp / 3), 4000, 10000);
            CrossModBus.PublishRealEconomy(new RealEconomyBusSnapshot(
                constructionMaterialsStock: buildStock,
                monthlyNetFiscalDeltaMinor: LatestMonthlyRevenueMinor - LatestMonthlyExpenseMinor,
                cityAverageRoadConditionBp: roadCond));

            var alerts = new List<CausalChain>();
            int traceCap = Math.Min(6, summary.ShortageTraces.Count);
            for (int i = 0; i < traceCap; i++)
            {
                ShortageCausalTrace tr = summary.ShortageTraces[i];
                alerts.Add(new CausalChain(
                    id: $"realecon.shortage.{tr.ConsumerLotId}.{tr.MissingGood}",
                    title: $"{tr.ConsumerLabel}: {LogisticsCatalog.GetSpec(tr.MissingGood).DisplayName} Shortage ({tr.NeedSatisfactionBp / 100}% sat)",
                    severity: tr.SeverityBp >= 6000 ? CausalSeverity.Critical : CausalSeverity.Warning,
                    rootCause: tr.TraceSummary,
                    chainSteps: tr.Hops,
                    suggestedAction: "Designate upstream Refinery/Extractor, expand Distribution Office trucks, or lower Customs tariffs.",
                    impactScoreBp: tr.SeverityBp));
            }

            if (Agents.DelayedTruckCount > 0)
            {
                alerts.Add(new CausalChain(
                    id: "realecon.anthill_freight_jam",
                    title: $"{Agents.DelayedTruckCount} Freight Truck(s) Delayed on Congested Splines",
                    severity: Agents.DelayedTruckCount >= 3 ? CausalSeverity.Critical : CausalSeverity.Warning,
                    rootCause: $"City traffic congestion ({LatestCongestionBp / 100.0:0.0}%) is slowing spline-routed cargo delivery.",
                    chainSteps: new[]
                    {
                        "High junction congestion reduced road edge EffectiveSpeedMps.",
                        $"{Agents.DelayedTruckCount} Distribution Office trucks are crawling in escrow.",
                        "Delayed cargo starves downstream factories and commercial markets."
                    },
                    suggestedAction: "Inspect delayed trucks in Logistics Inspector or coordinate Green Waves in Signal Control.",
                    impactScoreBp: Math.Clamp(3000 + (Agents.DelayedTruckCount * 800), 3000, 9000)));
            }

            LatestPublishedAlerts = Array.AsReadOnly(alerts.ToArray());
            if (Settings.PublishCausalAlertsToCivicPulse)
            {
                CrossModBus.PublishExternalCausalAlerts("RealEconomy", LatestPublishedAlerts);
            }
        }

        private void SeedInitialBuffersIfEmpty()
        {
            bool anyStock = false;
            long[] totals = Production.ComputeDomesticStockTotals();
            for (int i = 0; i < totals.Length; i++)
            {
                if (totals[i] > 0L)
                {
                    anyStock = true;
                    break;
                }
            }

            if (anyStock) return;

            foreach (FacilityNode f in Production.Facilities.Values)
            {
                if (f.Role == FacilityRole.Warehouse)
                {
                    Production.SeedFacilityStock(f.LotId, LogisticsGood.ProcessedFood, 120L);
                    Production.SeedFacilityStock(f.LotId, LogisticsGood.Fuel, 120L);
                    Production.SeedFacilityStock(f.LotId, LogisticsGood.ConsumerGoods, 120L);
                    Production.SeedFacilityStock(f.LotId, LogisticsGood.Steel, 80L);
                    Production.SeedFacilityStock(f.LotId, LogisticsGood.Concrete, 100L);
                }
                else if (f.Role == FacilityRole.Extractor)
                {
                    Production.SeedFacilityStock(f.LotId, f.PrimaryGood, 160L);
                }
            }
        }

        private void TriggerGuestWorkerBusDispatchQuiet()
        {
            try
            {
                if (RoadGraph.NodeCount < 2) return;
                FacilityNode? customs = null;
                FacilityNode? workplace = null;
                foreach (FacilityNode f in Production.Facilities.Values)
                {
                    if (f.Role == FacilityRole.BorderCustoms && customs == null) customs = f;
                    if ((f.Role == FacilityRole.Factory || f.Role == FacilityRole.Refinery) && workplace == null) workplace = f;
                }

                if (customs != null && workplace != null)
                {
                    Agents.TryDispatchService(
                        ServiceDispatchKind.GuestWorkerBus,
                        $"Guest Bus -> {workplace.Label}",
                        customs,
                        workplace,
                        RoadGraph);
                }
            }
            catch
            {
                // Ignore quiet dispatch failure
            }
        }

        private static float SampleTerrainHeightSafe(float x, float z)
        {
            float y = ModUiHelpers.SampleTerrainY(x, z);
            if (Math.Abs(y) < 0.001f)
            {
                try
                {
                    y = SGModEdit.GroundHeight(new Vector3(x, 0f, z));
                }
                catch
                {
                    y = 40f;
                }
            }

            return float.IsNaN(y) || float.IsInfinity(y) ? 40f : y;
        }

        private static ulong ComputeCitySeed()
        {
            try
            {
                string src = DataManager._ != null && !string.IsNullOrEmpty(DataManager._.saveFolder)
                    ? DataManager._.saveFolder
                    : "csm-real-economy-city";
                ulong h = SplitMix64.HashString64(src);
                return h == 0UL ? 1UL : h;
            }
            catch
            {
                return 42UL;
            }
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            _renderer?.Dispose();
            _renderer = null;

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
        private void Update() => _mod?.OnFrameUpdate(Time.unscaledDeltaTime);
    }
}
