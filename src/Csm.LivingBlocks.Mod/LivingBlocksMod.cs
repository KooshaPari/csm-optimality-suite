using System;
using System.Collections.Generic;
using Csm.LivingBlocks.Mod.HarmonyShims;
using Csm.LivingBlocks.Mod.NativeUI;
using Csm.LivingBlocks.Mod.UI;
using Csm.Optimality.Core.Determinism;
using Csm.Optimality.Core.CrossDlc;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.LivingBlocks;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Placemaker;
using Csm.Optimality.Shared;
using HarmonyLib;
using UnityEngine;

namespace Csm.LivingBlocks.Mod
{
    public sealed class DistrictMaturitySummary
    {
        public int LotCount { get; }
        public int AverageTierHundredths { get; }
        public int AverageCompositeBp { get; }
        public AmenityCategory WeakestCategory { get; }

        public DistrictMaturitySummary(
            int lotCount,
            int averageTierHundredths,
            int averageCompositeBp,
            AmenityCategory weakestCategory)
        {
            LotCount = lotCount;
            AverageTierHundredths = averageTierHundredths;
            AverageCompositeBp = averageCompositeBp;
            WeakestCategory = weakestCategory;
        }
    }

    /// <summary>
    /// Mod 3: CSM: District Placemaker &amp; Platter (re-architected from Living Blocks).
    /// Block-scale urbanism &amp; architectural style orchestration:
    /// - Whole-district procedural parcel subdivision over real SGModEdit road splines (7 platter presets)
    /// - Block Platter capture, rotation, and world-space stamping
    /// - Batch neighborhood Building Style (LotData.buildingSetID, colors, zoningMin/MaxFloors) painting
    /// - Read-only 5-category Neighborhood Maturity Index style/density gate
    /// - Live SGModDraw world overlays over SGModEdit.GroundHeight
    /// Hotkey: Ctrl+Shift+3.
    /// </summary>
    public sealed class LivingBlocksMod : SGCodeMod
    {
        public const string ModTitle = "CSM: District Placemaker & Platter";
        private const string SaveFileName = "placemaker.csmopt";
        private const string PlacemakerToolId = "CsmPlacemaker";
        private GameObject? _nativePlacemakerSubBar;

        private static readonly string[] PreferredCourtyardPropIds =
        {
            "eu_pocket_park_fountain",
            "eu_tram_plaza_kiosk",
            "ea_pocket_shrine_gate",
            "civic_market_hall"
        };

        public static LivingBlocksMod? Instance { get; private set; }

        public LivingBlocksSettings Settings { get; private set; } = new LivingBlocksSettings();
        public SafeHarmony? SafeHarmony { get; private set; }
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        /// <summary>Current effective era for DLC 3 floor-cap/style gate.</summary>
        public EraId CurrentEra => CrossModBus.GetEraProgressionSnapshot().ActiveEra;
        /// <summary>Current settlement level derived from district maturity and era metrics.</summary>
        public SettlementLevel CurrentSettlementLevel => CrossModBus.GetEraProgressionSnapshot().SettlementLevel;
        public GovernanceMaturityImpact LatestGovernanceImpact { get; private set; }

        public DistrictPlacemakerEngine Engine { get; } = new DistrictPlacemakerEngine();
        public PlacemakerState State { get; private set; } = new PlacemakerState();
        public PlatterPreset ActivePreset { get; private set; } = PlatterPresetCatalog.GetDefault(PlatterPresetKind.EuropeanPerimeterBlock);

        public DistrictSubdivisionResult? LatestSubdivisionPreview { get; private set; }
        public DistrictSubdivisionResult? LatestStampPreview { get; private set; }
        public DistrictMaturitySummary LatestMaturitySummary { get; private set; } =
            new DistrictMaturitySummary(0, 100, 0, AmenityCategory.DailyNeeds);

        public string SelectedTemplateId { get; set; } = string.Empty;
        public int StampRotationDeg { get; set; }
        public bool IsPaintingDistrict { get; private set; }

        private readonly List<IntPoint2> _draftPolygon = new List<IntPoint2>();
        private SGModKey? _rebindableKey;
        private LivingBlocksUI? _ui;
        private readonly NativeZoningRegistrar _nativeZoning = new NativeZoningRegistrar();
        private NativeZoningAction[]? _nativeStyleActions;
        private SGModDraw? _overlayDraw;
        private GameObject? _runnerHost;
        private LivingBlocksSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private readonly PersistentNeighborhoodMaturity _maturity = new PersistentNeighborhoodMaturity();
        private ulong _subdivisionCounter = 1UL;

        public int DraftVertexCount => _draftPolygon.Count;
        public IReadOnlyList<IntPoint2> DraftPolygon => _draftPolygon;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<LivingBlocksSettings>(this) ?? new LivingBlocksSettings();
            Settings.MaxSlopePercent = Math.Clamp(Settings.MaxSlopePercent, 5, 60);
            RefreshEraState();
            Settings.SelectedPresetIndex = Math.Clamp(Settings.SelectedPresetIndex, 0, PlatterPresetCatalog.All.Count - 1);
            ActivePreset = PlatterPresetCatalog.GetDefault((PlatterPresetKind)Settings.SelectedPresetIndex);
            StampRotationDeg = IntMath.NormalizeDegrees(Settings.DefaultStampRotationDeg);

            SafeHarmony = new SafeHarmony(this);
            LivingBlocksPatches.RegisterAll(this, SafeHarmony);
            NativeZoningRegistrar.Bind(HandleNativeZoningAction, msg => Log(msg));
            Playset = PlaysetDetector.Detect();

            _rebindableKey = SGModAPI.RegisterKey(this, "placemaker_toggle", "District Placemaker & Platter Window", KeyCode.None);

            if (!_eventsSubscribed)
            {
                SGModAPI.LotBuilt += OnLotBuilt;
                SGModAPI.RoadNetworkChanged += OnRoadNetworkChanged;
                SGModAPI.MonthStarted += OnMonthStarted;
                _eventsSubscribed = true;
            }

            string sha = ModBuildInfo.ResolveGitSha(typeof(LivingBlocksMod).Assembly);
            Log($"{ModTitle} v{ModBuildInfo.Version} ({sha}) loaded. {SafeHarmony.GetSummaryLine()}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            State = new PlacemakerState();
            _maturity.Clear();
            LatestSubdivisionPreview = null;
            LatestStampPreview = null;
            _draftPolygon.Clear();
            IsPaintingDistrict = false;
            SelectedTemplateId = string.Empty;
            CrossModBus.ClearCityLivingBlocks();
            CrossModBus.ClearCityStatecraftGovernance();
            LatestGovernanceImpact = default;

            DisposeSceneResources();

            _overlayDraw = new SGModDraw
            {
                visible = Settings.ShowWorldOverlays
            };

            _ui = new LivingBlocksUI(this);
            _runnerHost = new GameObject("CsmPlacemakerSceneRunner");
            _runner = _runnerHost.AddComponent<LivingBlocksSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.20f, 0.72f, 0.54f, 1f),
                new Color(0.94f, 0.88f, 0.44f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, $"{ModTitle} (Ctrl+Shift+3)", OpenNativeOrFallback);

            // DLC 3 native InfoView 'CsmDistrictStyle' (Indicator 102) + native zoning bar.
            // Each registration is defensive: missing game members degrade gracefully.
            DistrictOverlayRegistrar.ClearAllScoresAndScene();
            DistrictOverlayRegistrar.TryRegisterOverlayButton(msg => Log(msg));
            try
            {
                _nativeZoning.TryRegister();
            }
            catch (Exception ex)
            {
                LogWarning($"[Placemaker] Native zoning bar registration skipped: {ex.Message}");
            }

            int styleCount = DiscoverBuildingStyleIds().Count;
            _nativeStyleActions = styleCount > 0 ? new NativeZoningAction[styleCount] : null;
            RefreshDistrictStyleOverlay();
            TryInstallNativePlacemakerBar(icon);
        }

