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
    public readonly struct LiveJunctionSummary
    {
        public int Index { get; }
        public Vector3 Center { get; }
        public int BranchCount { get; }
        public JunctionControlMode CurrentMode { get; }
        public LiveJunctionSummary(int index, Vector3 center, int branchCount, JunctionControlMode currentMode)
        {
            Index = index;
            Center = center;
            BranchCount = branchCount;
            CurrentMode = currentMode;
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
    /// Mod 5: CSM: Signal & Street Control ΓÇö Burst-safe TM:PE-lite!
    /// ZERO Harmony patches on any Burst job. TrafficManager.signals and allNodeCongestion are touched
    /// EXCLUSIVELY on the Unity main thread inside SGModAPI.TrafficUpdated.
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
        public RoadWorksStepResult? LatestRoadWorksStep { get; private set; }
        public int LatestCongestionBp { get; private set; }
        public long CumulativeTollRevenueMinor { get; private set; }
        public long LastDayTollRevenueMinor { get; private set; }
        public int ActiveSignalSyncCount { get; private set; }
        private readonly Dictionary<int, float> _baselineRoadSpeedsMps = new Dictionary<int, float>();
        private readonly Dictionary<long, int> _roadConditionsBySegment = new Dictionary<long, int>();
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
            Log($"{ModBuildInfo.SignalControlTitle} v{ModBuildInfo.Version} ({sha}) loaded (Burst-safe: 0 Burst patches; TrafficUpdated main-thread only). {Playset.SummaryLine}");
        }
        public override void OnSceneReady()
        {
            Planner = new TrafficControlPlanner();
            ActiveGreenWavePlan = null;
            LatestRoadWorksStep = null;
            LatestCongestionBp = 0;
            CumulativeTollRevenueMinor = 0L;
            LastDayTollRevenueMinor = 0L;
            ActiveSignalSyncCount = 0;
            _baselineRoadSpeedsMps.Clear();
            _roadConditionsBySegment.Clear();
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
                    Log($"Loaded Signal Control save ({Planner.JunctionOverrides.Count} junctions, {Planner.SpeedOverrides.Count} speed overrides, {Planner.TollGantries.Count} toll gantries, {Planner.RoadWorksZones.Count} road works).");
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
            ApplyAllManagedJunctionOverrides();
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
            ui.AddHeader($"{ModBuildInfo.SignalControlTitle} v{ModBuildInfo.Version} (git {sha}) ΓÇö Load Proof");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+5  |  {ModBuildInfo.FormatMapSummary(MapInfo)}");
            ui.AddText($"Soft-Stacking (2A): {Playset.SummaryLine}");
            ui.AddText("Burst Safety: VERIFIED ΓÇö 0 Burst job Harmony patches; TrafficManager.signals & congestion touched strictly inside SGModAPI.TrafficUpdated.");
            ui.AddHeader("Subsystem Toggles");
            ui.AddToggle("Enable Junction Control & Signal Timing Overrides", Settings.EnableJunctionOverrides, v =>
            {
                Settings.EnableJunctionOverrides = v;
                SGModSettings.Save(this, Settings);
                ApplyAllManagedJunctionOverrides();
                RedrawWorldOverlays();
            });
            ui.AddToggle("Enable Green Wave Corridor Synchronization", Settings.EnableGreenWaveSync, v =>
            {
                Settings.EnableGreenWaveSync = v;
                SGModSettings.Save(this, Settings);
                RedrawWorldOverlays();
            });
            ui.AddToggle("Enable Speed Limit Overrides & Dynamic Toll Gantries", Settings.EnableSpeedAndTollControl, v =>
            {
                Settings.EnableSpeedAndTollControl = v;
                SGModSettings.Save(this, Settings);
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
            });
            ui.AddToggle("Enable Scheduled Road Works Maintenance Zones", Settings.EnableRoadWorksZones, v =>
            {
                Settings.EnableRoadWorksZones = v;
                SGModSettings.Save(this, Settings);
                ApplyAllRoadSpeedLimits();
                RedrawWorldOverlays();
            });
            ui.AddToggle("Render SGModDraw World Overlays (Junctions, Green Waves, Tolls, Road Works)", Settings.ShowWorldOverlays, v =>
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
        public List<LiveJunctionSummary> GetLiveJunctions(int maxCount)
        {
            var list = new List<LiveJunctionSummary>();
            RoadIntersection[]? arr = RoadManager.allIntersections;
            if (arr == null) return list;
            int limit = arr.Length;
            if (RoadManager.nextAvailableIntersectionIndex > 0 && RoadManager.nextAvailableIntersectionIndex < limit)
            {
                limit = RoadManager.nextAvailableIntersectionIndex;
            }
            for (int i = 0; i < limit && list.Count < maxCount; i++)
            {
                RoadIntersection? ri = arr[i];
                if (ri == null) continue;
                int branches = ri.splinesBranch != null ? ri.splinesBranch.Count : 0;
                if (branches < 2) continue;
                JunctionControlMode mode = ReadJunctionMode(ri);
                list.Add(new LiveJunctionSummary(ri.allIntersectionsIndex >= 0 ? ri.allIntersectionsIndex : i, ri.center, branches, mode));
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
                float flow = (flows != null && roadIdx >= 0 && roadIdx < flows.Length) ? Math.Max(0f, flows[roadIdx]) : 0f;
                list.Add(new LiveRoadSummary(roadIdx, mid, kmh, flow));
            }
            return list;
        }
        public void SetJunctionOverride(int junctionId, JunctionControlMode mode, int minGreen, int maxGreen, bool tsp)
        {
            int cycle = Math.Clamp(maxGreen + 15, 30, 150);
            var timing = new SignalTimingBounds(
                minGreenSeconds: Math.Clamp(minGreen, 6, 40),
                maxGreenSeconds: Math.Clamp(maxGreen, Math.Max(minGreen, 12), 90),
                yellowSeconds: 3,
                allRedSeconds: 2,
                cycleLengthSeconds: cycle,
                phaseOffsetSeconds: 0);
            var ov = new JunctionOverride(junctionId, mode, timing, priorityAxisIndex: 0, transitSignalPriority: tsp);
            Planner.SetJunctionOverride(ov);
            ApplySingleJunctionOverride(junctionId, ov);
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Junction #{junctionId} set to {mode} (Green {timing.MinGreenSeconds}-{timing.MaxGreenSeconds}s).", 3.5f);
            _ui?.RefreshIfOpen();
        }
        public void ClearJunctionOverride(int junctionId)
        {
            if (Planner.RemoveJunctionOverride(junctionId))
            {
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
        }
        public bool BuildAutoGreenWaveCorridor(int cycleLengthSeconds, int targetSpeedKmh, out string message)
        {
            List<LiveJunctionSummary> junctions = GetLiveJunctions(64);
            if (junctions.Count < 2)
            {
                message = "Need at least 2 intersections in the city to coordinate a Green Wave corridor.";
                SGModAPI.Notify($"[Signal Control] {message}", 4f);
                return false;
            }
            // Pick a spatial chain of up to 4 nearest sequential junctions
            var chain = new List<LiveJunctionSummary> { junctions[0] };
            var used = new HashSet<int> { junctions[0].Index };
            while (chain.Count < 4 && chain.Count < junctions.Count)
            {
                LiveJunctionSummary last = chain[chain.Count - 1];
                int bestIdx = -1;
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < junctions.Count; i++)
                {
                    if (used.Contains(junctions[i].Index)) continue;
                    float d = Vector3.Distance(last.Center, junctions[i].Center);
                    if (d >= 20f && d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;
                chain.Add(junctions[bestIdx]);
                used.Add(junctions[bestIdx].Index);
            }
            if (chain.Count < 2)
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
            Planner.ApplyGreenWavePlan(plan, transitSignalPriority: true);
            ActiveGreenWavePlan = plan;
            ApplyAllManagedJunctionOverrides();
            RedrawWorldOverlays();
            message = $"Green Wave synchronized across {plan.Junctions.Count} junctions ({plan.TotalDistanceMeters}m, reverse sync {ModUiHelpers.FormatBpPercent(plan.ReverseDirectionSyncBp)}).";
            SGModAPI.Notify($"[Signal Control] {message}", 4.5f);
            _ui?.RefreshIfOpen();
            return true;
        }
        public void SetRoadSpeedOverride(int roadIndex, int baseKmh, int overrideKmh, bool truckBan, bool busOnly)
        {
            var ov = new RoadSpeedOverride(
                roadSegmentId: roadIndex,
                baseSpeedLimitKmh: Math.Clamp(baseKmh, 20, 130),
                overrideSpeedLimitKmh: Math.Clamp(overrideKmh, 20, 130),
                heavyTruckBan: truckBan,
                busOnlyLane: busOnly);
            Planner.SetRoadSpeedOverride(ov);
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Road #{roadIndex} speed set to {ov.OverrideSpeedLimitKmh} km/h.", 3.5f);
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
            SGModAPI.Notify($"[Signal Control] Toll gantry '{id}' deployed on Road #{roadIndex}.", 3.5f);
            _ui?.RefreshIfOpen();
        }
        public void RemoveTollGantry(string gantryId)
        {
            if (Planner.RemoveTollGantry(gantryId))
            {
                RedrawWorldOverlays();
                _ui?.RefreshIfOpen();
            }
        }
        public void ScheduleRoadWorks(int roadIndex, int durationDays, int speedCapKmh)
        {
            string id = $"works_r{roadIndex}";
            var zone = new RoadWorksZone(
                zoneId: id,
                roadSegmentId: roadIndex,
                targetConditionBp: 10000,
                repairRateBpPerDay: 500,
                workZoneSpeedCapKmh: Math.Clamp(speedCapKmh, 20, 60),
                laneCapacityPenaltyBp: 3500,
                dailyMaintenanceCostMinor: 1_500_00L,
                remainingDays: Math.Clamp(durationDays, 2, 30),
                isActive: true);
            if (!_roadConditionsBySegment.ContainsKey(roadIndex))
            {
                _roadConditionsBySegment[roadIndex] = 6500;
            }
            Planner.AddOrUpdateRoadWorks(zone);
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            SGModAPI.Notify($"[Signal Control] Road Works scheduled on Road #{roadIndex} ({zone.RemainingDays} days, cap {zone.WorkZoneSpeedCapKmh} km/h).", 4f);
            _ui?.RefreshIfOpen();
        }
        public void RemoveRoadWorks(string zoneId)
        {
            if (Planner.RemoveRoadWorks(zoneId))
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
            // 1. Controlled Junctions
            RoadIntersection[]? intersections = RoadManager.allIntersections;
            if (intersections != null)
            {
                foreach (JunctionOverride ov in Planner.JunctionOverrides.Values)
                {
                    int idx = (int)ov.JunctionId;
                    if (idx < 0 || idx >= intersections.Length || intersections[idx] == null) continue;
                    Vector3 p = intersections[idx].center + new Vector3(0f, 2f, 0f);
                    Color c = ov.ControlMode switch
                    {
                        JunctionControlMode.Light => new Color(0.20f, 0.90f, 0.40f, 1f),
                        JunctionControlMode.Stop => new Color(0.95f, 0.25f, 0.25f, 1f),
                        JunctionControlMode.Yield => new Color(0.96f, 0.80f, 0.20f, 1f),
                        _ => new Color(0.25f, 0.85f, 0.95f, 1f)
                    };
                    _overlayDraw.Circle(p, 11f, c, 2.5f);
                    _overlayDraw.Label(p + new Vector3(0f, 6f, 0f), $"J#{idx} {ov.ControlMode} (+{ov.Timing.PhaseOffsetSeconds}s)", c);
                }
                // 2. Green Wave Corridor polyline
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
                        _overlayDraw.Polyline(pts, new Color(0.15f, 1.0f, 0.55f, 1f), 4.5f, closed: false);
                    }
                }
            }
            // 3. Toll Gantries & Road Works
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
                foreach (RoadWorksZone z in Planner.RoadWorksZones.Values)
                {
                    if (!z.IsActive) continue;
                    int rIdx = (int)z.RoadSegmentId;
                    if (rIdx < 0 || rIdx >= roads.Length || roads[rIdx] == null || roads[rIdx].roadData == null) continue;
                    Vector3 mid = EstimateRoadMidpoint(roads[rIdx].roadData) + new Vector3(0f, 2.5f, 0f);
                    Color orange = new Color(1.0f, 0.55f, 0.10f, 1f);
                    _overlayDraw.Circle(mid, 14f, orange, 3f);
                    _overlayDraw.Label(mid + new Vector3(0f, 7f, 0f), $"ROAD WORKS ({z.RemainingDays}d, {z.WorkZoneSpeedCapKmh}km/h)", orange);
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
                // Sample congestion every 30 traffic frames
                if ((_trafficFrameCounter % CongestionSampleStride) == 0)
                {
                    SampleCongestionMainThread();
                }
                // Synchronize signal timing bounds & Green Wave phase offsets safely on main thread
                if ((Settings.EnableJunctionOverrides || Settings.EnableGreenWaveSync) &&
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
                        if (Settings.EnableGreenWaveSync && ov.Timing.CycleLengthSeconds >= 20)
                        {
                            long simSec = Math.Max(0L, nowTick / TicksPerSecond);
                            int primaryGreen = Math.Clamp(ov.Timing.MaxGreenSeconds, ov.Timing.MinGreenSeconds, ov.Timing.CycleLengthSeconds - 8);
                            bool shouldBePrimary = ov.Timing.IsPrimaryAxisGreenAt(simSec, primaryGreen);
                            byte desiredPhase = shouldBePrimary ? (byte)(ov.PriorityAxisIndex % Math.Max(1, (int)sig.phaseCount)) : (byte)((ov.PriorityAxisIndex + 1) % Math.Max(1, (int)sig.phaseCount));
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
                // 1. Evaluate Toll Gantries & credit revenue via Budget._.Charge helper
                long dayTollMinor = 0L;
                if (Settings.EnableSpeedAndTollControl && Planner.TollGantries.Count > 0)
                {
                    float[]? flows = TrafficNetwork.roadFlows;
                    foreach (TollGantry gantry in Planner.TollGantries.Values)
                    {
                        if (!gantry.IsActive) continue;
                        int rIdx = (int)gantry.RoadSegmentId;
                        float rawFlow = (flows != null && rIdx >= 0 && rIdx < flows.Length && !float.IsNaN(flows[rIdx]))
                            ? Math.Max(0f, flows[rIdx])
                            : 0f;
                        int totalVeh = Math.Max(20, (int)Math.Round(rawFlow * 10f));
                        int freight = totalVeh / 6;
                        int passenger = totalVeh - freight;
                        TollCollectionResult res = gantry.EvaluateTraffic(passenger, freight, LatestCongestionBp);
                        dayTollMinor += res.TotalRevenueMinor;
                    }
                    LastDayTollRevenueMinor = dayTollMinor;
                    if (dayTollMinor > 0L)
                    {
                        CumulativeTollRevenueMinor += dayTollMinor;
                        ModUiHelpers.CreditTreasuryMinor(dayTollMinor);
                    }
                }
                // 2. Step Road Works zones & charge daily maintenance
                if (Settings.EnableRoadWorksZones && Planner.RoadWorksZones.Count > 0)
                {
                    LatestRoadWorksStep = Planner.StepRoadWorksDay(_roadConditionsBySegment);
                    if (LatestRoadWorksStep.TotalDailyCostMinor > 0L)
                    {
                        ModUiHelpers.TryChargeTreasuryMinor(LatestRoadWorksStep.TotalDailyCostMinor);
                    }
                    if (LatestRoadWorksStep.CompletedZoneCount > 0)
                    {
                        SGModAPI.Notify($"[Signal Control] {LatestRoadWorksStep.CompletedZoneCount} Road Works zone(s) completed and reopened!", 4f);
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
            ApplyAllManagedJunctionOverrides();
            ApplyAllRoadSpeedLimits();
            RedrawWorldOverlays();
            _ui?.RefreshIfOpen();
        }
        private void ApplyAllManagedJunctionOverrides()
        {
            if (!Settings.EnableJunctionOverrides) return;
            foreach (KeyValuePair<long, JunctionOverride> kv in Planner.JunctionOverrides)
            {
                ApplySingleJunctionOverride((int)kv.Key, kv.Value);
            }
        }
        private static void ApplySingleJunctionOverride(int junctionId, JunctionOverride ov)
        {
            RoadIntersection[]? intersections = RoadManager.allIntersections;
            if (intersections == null || junctionId < 0 || junctionId >= intersections.Length) return;
            RoadIntersection? ri = intersections[junctionId];
            if (ri == null) return;
            byte modeByte = (byte)ov.ControlMode;
            if (ri.controls != null)
            {
                for (int i = 0; i < ri.controls.Length; i++)
                {
                    ri.controls[i] = modeByte;
                }
            }
            if (ri.branchControl != null)
            {
                for (int i = 0; i < ri.branchControl.Length; i++)
                {
                    ri.branchControl[i] = modeByte;
                }
            }
            if (ov.ControlMode == JunctionControlMode.Light)
            {
                if (ri.lightPhases == 0)
                {
                    ri.lightPhases = Math.Max((byte)2, ri.phaseCount);
                }
            }
        }
        private void ApplyAllRoadSpeedLimits()
        {
            float[]? limits = TrafficNetwork.roadSpeedLimits;
            if (limits == null || limits.Length == 0) return;
            DynamicWorldBusSnapshot dw = CrossModBus.GetDynamicWorldSnapshot();
            RealEconomyBusSnapshot re = CrossModBus.GetRealEconomySnapshot();
            var touched = new HashSet<int>();
            foreach (long rId in Planner.SpeedOverrides.Keys) touched.Add((int)rId);
            foreach (RoadWorksZone z in Planner.RoadWorksZones.Values) touched.Add((int)z.RoadSegmentId);
            foreach (int rId in _baselineRoadSpeedsMps.Keys) touched.Add(rId);
            foreach (int rIdx in touched)
            {
                if (rIdx < 0 || rIdx >= limits.Length) continue;
                if (!_baselineRoadSpeedsMps.TryGetValue(rIdx, out float baseMps))
                {
                    baseMps = limits[rIdx] > 0.5f ? limits[rIdx] : 13.89f;
                    _baselineRoadSpeedsMps[rIdx] = baseMps;
                }
                if (!Settings.EnableSpeedAndTollControl && !Settings.EnableRoadWorksZones)
                {
                    limits[rIdx] = baseMps;
                    continue;
                }
                int defaultKmh = Math.Clamp((int)Math.Round(baseMps * 3.6f), 20, 130);
                int condBp = _roadConditionsBySegment.TryGetValue(rIdx, out int c) ? c : re.CityAverageRoadConditionBp;
                int effKmh = Planner.ComputeEffectiveSpeedLimitKmh(
                    roadSegmentId: rIdx,
                    defaultSpeedKmh: defaultKmh,
                    roadConditionBp: condBp,
                    weatherSpeedMultiplierBp: dw.WeatherRoadSpeedMultiplierBp);
                limits[rIdx] = Mathf.Clamp(effKmh / 3.6f, 4f, 45f);
            }
        }
        private static JunctionControlMode ReadJunctionMode(RoadIntersection ri)
        {
            if (ri.controls != null && ri.controls.Length > 0)
            {
                return (JunctionControlMode)Math.Clamp((int)ri.controls[0], 0, 3);
            }
            if (ri.branchControl != null && ri.branchControl.Length > 0)
            {
                return (JunctionControlMode)Math.Clamp((int)ri.branchControl[0], 0, 3);
            }
            return ri.lightPhases > 0 ? JunctionControlMode.Light : JunctionControlMode.Free;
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