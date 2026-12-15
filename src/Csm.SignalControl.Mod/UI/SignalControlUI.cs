using System;
using System.Collections.Generic;
using Csm.Optimality.Core.TrafficControl;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Csm.SignalControl.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 4-tab window for Mod 5 (CSM: Signal & Street Control):
    /// Junction & Signals, Green Wave Corridors, Speed & Tolls, Road Works.
    /// </summary>
    internal sealed class SignalControlUI : IDisposable
    {
        private const float WindowWidth = 1540f;
        private const float WindowHeight = 1040f;
        private const float Padding = 24f;
        private readonly SignalControlMod _mod;
        private RectTransform? _window;
        private RectTransform? _tabBody;
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTab;
        private int _gwCycleSeconds = 60;
        private int _gwTargetSpeedKmh = 50;
        public bool IsOpen => _window != null;
        public SignalControlUI(SignalControlMod mod)
        {
            _mod = mod ?? throw new ArgumentNullException(nameof(mod));
        }
        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }
        public void Open()
        {
            if (IsOpen || SGModUIResources._ == null) return;
            SGModUIResources kit = SGModUIResources._;
            _window = kit.CreateWindow("CSM: Signal & Street Control (Burst-Safe)", WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);
            string[] tabs = { "Junction & Signals", "Green Wave Corridors", "Speed & Tolls", "Road Works" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 36f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 56f, () => SelectTab(idx), 23f);
                _tabButtons.Add(btn);
            }
            _tabBody = SGModUIResources.CreateContainer(content, "SignalControlTabBody", Padding, 84f, WindowWidth - (Padding * 2f), WindowHeight - 170f);
            SelectTab(_activeTab);
        }
        public void Close()
        {
            if (_window == null) return;
            GameObject go = _window.gameObject;
            _window = null;
            _tabBody = null;
            _tabButtons.Clear();
            SGModUIResources.CloseWindow(go, null);
        }
        public void RefreshIfOpen()
        {
            if (IsOpen) RebuildActiveTab();
        }
        public void Dispose() => Close();
        private void OnWindowClosed()
        {
            _window = null;
            _tabBody = null;
            _tabButtons.Clear();
        }
        private void SelectTab(int index)
        {
            _activeTab = Math.Clamp(index, 0, 3);
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                SGModUIResources._?.SetButtonColors(_tabButtons[i], i == _activeTab);
            }
            RebuildActiveTab();
        }
        private void RebuildActiveTab()
        {
            if (_tabBody == null || SGModUIResources._ == null) return;
            for (int i = _tabBody.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_tabBody.GetChild(i).gameObject);
            }
            switch (_activeTab)
            {
                case 0: BuildJunctionsTab(_tabBody); break;
                case 1: BuildGreenWaveTab(_tabBody); break;
                case 2: BuildSpeedTollsTab(_tabBody); break;
                default: BuildRoadWorksTab(_tabBody); break;
            }
        }
        private void BuildJunctionsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 108f, false);
            kit.CreateLabel(header, $"Managed Junction Overrides: {_mod.Planner.JunctionOverrides.Count}  |  Live Signals Synced: {_mod.ActiveSignalSyncCount}  |  Avg Congestion: {ModUiHelpers.FormatBpPercent(_mod.LatestCongestionBp)}", 22f, 14f, w - 44f, 40f, 25f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, "Burst-Safe Mode: Signal bounds & offsets sync strictly on main thread inside SGModAPI.TrafficUpdated (0 Burst patches).", 22f, 58f, w - 44f, 36f, 21f, TextAlignmentOptions.Left, false);
            List<LiveJunctionSummary> junctions = _mod.GetLiveJunctions(30);
            kit.CreateScrollList(host, 0f, 124f, w, h - 132f, out RectTransform listContent, 10f);
            if (junctions.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No multi-branch road intersections built yet.", 18f, 12f, w - 60f, 40f, 23f, TextAlignmentOptions.Left, false);
                return;
            }
            for (int i = 0; i < junctions.Count; i++)
            {
                LiveJunctionSummary j = junctions[i];
                bool hasOverride = _mod.Planner.JunctionOverrides.TryGetValue(j.Index, out JunctionOverride? ov);
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                string tag = hasOverride && ov != null ? $"[OVERRIDE: {ov.ControlMode}, Offset +{ov.Timing.PhaseOffsetSeconds}s]" : $"[VANILLA: {j.CurrentMode}]";
                kit.CreateLabel(row, $"Junction #{j.Index} ({j.BranchCount} branches) @ ({j.Center.x:0}, {j.Center.z:0})  {tag}", 18f, 12f, w - 580f, 36f, 23f, TextAlignmentOptions.Left, false);
                int jIdx = j.Index;
                kit.CreateButton(row, "Free", w - 540f, 22f, 104f, 48f, () => _mod.SetJunctionOverride(jIdx, JunctionControlMode.Free, 12, 45, false), 19f);
                kit.CreateButton(row, "Stop", w - 428f, 22f, 104f, 48f, () => _mod.SetJunctionOverride(jIdx, JunctionControlMode.Stop, 12, 45, false), 19f);
                kit.CreateButton(row, "Yield", w - 316f, 22f, 104f, 48f, () => _mod.SetJunctionOverride(jIdx, JunctionControlMode.Yield, 12, 45, false), 19f);
                kit.CreateButton(row, "Light", w - 204f, 22f, 104f, 48f, () => _mod.SetJunctionOverride(jIdx, JunctionControlMode.Light, 14, 48, true), 19f);
                if (hasOverride)
                {
                    kit.CreateButton(row, "X", w - 92f, 22f, 48f, 48f, () => _mod.ClearJunctionOverride(jIdx), 19f);
                }
            }
        }
        private void BuildGreenWaveTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 240f, false);
            float y = 18f;
            kit.CreateLabel(top, "Green Wave Arterial Corridor Coordinator (Zero-Drift Integer Millisecond Math)", 22f, y, w - 44f, 42f, 27f, TextAlignmentOptions.Left, false);
            y += 52f;
            kit.CreateLabel(top, $"Cycle Length: {_gwCycleSeconds}s   |   Target Progression Speed: {_gwTargetSpeedKmh} km/h", 22f, y, 680f, 40f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, "Cycle -10s", 720f, y - 4f, 148f, 44f, () => { _gwCycleSeconds = Math.Clamp(_gwCycleSeconds - 10, 40, 120); RebuildActiveTab(); }, 20f);
            kit.CreateButton(top, "Cycle +10s", 880f, y - 4f, 148f, 44f, () => { _gwCycleSeconds = Math.Clamp(_gwCycleSeconds + 10, 40, 120); RebuildActiveTab(); }, 20f);
            kit.CreateButton(top, "Speed -5", 1040f, y - 4f, 130f, 44f, () => { _gwTargetSpeedKmh = Math.Clamp(_gwTargetSpeedKmh - 5, 25, 80); RebuildActiveTab(); }, 20f);
            kit.CreateButton(top, "Speed +5", 1182f, y - 4f, 130f, 44f, () => { _gwTargetSpeedKmh = Math.Clamp(_gwTargetSpeedKmh + 5, 25, 80); RebuildActiveTab(); }, 20f);
            y += 62f;
            kit.CreateButton(top, "Auto-Detect & Synchronize Green Wave Corridor", 22f, y, 620f, 58f, () => _mod.BuildAutoGreenWaveCorridor(_gwCycleSeconds, _gwTargetSpeedKmh, out _), 24f);
            GreenWavePlan? plan = _mod.ActiveGreenWavePlan;
            kit.CreateScrollList(host, 0f, 256f, w, h - 264f, out RectTransform listContent, 10f);
            if (plan == null)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 72f);
                kit.CreateLabel(emptyRow, "No Green Wave corridor active yet. Click 'Auto-Detect & Synchronize' to link arterial intersections.", 18f, 14f, w - 60f, 44f, 23f, TextAlignmentOptions.Left, true);
                return;
            }
            RectTransform summary = SGModUIResources.AddRow(listContent, 80f);
            kit.CreatePanel(summary, 0f, 0f, w - 36f, 76f, false);
            kit.CreateLabel(summary, $"Corridor '{plan.CorridorId}'  |  Distance: {plan.TotalDistanceMeters}m  |  Ideal Travel: {plan.TotalIdealTravelTimeSeconds}s  |  Cycle: {plan.CycleLengthSeconds}s  |  Reverse Sync: {ModUiHelpers.FormatBpPercent(plan.ReverseDirectionSyncBp)}", 18f, 18f, w - 76f, 40f, 24f, TextAlignmentOptions.Left, false);
            for (int i = 0; i < plan.Junctions.Count; i++)
            {
                GreenWaveJunctionPlan jp = plan.Junctions[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 76f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 72f, false);
                kit.CreateLabel(row, $"Stop #{i + 1}: Junction #{jp.JunctionId}  |  Dist: {jp.CumulativeDistanceMeters}m  |  Ideal Arrival: +{jp.IdealTravelTimeSeconds}s  |  Phase Offset: +{jp.PhaseOffsetSeconds}s  |  Primary Green: {jp.PrimaryGreenSeconds}s", 18f, 16f, w - 76f, 40f, 23f, TextAlignmentOptions.Left, false);
            }
        }
        private void BuildSpeedTollsTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 108f, false);
            kit.CreateLabel(header, $"Speed Overrides: {_mod.Planner.SpeedOverrides.Count}  |  Active Toll Gantries: {_mod.Planner.TollGantries.Count}  |  Toll Revenue: {ModUiHelpers.FormatMinorCurrency(_mod.CumulativeTollRevenueMinor)} total ({ModUiHelpers.FormatMinorCurrency(_mod.LastDayTollRevenueMinor)}/day)", 22f, 14f, w - 44f, 40f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, "Speed edits write directly to TrafficNetwork.roadSpeedLimits[] and restore vanilla speeds on removal.", 22f, 58f, w - 44f, 36f, 21f, TextAlignmentOptions.Left, false);
            List<LiveRoadSummary> roads = _mod.GetLiveRoads(30);
            kit.CreateScrollList(host, 0f, 124f, w, h - 132f, out RectTransform listContent, 10f);
            if (roads.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 64f);
                kit.CreateLabel(emptyRow, "No roads found yet.", 18f, 12f, w - 60f, 40f, 23f, TextAlignmentOptions.Left, false);
                return;
            }
            for (int i = 0; i < roads.Count; i++)
            {
                LiveRoadSummary r = roads[i];
                bool hasSpeed = _mod.Planner.SpeedOverrides.TryGetValue(r.RoadIndex, out RoadSpeedOverride? sov);
                string gantryId = $"toll_r{r.RoadIndex}";
                bool hasToll = _mod.Planner.TollGantries.ContainsKey(gantryId);
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                string speedTag = hasSpeed && sov != null ? $"Override {sov.OverrideSpeedLimitKmh} km/h" : $"Vanilla {r.VanillaSpeedKmh} km/h";
                kit.CreateLabel(row, $"Road #{r.RoadIndex}  |  {speedTag}  |  Flow: {r.Flow:0.0}  |  {(hasToll ? "[TOLL ACTIVE]" : "No Toll")}", 18f, 24f, w - 620f, 40f, 23f, TextAlignmentOptions.Left, false);
                int rIdx = r.RoadIndex;
                int baseKmh = r.VanillaSpeedKmh;
                kit.CreateButton(row, "30 km/h", w - 580f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 30, true, false), 18f);
                kit.CreateButton(row, "60 km/h", w - 456f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 60, false, false), 18f);
                kit.CreateButton(row, "90 km/h", w - 332f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 90, false, false), 18f);
                if (!hasToll)
                {
                    kit.CreateButton(row, "+Toll", w - 208f, 22f, 108f, 48f, () => _mod.AddTollGantry(rIdx, 250L, 800L), 18f);
                }
                else
                {
                    kit.CreateButton(row, "-Toll", w - 208f, 22f, 108f, 48f, () => _mod.RemoveTollGantry(gantryId), 18f);
                }
                if (hasSpeed)
                {
                    kit.CreateButton(row, "Rst", w - 92f, 22f, 52f, 48f, () => _mod.RemoveRoadSpeedOverride(rIdx), 18f);
                }
            }
        }
        private void BuildRoadWorksTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 108f, false);
            int activeCount = _mod.Planner.RoadWorksZones.Count;
            long lastCost = _mod.LatestRoadWorksStep != null ? _mod.LatestRoadWorksStep.TotalDailyCostMinor : 0L;
            kit.CreateLabel(header, $"Scheduled Road Works Zones: {activeCount}  |  Last Daily Maintenance Cost: {ModUiHelpers.FormatMinorCurrency(lastCost)}", 22f, 14f, w - 44f, 40f, 25f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, "Active Road Works cap segment speed to 30 km/h, repair road condition daily, and auto-reopen when finished.", 22f, 58f, w - 44f, 36f, 21f, TextAlignmentOptions.Left, false);
            List<LiveRoadSummary> roads = _mod.GetLiveRoads(24);
            kit.CreateScrollList(host, 0f, 124f, w, h - 132f, out RectTransform listContent, 10f);
            for (int i = 0; i < roads.Count; i++)
            {
                LiveRoadSummary r = roads[i];
                string zoneId = $"works_r{r.RoadIndex}";
                bool hasZone = _mod.Planner.RoadWorksZones.TryGetValue(zoneId, out RoadWorksZone? zone);
                RectTransform row = SGModUIResources.AddRow(listContent, 88f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 84f, false);
                string status = hasZone && zone != null && zone.IsActive
                    ? $"[ACTIVE: {zone.RemainingDays}d left, Cap {zone.WorkZoneSpeedCapKmh} km/h]"
                    : "[OPEN]";
                kit.CreateLabel(row, $"Road #{r.RoadIndex} @ ({r.Midpoint.x:0}, {r.Midpoint.z:0})  {status}", 18f, 22f, w - 340f, 40f, 23f, TextAlignmentOptions.Left, false);
                int rIdx = r.RoadIndex;
                if (!hasZone || zone == null || !zone.IsActive)
                {
                    kit.CreateButton(row, "Start 7d Works", w - 280f, 18f, 224f, 48f, () => _mod.ScheduleRoadWorks(rIdx, 7, 30), 20f);
                }
                else
                {
                    kit.CreateButton(row, "Cancel Works", w - 280f, 18f, 224f, 48f, () => _mod.RemoveRoadWorks(zoneId), 20f);
                }
            }
        }
    }
}