        /// <summary>
        /// Installs a native bottom-bar entry and placemaker sub-bar. If native UI resolution fails,
        /// the existing SGModUIResources window remains the fallback surface (no floating IMGUI panel
        /// is installed as primary).
        /// </summary>
        private void TryInstallNativePlacemakerBar(Sprite icon)
        {
            try
            {
                if (_nativePlacemakerSubBar != null) return;
                Action<string> log = msg => Log(msg);
                if (!NativeBottomBarKit.InstallBottomBarButton(
                        PlacemakerToolId, icon, "District Placemaker", log, slot: 2))
                {
                    log("[PlacemakerNativeBar] native bottom-bar unavailable; settings window fallback stays active.");
                    return;
                }

                GameObject? subBar = NativeBottomBarKit.CreateSubBar("CsmPlacemakerBar", log);
                if (subBar == null) return;
                EraProgressionControls.Install(subBar.transform, log);
                AddNativeAction(subBar.transform, "DrawDistrict", "Draw District Polygon", NativeZoningAction.DistrictPolygonBrush, log);
                AddNativeAction(subBar.transform, "StampPlatter", "Stamp Block Platter", NativeZoningAction.StampBlockPlatter, log);
                AddNativeAction(subBar.transform, "Rotate15", "Rotate 15 Degrees", NativeZoningAction.RotatePlatter15, log);
                AddNativeAction(subBar.transform, "StyleAmerican", "Style: American", NativeZoningAction.StyleAmerican, log);
                AddNativeAction(subBar.transform, "StyleEuropean", "Style: European", NativeZoningAction.StyleEuropean, log);
                AddNativeAction(subBar.transform, "StyleEastAsian", "Style: East Asian", NativeZoningAction.StyleEastAsian, log);
                AddNativeAction(subBar.transform, "MaturityGate", "Maturity Gate", NativeZoningAction.StyleMaturityGate, log);

                NativeBottomBarKit.RegisterToolHooks(Harmony, PlacemakerToolId, subBar, null, log);
                _nativePlacemakerSubBar = subBar;
            }
            catch (Exception ex)
            {
                LogWarning($"[PlacemakerNativeBar] install failed: {ex.Message}; settings window fallback remains.");
            }
        }

        private void AddNativeAction(Transform parent, string name, string label, NativeZoningAction action, Action<string> log)
        {
            NativeZoningAction captured = action;
            NativeBottomBarKit.AddClonedButton(
                parent, name, label, 190f, () => HandleNativeZoningAction(captured), log);
        }

