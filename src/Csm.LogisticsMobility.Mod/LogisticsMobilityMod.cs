using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using Csm.LogisticsMobility.Mod.Construction;
using Csm.LogisticsMobility.Mod.HarmonyShims;
using Csm.LogisticsMobility.Mod.NativeUI;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Shared;

namespace Csm.LogisticsMobility.Mod
{
    /// <summary>
    /// DLC 1 fused module. Hosts the Outside Connections engine, coroutine-safe NonMonetaryConstructionGate
    /// bridge, KeyedSaveCodec persistence (save version 1), native build-bar buttons (logical services
    /// 17..26 mapped to dynamically allocated free ServiceType slots), and Overlays.GetBuildingBar integration.
    /// </summary>
    public sealed class LogisticsMobilityMod : SGCodeMod
    {
        public const string DisplayTitle = "CSM: Logistics & Mobility (DLC 1)";
        private const string OutsideSaveFile = "logisticsmobility.outside.csmopt";
        private const string GateSaveFile = "logisticsmobility.gate.csmopt";
        private const string LogisticsToolId = "CsmLogistics";
        private GameObject? _nativeLogisticsSubBar;

        public static LogisticsMobilityMod? Instance { get; private set; }

        public LogisticsMobilitySettings Settings { get; private set; } = new LogisticsMobilitySettings();
        /// <summary>Current effective era for DLC 1 (Outside Connections gate + era recipes).</summary>
        public EraId CurrentEra => CrossModBus.GetEraProgressionSnapshot().ActiveEra;
        public OutsideConnectionsEngine Outside { get; } = new OutsideConnectionsEngine();
        public NonMonetaryConstructionGate Gate { get; } = new NonMonetaryConstructionGate();
        public NonMonetaryConstructionGateBridge GateBridge { get; }
        public NativeBuildBarRegistrar BuildBar { get; } = new NativeBuildBarRegistrar();
        public NativeServiceRegistrar Services { get; } = new NativeServiceRegistrar();
        public SafeHarmony? SafeHarmony { get; private set; }

        private bool _eventsSubscribed;
        private long _passTick;
        private EraLogisticsBusSnapshot? _lastEraLogistics;
        private WarfareCivicImpact _lastWarfareImpact;
        private CivisWarfareBusSnapshot _lastCivisWarfare = CivisWarfareBusSnapshot.Neutral;
        private readonly List<int> _lotIdBuffer = new List<int>(64);

        public LogisticsMobilityMod()
        {
            GateBridge = new NonMonetaryConstructionGateBridge(Gate, Outside);
        }

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<LogisticsMobilitySettings>(this) ?? new LogisticsMobilitySettings();
            RefreshEraState();
            SyncGateSettings();

