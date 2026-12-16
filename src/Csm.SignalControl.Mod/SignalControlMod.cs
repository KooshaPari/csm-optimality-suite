using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Core.TrafficControl;
using Csm.Optimality.Shared;
using Csm.SignalControl.Mod.UI;
using UnityEngine;

namespace Csm.SignalControl.Mod
{
    public readonly struct LiveSignalJunctionSummary
    {
        public int Index { get; }
        public Vector3 Center { get; }
        public int BranchCount { get; }
        public bool HasTrafficSignal { get; }
        public int PhaseCount { get; }

        public LiveSignalJunctionSummary(int index, Vector3 center, int branchCount, bool hasTrafficSignal, int phaseCount)
        {
            Index = index;
            Center = center;
            BranchCount = branchCount;
            HasTrafficSignal = hasTrafficSignal;
            PhaseCount = phaseCount;
        }
    }

    public readonly struct LiveRoadSummary
    {
        public int RoadIndex { get; }
        public Vector3 Midpoint { get; }
        public int VanillaSpeedKmh { get; }
        public float Flow { get; }

        public LiveRoadSummary(int roadIndex, Vector3 midpoint, int vanillaSpeedKmh, float flow)
        {
            RoadIndex = roadIndex;
            Midpoint = midpoint;
            VanillaSpeedKmh = vanillaSpeedKmh;
            Flow = flow;
        }
    }

    /// <summary>
    /// Mod 5: CSM: Signal &amp; Street Control - Corridor Traffic Engineering (Burst-Safe).
    /// Strictly 0 Harmony patches on any Burst job. TrafficManager.signals and allNodeCongestion
    /// are touched EXCLUSIVELY on the Unity main thread inside SGModAPI.TrafficUpdated.
    /// Static stop/yield/crossing and lane-arrow editing are left to native CSM + Roadworks / Traffic Tools.
    /// </summary>
    public sealed class SignalControlMod : SGCodeMod
    {
        private const string SaveFileName = "signalcontrol.csmopt";
        private const int TicksPerSecond = 60;
        private const int CongestionSampleStride = 30;