        /// <summary>Primary click path: switch to the native tool; fall back to the settings window.</summary>
        private void OpenNativeOrFallback()
        {
            if (_nativePlacemakerSubBar != null)
            {
                try
                {
                    Type? toolType = AccessTools.TypeByName("ToolManager");
                    object? tool = toolType == null ? null : AccessTools.Field(toolType, "_")?.GetValue(null);
                    if (tool != null)
                    {
                        AccessTools.Method(tool.GetType(), "SwitchTool", new[] { typeof(string) })
                            ?.Invoke(tool, new object[] { PlacemakerToolId });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    LogWarning($"[PlacemakerNativeBar] switch failed: {ex.Message}; opening fallback window.");
                }
            }

            ToggleWindow();
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                if (CrossModBus.LoadCityEra(folder)) _eraSettingsApplied = true;
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    State.LoadFromBlock(block, SaveReadMode.LenientProduction);
                    _maturity.LoadFromBlock(block, CrossModBus.GetEraProgressionSnapshot());
                    if (State.SavedTemplates.Count > 0 && string.IsNullOrEmpty(SelectedTemplateId))
                    {
                        SelectedTemplateId = State.SavedTemplates[0].Id;
                    }
                    Log($"Loaded Placemaker save ({State.DistrictPlans.Count} district plans, {State.SavedTemplates.Count} platter templates, {State.StyleRules.Count} style rules).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Placemaker save data (falling back to fresh state): {ex.Message}");
                State = new PlacemakerState();
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            RefreshEraState();
            Playset = PlaysetDetector.Detect();
            RefreshDistrictMaturitySummary(_draftPolygon);
            RefreshEraState();
            RedrawOverlays();
            _ui?.RefreshIfOpen();
            Log($"City ready (loadedFromSave={loadedFromSave}, {ModBuildInfo.FormatMapSummary(MapInfo)}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                CrossModBus.SaveCityEra(folder);
                KeyedSaveBlock block = State.SaveToBlock();
                _maturity.SaveToBlock(block);
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Placemaker data: {ex.Message}");
            }
        }

        public override void OnSceneUnloading()
        {
            CrossModBus.ClearCityEraProgression();
            _eraSettingsApplied = false;
            _maturity.Clear();
            CrossModBus.ClearCityLivingBlocks();
            CrossModBus.ClearCityStatecraftGovernance();
            LatestGovernanceImpact = default;
            DistrictOverlayRegistrar.ClearAllScoresAndScene();
            DistrictOverlayRegistrar.DisposeTextures();
            NativeZoningRegistrar.Unbind();
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(LivingBlocksMod).Assembly);
            ui.AddHeader($"{ModTitle} v{ModBuildInfo.Version} (git {sha}) — Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+3  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (Yields single-lot edits to Plots Plus+ & R&D to Research Tree): {Playset.SummaryLine}");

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

            ui.AddHeader("Placemaker & Platter Options");
            ui.AddToggle("Render SGModDraw World Previews (Parcels, Courtyards, Style Zones)", Settings.ShowWorldOverlays, v =>
            {
                Settings.ShowWorldOverlays = v;
                SGModSettings.Save(this, Settings);
                RedrawOverlays();
            });
            ui.AddToggle("Auto-Apply Neighborhood Style Rules to Newly Grown Lots", Settings.AutoApplyStyleRulesOnLotBuilt, v =>
            {
                Settings.AutoApplyStyleRulesOnLotBuilt = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Read-Only Neighborhood Maturity Gate (Caps >8-floor towers below Tier 3)", Settings.EnableMaturityStyleGate, v =>
            {
                Settings.EnableMaturityStyleGate = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Sample Real Terrain Slope & Water Checks During Subdivision", Settings.SampleTerrainSlope, v =>
            {
                Settings.SampleTerrainSlope = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddToggle("Stamp Courtyard Focal Props on Plan Commit (when plaza props loaded)", Settings.StampCourtyardPropsOnCommit, v =>
            {
                Settings.StampCourtyardPropsOnCommit = v;
                SGModSettings.Save(this, Settings);
            });
            ui.AddSlider("Max Buildable Slope (%)", 5f, 45f, Settings.MaxSlopePercent, v =>
            {
                Settings.MaxSlopePercent = Math.Clamp(Mathf.RoundToInt(v), 5, 45);
                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);

            ui.AddHeader("Era Progression (DLC 3 Floor Cap & Style Gate)");
            ui.AddToggle(
                "Enable Era/Settlement-Level Floor Cap (off = legacy maturity-only cap)",
                Settings.EnableErasProgression,
                v =>
                {
                    Settings.EnableErasProgression = v;
                    _eraSettingsApplied = false;
                    if (!v) CrossModBus.PublishEraProgression(EraProgressionSnapshot.LegacyUnlocked);
                    RefreshEraState();
                    SGModSettings.Save(this, Settings);
                });
            ui.AddSlider(
                "Starting Era (0=Encampment, 1=Medieval, 2=EarlyIndustrial, 3=Mid20th, 4=Contemporary)",
                0f, 4f, Settings.StartingEra,
                v =>
                {
                    Settings.StartingEra = Math.Clamp(Mathf.RoundToInt(v), 0, 4);
                    _eraSettingsApplied = false;
                    RefreshEraState();
                    SGModSettings.Save(this, Settings);
                },
                wholeNumbers: true);
            ui.AddText($"Current Era: {CurrentEra}  |  Settlement Level: {CurrentSettlementLevel}");
            ui.AddText("Cross-DLC: " + GetCrossDlcEraBadgeText());
            ui.AddText("Cross-DLC Governance: " + GetCrossDlcGovernanceSummary());
        }

        /// <summary>
        /// DLC 2 -&gt; DLC 3 closed loop: reads the shared governance snapshot and applies bounded
        /// maturity growth pressure. High-unrest throttles fast upzoning; stable civic life grants
        /// a small growth bonus. Default/no-bus state leaves all existing behavior unchanged.
        /// </summary>
        private void ApplyCrossDlcGovernanceGrowth()
        {
            StatecraftGovernanceBusSnapshot? snap = CrossModBus.GetStatecraftGovernanceSnapshot();
            if (!snap.HasValue)
            {
                LatestGovernanceImpact = default;
                return;
            }

            StatecraftGovernanceBusSnapshot gov = snap.Value;
            GovernanceMaturityImpact impact = CrossDlcFeedbackEngine.ComputeGovernanceMaturityImpact(
                gov.ApprovalBp, gov.UnrestScoreBp, gov.ActiveEra);
            LatestGovernanceImpact = impact;
        }

        private string GetCrossDlcEraBadgeText()
        {
            int cap = Settings.EnableErasProgression
                ? EraProgressionEngine.GetMaxAllowedFloors(CurrentEra, CurrentSettlementLevel, CurrentMaturityTier())
                : EraProgressionEngine.GetBackwardCompatibleMaxFloors(CurrentSettlementLevel);
            return CrossDlcFeedbackEngine.FormatEraBadgeText(
                Settings.EnableErasProgression, CurrentEra, CurrentSettlementLevel, cap, 0);
        }

        private string GetCrossDlcGovernanceSummary()
        {
            StatecraftGovernanceBusSnapshot? gov = CrossModBus.GetStatecraftGovernanceSnapshot();
            if (!gov.HasValue)
            {
                return "No governance link (standalone).";
            }
            string throttle = LatestGovernanceImpact.HighUnrestGrowthThrottle ? "throttled" : "normal";
            return $"approval {gov.Value.ApprovalBp / 100.0:F0}%, unrest {gov.Value.UnrestScoreBp / 100.0:F0}% | growth {throttle} ({LatestGovernanceImpact.MaturityPressureBp:+0;-0;0} bp)";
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

        /// <summary>Maturity tier used for era floor-cap intersection (-1 = unknown/no cap).</summary>
        private int CurrentMaturityTier()
        {
            if (LatestMaturitySummary.LotCount <= 0)
            {
                return -1;
            }
            int tier = LatestMaturitySummary.AverageTierHundredths / 100;
            return Math.Clamp(tier, 0, 4);
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        public void SelectPreset(PlatterPresetKind kind)
        {
            ActivePreset = PlatterPresetCatalog.GetDefault(kind);
            Settings.SelectedPresetIndex = (int)kind;
            SGModSettings.Save(this, Settings);
            if (_draftPolygon.Count >= 3)
            {
                PreviewCurrentDistrict();
            }
            else
            {
                _ui?.RefreshIfOpen();
            }
        }

        public void StartDistrictPainting()
        {
            _draftPolygon.Clear();
            LatestSubdivisionPreview = null;
            IsPaintingDistrict = true;
            SGModAPI.Notify("[Placemaker] District Painter active: Left-click terrain for 3+ corners, Right-click to preview subdivision.", 5f);
            RedrawOverlays();
            _ui?.RefreshIfOpen();
        }

        public void CancelDistrictPainting()
        {
            IsPaintingDistrict = false;
            _draftPolygon.Clear();
            LatestSubdivisionPreview = null;
            RedrawOverlays();
            _ui?.RefreshIfOpen();
        }

        public void AddDraftVertex(Vector3 worldPos)
        {
            if (!IsPaintingDistrict)
            {
                return;
            }

            _draftPolygon.Add(ToIntPoint(worldPos));
            RedrawOverlays();
            _ui?.RefreshIfOpen();
        }

        public void CreateQuickBlockAtCamera(int halfSizeM = 110)
        {
            Vector3 center = GetCameraLookTarget();
            int half = Math.Clamp(halfSizeM, 40, 400);
            long cxM = (long)Math.Round(center.x);
            long czM = (long)Math.Round(center.z);

            _draftPolygon.Clear();
            _draftPolygon.Add(IntPoint2.FromMeters(cxM - half, czM - half));
            _draftPolygon.Add(IntPoint2.FromMeters(cxM + half, czM - half));
            _draftPolygon.Add(IntPoint2.FromMeters(cxM + half, czM + half));
            _draftPolygon.Add(IntPoint2.FromMeters(cxM - half, czM + half));
            IsPaintingDistrict = false;

            PreviewCurrentDistrict();
        }

        public DistrictSubdivisionResult? PreviewCurrentDistrict()
        {
            if (_draftPolygon.Count < 3)
            {
                SGModAPI.Notify("[Placemaker] Paint at least 3 corners (or click Quick Block @ Camera) first.", 4f);
                return null;
            }

            IsPaintingDistrict = false;
            PlacemakerGeometry.ComputeBounds(_draftPolygon, out long minXCm, out long maxXCm, out long minZCm, out long maxZCm);
            int minChordM = Math.Max(36, ActivePreset.MaxFrontageM + 10);
            List<IntSegment2> roads = SampleRoadSegmentsAroundBounds(minXCm, maxXCm, minZCm, maxZCm, minChordM);

            ulong seed = unchecked(0x504C4143454D4B52UL ^ (_subdivisionCounter++ * 0x9E3779B97F4A7C15UL));
            LatestSubdivisionPreview = Engine.SubdivideDistrict(
                _draftPolygon,
                roads,
                ActivePreset,
                seed,
                CheckSiteSuitability);

            RefreshDistrictMaturitySummary(_draftPolygon);
            RedrawOverlays();
            _ui?.RefreshIfOpen();
            return LatestSubdivisionPreview;
        }

        public bool CommitLatestPreview(string? planName, out string message)
        {
            if (LatestSubdivisionPreview == null || LatestSubdivisionPreview.Summary.TotalParcels == 0)
            {
                if (_draftPolygon.Count >= 3)
                {
                    PreviewCurrentDistrict();
                }

                if (LatestSubdivisionPreview == null || LatestSubdivisionPreview.Summary.TotalParcels == 0)
                {
                    message = "No viable parcels in current district preview.";
                    SGModAPI.Notify($"[Placemaker] {message}", 4f);
                    return false;
                }
            }

            DistrictSubdivisionResult preview = LatestSubdivisionPreview;
            string cleanName = string.IsNullOrWhiteSpace(planName)
                ? $"{ActivePreset.Name} #{State.DistrictPlans.Count + 1}"
                : planName.Trim();
            string planId = "plan_" + Guid.NewGuid().ToString("N").Substring(0, 8);

            var plan = new SavedDistrictPlan(
                planId: planId,
                name: cleanName,
                presetKind: preview.PresetKind,
                buildingStyleId: ActivePreset.BuildingStyleTag,
                colorPaletteIndex: ActivePreset.ColorPaletteIndex,
                committedParcelCount: preview.Summary.TotalParcels,
                committedCourtyardCount: preview.Summary.CourtyardCount,
                estimatedResidents: preview.Summary.EstimatedResidents,
                estimatedJobs: preview.Summary.EstimatedJobs,
                greenSpaceRatioBp: preview.Summary.GreenSpaceRatioBp,
                districtPolygon: preview.DistrictPolygon);

            State.AddOrReplaceDistrictPlan(plan);
            State.TotalCommittedDistricts++;

            int stampedProps = 0;
            if (Settings.StampCourtyardPropsOnCommit && preview.OpenSpaces.Count > 0)
            {
                stampedProps = TryStampCourtyardProps(preview.OpenSpaces);
                State.TotalStampedProps += stampedProps;
            }

            int styledLots = 0;
            if (!string.IsNullOrWhiteSpace(ActivePreset.BuildingStyleTag) || ActivePreset.ColorPaletteIndex >= 0)
            {
                var autoRule = new NeighborhoodStyleRule(
                    ruleId: "rule_" + planId,
                    name: cleanName + " Style",
                    buildingStyleId: ActivePreset.BuildingStyleTag,
                    colorPaletteIndex: ActivePreset.ColorPaletteIndex,
                    colorSwatchIndex: -1,
                    minFloors: ActivePreset.MinFloors,
                    maxFloors: ActivePreset.MaxFloors,
                    applyToLowWealth: true,
                    applyToMidWealth: true,
                    applyToHighWealth: true,
                    applyToResidential: true,
                    applyToCommercial: true,
                    applyToOffice: true,
                    applyToIndustrial: true,
                    districtPolygon: preview.DistrictPolygon);

                State.AddOrReplaceStyleRule(autoRule);
                ApplyStyleRuleToLiveLots(autoRule, out styledLots, out _);
            }

            RedrawOverlays();
            _ui?.RefreshIfOpen();
            message = $"Committed '{cleanName}': {preview.Summary.TotalParcels} parcels, {preview.Summary.CourtyardCount} courtyards, {styledLots} lots styled, {stampedProps} props stamped.";
            SGModAPI.Notify($"[Placemaker] {message}", 5f);
            return true;
        }

        public PlatterTemplate? CapturePlatterFromRegion(string? templateName, bool useCurrentDistrictOrCameraRadius)
        {
            List<LiveLotRecord> allLots = CollectLiveLotRecords();
            if (allLots.Count == 0)
            {
                SGModAPI.Notify("[Placemaker] No built or zoned lots available to capture.", 4f);
                return null;
            }

            IReadOnlyList<IntPoint2> region;
            if (useCurrentDistrictOrCameraRadius && _draftPolygon.Count >= 3)
            {
                region = _draftPolygon;
            }
            else
            {
                Vector3 center = GetCameraLookTarget();
                long cxM = (long)Math.Round(center.x);
                long czM = (long)Math.Round(center.z);
                const long halfM = 90L;
                region = new IntPoint2[]
                {
                    IntPoint2.FromMeters(cxM - halfM, czM - halfM),
                    IntPoint2.FromMeters(cxM + halfM, czM - halfM),
                    IntPoint2.FromMeters(cxM + halfM, czM + halfM),
                    IntPoint2.FromMeters(cxM - halfM, czM + halfM)
                };
            }

            string id = "tpl_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string cleanName = string.IsNullOrWhiteSpace(templateName)
                ? $"Block Platter #{State.SavedTemplates.Count + 1}"
                : templateName.Trim();

            PlatterTemplate captured = Engine.CapturePlatterTemplate(id, cleanName, region, allLots);
            if (captured.Lots.Count == 0)
            {
                SGModAPI.Notify("[Placemaker] No lots found inside the capture region.", 4f);
                return null;
            }

            State.AddOrReplaceTemplate(captured);
            SelectedTemplateId = captured.Id;
            _ui?.RefreshIfOpen();
            SGModAPI.Notify($"[Placemaker] Captured platter '{captured.Name}' ({captured.Lots.Count} lots, {captured.BoundingWidthM}x{captured.BoundingDepthM}m).", 4.5f);
            return captured;
        }

        public DistrictSubdivisionResult? PreviewTemplateStampAtCamera()
        {
            PlatterTemplate? tpl = GetSelectedTemplate();
            if (tpl == null)
            {
                SGModAPI.Notify("[Placemaker] Select or capture a Platter Template first.", 4f);
                return null;
            }

            Vector3 center = GetCameraLookTarget();
            IntPoint2 origin = ToIntPoint(center);
            LatestStampPreview = Engine.StampPlatterTemplate(tpl, origin, StampRotationDeg, CheckSiteSuitability);
            RedrawOverlays();
            _ui?.RefreshIfOpen();
            return LatestStampPreview;
        }

        public bool CommitLatestStamp(out string message)
        {
            PlatterTemplate? tpl = GetSelectedTemplate();
            if (tpl == null)
            {
                message = "No platter template selected.";
                return false;
            }

            if (LatestStampPreview == null)
            {
                PreviewTemplateStampAtCamera();
            }

            if (LatestStampPreview == null || LatestStampPreview.Parcels.Count == 0)
            {
                message = "No viable parcels in stamped platter preview.";
                SGModAPI.Notify($"[Placemaker] {message}", 4f);
                return false;
            }

            DistrictSubdivisionResult stamp = LatestStampPreview;
            string planId = "stamp_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var plan = new SavedDistrictPlan(
                planId: planId,
                name: $"{tpl.Name} ({StampRotationDeg} deg)",
                presetKind: PlatterPresetKind.CustomPlatter,
                buildingStyleId: tpl.Lots.Count > 0 ? tpl.Lots[0].BuildingStyleId : string.Empty,
                colorPaletteIndex: tpl.Lots.Count > 0 ? tpl.Lots[0].ColorPaletteIndex : -1,
                committedParcelCount: stamp.Summary.TotalParcels,
                committedCourtyardCount: stamp.Summary.CourtyardCount,
                estimatedResidents: stamp.Summary.EstimatedResidents,
                estimatedJobs: stamp.Summary.EstimatedJobs,
                greenSpaceRatioBp: stamp.Summary.GreenSpaceRatioBp,
                districtPolygon: stamp.DistrictPolygon);

            State.AddOrReplaceDistrictPlan(plan);
            State.TotalCommittedDistricts++;

            // Apply blueprint styles/heights to any live lots overlapping the stamped footprint.
            int styled = ApplyStampFootprintsToLiveLots(stamp.Parcels);
            RedrawOverlays();
            _ui?.RefreshIfOpen();

            message = $"Stamped '{tpl.Name}' at {StampRotationDeg} deg: {stamp.Summary.TotalParcels} parcels planned, {styled} overlapping lots styled.";
            SGModAPI.Notify($"[Placemaker] {message}", 4.5f);
            return true;
        }

        public bool ApplyBatchStyleRule(
            NeighborhoodStyleRule rule,
            bool savePersistentRule,
            out int updatedCount,
            out string message)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));

            if (savePersistentRule)
            {
                State.AddOrReplaceStyleRule(rule);
            }

            ApplyStyleRuleToLiveLots(rule, out updatedCount, out bool maturityCapped);
            RedrawOverlays();
            _ui?.RefreshIfOpen();

            string capNote = maturityCapped ? " (Maturity Gate capped high-rises at 8F; district < Tier 3)" : string.Empty;
            message = $"Applied style rule '{rule.Name}' to {updatedCount} matching lot(s){capNote}.";
            SGModAPI.Notify($"[Placemaker] {message}", 4.5f);
            return true;
        }

        public bool TryApplyMatchingStyleRuleToLot(LotUnit lu, bool callUpdateLot)
        {
            if (lu == null || lu.data == null)
            {
                return false;
            }

            if (!TryMapEstateCode((EstateType)lu.data.estate, out ParcelEstateCode code))
            {
                return false;
            }

            IntPoint2 center = ToIntPoint(lu.data.center);
            NeighborhoodStyleRule? rule = State.FindMatchingRuleForLot(code, center);
            if (rule == null)
            {
                return false;
            }

            int swatch = rule.ColorSwatchIndex >= 0
                ? rule.ColorSwatchIndex
                : (int)(SplitMix64.Create(0x9E3779B97F4A7C15UL, 0x504C4143454D4B52UL, 0L, lu.data.lotIndex).NextUInt64() % 8UL);

            byte minF = rule.MinFloors > 0 ? rule.MinFloors : lu.data.zoningMinFloors;
            byte maxF = rule.MaxFloors > 0 ? Math.Max(minF, rule.MaxFloors) : Math.Max(minF, lu.data.zoningMaxFloors);
            if (Settings.EnableMaturityStyleGate && maxF > 8 && LatestMaturitySummary.LotCount > 0 && LatestMaturitySummary.AverageTierHundredths < 300)
            {
                maxF = Math.Max(minF, (byte)8);
            }
            if (CrossModBus.GetEraProgressionSnapshot().Mode == EraProgressionMode.EraCoupled)
            {
                int eraCap = CrossModBus.GetEraProgressionSnapshot().GetMaxAllowedFloors(CurrentMaturityTier());
                maxF = (byte)Math.Max(minF, Math.Min((int)maxF, eraCap));
            }

            var assignment = new LotStyleAssignment(
                lu.data.lotIndex,
                rule.BuildingStyleId,
                rule.ColorPaletteIndex,
                swatch,
                minF,
                maxF);

            return ApplyAssignmentToLotUnit(lu, assignment, callUpdateLot);
        }

        public List<string> DiscoverBuildingStyleIds()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string> { string.Empty }; // Empty string = Vanilla Default
            seen.Add(string.Empty);

            void TryAdd(string? id)
            {
                if (string.IsNullOrWhiteSpace(id)) return;
                string trimmed = id!.Trim();
                if (seen.Add(trimmed))
                {
                    list.Add(trimmed);
                }
            }

            // 1. Live BuildingSets loaded in Assets (vanilla + Workshop style packs)
            try
            {
                Assets? assets = UnityEngine.Object.FindObjectOfType<Assets>();
                if (assets != null && assets.allBuildingSets != null)
                {
                    for (int i = 0; i < assets.allBuildingSets.Length; i++)
                    {
                        BuildingSets bs = assets.allBuildingSets[i];
                        if (bs == null) continue;
                        TryAdd(SGModBuilding.FamilyKey(bs));
                        for (int k = 0; k < 16; k++)
                        {
                            string? id = SGModBuilding.GetID(bs, k);
                            if (string.IsNullOrWhiteSpace(id))
                            {
                                break;
                            }
                            TryAdd(id);
                        }
                    }
                }
            }
            catch
            {
                // Ignore if scene Assets singleton is unavailable.
            }

            // 2. Existing lots in city
            try
            {
                LotUnit[]? lots = LotManager.lots;
                if (lots != null)
                {
                    int limit = GetLotLimit(lots);
                    for (int i = 0; i < limit; i++)
                    {
                        LotUnit? lu = lots[i];
                        if (lu?.data != null)
                        {
                            TryAdd(lu.data.buildingSetID);
                        }
                    }
                }
            }
            catch
            {
                // Ignore scan errors.
            }

            // 3. Suite preset tags & saved rules
            IReadOnlyList<PlatterPreset> presets = PlatterPresetCatalog.All;
            for (int i = 0; i < presets.Count; i++)
            {
                TryAdd(presets[i].BuildingStyleTag);
            }

            for (int i = 0; i < State.StyleRules.Count; i++)
            {
                TryAdd(State.StyleRules[i].BuildingStyleId);
            }

            if (list.Count > 2)
            {
                list.Sort(1, list.Count - 1, StringComparer.OrdinalIgnoreCase);
            }

            return list;
        }

        public DistrictMaturitySummary RefreshDistrictMaturitySummary(IReadOnlyList<IntPoint2>? districtPolygon)
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                LatestMaturitySummary = new DistrictMaturitySummary(0, 100, 0, AmenityCategory.DailyNeeds);
                return LatestMaturitySummary;
            }

            IntPoint2[] poly = districtPolygon != null && districtPolygon.Count >= 3
                ? PlacemakerGeometry.NormalizePolygonCcw(districtPolygon)
                : Array.Empty<IntPoint2>();

            int limit = GetLotLimit(lots);
            int count = 0;
            long tierSum = 0L;
            long compSum = 0L;
            long[] catSums = new long[5];

            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu == null || lu.data == null || !IsBuiltOrUpgradingLot(lu))
                {
                    continue;
                }

