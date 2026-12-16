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
    /// Native SGModUIResources 3-tab corridor traffic engineering window for Mod 5 (CSM: Signal &amp; Street Control):
    /// Green Wave Corridors, Speed &amp; Toll Gantries, Corridor Maintenance Speed Cap.
    /// Static per-junction stop/yield/crossing toggles are intentionally excluded.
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
        private bool _gwTransitPriority = true;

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
            _window = kit.CreateWindow("CSM: Signal & Street Control (Corridor Engineering)", WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);

            string[] tabs = { "Green Wave Corridors", "Speed & Toll Gantries", "Corridor Maintenance" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 24f) / tabs.Length;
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
            _activeTab = Math.Clamp(index, 0, 2);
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
                case 0: BuildGreenWaveTab(_tabBody); break;
                case 1: BuildSpeedTollsTab(_tabBody); break;
                default: BuildCorridorMaintenanceTab(_tabBody); break;
            }
        }

        private void BuildGreenWaveTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 268f, false);
            float y = 16f;
            kit.CreateLabel(top, "Green Wave Arterial Corridor Coordinator (2-12 Signalized Junctions, 0 Harmony Patches)", 22f, y, w - 44f, 40f, 26f, TextAlignmentOptions.Left, false);
            y += 44f;
            kit.CreateLabel(top, $"Synced Signals: {_mod.ActiveSignalSyncCount}  |  Avg Congestion: {ModUiHelpers.FormatBpPercent(_mod.LatestCongestionBp)}  |  {_mod.CompanionRoadStatus}", 22f, y, w - 44f, 36f, 20f, TextAlignmentOptions.Left, false);
            y += 44f;
            kit.CreateLabel(top, $"Cycle Length: {_gwCycleSeconds}s   |   Target Progression Speed: {_gwTargetSpeedKmh} km/h   |   TSP: {(_gwTransitPriority ? "ON" : "OFF")}", 22f, y, 680f, 40f, 23f, TextAlignmentOptions.Left, false);

            kit.CreateButton(top, "Cycle -10s", 710f, y - 4f, 144f, 44f, () => { _gwCycleSeconds = Math.Clamp(_gwCycleSeconds - 10, 40, 120); RebuildActiveTab(); }, 19f);
            kit.CreateButton(top, "Cycle +10s", 864f, y - 4f, 144f, 44f, () => { _gwCycleSeconds = Math.Clamp(_gwCycleSeconds + 10, 40, 120); RebuildActiveTab(); }, 19f);
            kit.CreateButton(top, "Speed -5", 1018f, y - 4f, 126f, 44f, () => { _gwTargetSpeedKmh = Math.Clamp(_gwTargetSpeedKmh - 5, 25, 80); RebuildActiveTab(); }, 19f);
            kit.CreateButton(top, "Speed +5", 1154f, y - 4f, 126f, 44f, () => { _gwTargetSpeedKmh = Math.Clamp(_gwTargetSpeedKmh + 5, 25, 80); RebuildActiveTab(); }, 19f);
            kit.CreateButton(top, _gwTransitPriority ? "TSP: ON" : "TSP: OFF", 1290f, y - 4f, 160f, 44f, () => { _gwTransitPriority = !_gwTransitPriority; RebuildActiveTab(); }, 19f);
            y += 58f;

            kit.CreateButton(top, "Auto-Detect & Synchronize Green Wave (2-12 Junctions)", 22f, y, 660f, 56f, () => _mod.BuildAutoGreenWaveCorridor(_gwCycleSeconds, _gwTargetSpeedKmh, _gwTransitPriority, out _), 23f);
            if (_mod.ActiveGreenWavePlan != null)
            {
                kit.CreateButton(top, "Clear Corridor", 700f, y, 220f, 56f, () => _mod.ClearGreenWaveCorridor(), 22f);
            }

            GreenWavePlan? plan = _mod.ActiveGreenWavePlan;
            kit.CreateScrollList(host, 0f, 284f, w, h - 292f, out RectTransform listContent, 10f);
            if (plan == null)
            {
                List<LiveSignalJunctionSummary> signalized = _mod.GetLiveSignalJunctions(24);
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 72f);
                kit.CreateLabel(emptyRow, $"No Green Wave corridor active yet. Detected {signalized.Count} multi-branch intersections; click 'Auto-Detect & Synchronize' to link 2-12 intersections via TrafficManager.signals.", 18f, 12f, w - 60f, 48f, 22f, TextAlignmentOptions.Left, true);
                return;
            }

            RectTransform summary = SGModUIResources.AddRow(listContent, 80f);
            kit.CreatePanel(summary, 0f, 0f, w - 36f, 76f, false);
            kit.CreateLabel(summary, $"Corridor '{plan.CorridorId}' ({plan.Junctions.Count} stops)  |  Distance: {plan.TotalDistanceMeters}m  |  Ideal Travel: {plan.TotalIdealTravelTimeSeconds}s  |  Cycle: {plan.CycleLengthSeconds}s  |  Reverse Sync: {ModUiHelpers.FormatBpPercent(plan.ReverseDirectionSyncBp)}", 18f, 18f, w - 76f, 40f, 23f, TextAlignmentOptions.Left, false);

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
            kit.CreateLabel(header, "Writes directly to TrafficNetwork.roadSpeedLimits[] & roadDrivingSpeeds[]; meters TrafficNetwork.roadFlows[] into Budget._.Charge.", 22f, 58f, w - 44f, 36f, 21f, TextAlignmentOptions.Left, false);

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
                string tollTag = hasToll
                    ? $"[TOLL {ModUiHelpers.FormatMinorCurrency(_mod.GetLastDayGantryRevenueMinor(gantryId))}/d]"
                    : "No Toll";
                kit.CreateLabel(row, $"Road #{r.RoadIndex}  |  {speedTag}  |  Flow: {r.Flow:0.0}  |  {tollTag}", 18f, 24f, w - 620f, 40f, 22f, TextAlignmentOptions.Left, false);

                int rIdx = r.RoadIndex;
                int baseKmh = r.VanillaSpeedKmh;
                kit.CreateButton(row, "30 km/h", w - 580f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 30), 18f);
                kit.CreateButton(row, "60 km/h", w - 456f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 60), 18f);
                kit.CreateButton(row, "90 km/h", w - 332f, 22f, 114f, 48f, () => _mod.SetRoadSpeedOverride(rIdx, baseKmh, 90), 18f);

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

        private void BuildCorridorMaintenanceTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 108f, false);
            int activeCount = 0;
            foreach (CorridorMaintenanceCap cap in _mod.Planner.MaintenanceCaps.Values)
            {
                if (cap.IsActive) activeCount++;
            }

            long lastCost = _mod.LatestMaintenanceStep != null ? _mod.LatestMaintenanceStep.TotalDailyCostMinor : 0L;
            kit.CreateLabel(header, $"Corridor Maintenance Speed Caps: {activeCount} active  |  Last Daily Maintenance Cost: {ModUiHelpers.FormatMinorCurrency(lastCost)}", 22f, 14f, w - 44f, 40f, 24f, TextAlignmentOptions.Left, false);
            kit.CreateLabel(header, "Enforces temporary 30 km/h work-zone caps on TrafficNetwork.roadSpeedLimits[] & roadDrivingSpeeds[] while repairing road condition.", 22f, 58f, w - 44f, 36f, 21f, TextAlignmentOptions.Left, false);

            List<LiveRoadSummary> roads = _mod.GetLiveRoads(24);
            kit.CreateScrollList(host, 0f, 124f, w, h - 132f, out RectTransform listContent, 10f);

            for (int i = 0; i < roads.Count; i++)
            {
                LiveRoadSummary r = roads[i];
                string zoneId = $"maint_r{r.RoadIndex}";
                bool hasZone = _mod.Planner.MaintenanceCaps.TryGetValue(zoneId, out CorridorMaintenanceCap? zone);
                RectTransform row = SGModUIResources.AddRow(listContent, 88f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 84f, false);

                string status = hasZone && zone != null && zone.IsActive
                    ? $"[CAP ACTIVE: {zone.RemainingDays}d left, {zone.MaintenanceSpeedCapKmh} km/h]"
                    : "[OPEN]";
                kit.CreateLabel(row, $"Road #{r.RoadIndex} @ ({r.Midpoint.x:0}, {r.Midpoint.z:0})  {status}", 18f, 22f, w - 340f, 40f, 23f, TextAlignmentOptions.Left, false);

                int rIdx = r.RoadIndex;
                if (!hasZone || zone == null || !zone.IsActive)
                {
                    kit.CreateButton(row, "Start 7d Cap (30)", w - 280f, 18f, 224f, 48f, () => _mod.ScheduleCorridorMaintenanceCap(rIdx, 7, 30), 20f);
                }
                else
                {
                    kit.CreateButton(row, "Lift Speed Cap", w - 280f, 18f, 224f, 48f, () => _mod.RemoveCorridorMaintenanceCap(zoneId), 20f);
                }
            }
        }
    }
}