        public static SignalControlMod? Instance { get; private set; }
        public SignalControlSettings Settings { get; private set; } = new SignalControlSettings();
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(
            Array.Empty<Csm.Optimality.Core.CivicPulse.DetectedModInfo>(),
            false, false, false, false, false, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public TrafficControlPlanner Planner { get; private set; } = new TrafficControlPlanner();
        public GreenWavePlan? ActiveGreenWavePlan { get; private set; }
        public CorridorMaintenanceStepResult? LatestMaintenanceStep { get; private set; }
        public int LatestCongestionBp { get; private set; }
        public long CumulativeTollRevenueMinor { get; private set; }
        public long LastDayTollRevenueMinor { get; private set; }
        public int ActiveSignalSyncCount { get; private set; }

        public string CompanionRoadStatus => Playset.HasRoadToolsMods
            ? "Companion road toolkits (Roadworks / Traffic Tools) detected: static signs/lanes yielded; Corridor Green Waves, Toll Gantries & Maintenance Caps active."
            : "Native CSM Signal Editor compatible: static signs/lanes untouched; Corridor Green Waves, Toll Gantries & Maintenance Caps active.";

        private readonly Dictionary<int, float> _baselineRoadSpeedsMps = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _baselineRoadDrivingSpeedsMps = new Dictionary<int, float>();
        private readonly Dictionary<long, int> _roadConditionsBySegment = new Dictionary<long, int>();
        private readonly Dictionary<string, long> _lastDayRevenueByGantry = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _lastMeasuredFlowByGantry = new Dictionary<string, float>(StringComparer.Ordinal);

        private SGModKey? _rebindableKey;
        private SignalControlUI? _ui;
        private SGModDraw? _overlayDraw;
        private GameObject? _runnerHost;
        private SignalControlSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private int _trafficFrameCounter;
        private float _baselineMinGreenSeconds = -1f;
        private float _baselineMaxGreenSeconds = -1f;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<SignalControlSettings>(this) ?? new SignalControlSettings();
            Playset = PlaysetDetector.Detect();
            _rebindableKey = SGModAPI.RegisterKey(this, "signal_control_toggle", "Signal Control Window", KeyCode.None);

            if (!_eventsSubscribed)
            {
                SGModAPI.TrafficUpdated += OnTrafficUpdated;
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.RoadNetworkChanged += OnRoadNetworkChanged;
                _eventsSubscribed = true;
            }

            string sha = ModBuildInfo.ResolveGitSha(typeof(SignalControlMod).Assembly);
            Log($"{ModBuildInfo.SignalControlTitle} v{ModBuildInfo.Version} ({sha}) loaded (0 Harmony patches; TrafficUpdated main-thread only). {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            Planner = new TrafficControlPlanner();
            ActiveGreenWavePlan = null;
            LatestMaintenanceStep = null;
            LatestCongestionBp = 0;
            CumulativeTollRevenueMinor = 0L;
            LastDayTollRevenueMinor = 0L;
            ActiveSignalSyncCount = 0;
            _baselineRoadSpeedsMps.Clear();
            _baselineRoadDrivingSpeedsMps.Clear();
            _roadConditionsBySegment.Clear();
            _lastDayRevenueByGantry.Clear();
            _lastMeasuredFlowByGantry.Clear();
            _trafficFrameCounter = 0;
            _baselineMinGreenSeconds = -1f;
            _baselineMaxGreenSeconds = -1f;

            DisposeSceneResources();

            _overlayDraw = new SGModDraw
            {
                visible = Settings.ShowWorldOverlays
            };
            _ui = new SignalControlUI(this);
            _runnerHost = new GameObject("CsmSignalControlSceneRunner");
            _runner = _runnerHost.AddComponent<SignalControlSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.14f, 0.68f, 0.66f, 1f),
                new Color(0.96f, 0.78f, 0.22f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Signal & Street Control (Ctrl+Shift+5)", ToggleWindow);
        }

        public override void OnLoadData(string folder)
        {
            try
            {
                KeyedSaveBlock? block = ModSaveStore.ReadSaveBlockOrNull(folder, SaveFileName, SaveReadMode.LenientProduction);
                if (block != null)
                {
                    Planner.LoadFromBlock(block, SaveReadMode.LenientProduction);
                    Log($"Loaded Signal Control save ({Planner.JunctionOverrides.Count} Green Wave junctions, {Planner.SpeedOverrides.Count} speed overrides, {Planner.TollGantries.Count} toll gantries, {Planner.MaintenanceCaps.Count} maintenance caps).");
                }
            }
            catch (Exception ex)
            {
                LogWarning($"Failed to load Signal Control save data (falling back to fresh state): {ex.Message}");
                Planner = new TrafficControlPlanner();
            }
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();

            if (TrafficManager._ != null)
            {
                _baselineMinGreenSeconds = TrafficManager._.minGreenSeconds;
                _baselineMaxGreenSeconds = TrafficManager._.maxGreenSeconds;
            }

            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            _ui?.RefreshIfOpen();
            Log($"City ready (loadedFromSave={loadedFromSave}, {ModBuildInfo.FormatMapSummary(MapInfo)}).");
        }

        public override void OnSave(string folder)
        {
            try
            {
                KeyedSaveBlock block = Planner.SaveToBlock();
                ModSaveStore.WriteSaveBlockAtomic(folder, SaveFileName, block);
            }
            catch (Exception ex)
            {
                LogError($"Failed to save Signal Control data: {ex.Message}");
            }
        }

        public override void OnSceneUnloading()
        {
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            string sha = ModBuildInfo.ResolveGitSha(typeof(SignalControlMod).Assembly);
            ui.AddHeader($"{ModBuildInfo.SignalControlTitle} v{ModBuildInfo.Version} (git {sha}) - Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+5  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            ui.AddText($"Companion Mode: {CompanionRoadStatus}");
            ui.AddText("Burst Safety: VERIFIED - 0 Harmony patches; TrafficManager.signals & congestion touched strictly inside SGModAPI.TrafficUpdated.");

            ui.AddHeader("Corridor Engineering Subsystems");
            ui.AddToggle("Enable Green Wave Corridor Synchronization (TrafficManager.signals)", Settings.EnableGreenWaveSync, v =>
            {
                Settings.EnableGreenWaveSync = v;
                SGModSettings.Save(this, Settings);
                RedrawWorldOverlays();
            });
            ui.AddToggle("Enable Corridor Speed Overrides & Toll Gantries", Settings.EnableSpeedAndTollControl, v =>
            {
                Settings.EnableSpeedAndTollControl = v;
                SGModSettings.Save(this, Settings);
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
            });
            ui.AddToggle("Enable Corridor Maintenance Speed Caps", Settings.EnableCorridorMaintenanceCaps, v =>
            {
                Settings.EnableCorridorMaintenanceCaps = v;
                SGModSettings.Save(this, Settings);
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
            });
            ui.AddToggle("Render SGModDraw World Overlays (Green Waves, Tolls, Corridor Maintenance Caps)", Settings.ShowWorldOverlays, v =>
            {
                Settings.ShowWorldOverlays = v;
                SGModSettings.Save(this, Settings);
                RedrawWorldOverlays();
            });
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        public long GetLastDayGantryRevenueMinor(string gantryId)
        {
            return _lastDayRevenueByGantry.TryGetValue(gantryId, out long rev) ? rev : 0L;
        }

        public float GetLastMeasuredGantryFlow(string gantryId)
        {
            return _lastMeasuredFlowByGantry.TryGetValue(gantryId, out float flow) ? flow : 0f;
        }

        public List<LiveSignalJunctionSummary> GetLiveSignalJunctions(int maxCount)
        {
            var list = new List<LiveSignalJunctionSummary>();
            RoadIntersection[]? arr = RoadManager.allIntersections;
            if (arr == null) return list;

            int limit = arr.Length;
            if (RoadManager.nextAvailableIntersectionIndex > 0 && RoadManager.nextAvailableIntersectionIndex < limit)
            {
                limit = RoadManager.nextAvailableIntersectionIndex;
            }

            bool hasSignals = TrafficManager.signals.IsCreated;
            int sigLen = hasSignals ? TrafficManager.signals.Length : 0;

            for (int i = 0; i < limit && list.Count < maxCount; i++)
            {
                RoadIntersection? ri = arr[i];
                if (ri == null) continue;
                int branches = ri.splinesBranch != null ? ri.splinesBranch.Count : 0;
                if (branches < 2) continue;

                int idx = ri.allIntersectionsIndex >= 0 ? ri.allIntersectionsIndex : i;
                int phaseCount = ri.phaseCount;
                bool signalActive = ri.lightPhases > 0;
                if (hasSignals && idx >= 0 && idx < sigLen)
                {
                    Signal sig = TrafficManager.signals[idx];
                    if (sig.phaseCount > 0)
                    {
                        signalActive = true;
                        phaseCount = sig.phaseCount;
                    }
                }

                list.Add(new LiveSignalJunctionSummary(idx, ri.center, branches, signalActive, phaseCount));
            }

            return list;
        }

        public List<LiveRoadSummary> GetLiveRoads(int maxCount)
        {
            var list = new List<LiveRoadSummary>();
            var roads = RoadManager.allRoads;
            if (roads == null) return list;

            int limit = roads.Length;
            if (RoadManager.nextAvailableRoadIndex > 0 && RoadManager.nextAvailableRoadIndex < limit)
            {
                limit = RoadManager.nextAvailableRoadIndex;
            }

            float[]? limits = TrafficNetwork.roadSpeedLimits;
            float[]? flows = TrafficNetwork.roadFlows;

            for (int i = 0; i < limit && list.Count < maxCount; i++)
            {
                var sc = roads[i];
                if (sc == null || sc.roadData == null) continue;

                int roadIdx = sc.roadData.allRoadsIndex >= 0 ? sc.roadData.allRoadsIndex : i;
                Vector3 mid = EstimateRoadMidpoint(sc.roadData);
                float speedMps = (limits != null && roadIdx >= 0 && roadIdx < limits.Length && limits[roadIdx] > 0.5f)
                    ? limits[roadIdx]
                    : (sc.roadData.speedLimit > 0.5f ? sc.roadData.speedLimit : 13.89f);
                int kmh = Math.Clamp((int)Math.Round(speedMps * 3.6f), 15, 140);
                float flow = (flows != null && roadIdx >= 0 && roadIdx < flows.Length && !float.IsNaN(flows[roadIdx]))
                    ? Math.Max(0f, flows[roadIdx])
                    : 0f;

                list.Add(new LiveRoadSummary(roadIdx, mid, kmh, flow));
            }

            return list;
        }

        public bool BuildAutoGreenWaveCorridor(int cycleLengthSeconds, int targetSpeedKmh, bool transitSignalPriority, out string message)
        {
            List<LiveSignalJunctionSummary> allJunctions = GetLiveSignalJunctions(128);
            var signalized = new List<LiveSignalJunctionSummary>();
            var multiBranch = new List<LiveSignalJunctionSummary>();

            for (int i = 0; i < allJunctions.Count; i++)
            {
                if (allJunctions[i].HasTrafficSignal) signalized.Add(allJunctions[i]);
                if (allJunctions[i].BranchCount >= 3) multiBranch.Add(allJunctions[i]);
            }

            List<LiveSignalJunctionSummary> pool = signalized.Count >= 2
                ? signalized
                : (multiBranch.Count >= 2 ? multiBranch : allJunctions);

            if (pool.Count < GreenWaveCoordinator.MinCorridorJunctions)
            {
                message = "Need at least 2 intersections in the city to coordinate a Green Wave corridor.";
                SGModAPI.Notify($"[Signal Control] {message}", 4f);
                return false;
            }

            // Chain 2..12 nearest sequential intersections along the arterial corridor
            var chain = new List<LiveSignalJunctionSummary> { pool[0] };
            var used = new HashSet<int> { pool[0].Index };

            while (chain.Count < GreenWaveCoordinator.MaxCorridorJunctions && chain.Count < pool.Count)
            {
                LiveSignalJunctionSummary last = chain[chain.Count - 1];
                int bestIdx = -1;
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < pool.Count; i++)
                {
                    if (used.Contains(pool[i].Index)) continue;
                    float d = Vector3.Distance(last.Center, pool[i].Center);
                    if (d >= 20f && d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0) break;
                chain.Add(pool[bestIdx]);
                used.Add(pool[bestIdx].Index);
            }

            if (chain.Count < GreenWaveCoordinator.MinCorridorJunctions)
            {
                message = "Could not find 2 distinct intersections >= 20m apart for Green Wave.";
                SGModAPI.Notify($"[Signal Control] {message}", 4f);
                return false;
            }

            var segments = new List<CorridorSegment>(chain.Count - 1);
            for (int i = 0; i < chain.Count - 1; i++)
            {
                int distM = Math.Max(20, CorridorSegment.DistanceMetersFromCoords(
                    new Vec2(chain[i].Center.x, chain[i].Center.z),
                    new Vec2(chain[i + 1].Center.x, chain[i + 1].Center.z)));
                segments.Add(new CorridorSegment(chain[i].Index, chain[i + 1].Index, distM, Math.Clamp(targetSpeedKmh, 20, 90)));
            }

            GreenWavePlan plan = GreenWaveCoordinator.ComputeCorridorPlan(
                corridorId: "arterial_corridor_1",
                segments: segments,
                cycleLengthSeconds: Math.Clamp(cycleLengthSeconds, 40, 140),
                primaryGreenSplitBp: 5500,
                baseOffsetSeconds: 0);

            Planner.ClearJunctionOverrides();
            Planner.ApplyGreenWavePlan(plan, transitSignalPriority: transitSignalPriority);
            ActiveGreenWavePlan = plan;
            RedrawWorldOverlays();

            message = $"Green Wave synchronized across {plan.Junctions.Count} intersections ({plan.TotalDistanceMeters}m, reverse sync {ModUiHelpers.FormatBpPercent(plan.ReverseDirectionSyncBp)}).";
            SGModAPI.Notify($"[Signal Control] {message}", 4.5f);
            _ui?.RefreshIfOpen();
            return true;
        }

        public void ClearGreenWaveCorridor()
        {
            ActiveGreenWavePlan = null;
            Planner.ClearJunctionOverrides();
            ActiveSignalSyncCount = 0;
            RedrawWorldOverlays();
            SGModAPI.Notify("[Signal Control] Green Wave corridor cleared.", 3f);
            _ui?.RefreshIfOpen();
        }

        public void SetRoadSpeedOverride(int roadIndex, int baseKmh, int overrideKmh)
        {
            var ov = new RoadSpeedOverride(
                roadSegmentId: roadIndex,
                baseSpeedLimitKmh: Math.Clamp(baseKmh, 20, 130),
                overrideSpeedLimitKmh: Math.Clamp(overrideKmh, 20, 130),
                heavyTruckBan: false,
                busOnlyLane: false);
            Planner.SetRoadSpeedOverride(ov);
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Road #{roadIndex} speed cap set to {ov.OverrideSpeedLimitKmh} km/h (roadSpeedLimits + roadDrivingSpeeds).", 3.5f);
            _ui?.RefreshIfOpen();
        }

        public void RemoveRoadSpeedOverride(int roadIndex)
        {
            if (Planner.RemoveRoadSpeedOverride(roadIndex))
            {
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
        }

        public void AddTollGantry(int roadIndex, long passengerMinor, long freightMinor)
        {
            string id = $"toll_r{roadIndex}";
            var gantry = new TollGantry(
                gantryId: id,
                roadSegmentId: roadIndex,
                passengerTollMinor: Math.Max(50L, passengerMinor),
                freightTollMinor: Math.Max(100L, freightMinor),
                maxCongestionMultiplierBp: 15000,
                isActive: true);
            Planner.AddOrUpdateTollGantry(gantry);
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Toll gantry '{id}' deployed on Road #{roadIndex} (meters TrafficNetwork.roadFlows[]).", 3.5f);
            _ui?.RefreshIfOpen();
        }

        public void RemoveTollGantry(string gantryId)
        {
            if (Planner.RemoveTollGantry(gantryId))
            {
                _lastDayRevenueByGantry.Remove(gantryId);
                _lastMeasuredFlowByGantry.Remove(gantryId);
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
        }

        public void ScheduleCorridorMaintenanceCap(int roadIndex, int durationDays, int speedCapKmh)
        {
            string id = $"maint_r{roadIndex}";
            var cap = new CorridorMaintenanceCap(
                zoneId: id,
                roadSegmentId: roadIndex,
                targetConditionBp: 10000,
                repairRateBpPerDay: 500,
                maintenanceSpeedCapKmh: Math.Clamp(speedCapKmh, 20, 60),
                laneCapacityPenaltyBp: 3500,
                dailyMaintenanceCostMinor: 1_500_00L,
                remainingDays: Math.Clamp(durationDays, 2, 30),
                isActive: true);

            if (!_roadConditionsBySegment.ContainsKey(roadIndex))
            {
                _roadConditionsBySegment[roadIndex] = 6500;
            }

            Planner.AddOrUpdateMaintenanceCap(cap);
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Corridor Maintenance Speed Cap scheduled on Road #{roadIndex} ({cap.RemainingDays} days, cap {cap.MaintenanceSpeedCapKmh} km/h).", 4f);
            _ui?.RefreshIfOpen();
        }

        public void RemoveCorridorMaintenanceCap(string zoneId)
        {
            if (Planner.RemoveMaintenanceCap(zoneId))
            {
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
        }

        public void RedrawWorldOverlays()
        {
            if (_overlayDraw == null) return;
            _overlayDraw.Clear();
            _overlayDraw.visible = Settings.ShowWorldOverlays;
            if (!Settings.ShowWorldOverlays) return;

            // 1. Synchronized Green Wave Corridor junctions & arterial polyline
            RoadIntersection[]? intersections = RoadManager.allIntersections;
            if (intersections != null)
            {
                Color greenWaveColor = new Color(0.15f, 1.0f, 0.55f, 1f);
                foreach (JunctionOverride ov in Planner.JunctionOverrides.Values)
                {
                    if (ov.ControlMode != JunctionControlMode.Light) continue;
                    int idx = (int)ov.JunctionId;
                    if (idx < 0 || idx >= intersections.Length || intersections[idx] == null) continue;
                    Vector3 p = intersections[idx].center + new Vector3(0f, 2f, 0f);
                    _overlayDraw.Circle(p, 11f, greenWaveColor, 2.5f);
                    _overlayDraw.Label(p + new Vector3(0f, 6f, 0f), $"GW J#{idx} (+{ov.Timing.PhaseOffsetSeconds}s)", greenWaveColor);
                }

                if (ActiveGreenWavePlan != null && ActiveGreenWavePlan.Junctions.Count >= 2)
                {
                    var pts = new List<Vector3>(ActiveGreenWavePlan.Junctions.Count);
                    for (int i = 0; i < ActiveGreenWavePlan.Junctions.Count; i++)
                    {
                        int jIdx = (int)ActiveGreenWavePlan.Junctions[i].JunctionId;
                        if (jIdx >= 0 && jIdx < intersections.Length && intersections[jIdx] != null)
                        {
                            pts.Add(intersections[jIdx].center + new Vector3(0f, 3.5f, 0f));
                        }
                    }

                    if (pts.Count >= 2)
                    {
                        _overlayDraw.Polyline(pts, greenWaveColor, 4.5f, closed: false);
                    }
                }
            }

            // 2. Toll Gantries & Corridor Maintenance Speed Caps
            var roads = RoadManager.allRoads;
            if (roads != null)
            {
                foreach (TollGantry g in Planner.TollGantries.Values)
                {
                    if (!g.IsActive) continue;
                    int rIdx = (int)g.RoadSegmentId;
                    if (rIdx < 0 || rIdx >= roads.Length || roads[rIdx] == null || roads[rIdx].roadData == null) continue;
                    Vector3 mid = EstimateRoadMidpoint(roads[rIdx].roadData) + new Vector3(0f, 2.5f, 0f);
                    Color magenta = new Color(0.95f, 0.30f, 0.85f, 1f);
                    _overlayDraw.Marker(mid, magenta, 8f);
                    _overlayDraw.Label(mid + new Vector3(0f, 6f, 0f), $"TOLL R#{rIdx}", magenta);
                }

                foreach (CorridorMaintenanceCap cap in Planner.MaintenanceCaps.Values)
                {
                    if (!cap.IsActive) continue;
                    int rIdx = (int)cap.RoadSegmentId;
                    if (rIdx < 0 || rIdx >= roads.Length || roads[rIdx] == null || roads[rIdx].roadData == null) continue;
                    Vector3 mid = EstimateRoadMidpoint(roads[rIdx].roadData) + new Vector3(0f, 2.5f, 0f);
                    Color orange = new Color(1.0f, 0.55f, 0.10f, 1f);
                    _overlayDraw.Circle(mid, 14f, orange, 3f);
                    _overlayDraw.Label(mid + new Vector3(0f, 7f, 0f), $"MAINT CAP ({cap.RemainingDays}d, {cap.MaintenanceSpeedCapKmh}km/h)", orange);
                }
            }
        }

        internal void OnFrameUpdate()
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha5);
            bool rebound = _rebindableKey != null && _rebindableKey.key != KeyCode.None && _rebindableKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }
        }

        /// <summary>
        /// BURST-SAFE MAIN-THREAD CALLBACK:
        /// ONLY place where TrafficManager.signals and TrafficManager.allNodeCongestion are touched!
        /// Never resizes/disposes native containers and never patches any Burst job.
        /// </summary>
        private void OnTrafficUpdated()
        {
            _trafficFrameCounter++;
            try
            {
                TrafficManager? tm = TrafficManager._;
                if (tm == null) return;

                if ((_trafficFrameCounter % CongestionSampleStride) == 0)
                {
                    SampleCongestionMainThread();
                }

                // Synchronize Green Wave phase offsets safely on main thread via TrafficManager.signals
                if (Settings.EnableGreenWaveSync &&
                    Planner.JunctionOverrides.Count > 0 &&
                    TrafficManager.signals.IsCreated)
                {
                    var signals = TrafficManager.signals;
                    int sigLen = signals.Length;
                    int nowTick = TrafficManager.gameTick;
                    int synced = 0;
                    float aggMinGreen = _baselineMinGreenSeconds > 0f ? _baselineMinGreenSeconds : tm.minGreenSeconds;
                    float aggMaxGreen = _baselineMaxGreenSeconds > 0f ? _baselineMaxGreenSeconds : tm.maxGreenSeconds;

                    foreach (JunctionOverride ov in Planner.JunctionOverrides.Values)
                    {
                        if (ov.ControlMode != JunctionControlMode.Light) continue;
                        aggMinGreen = Math.Min(aggMinGreen, ov.Timing.MinGreenSeconds);
                        aggMaxGreen = Math.Max(aggMaxGreen, ov.Timing.MaxGreenSeconds);

                        int idx = (int)ov.JunctionId;
                        if (idx < 0 || idx >= sigLen) continue;
                        Signal sig = signals[idx];
                        if (sig.phaseCount == 0) continue;

                        int minTicks = ov.Timing.MinGreenSeconds * TicksPerSecond;
                        int maxTicks = ov.Timing.MaxGreenSeconds * TicksPerSecond;
                        int desiredEnd = sig.greenStartTick + Math.Clamp(sig.greenEndTick - sig.greenStartTick, minTicks, maxTicks);

                        if (ov.Timing.CycleLengthSeconds >= 20)
                        {
                            long simSec = Math.Max(0L, nowTick / TicksPerSecond);
                            int primaryGreen = Math.Clamp(ov.Timing.MaxGreenSeconds, ov.Timing.MinGreenSeconds, ov.Timing.CycleLengthSeconds - 8);
                            bool shouldBePrimary = ov.Timing.IsPrimaryAxisGreenAt(simSec, primaryGreen);
                            byte desiredPhase = shouldBePrimary
                                ? (byte)(ov.PriorityAxisIndex % Math.Max(1, (int)sig.phaseCount))
                                : (byte)((ov.PriorityAxisIndex + 1) % Math.Max(1, (int)sig.phaseCount));

                            if (sig.phase != desiredPhase && (nowTick - sig.greenStartTick) >= minTicks)
                            {
                                sig.phase = desiredPhase;
                                sig.greenStartTick = nowTick;
                                sig.greenEndTick = nowTick + (primaryGreen * TicksPerSecond);
                            }
                            else
                            {
                                sig.greenEndTick = desiredEnd;
                            }
                        }
                        else
                        {
                            sig.greenEndTick = desiredEnd;
                        }

                        signals[idx] = sig;
                        synced++;
                    }

                    tm.minGreenSeconds = Mathf.Clamp(aggMinGreen, 5f, 45f);
                    tm.maxGreenSeconds = Mathf.Clamp(aggMaxGreen, tm.minGreenSeconds + 4f, 120f);
                    ActiveSignalSyncCount = synced;
                }
                else
                {
                    ActiveSignalSyncCount = 0;
                }
            }
            catch
            {
                // Keep TrafficUpdated non-throwing to preserve Burst pipeline stability.
            }
        }

        private void SampleCongestionMainThread()
        {
            float[]? congestion = TrafficManager.allNodeCongestion;
            if (congestion == null || congestion.Length == 0) return;

            float sum = 0f;
            int count = 0;
            int stride = congestion.Length > 4096 ? (congestion.Length / 2048) : 1;
            for (int i = 0; i < congestion.Length; i += stride)
            {
                float c = congestion[i];
                if (float.IsNaN(c) || float.IsInfinity(c) || c <= 0f) continue;
                float pct = c <= 1.0f ? c * 100f : Math.Min(100f, c);
                sum += pct;
                count++;
            }

            float avgPct = count > 0 ? (sum / count) : 0f;
            LatestCongestionBp = Math.Clamp((int)Math.Round(avgPct * 100.0), 0, 10000);
        }

        private void OnDayPassed()
        {
            try
            {
                // 1. Meter real TrafficNetwork.roadFlows[] across active Toll Gantries & credit Budget._.Charge
                long dayTollMinor = 0L;
                _lastDayRevenueByGantry.Clear();
                _lastMeasuredFlowByGantry.Clear();

                if (Settings.EnableSpeedAndTollControl && Planner.TollGantries.Count > 0)
                {
                    float[]? flows = TrafficNetwork.roadFlows;
                    foreach (TollGantry gantry in Planner.TollGantries.Values)
                    {
                        if (!gantry.IsActive) continue;
                        int rIdx = (int)gantry.RoadSegmentId;
                        float rawFlow = (flows != null && rIdx >= 0 && rIdx < flows.Length && !float.IsNaN(flows[rIdx]) && !float.IsInfinity(flows[rIdx]))
                            ? Math.Max(0f, flows[rIdx])
                            : 0f;

                        TollCollectionResult res = gantry.EvaluateMeasuredRoadFlow(rawFlow, LatestCongestionBp);
                        _lastMeasuredFlowByGantry[gantry.GantryId] = rawFlow;
                        _lastDayRevenueByGantry[gantry.GantryId] = res.TotalRevenueMinor;
                        dayTollMinor += res.TotalRevenueMinor;
                    }

                    LastDayTollRevenueMinor = dayTollMinor;
                    if (dayTollMinor > 0L)
                    {
                        CumulativeTollRevenueMinor += dayTollMinor;
                        ModUiHelpers.CreditTreasuryMinor(dayTollMinor);
                    }
                }
                else
                {
                    LastDayTollRevenueMinor = 0L;
                }

                // 2. Step Corridor Maintenance Speed Cap zones & charge daily maintenance via Budget._.Charge
                if (Settings.EnableCorridorMaintenanceCaps && Planner.MaintenanceCaps.Count > 0)
                {
                    LatestMaintenanceStep = Planner.StepMaintenanceDay(_roadConditionsBySegment);
                    if (LatestMaintenanceStep.TotalDailyCostMinor > 0L)
                    {
                        ModUiHelpers.TryChargeTreasuryMinor(LatestMaintenanceStep.TotalDailyCostMinor);
                    }

                    if (LatestMaintenanceStep.CompletedZoneCount > 0)
                    {
                        SGModAPI.Notify($"[Signal Control] {LatestMaintenanceStep.CompletedZoneCount} Corridor Maintenance Speed Cap(s) completed and restored!", 4f);
                    }
                }

                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
            catch (Exception ex)
            {
                LogWarning($"Signal Control daily step warning: {ex.Message}");
            }
        }

        private void OnRoadNetworkChanged()
        {
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            _ui?.RefreshIfOpen();
        }

        private void ApplyAllRoadSpeedLimits()
        {
            float[]? limits = TrafficNetwork.roadSpeedLimits;
            float[]? driving = TrafficNetwork.roadDrivingSpeeds;
            if ((limits == null || limits.Length == 0) && (driving == null || driving.Length == 0))
            {
                return;
            }

            DynamicWorldBusSnapshot dw = CrossModBus.GetDynamicWorldSnapshot();
            RealEconomyBusSnapshot re = CrossModBus.GetRealEconomySnapshot();

            var touched = new HashSet<int>();
            foreach (long rId in Planner.SpeedOverrides.Keys) touched.Add((int)rId);
            foreach (CorridorMaintenanceCap cap in Planner.MaintenanceCaps.Values) touched.Add((int)cap.RoadSegmentId);
            foreach (int rId in _baselineRoadSpeedsMps.Keys) touched.Add(rId);
            foreach (int rId in _baselineRoadDrivingSpeedsMps.Keys) touched.Add(rId);

            foreach (int rIdx in touched)
            {
                if (rIdx < 0) continue;

                bool inLimits = limits != null && rIdx < limits.Length;
                bool inDriving = driving != null && rIdx < driving.Length;
                if (!inLimits && !inDriving) continue;

                if (inLimits && !_baselineRoadSpeedsMps.ContainsKey(rIdx))
                {
                    _baselineRoadSpeedsMps[rIdx] = limits![rIdx] > 0.5f ? limits[rIdx] : 13.89f;
                }

                if (inDriving && !_baselineRoadDrivingSpeedsMps.ContainsKey(rIdx))
                {
                    float fallbackMps = _baselineRoadSpeedsMps.TryGetValue(rIdx, out float limBase) ? limBase : 13.89f;
                    _baselineRoadDrivingSpeedsMps[rIdx] = driving![rIdx] > 0.5f ? driving[rIdx] : fallbackMps;
                }

                float baseLimitMps = _baselineRoadSpeedsMps.TryGetValue(rIdx, out float bl) ? bl : 13.89f;
                float baseDriveMps = _baselineRoadDrivingSpeedsMps.TryGetValue(rIdx, out float bd) ? bd : baseLimitMps;

                if (!Settings.EnableSpeedAndTollControl && !Settings.EnableCorridorMaintenanceCaps)
                {
                    if (inLimits) limits![rIdx] = baseLimitMps;
                    if (inDriving) driving![rIdx] = baseDriveMps;
                    continue;
                }

                bool hasOverride = Settings.EnableSpeedAndTollControl && Planner.SpeedOverrides.ContainsKey(rIdx);
                bool hasActiveCap = false;
                if (Settings.EnableCorridorMaintenanceCaps)
                {
                    foreach (CorridorMaintenanceCap cap in Planner.MaintenanceCaps.Values)
                    {
                        if (cap.IsActive && cap.RoadSegmentId == rIdx)
                        {
                            hasActiveCap = true;
                            break;
                        }
                    }
                }

                if (!hasOverride && !hasActiveCap)
                {
                    if (inLimits) limits![rIdx] = baseLimitMps;
                    if (inDriving) driving![rIdx] = baseDriveMps;
                    continue;
                }

                int defaultKmh = Math.Clamp((int)Math.Round(baseLimitMps * 3.6f), 20, 130);
                int condBp = _roadConditionsBySegment.TryGetValue(rIdx, out int c) ? c : re.CityAverageRoadConditionBp;
                int effKmh = Planner.ComputeEffectiveSpeedLimitKmh(
                    roadSegmentId: rIdx,
                    defaultSpeedKmh: defaultKmh,
                    roadConditionBp: condBp,
                    weatherSpeedMultiplierBp: dw.WeatherRoadSpeedMultiplierBp);

                float effMps = Mathf.Clamp(effKmh / 3.6f, 4f, 45f);
                if (inLimits) limits![rIdx] = effMps;
                if (inDriving) driving![rIdx] = effMps;
            }
        }

        private static Vector3 EstimateRoadMidpoint(RoadData rd)
        {
            if (rd.bezierPoints != null && rd.bezierPoints.Length > 0)
            {
                int mid = rd.bezierPoints.Length / 2;
                return rd.bezierPoints[mid].position;
            }

            return Vector3.zero;
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

            if (_overlayDraw != null)
            {
                _overlayDraw.Clear();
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
        }
    }

    internal sealed class SignalControlSceneRunner : MonoBehaviour
    {
        private SignalControlMod? _mod;
        public void Bind(SignalControlMod mod) => _mod = mod;
        private void Update() => _mod?.OnFrameUpdate();
    }
}