            SafeHarmony = new SafeHarmony(this);
            SafeHarmony.PatchPostfix(
                typeof(Overlays),
                "GetBuildingBar",
                NativeOverlaysRegistrar.TargetParameterTypes(),
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.GetBuildingBar_Postfix));
            SafeHarmony.PatchPostfix(
                typeof(Overlays),
                "TurnOffAllOverlays",
                Type.EmptyTypes,
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.TurnOffAllOverlays_Postfix));
            SafeHarmony.PatchPostfix(
                typeof(Census),
                "ShowLotData",
                new[] { typeof(LotUnit) },
                typeof(NativeOverlaysRegistrar),
                nameof(NativeOverlaysRegistrar.ShowLotData_Postfix));
            ConstructionGatePatches.RegisterAll(SafeHarmony);

            if (!_eventsSubscribed)
            {
                SGModAPI.LotBuilt += OnLotBuiltForScores;
                SGModAPI.LotRemoved += OnLotRemovedForScores;
                SGModAPI.TrafficUpdated += OnTrafficUpdatedForScores;
                SGModAPI.PassCompleted += OnPassCompletedForGate;
                _eventsSubscribed = true;
            }

            Log(SafeHarmony.GetSummaryLine());
            Log(GateBridge.GetStatusLine());
            Log($"{DisplayTitle} loaded.");
        }

        public override void OnSceneReady()
        {
            Outside.Clear();
            Gate.Clear();
            GateBridge.Clear();
            _passTick = 0L;
            SyncGateSettings();
            Services.CustomLotSlots.Clear();
            NativeOverlaysRegistrar.ClearScores();
            NativeOverlaysRegistrar.SetVisualizationSources(
                () => Services.CustomLotSlots.Keys,
                () => GateBridge.GetDeferredLotIds(),
                Log);
            if (Settings.EnableBuildBar)
            {
                // Live runtime prop catalog probe: only prefabs actually registered by CSM bind;
                // disabled or missing packs yield an empty set and clean vanilla fallback.
                NativeServiceRegistrar.TryCollectLoadedPropIds(Log, out var loadedPropIds, out bool eraHintsLoaded);
                Services.TryRegister(Log, loadedPropIds, eraHintsLoaded);
                BuildBar.TryRegister(Log);
                TryInstallNativeLogisticsBar();
            }
            NativeOverlaysRegistrar.TryRegisterOverlayButton(Log);
            RefreshEraState();
        }

        /// <summary>
        /// Installs the native bottom-bar entry and a logistics sub-bar. The existing native
        /// build-bar clones remain the authoritative service buttons; this surface gives DLC 1
        /// a native tool entry instead of a floating IMGUI window.
        /// </summary>
        private void TryInstallNativeLogisticsBar()
        {
            try
            {
                if (_nativeLogisticsSubBar != null) return;
                Action<string> log = Log;
                if (!NativeBottomBarKit.InstallBottomBarButton(
                        LogisticsToolId, null!, "Logistics & Mobility", log))
                {
                    log("[LogisticsNativeBar] native bottom-bar unavailable; build-bar clones remain active.");
                    return;
                }

                GameObject? subBar = NativeBottomBarKit.CreateSubBar("CsmLogisticsBar", log);
                if (subBar == null) return;
                EraProgressionControls.Install(subBar.transform, log, includeMode: true);
                for (int slot = NativeServiceRegistrar.FirstSlot; slot <= NativeServiceRegistrar.LastSlot; slot++)
                {
                    int captured = slot;
                    NativeBottomBarKit.AddClonedButton(
                        subBar.transform,
                        "LogisticsService" + slot,
                        NativeBuildBarRegistrar.GetSlotLabel(slot),
                        180f,
                        () => SwitchToDepotFor(captured, log),
                        log);
                }

                NativeBottomBarKit.RegisterToolHooks(Harmony, LogisticsToolId, subBar, null, log);
                _nativeLogisticsSubBar = subBar;
            }
            catch (Exception ex)
            {
                LogWarning($"[LogisticsNativeBar] install failed: {ex.Message}; build-bar fallback remains.");
            }
        }

        private static void SwitchToDepotFor(int slot, Action<string> log)
        {
            if (!NativeBuildBarRegistrar.IsSlotAllowed(slot))
            {
                if (Instance?._nativeLogisticsSubBar != null)
                    EraProgressionControls.ShowFeedback(Instance._nativeLogisticsSubBar, "Locked outside connection. " + EraProgressionControls.Describe(), log);
                return;
            }
            try
            {
                Type? toolType = AccessTools.TypeByName("ToolManager");
                object? tool = toolType == null ? null : AccessTools.Field(toolType, "_")?.GetValue(null);
                if (tool == null) return;
                AccessTools.Method(tool.GetType(), "SwitchTool", new[] { typeof(string) })
                    ?.Invoke(tool, new object[] { "Depot" });
            }
            catch (Exception ex)
            {
                log($"[LogisticsNativeBar] service {slot} switch failed: {ex.Message}");
            }
        }

        /// <summary>
        /// ADV-4: clean scene-unload lifecycle. Disposes the 256x256 TerrainBlobOverlay Texture2D via
        /// ClearScores() and resets the stale overlay-button flag so city reloads never leak textures
        /// or leave _buttonRegistered set when Overlays._ is rebuilt.
        /// </summary>
        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityEraProgression();
            _eraSettingsApplied = false;
            NativeOverlaysRegistrar.ClearScores();
            NativeOverlaysRegistrar.ResetButtonRegistration();
            CrossModBus.ClearCityEraLogistics();
            CrossModBus.ClearCityCivisWarfare();
            _lastEraLogistics = null;
            _lastWarfareImpact = WarfareCivicImpact.Zero;
            _lastCivisWarfare = CivisWarfareBusSnapshot.Neutral;
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(LogisticsMobilityMod).Assembly);
            ui.AddHeader($"{DisplayTitle} v{ModBuildInfo.Version} (git {sha})");
            ui.AddText($"Status: LOADED OK  |  {GateBridge.GetStatusLine()}");

            if (SafeHarmony != null)
            {
                ui.AddText(SafeHarmony.GetSummaryLine());
                IReadOnlyList<PatchRecord> records = SafeHarmony.GetRecords();
                for (int i = 0; i < records.Count; i++)
                {
                    PatchRecord r = records[i];
                    ui.AddText($"  [{(r.Applied ? "OK" : "SKIP")}] {r.TargetName} -> {r.StatusMessage}");
                }
            }

            ui.AddHeader("Construction & Build Bar");
            ui.AddToggle(
                "Enable Non-Monetary Construction Material Gate (Lumber / Concrete / Steel / Prefabs)",
                Settings.EnableNonMonetaryConstructionGate,
                v =>
                {
                    Settings.EnableNonMonetaryConstructionGate = v;
                    SyncGateSettings();
                    SGModSettings.Save(this, Settings);
                });
            ui.AddToggle(
                "Enable Native Build-Bar Custom Services (dynamic free slots)",
                Settings.EnableBuildBar,
                v =>
                {
                    Settings.EnableBuildBar = v;
                    SGModSettings.Save(this, Settings);
                });

            ui.AddHeader("Era Progression (DLC 1 Outside Connections & Construction)");
            ui.AddToggle(
                "Enable Era Progression (off = legacy Era4 behavior for existing saves)",
                Settings.EnableErasProgression,
                v =>
                {
                    Settings.EnableErasProgression = v;
                    _eraSettingsApplied = false;
                    if (!v) CrossModBus.PublishEraProgression(EraProgressionSnapshot.LegacyUnlocked);
                    RefreshEraState();
                    ApplyEraOutsideGate();
                    SGModSettings.Save(this, Settings);
                });
            ui.AddSlider(
                "Starting Era (0=Encampment, 1=Medieval, 2=EarlyIndustrial, 3=Mid20th, 4=Contemporary)",
                0f, 4f, Settings.StartingEra,
                v =>
                {
                    Settings.StartingEra = Math.Clamp((int)v, 0, 4);
                    _eraSettingsApplied = false;
                    RefreshEraState();
                    ApplyEraOutsideGate();
                    SGModSettings.Save(this, Settings);
                },
                wholeNumbers: true);
            ui.AddText($"Current Era: {CurrentEra}  |  Allowed Outside Modes: {GetAllowedOutsideModeSummary()}");
            ui.AddText("Cross-DLC: " + GetEraBadgeText());
            ui.AddText("Cross-DLC Impact: " + GetCrossDlcImpactSummary());
            ui.AddText("Civis Warfare: " + GetWarfareSummary());
        }

        /// <summary>
        /// Monthly/periodic (every 8 passes) zero-per-frame-allocation cross-DLC publication.
        /// Computes gate shortage telemetry and publishes an immutable bus snapshot + causal alert
        /// only while severe; clears both cleanly once the bottleneck resolves.
        /// </summary>
        private void PublishCrossDlcLogistics(long passTick)
        {
            int deferred = GateBridge.DeferredLotCount;
            int goods = 0;
            long deficit = 0L;
            foreach (KeyValuePair<int, ConstructionLotEntry> kv in Gate.Lots)
            {
                ConstructionLotEntry lot = kv.Value;
                if (lot.IsConstructed) continue;
                int lotGoods = 0;
                for (int g = 0; g < ConstructionMaterialsCatalog.RequiredGoods.Count; g++)
                {
                    long missing = lot.GetMissingUnits(ConstructionMaterialsCatalog.RequiredGoods[g]);
                    if (missing > 0L)
                    {
                        lotGoods++;
                        deficit += missing;
                    }
                }
                if (lotGoods > goods) goods = lotGoods;
            }

            ReadCivisWarfareForLogistics();

            ShortageCivicImpact impact = CrossDlcFeedbackEngine.ComputeShortageCivicImpact(
                deferred, goods, deficit, CurrentEra);
            var snapshot = new EraLogisticsBusSnapshot(
                CurrentEra, deferred, goods, deficit, impact.UnrestDeltaBp, impact.ApprovalDeltaBp,
                impact.Severity, impact.Headline, impact.Recommendation,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            CrossModBus.PublishEraLogistics(snapshot);
            _lastEraLogistics = snapshot;
            NativeOverlaysRegistrar.SetEraBadgeText(GetEraBadgeText());

            if (impact.Severity >= ShortageSeverity.Severe)
            {
                var alert = new CausalChain(
                    "LogisticsShortage",
                    impact.Headline,
                    impact.Severity == ShortageSeverity.Critical ? CausalSeverity.Critical : CausalSeverity.Warning,
                    $"Construction gate has {deferred} deferred lot(s) short {goods} material type(s) ({deficit} units).",
                    Array.AsReadOnly(new[] { "Material shortage", "Stalled construction", "Civic unrest" }),
                    impact.Recommendation,
                    Math.Clamp(impact.UnrestDeltaBp, 0, 10000));
                CrossModBus.PublishExternalCausalAlerts("LogisticsShortage", Array.AsReadOnly(new[] { alert }));
            }
            else
            {
                CrossModBus.ClearExternalCausalAlerts("LogisticsShortage");
            }
        }

        private string GetEraBadgeText()
        {
            int cap = Settings.EnableErasProgression
                ? EraProgressionEngine.GetMaxAllowedFloors(CurrentEra, SettlementLevel.Village, -1)
                : EraProgressionEngine.GetBackwardCompatibleMaxFloors(SettlementLevel.Village);
            return CrossDlcFeedbackEngine.FormatEraBadgeText(
                Settings.EnableErasProgression, CurrentEra, SettlementLevel.Village, cap,
                GateBridge.DeferredLotCount);
        }

        private string GetCrossDlcImpactSummary()
        {
            EraLogisticsBusSnapshot? snap = _lastEraLogistics ?? CrossModBus.GetEraLogisticsSnapshot();
            if (!snap.HasValue || snap.Value.Severity == ShortageSeverity.None)
            {
                return "No active cross-DLC shortage impact.";
            }
            return $"{snap.Value.Severity}: unrest {snap.Value.UnrestDeltaBp:+0;-0;0} bp, approval {snap.Value.ApprovalDeltaBp:+0;-0;0} bp";
        }
        /// <summary>
        /// Reads the Civis warfare bus on the periodic logistics tick. War mobilization adds a
        /// bounded supply draw to the logistics readout; Neutral/absent snapshots are strict no-ops.
        /// </summary>
        private void ReadCivisWarfareForLogistics()
        {
            CivisWarfareBusSnapshot snap = CrossModBus.GetCivisWarfareSnapshot();
            _lastCivisWarfare = snap;
            _lastWarfareImpact = CrossDlcFeedbackEngine.ComputeWarfareImpact(snap);
        }

        private string GetWarfareSummary()
        {
            CivisWarfareBusSnapshot snap = _lastCivisWarfare;
            if (snap.ActiveConflictSeverityBp == 0 && snap.SupplyDemandUnits == 0L)
            {
                return $"Neutral ({snap.DiplomacyState}); no supply impact.";
            }
            return $"{snap.DiplomacyState}: severity {snap.ActiveConflictSeverityBp} bp, " +
                   $"draw {_lastWarfareImpact.LogisticsSupplyDrawUnits} units, " +
                   $"unrest {_lastWarfareImpact.UnrestDeltaBp:+0;-0;0} bp";
        }

        private bool _eraSettingsApplied;
        private void RefreshEraState()
        {
            if (_eraSettingsApplied) return;
            _eraSettingsApplied = true;
            if (Settings.EnableErasProgression && CrossModBus.GetEraProgressionSnapshot().Mode == EraProgressionMode.LegacyUnlocked)
                CrossModBus.PublishEraProgression(new EraProgressionSnapshot(EraProgressionMode.EraCoupled,
                    EraProgressionEngine.ClampEra(Settings.StartingEra), SettlementLevel.Encampment));
        }

        /// <summary>
        /// Applies the era Outside Connections mode filter: when eras are enabled, disables any live POI
        /// whose mode is not unlocked in the current era. When disabled, all modes remain untouched so
        /// existing saves behave identically.
        /// </summary>
        private void ApplyEraOutsideGate()
        {
            if (CrossModBus.GetEraProgressionSnapshot().Mode == EraProgressionMode.LegacyUnlocked)
            {
                return;
            }

            foreach (OutsideConnectionPoi poi in Outside.Pois.Values)
            {
                if (!CrossModBus.GetEraProgressionSnapshot().IsOutsideModeAllowed(poi.Mode))
                {
                    Outside.SetPoiEnabled(poi.PoiId, false);
                }
            }
        }

        private string GetAllowedOutsideModeSummary()
        {
            IReadOnlyList<OutsideConnectionMode> modes = CrossModBus.GetEraProgressionSnapshot().UnlockedOutsideConnectionModes;
            return string.Join(", ", modes);
        }

        private void SyncGateSettings()
        {
            GateBridge.GateEnabled = Settings.EnableNonMonetaryConstructionGate;
        }

        private void OnPassCompletedForGate()
        {
            _passTick++;
            try
            {
                GateBridge.TryDispatchFromOutsideConnections(_passTick);
            if ((_passTick & 7L) == 0L)
            {
                PublishCrossDlcLogistics(_passTick);
            }
            }
            catch (Exception ex)
            {
                SafeHarmony?.ThrottledLogError("PassCompleted.GateDispatch", ex);
            }
        }

        private void OnLotBuiltForScores(LotUnit lot)
        {
            if (lot == null || lot.data == null)
            {
                return;
            }

            int service = lot.data.service;
            if (Services.LogicalSlotFor(service) >= 0)
            {
                Services.TrackPhysicalLot(lot.data.lotIndex, service);
                PublishScore(lot);
            }
        }

        private void OnLotRemovedForScores(LotUnit lot)
        {
            if (lot == null || lot.data == null)
            {
                return;
            }

            GateBridge.OnLotRemoved(lot.data.lotIndex);
            Services.CustomLotSlots.Remove(lot.data.lotIndex);
            NativeOverlaysRegistrar.RemoveLotScore(lot.data.lotIndex);
        }

        /// <summary>
        /// Read-only refresh of tracked custom lots. Never writes TrafficManager.allAgents.
        /// Score rule: Built = 100 (1 occupant unit), Constructing/Upgrading = 50, other states = 0.
        /// </summary>
        private void OnTrafficUpdatedForScores()
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return;
            }

            _lotIdBuffer.Clear();
            foreach (int k in Services.CustomLotSlots.Keys)
            {
                _lotIdBuffer.Add(k);
            }
            foreach (int lotIndex in _lotIdBuffer)
            {
                if (lotIndex < 0 || lotIndex >= lots.Length || lots[lotIndex] == null)
                {
                    Services.CustomLotSlots.Remove(lotIndex);
                    NativeOverlaysRegistrar.RemoveLotScore(lotIndex);
                    continue;
                }

                PublishScore(lots[lotIndex]);
            }
            if (NativeOverlaysRegistrar.IsLogisticsOverlayActive())
            {
                NativeOverlaysRegistrar.RefreshActiveVisualization();
            }
            NativeOverlaysRegistrar.RefreshCorridorLinesWithTraffic();
        }

        private static void PublishScore(LotUnit lot)
        {
            LotState state = lot.data.state;
            if (state == LotState.Built)
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 100f, 1);
            }
            else if (state == LotState.Constructing || state == LotState.Upgrading)
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 50f, 0);
            }
            else
            {
                NativeOverlaysRegistrar.SetLotScore(lot.data.lotIndex, 0f, 0);
            }
        }

        public override void OnSave(string folder)
        {
            try
            {
                CrossModBus.SaveCityEra(folder);
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, OutsideSaveFile), KeyedSaveCodec.EncodeBase64(Outside.SaveToBlock()));
                File.WriteAllText(Path.Combine(folder, GateSaveFile), KeyedSaveCodec.EncodeBase64(Gate.SaveToBlock()));
            }
            catch (Exception ex)
            {
                Log($"[Save] failed: {ex.Message}");
            }
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                if (CrossModBus.LoadCityEra(folder)) _eraSettingsApplied = true;
                string outsidePath = Path.Combine(folder, OutsideSaveFile);
                if (File.Exists(outsidePath))
                {
                    Outside.LoadFromBlock(KeyedSaveCodec.DecodeBase64(File.ReadAllText(outsidePath)));
                }

                string gatePath = Path.Combine(folder, GateSaveFile);
                if (File.Exists(gatePath))
                {
                    Gate.LoadFromBlock(KeyedSaveCodec.DecodeBase64(File.ReadAllText(gatePath)));
                }

                GateBridge.RebuildDeferredIndex();
                SyncGateSettings();
                RefreshEraState();
                ApplyEraOutsideGate();
            }
            catch (Exception ex)
            {
                Log($"[Load] failed: {ex.Message}");
            }
        }
    }
}