                if (poly.Length >= 3 && !PlacemakerGeometry.PointInPolygon(ToIntPoint(lu.data.center), poly))
                {
                    continue;
                }

                MaturityEvaluationResult eval = EvaluateReadOnlyMaturity(lu);
                count++;
                tierSum += CrossModBus.GetEraProgressionSnapshot().CapDistrictMaturityTier(eval.CurrentTier);
                EraProgressionControls.ObservedMaturityTier = (int)Math.Max(1L, tierSum / count);
                compSum += eval.CompositeDesirabilityBp;
                catSums[0] += eval.EffectiveAmenities.DailyNeedsBp;
                catSums[1] += eval.EffectiveAmenities.MobilityBp;
                catSums[2] += eval.EffectiveAmenities.CivicHealthBp;
                catSums[3] += eval.EffectiveAmenities.CultureThirdPlacesBp;
                catSums[4] += eval.EffectiveAmenities.EnvironmentalQualityBp;
            }

            if (count == 0)
            {
                LatestMaturitySummary = new DistrictMaturitySummary(0, 100, 0, AmenityCategory.DailyNeeds);
                return LatestMaturitySummary;
            }

            int weakestIdx = 0;
            for (int c = 1; c < 5; c++)
            {
                if (catSums[c] < catSums[weakestIdx])
                {
                    weakestIdx = c;
                }
            }

            LatestMaturitySummary = new DistrictMaturitySummary(
                lotCount: count,
                averageTierHundredths: (int)((tierSum * 100L) / count),
                averageCompositeBp: (int)(compSum / count),
                weakestCategory: (AmenityCategory)weakestIdx);
            ApplyCrossDlcGovernanceGrowth();
            return LatestMaturitySummary;
        }

        public PlatterTemplate? GetSelectedTemplate()
        {
            for (int i = 0; i < State.SavedTemplates.Count; i++)
            {
                if (string.Equals(State.SavedTemplates[i].Id, SelectedTemplateId, StringComparison.OrdinalIgnoreCase))
                {
                    return State.SavedTemplates[i];
                }
            }

            return State.SavedTemplates.Count > 0 ? State.SavedTemplates[0] : null;
        }

        public void DeleteTemplate(string templateId)
        {
            if (State.RemoveTemplate(templateId))
            {
                if (string.Equals(SelectedTemplateId, templateId, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedTemplateId = State.SavedTemplates.Count > 0 ? State.SavedTemplates[0].Id : string.Empty;
                }
                _ui?.RefreshIfOpen();
            }
        }

        public void DeleteStyleRule(string ruleId)
        {
            if (State.RemoveStyleRule(ruleId))
            {
                RedrawOverlays();
                _ui?.RefreshIfOpen();
            }
        }

        public void DeleteDistrictPlan(string planId)
        {
            if (State.RemoveDistrictPlan(planId))
            {
                RedrawOverlays();
                _ui?.RefreshIfOpen();
            }
        }

        public void RedrawOverlays()
        {
            if (_overlayDraw == null)
            {
                return;
            }

            _overlayDraw.Clear();
            _overlayDraw.visible = Settings.ShowWorldOverlays || IsPaintingDistrict;
            if (!_overlayDraw.visible)
            {
                return;
            }

            // 1. Committed District Plans
            for (int i = 0; i < State.DistrictPlans.Count; i++)
            {
                SavedDistrictPlan plan = State.DistrictPlans[i];
                DrawPolygon(_overlayDraw, plan.DistrictPolygon, new Color(0.24f, 0.78f, 0.88f, 0.88f), 3.2f, 1.2f, plan.Name);
            }

            // 2. Active Neighborhood Style Rules
            for (int i = 0; i < State.StyleRules.Count; i++)
            {
                NeighborhoodStyleRule rule = State.StyleRules[i];
                if (rule.DistrictPolygon.Count >= 3)
                {
                    DrawPolygon(_overlayDraw, rule.DistrictPolygon, new Color(0.84f, 0.46f, 0.96f, 0.85f), 2.5f, 1.6f, rule.Name);
                }
            }

            // 3. Draft District Polygon
            if (_draftPolygon.Count > 0)
            {
                Color draftColor = new Color(0.98f, 0.86f, 0.24f, 0.96f);
                var draftPts = new List<Vector3>(_draftPolygon.Count);
                for (int i = 0; i < _draftPolygon.Count; i++)
                {
                    Vector3 pt = ToTerrainWorld(_draftPolygon[i], 1.8f);
                    draftPts.Add(pt);
                    _overlayDraw.Marker(pt, draftColor, 6f);
                }

                if (draftPts.Count >= 2)
                {
                    _overlayDraw.Polyline(draftPts, draftColor, 3.5f, closed: draftPts.Count >= 3);
                }
            }

            // 4. Live Subdivision Preview Parcels & Open Spaces
            if (LatestSubdivisionPreview != null)
            {
                IReadOnlyList<GeneratedParcel> parcels = LatestSubdivisionPreview.Parcels;
                for (int i = 0; i < parcels.Count; i++)
                {
                    GeneratedParcel parcel = parcels[i];
                    Color col = PickParcelPreviewColor(parcel.EstateCode);
                    DrawPolygon(_overlayDraw, parcel.Vertices, col, 2.2f, 1.0f, null);
                }

                IReadOnlyList<GeneratedParcel> spaces = LatestSubdivisionPreview.OpenSpaces;
                for (int i = 0; i < spaces.Count; i++)
                {
                    GeneratedParcel space = spaces[i];
                    Color col = space.Kind == ParcelKind.CourtyardPlaza
                        ? new Color(0.25f, 0.94f, 0.54f, 0.92f)
                        : new Color(0.70f, 0.75f, 0.80f, 0.75f);
                    DrawPolygon(_overlayDraw, space.Vertices, col, 2.0f, 0.9f, space.Kind == ParcelKind.CourtyardPlaza ? "Plaza" : null);
                }
            }

            // 5. Stamped Platter Preview
            if (LatestStampPreview != null)
            {
                DrawPolygon(_overlayDraw, LatestStampPreview.DistrictPolygon, new Color(1.0f, 0.65f, 0.18f, 0.95f), 3.2f, 1.8f, "Stamp");
                for (int i = 0; i < LatestStampPreview.Parcels.Count; i++)
                {
                    DrawPolygon(_overlayDraw, LatestStampPreview.Parcels[i].Vertices, new Color(1.0f, 0.78f, 0.25f, 0.92f), 2.4f, 1.3f, null);
                }
            }
        }

        /// <summary>
        /// Handles native zoning toolbar clicks. Every action delegates to existing public mod
        /// operations so the native bar and the Ctrl+Shift+3 inspector stay in tandem.
        /// </summary>
        private void HandleNativeZoningAction(NativeZoningAction action)
        {
            switch (action)
            {
                case NativeZoningAction.DistrictPolygonBrush:
                    StartDistrictPainting();
                    break;
                case NativeZoningAction.StampBlockPlatter:
                    if (LatestStampPreview != null)
                    {
                        CommitLatestStamp(out _);
                    }
                    else
                    {
                        SGModAPI.Notify("[Placemaker] Capture a platter first (Ctrl+Shift+3, tab 2).", 4f);
                    }
                    break;
                case NativeZoningAction.RotatePlatter15:
                    StampRotationDeg = IntMath.NormalizeDegrees(StampRotationDeg + 15);
                    Settings.DefaultStampRotationDeg = StampRotationDeg;
                    SGModSettings.Save(this, Settings);
                    SGModAPI.Notify($"[Placemaker] Stamp rotation = {StampRotationDeg} deg.", 3f);
                    break;
                case NativeZoningAction.StyleAmerican:
                case NativeZoningAction.StyleEuropean:
                case NativeZoningAction.StyleEastAsian:
                case NativeZoningAction.StyleMaturityGate:
                    ApplyQuickBatchStyle(action);
                    break;
            }
        }

        private void ApplyQuickBatchStyle(NativeZoningAction action)
        {
            string styleId = action switch
            {
                NativeZoningAction.StyleAmerican => "American_5over1_Brick",
                NativeZoningAction.StyleEuropean => "European_Haussmann_Perimeter",
                NativeZoningAction.StyleEastAsian => "EastAsian_HighDensity_Tower",
                NativeZoningAction.StyleMaturityGate => "MaturityGate_Balanced",
                _ => string.Empty,
            };

            var rule = new NeighborhoodStyleRule(
                ruleId: $"native_{action}",
                name: action.ToString(),
                buildingStyleId: styleId,
                colorPaletteIndex: 2,
                colorSwatchIndex: -1,
                minFloors: 1,
                maxFloors: Settings.EnableMaturityStyleGate ? (byte)8 : (byte)20,
                applyToLowWealth: true,
                applyToMidWealth: true,
                applyToHighWealth: true,
                applyToResidential: true,
                applyToCommercial: true,
                applyToOffice: false,
                applyToIndustrial: false,
                districtPolygon: _draftPolygon.Count >= 3 ? _draftPolygon : Array.Empty<IntPoint2>());
            ApplyBatchStyleRule(rule, savePersistentRule: false, out _, out _);
            RefreshDistrictStyleOverlay();
        }

        /// <summary>
        /// Rebuilds the DLC 3 native 256x256 District Style / Maturity heatmap from live lots
        /// using the shared pure-core encoder. Cooked only on city-ready, monthly tick, style
        /// paint, and district preview changes, never per frame.
        /// </summary>
        private void RefreshDistrictStyleOverlay()
        {
            try
            {
                LotUnit[]? lots = LotManager.lots;
                if (lots == null || lots.Length == 0)
                {
                    return;
                }

                DistrictOverlayRegistrar.CacheLotIds(lots);
                var styleIds = new List<string>(lots.Length);
                var tiers = new List<int>(lots.Length);
                DistrictMaturitySummary summary = RefreshDistrictMaturitySummary(_draftPolygon);
                int tier = (summary.AverageTierHundredths + 50) / 100;
                int tierBp = IntMath.Clamp(tier * 2000, 0, 10000);

                int count = LotsLimit(lots);
                for (int i = 0; i < count; i++)
                {
                    LotUnit? lu = lots[i];
                    string style = lu != null && lu.data != null && !string.IsNullOrEmpty(lu.data.buildingSetID)
                        ? lu.data.buildingSetID
                        : ActivePreset.BuildingStyleTag;
                    styleIds.Add(style ?? string.Empty);
                    tiers.Add(tierBp);
                }

                float worldSize = MapInfo.WidthMeters > 1f ? MapInfo.WidthMeters : (SG.WORLD_SIZE > 1f ? SG.WORLD_SIZE : 4096f);
                DistrictOverlayRegistrar.UpdateHeatmap(lots, styleIds, tiers, worldSize);
            }
            catch (Exception ex)
            {
                SafeHarmony?.ThrottledLogError("DistrictOverlay.Refresh", ex);
            }
        }

        private static int LotsLimit(LotUnit[] lots)
        {
            int limit = lots.Length;
            if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
            {
                limit = LotManager._.nextAvailableIndex;
            }
            return limit;
        }

        internal void OnFrameUpdate()
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha3);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                OpenNativeOrFallback();
            }

            if (IsPaintingDistrict && !Raycaster.overUI)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    Vector3 pos = Raycaster.hit.point;
                    if (Raycaster.targetTerrain != null || pos.sqrMagnitude > 0.01f)
                    {
                        AddDraftVertex(pos);
                    }
                }
                else if (Input.GetMouseButtonDown(1))
                {
                    if (_draftPolygon.Count >= 3)
                    {
                        PreviewCurrentDistrict();
                    }
                    else
                    {
                        CancelDistrictPainting();
                    }
                }
            }
        }

        private void OnLotBuilt(LotUnit lot)
        {
            if (Settings.AutoApplyStyleRulesOnLotBuilt && lot != null && lot.data != null)
            {
                TryApplyMatchingStyleRuleToLot(lot, callUpdateLot: true);
            }
        }

        private void OnRoadNetworkChanged()
        {
            if (LatestSubdivisionPreview != null && _draftPolygon.Count >= 3)
            {
                PreviewCurrentDistrict();
            }
        }

        private void OnMonthStarted()
        {
            try
            {
                ExtendedCityTelemetry telemetry = CityMacroCollector.Collect();
                State.LastMonthIndex = telemetry.TotalMonths;
                var liveIds = new HashSet<int>();
                foreach (var lot in LotManager.lots ?? Array.Empty<LotUnit>())
                {
                    if (lot?.data == null || !IsBuiltOrUpgradingLot(lot)) continue;
                    liveIds.Add(lot.data.lotIndex);
                    EvaluateReadOnlyMaturity(lot, true);
                }
                _maturity.RetainLots(liveIds);
                RefreshDistrictMaturitySummary(_draftPolygon);
                RefreshDistrictStyleOverlay();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Placemaker monthly tick warning: {ex.Message}");
            }
        }

        private void ApplyStyleRuleToLiveLots(
            NeighborhoodStyleRule rule,
            out int updatedCount,
            out bool maturityCapped)
        {
            updatedCount = 0;
            maturityCapped = false;

            DistrictMaturitySummary maturity = RefreshDistrictMaturitySummary(rule.DistrictPolygon);
            NeighborhoodStyleRule effectiveRule = rule;
            if (Settings.EnableMaturityStyleGate
                && rule.MaxFloors > 8
                && maturity.LotCount > 0
                && maturity.AverageTierHundredths < 300)
            {
                byte cappedMax = Math.Max(rule.MinFloors, (byte)8);
                effectiveRule = new NeighborhoodStyleRule(
                    rule.RuleId,
                    rule.Name,
                    rule.BuildingStyleId,
                    rule.ColorPaletteIndex,
                    rule.ColorSwatchIndex,
                    rule.MinFloors,
                    cappedMax,
                    rule.ApplyToLowWealth,
                    rule.ApplyToMidWealth,
                    rule.ApplyToHighWealth,
                    rule.ApplyToResidential,
                    rule.ApplyToCommercial,
                    rule.ApplyToOffice,
                    rule.ApplyToIndustrial,
                    rule.DistrictPolygon);
                maturityCapped = true;
            }
            if (CrossModBus.GetEraProgressionSnapshot().Mode == EraProgressionMode.EraCoupled)
            {
                int eraTier = maturity.LotCount > 0 ? Math.Clamp(maturity.AverageTierHundredths / 100, 1, 5) : -1;
                int eraCap = CrossModBus.GetEraProgressionSnapshot().GetMaxAllowedFloors(eraTier);
                if (effectiveRule.MaxFloors > eraCap)
                {
                    byte cappedMax = (byte)Math.Max(effectiveRule.MinFloors, Math.Min((int)effectiveRule.MaxFloors, eraCap));
                    effectiveRule = new NeighborhoodStyleRule(
                        effectiveRule.RuleId,
                        effectiveRule.Name,
                        effectiveRule.BuildingStyleId,
                        effectiveRule.ColorPaletteIndex,
                        effectiveRule.ColorSwatchIndex,
                        effectiveRule.MinFloors,
                        cappedMax,
                        effectiveRule.ApplyToLowWealth,
                        effectiveRule.ApplyToMidWealth,
                        effectiveRule.ApplyToHighWealth,
                        effectiveRule.ApplyToResidential,
                        effectiveRule.ApplyToCommercial,
                        effectiveRule.ApplyToOffice,
                        effectiveRule.ApplyToIndustrial,
                        effectiveRule.DistrictPolygon);
                }
            }

            List<LiveLotRecord> records = CollectLiveLotRecords();
            IReadOnlyList<LotStyleAssignment> assignments = Engine.EvaluateBatchStyleRule(effectiveRule, records);
            if (assignments.Count == 0)
            {
                return;
            }

            var byLotId = BuildLotLookup();
            for (int i = 0; i < assignments.Count; i++)
            {
                LotStyleAssignment a = assignments[i];
                if (byLotId.TryGetValue(a.LotId, out LotUnit? lu) && lu != null)
                {
                    if (ApplyAssignmentToLotUnit(lu, a, callUpdateLot: true))
                    {
                        updatedCount++;
                    }
                }
            }

            State.TotalStyledLots += updatedCount;
        }

        private int ApplyStampFootprintsToLiveLots(IReadOnlyList<GeneratedParcel> stampedParcels)
        {
            LotUnit[]? lots = LotManager.lots;
            if (lots == null || stampedParcels.Count == 0)
            {
                return 0;
            }

            int styled = 0;
            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu == null || lu.data == null || !IsBuiltOrUpgradingLot(lu))
                {
                    continue;
                }

                IntPoint2 lotCenter = ToIntPoint(lu.data.center);
                for (int p = 0; p < stampedParcels.Count; p++)
                {
                    GeneratedParcel parcel = stampedParcels[p];
                    if (PlacemakerGeometry.PointInPolygon(lotCenter, parcel.Vertices))
                    {
                        int swatch = (int)(SplitMix64.Create(0x9E3779B97F4A7C15UL, 0x504C4143454D4B52UL, 0L, lu.data.lotIndex).NextUInt64() % 8UL);
                        var assign = new LotStyleAssignment(
                            lu.data.lotIndex,
                            parcel.BuildingStyleId,
                            parcel.ColorPaletteIndex,
                            swatch,
                            parcel.MinFloors,
                            parcel.MaxFloors);
                        if (ApplyAssignmentToLotUnit(lu, assign, callUpdateLot: true))
                        {
                            styled++;
                        }
                        break;
                    }
                }
            }

            State.TotalStyledLots += styled;
            return styled;
        }

        private static bool ApplyAssignmentToLotUnit(LotUnit lu, LotStyleAssignment assignment, bool callUpdateLot)
        {
            LotData? ld = lu.data;
            if (ld == null)
            {
                return false;
            }

            var era = CrossModBus.GetEraProgressionSnapshot();
            string? filteredStyle = EraGrowableStylePolicy.Filter(era, assignment.BuildingStyleId);
            if (filteredStyle == null) return false;
            ld.buildingSetID = filteredStyle;
            if (assignment.MinFloors > 0)
            {
                ld.zoningMinFloors = assignment.MinFloors;
            }
            if (assignment.MaxFloors > 0)
            {
                ld.zoningMaxFloors = Math.Max(ld.zoningMinFloors, assignment.MaxFloors);
            }

            if (era.Mode == EraProgressionMode.EraCoupled)
            {
                byte cap = (byte)era.GetMaxAllowedFloors(Instance?.CurrentMaturityTier() ?? 1);
                ld.zoningMinFloors = Math.Min(ld.zoningMinFloors, cap);
                ld.zoningMaxFloors = Math.Min(ld.zoningMaxFloors, cap);
            }

            if (assignment.ColorPaletteIndex >= 0)
            {
                byte pal = (byte)Math.Clamp(assignment.ColorPaletteIndex, 0, 255);
                byte sw = (byte)Math.Clamp(assignment.ColorSwatchIndex, 0, 255);
                if (ld.colors == null || ld.colors.Length == 0)
                {
                    ld.colors = new[] { (pal, sw) };
                }
                else
                {
                    for (int i = 0; i < ld.colors.Length; i++)
                    {
                        ld.colors[i] = (pal, sw);
                    }
                }
            }

            try
            {
                SGModBuilding.ResolveLot(lu);
            }
            catch
            {
                // Ignore if building set ID is custom/unregistered in current scene.
            }

            if (callUpdateLot && ld.state == LotState.Built)
            {
                try
                {
                    lu.UpdateLot();
                }
                catch
                {
                    // Safe fallback: style fields remain updated for next lot rebuild.
                }
            }

            return true;
        }

        private static int TryStampCourtyardProps(IReadOnlyList<GeneratedParcel> openSpaces)
        {
            if (!TryResolveCourtyardProp(out string propId, out int propIndex))
            {
                return 0;
            }

            int stamped = 0;
            for (int i = 0; i < openSpaces.Count; i++)
            {
                GeneratedParcel space = openSpaces[i];
                if (space.Kind != ParcelKind.CourtyardPlaza)
                {
                    continue;
                }

                try
                {
                    Vector3 worldPos = ToTerrainWorld(space.Centroid, 0f);
                    var propData = new PropData
                    {
                        propIndex = (short)propIndex,
                        contentID = propId,
                        position = worldPos,
                        rotation = 0f
                    };

                    if (SGModEdit.TryAddProp(propData, out _, out _))
                    {
                        stamped++;
                    }
                }
                catch
                {
                    // Never allow optional prop stamping to fail commit.
                }
            }

            if (stamped > 0)
            {
                try
                {
                    SGModEdit.Commit();
                }
                catch
                {
                    // Ignore commit errors if scene is transitioning.
                }
            }

            return stamped;
        }

        private static bool TryResolveCourtyardProp(out string propId, out int propIndex)
        {
            propId = string.Empty;
            propIndex = -1;
            try
            {
                for (int i = 0; i < PreferredCourtyardPropIds.Length; i++)
                {
                    string candidate = PreferredCourtyardPropIds[i];
                    int idx = SGModManager.ResolveProp(ref candidate, -1);
                    if (idx >= 0)
                    {
                        propId = candidate;
                        propIndex = idx;
                        return true;
                    }
                }
            }
            catch
            {
                // Ignore if SGModManager isn't populated.
            }

            return false;
        }

        private List<IntSegment2> SampleRoadSegmentsAroundBounds(
            long minXCm,
            long maxXCm,
            long minZCm,
            long maxZCm,
            int minChordM)
        {
            var result = new List<IntSegment2>();
            const float padM = 60f;
            float minXM = (minXCm / (float)IntPoint2.CmPerMeter) - padM;
            float maxXM = (maxXCm / (float)IntPoint2.CmPerMeter) + padM;
            float minZM = (minZCm / (float)IntPoint2.CmPerMeter) - padM;
            float maxZM = (maxZCm / (float)IntPoint2.CmPerMeter) + padM;

            try
            {
                int slots = SGModEdit.RoadSlots;
                for (int i = 0; i < slots; i++)
                {
                    if (!SGModEdit.TryGetRoad(i, out SGModEdit.Road road))
                    {
                        continue;
                    }

                    if (road.bridge || road.tunnel || road.length < 8f)
                    {
                        continue;
                    }

                    float rMinX = Math.Min(road.start.x, road.end.x);
                    float rMaxX = Math.Max(road.start.x, road.end.x);
                    float rMinZ = Math.Min(road.start.z, road.end.z);
                    float rMaxZ = Math.Max(road.start.z, road.end.z);
                    if (rMaxX < minXM || rMinX > maxXM || rMaxZ < minZM || rMinZ > maxZM)
                    {
                        continue;
                    }

                    int segments = Math.Clamp(Mathf.FloorToInt(road.length / Math.Max(32f, minChordM)), 1, 16);
                    int roadWidthM = Math.Clamp(road.width, 6, 48);
                    Vector3 prev = SGModEdit.PointOn(road, 0f);
                    for (int s = 1; s <= segments; s++)
                    {
                        float t = s / (float)segments;
                        Vector3 next = SGModEdit.PointOn(road, t);
                        result.Add(new IntSegment2(ToIntPoint(prev), ToIntPoint(next), road.index, roadWidthM));
                        prev = next;
                    }
                }
            }
            catch
            {
                // Fall back cleanly to perimeter greenfield frontage when SGModEdit has no active roads.
            }

            return result;
        }

        private bool CheckSiteSuitability(IntPoint2 centroid, int footprintRadiusM, out string? rejectionReason)
        {
            float cx = centroid.XCm / (float)IntPoint2.CmPerMeter;
            float cz = centroid.ZCm / (float)IntPoint2.CmPerMeter;

            if (cx < MapInfo.Bounds.MinX + 8f || cx > MapInfo.Bounds.MaxX - 8f
                || cz < MapInfo.Bounds.MinZ + 8f || cz > MapInfo.Bounds.MaxZ - 8f)
            {
                rejectionReason = "Outside map bounds";
                return false;
            }

            if (!Settings.SampleTerrainSlope)
            {
                rejectionReason = null;
                return true;
            }

            float hCenter = SampleGroundY(cx, cz);
            if (hCenter <= 0.25f)
            {
                rejectionReason = "Underwater / shoreline";
                return false;
            }

            float r = Math.Max(4f, footprintRadiusM);
            float hN = SampleGroundY(cx, cz + r);
            float hS = SampleGroundY(cx, cz - r);
            float hE = SampleGroundY(cx + r, cz);
            float hW = SampleGroundY(cx - r, cz);

            float minH = Math.Min(hCenter, Math.Min(Math.Min(hN, hS), Math.Min(hE, hW)));
            float maxH = Math.Max(hCenter, Math.Max(Math.Max(hN, hS), Math.Max(hE, hW)));
            float slopePct = ((maxH - minH) / (2f * r)) * 100f;
            if (slopePct > Settings.MaxSlopePercent)
            {
                rejectionReason = $"Slope {slopePct:0}% > {Settings.MaxSlopePercent}%";
                return false;
            }

            rejectionReason = null;
            return true;
        }

        private static List<LiveLotRecord> CollectLiveLotRecords()
        {
            var records = new List<LiveLotRecord>();
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return records;
            }

            float cellSize = LotManager._ != null && LotManager._.cellSize > 0.5f ? LotManager._.cellSize : 8f;
            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu == null || lu.data == null || !IsBuiltOrUpgradingLot(lu))
                {
                    continue;
                }

                LotData ld = lu.data;
                if (!TryMapEstateCode((EstateType)ld.estate, out ParcelEstateCode estateCode))
                {
                    continue;
                }

                int wM = Math.Max(8, Mathf.RoundToInt(Math.Max(1, ld.xSize) * cellSize));
                int dM = Math.Max(8, Mathf.RoundToInt(Math.Max(1, ld.zSize) * cellSize));
                int rotDeg = Mathf.RoundToInt(ld.lotRotation.eulerAngles.y);
                int pal = ld.colors != null && ld.colors.Length > 0 ? ld.colors[0].Item1 : -1;
                int sw = ld.colors != null && ld.colors.Length > 0 ? ld.colors[0].Item2 : -1;

                records.Add(new LiveLotRecord(
                    lotId: ld.lotIndex,
                    center: ToIntPoint(ld.center),
                    widthM: wM,
                    depthM: dM,
                    rotationDeg: rotDeg,
                    estateCode: estateCode,
                    minFloors: ld.zoningMinFloors,
                    maxFloors: ld.zoningMaxFloors,
                    buildingStyleId: ld.buildingSetID ?? string.Empty,
                    colorPaletteIndex: pal,
                    colorSwatchIndex: sw));
            }

            return records;
        }

        private static Dictionary<int, LotUnit> BuildLotLookup()
        {
            var dict = new Dictionary<int, LotUnit>();
            LotUnit[]? lots = LotManager.lots;
            if (lots == null)
            {
                return dict;
            }

            int limit = GetLotLimit(lots);
            for (int i = 0; i < limit; i++)
            {
                LotUnit? lu = lots[i];
                if (lu != null && lu.data != null)
                {
                    dict[lu.data.lotIndex] = lu;
                }
            }

            return dict;
        }

        private MaturityEvaluationResult EvaluateReadOnlyMaturity(LotUnit lu, bool monthlyTick = false)
        {
            LotRealtime rt = lu.realtime;
            int dailyNeedsBp = ScoreToBp((rt.retailNearby * 0.7f) + (rt.livingSpace * 0.3f));
            int mobilityBp = ScoreToBp((rt.commuteWork * 0.65f) + ((100f - rt.carShare) * 0.35f));
            int civicHealthBp = ScoreToBp((rt.healthTarget * 0.45f) + (rt.educationTarget * 0.35f) + (rt.security * 0.20f));
            int cultureBp = ScoreToBp((rt.parksNature * 0.55f) + (rt.landscaping * 0.45f));
            int envBp = ScoreToBp((rt.environment * 0.5f) + (rt.airQuality * 0.25f) + (rt.quietness * 0.25f));

            var era = CrossModBus.GetEraProgressionSnapshot();
            var progress = _maturity.Get(lu.data.lotIndex);
            var input = new MaturityInput(
                currentTier: era.CapDistrictMaturityTier(progress.Tier),
                landValueBp: ScoreToBp(rt.landValue),
                baseAmenities: new AmenityScoresBp(dailyNeedsBp, mobilityBp, civicHealthBp, cultureBp, envBp),
                installedExtensionEffects: ExtensionEffects.Zero,
                stabilityMonths: progress.StabilityMonths);
            if (monthlyTick)
                _maturity.Tick(lu.data.lotIndex, State.LastMonthIndex, input, era);
            return NeighborhoodMaturityEngine.Evaluate(new MaturityInput(
                era.CapDistrictMaturityTier(progress.Tier), input.LandValueBp, input.BaseAmenities,
                input.InstalledExtensionEffects, progress.StabilityMonths));
        }

        private static bool TryMapEstateCode(EstateType estate, out ParcelEstateCode code)
        {
            switch (estate)
            {
                case EstateType.LC: code = ParcelEstateCode.LowClassResidential; return true;
                case EstateType.MC: code = ParcelEstateCode.MidClassResidential; return true;
                case EstateType.UC: code = ParcelEstateCode.UpperClassResidential; return true;
                case EstateType.BO: code = ParcelEstateCode.BasicOffice; return true;
                case EstateType.AO: code = ParcelEstateCode.AdvancedOffice; return true;
                case EstateType.BR: code = ParcelEstateCode.BasicRetail; return true;
                case EstateType.AR: code = ParcelEstateCode.AdvancedRetail; return true;
                case EstateType.BI: code = ParcelEstateCode.BasicIndustrial; return true;
                case EstateType.AI: code = ParcelEstateCode.AdvancedIndustrial; return true;
                case EstateType.LEI: code = ParcelEstateCode.CivicLeisure; return true;
                default: code = ParcelEstateCode.MidClassResidential; return false;
            }
        }

        private static void DrawPolygon(
            SGModDraw draw,
            IReadOnlyList<IntPoint2> polygon,
            Color color,
            float width,
            float yOffset,
            string? label)
        {
            if (polygon == null || polygon.Count < 3)
            {
                return;
            }

            var pts = new List<Vector3>(polygon.Count);
            for (int i = 0; i < polygon.Count; i++)
            {
                pts.Add(ToTerrainWorld(polygon[i], yOffset));
            }

            draw.Polyline(pts, color, width, closed: true);
            if (!string.IsNullOrEmpty(label))
            {
                IntPoint2 centroid = PlacemakerGeometry.ComputeCentroid(polygon);
                draw.Label(ToTerrainWorld(centroid, yOffset + 6f), label!, color);
            }
        }

        private static Color PickParcelPreviewColor(ParcelEstateCode estate)
        {
            switch (estate)
            {
                case ParcelEstateCode.LowClassResidential:
                case ParcelEstateCode.MidClassResidential:
                case ParcelEstateCode.UpperClassResidential:
                    return new Color(0.30f, 0.88f, 0.45f, 0.90f);
                case ParcelEstateCode.BasicRetail:
                case ParcelEstateCode.AdvancedRetail:
                    return new Color(0.28f, 0.82f, 0.96f, 0.90f);
                case ParcelEstateCode.BasicOffice:
                case ParcelEstateCode.AdvancedOffice:
                    return new Color(0.45f, 0.58f, 0.98f, 0.90f);
                case ParcelEstateCode.BasicIndustrial:
                case ParcelEstateCode.AdvancedIndustrial:
                    return new Color(0.95f, 0.68f, 0.24f, 0.90f);
                default:
                    return new Color(0.75f, 0.92f, 0.58f, 0.90f);
            }
        }

        private static IntPoint2 ToIntPoint(Vector3 pos)
            => new IntPoint2((long)Math.Round(pos.x * IntPoint2.CmPerMeter), (long)Math.Round(pos.z * IntPoint2.CmPerMeter));

        private static Vector3 ToTerrainWorld(IntPoint2 pt, float yOffset)
        {
            float x = pt.XCm / (float)IntPoint2.CmPerMeter;
            float z = pt.ZCm / (float)IntPoint2.CmPerMeter;
            return new Vector3(x, SampleGroundY(x, z) + yOffset, z);
        }

        private static float SampleGroundY(float x, float z)
        {
            try
            {
                float h = SGModEdit.GroundHeight(new Vector3(x, 0f, z));
                if (!float.IsNaN(h) && !float.IsInfinity(h))
                {
                    return h;
                }
            }
            catch
            {
                // Fall back to Raycaster below.
            }

            return ModUiHelpers.SampleTerrainY(x, z);
        }

        private static Vector3 GetCameraLookTarget()
        {
            if (Raycaster.mainCamera != null)
            {
                Vector3 camPos = Raycaster.mainCamera.transform.position;
                Vector3 fwd = Raycaster.mainCamera.transform.forward;
                if (Math.Abs(fwd.y) > 0.05f)
                {
                    float t = -camPos.y / fwd.y;
                    if (t > 0f && t < 3000f)
                    {
                        return camPos + (fwd * t);
                    }
                }

                return new Vector3(camPos.x, 0f, camPos.z);
            }

            return Vector3.zero;
        }

        private static int ScoreToBp(float score)
        {
            if (float.IsNaN(score) || float.IsInfinity(score)) return 5000;
            if (score >= 0f && score <= 1.0f) return Math.Clamp((int)Math.Round(score * 10000.0), 0, 10000);
            return Math.Clamp((int)Math.Round(score * 100.0), 0, 10000);
        }

        private static int GetLotLimit(LotUnit[] lots)
        {
            int limit = lots.Length;
            if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
            {
                limit = LotManager._.nextAvailableIndex;
            }
            return limit;
        }

        private static bool IsBuiltOrUpgradingLot(LotUnit lu)
            => lu.data.state == LotState.Built || lu.data.state == LotState.Upgrading;

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            if (_overlayDraw != null)
            {
                _overlayDraw.Dispose();
                _overlayDraw = null;
            }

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

            _nativeZoning.Unregister();
            _nativeStyleActions = null;
        }
    }

    internal sealed class LivingBlocksSceneRunner : MonoBehaviour
    {
        private LivingBlocksMod? _mod;

        public void Bind(LivingBlocksMod mod) => _mod = mod;

        private void Update()
        {
            _mod?.OnFrameUpdate();
        }
    }
}
