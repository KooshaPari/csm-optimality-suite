using System;
using System.Collections.Generic;
using System.Globalization;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.DynamicWorld.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources 4-tab window for Mod 6 (CSM: Dynamic World):
    /// 24h Schedule &amp; Clock (Sun._.hour strictly read-only), Seasons &amp; Weather (auto-yields HDRP visuals
    /// to Weather Effects / Vibrancy), Civic Calendar, Disasters (Opt-In).
    /// </summary>
    internal sealed class DynamicWorldUI : IDisposable
    {
        private const float WindowWidth = 1520f;
        private const float WindowHeight = 1020f;
        private const float Padding = 24f;

        private readonly DynamicWorldMod _mod;
        private RectTransform? _window;
        private RectTransform? _tabBody;
        private readonly List<Button> _tabButtons = new List<Button>();
        private int _activeTab;

        public bool IsOpen => _window != null;

        public DynamicWorldUI(DynamicWorldMod mod)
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
            _window = kit.CreateWindow("CSM: Dynamic World", WindowWidth, WindowHeight, out RectTransform content, OnWindowClosed);

            string[] tabs = { "24h Schedule & Clock", "Seasons & Weather", "Civic Calendar", "Disasters (Opt-In)" };
            _tabButtons.Clear();
            float tabW = (WindowWidth - (Padding * 2f) - 36f) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                Button btn = kit.CreateButton(content, tabs[i], Padding + (i * (tabW + 12f)), 14f, tabW, 56f, () => SelectTab(idx), 23f);
                _tabButtons.Add(btn);
            }

            _tabBody = SGModUIResources.CreateContainer(content, "DynamicWorldTabBody", Padding, 84f, WindowWidth - (Padding * 2f), WindowHeight - 170f);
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
                case 0: BuildScheduleTab(_tabBody); break;
                case 1: BuildWeatherTab(_tabBody); break;
                case 2: BuildCalendarTab(_tabBody); break;
                default: BuildDisastersTab(_tabBody); break;
            }
        }

        private void BuildScheduleTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            HourlyScheduleProfile p = _mod.LatestSchedule;
            int hours = p.MinuteOfDay / 60;
            int mins = p.MinuteOfDay % 60;
            bool sunCycleOn = Sun._ != null && Sun._.cycle != null && Sun._.cycle.isOn;
            string clockSpanLabel = _mod.IsMeridianSunRange ? "0..24h (Meridian 24h Cycle)" : "9.0..17.15h (Vanilla Sun Span)";

            RectTransform panel = kit.CreatePanel(host, 0f, 0f, w, h - 12f, false);
            float y = 24f;
            kit.CreateLabel(panel, $"Live 24-Hour Schedule (Sun._.hour READ-ONLY)  |  Clock: {hours:00}:{mins:00}  |  Phase: {p.Phase}", 24f, y, w - 48f, 44f, 28f, TextAlignmentOptions.Left, false);
            y += 56f;
            kit.CreateLabel(panel, $"Sun Cycle: {(sunCycleOn ? "ACTIVE" : "PAUSED/STATIC")}  |  Span: {clockSpanLabel}  |  Meridian Safe: YES (Read-Only)", 24f, y, w - 48f, 38f, 23f, TextAlignmentOptions.Left, false);
            y += 58f;

            kit.CreateLabel(panel, $"  Commuter Traffic Multiplier:   {FormatMultiplier(p.CommuterTrafficMultiplierBp)}", 28f, y, w - 56f, 40f, 25f, TextAlignmentOptions.Left, false); y += 44f;
            kit.CreateLabel(panel, $"  Freight Traffic Multiplier:    {FormatMultiplier(p.FreightTrafficMultiplierBp)}", 28f, y, w - 56f, 40f, 25f, TextAlignmentOptions.Left, false); y += 44f;
            kit.CreateLabel(panel, $"  Commercial Demand Multiplier:  {FormatMultiplier(p.CommercialDemandMultiplierBp)}", 28f, y, w - 56f, 40f, 25f, TextAlignmentOptions.Left, false); y += 44f;
            kit.CreateLabel(panel, $"  Power Demand Multiplier:       {FormatMultiplier(p.PowerDemandMultiplierBp)}", 28f, y, w - 56f, 40f, 25f, TextAlignmentOptions.Left, false); y += 44f;
            kit.CreateLabel(panel, $"  Transit Ridership Multiplier:  {FormatMultiplier(p.TransitRidershipMultiplierBp)}", 28f, y, w - 56f, 40f, 25f, TextAlignmentOptions.Left, false); y += 64f;

            kit.CreateLabel(panel, "24-Hour Curve Key Anchors", 24f, y, w - 48f, 38f, 26f, TextAlignmentOptions.Left, false); y += 46f;
            int[] sampleHours = { 3, 8, 13, 18, 22 };
            for (int i = 0; i < sampleHours.Length; i++)
            {
                HourlyScheduleProfile s = DynamicWorldEngine.EvaluateScheduleAtSunHourHundredths(sampleHours[i] * 100);
                kit.CreateLabel(panel, $"  {sampleHours[i]:00}:00 ({s.Phase,-16}) -> Commuter {FormatMultiplier(s.CommuterTrafficMultiplierBp)} | Freight {FormatMultiplier(s.FreightTrafficMultiplierBp)} | Commercial {FormatMultiplier(s.CommercialDemandMultiplierBp)}", 28f, y, w - 56f, 36f, 22f, TextAlignmentOptions.Left, false);
                y += 40f;
            }
        }

        private void BuildWeatherTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            WeatherEffects wx = _mod.LatestDayResult != null
                ? _mod.LatestDayResult.Weather
                : DynamicWorldEngine.ComputeWeatherEffects(_mod.Engine.CurrentSeason, _mod.Engine.CurrentWeather);

            RectTransform panel = kit.CreatePanel(host, 0f, 0f, w, h - 12f, false);
            float y = 24f;
            kit.CreateLabel(panel, $"Season: {wx.Season}  |  Weather: {wx.State}  |  Temp: {(wx.TemperatureTenthsC / 10.0).ToString("0.0", CultureInfo.InvariantCulture)} C", 24f, y, w - 48f, 44f, 30f, TextAlignmentOptions.Left, false);
            y += 58f;
            kit.CreateLabel(panel, $"HDRP VolumetricClouds / Fog Hook: {_mod.HdrpSyncStatus}", 24f, y, w - 48f, 42f, 23f, TextAlignmentOptions.Left, true);
            y += 58f;

            kit.CreateLabel(panel, $"  Combined Utility Load Multiplier: {FormatMultiplier(wx.CombinedUtilityLoadMultiplierBp)} (Heating {FormatMultiplier(wx.HeatingLoadMultiplierBp)}, Cooling {FormatMultiplier(wx.CoolingLoadMultiplierBp)})", 28f, y, w - 56f, 40f, 24f, TextAlignmentOptions.Left, false); y += 46f;
            kit.CreateLabel(panel, $"  Road Speed Multiplier:            {FormatMultiplier(wx.RoadSpeedMultiplierBp)}", 28f, y, w - 56f, 40f, 24f, TextAlignmentOptions.Left, false); y += 46f;
            kit.CreateLabel(panel, $"  Cloud Cover:                      {ModUiHelpers.FormatBpPercent(wx.CloudCoverBp)}", 28f, y, w - 56f, 40f, 24f, TextAlignmentOptions.Left, false); y += 46f;
            kit.CreateLabel(panel, $"  Fog Density:                      {ModUiHelpers.FormatBpPercent(wx.FogDensityBp)}", 28f, y, w - 56f, 40f, 24f, TextAlignmentOptions.Left, false); y += 46f;
            kit.CreateLabel(panel, $"  Precipitation Intensity:          {ModUiHelpers.FormatBpPercent(wx.PrecipitationIntensityBp)}", 28f, y, w - 56f, 40f, 24f, TextAlignmentOptions.Left, false); y += 58f;

            kit.CreateLabel(panel, "Cross-Mod Synergy: Seasonal utility & road-speed multipliers publish to Real Economy Lifelines & Signal Control even when HDRP visuals auto-yield to Weather Effects / Vibrancy.", 24f, y, w - 48f, 54f, 22f, TextAlignmentOptions.Left, true);
        }

        private void BuildCalendarTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            ActiveFestivalEvent? active = _mod.LatestDayResult?.ActiveFestival;

            RectTransform header = kit.CreatePanel(host, 0f, 0f, w, 134f, false);
            string activeLine = active != null
                ? $"ACTIVE FESTIVAL: {active.Name} (Day {active.DayNumber}/{active.DurationDays}, Tourism +{ModUiHelpers.FormatMinorCurrency(active.DailyTourismRevenueBurstMinor)}/day, QoL +{ModUiHelpers.FormatBpPercent(active.QoLBoostBp)})"
                : "No festival active today - check the 4 annual civic events below.";
            kit.CreateLabel(header, activeLine, 22f, 14f, w - 310f, 54f, 24f, TextAlignmentOptions.Left, true);
            kit.CreateButton(header, "Launch Fireworks", w - 270f, 20f, 246f, 52f, () => _mod.LaunchCelebrationFireworks(), 22f);
            kit.CreateLabel(header, $"Festivals Hosted: {_mod.Engine.FestivalsHostedCount}  |  Month Tourism Burst: {ModUiHelpers.FormatMinorCurrency(_mod.CurrentMonthFestivalTourismMinor)}", 22f, 78f, w - 44f, 38f, 23f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 150f, w, h - 158f, out RectTransform listContent, 10f);
            IReadOnlyList<CivicFestivalDefinition> catalog = DynamicWorldEngine.FestivalCatalog;
            for (int i = 0; i < catalog.Count; i++)
            {
                CivicFestivalDefinition f = catalog[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 100f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 96f, false);
                kit.CreateLabel(row, $"{f.Name}  -  Month {f.ScheduledMonth1To12}, Day {f.StartDayOfMonth} ({f.DurationDays} days)", 18f, 12f, w - 76f, 36f, 25f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"QoL Boost: +{ModUiHelpers.FormatBpPercent(f.QoLBoostBp)}  |  Transit Load Spike: +{ModUiHelpers.FormatBpPercent(f.TransitLoadSpikeBp)}  |  Road Closure Impact: {ModUiHelpers.FormatBpPercent(f.RoadClosureImpactBp)}", 18f, 50f, w - 76f, 36f, 21f, TextAlignmentOptions.Left, false);
            }
        }

        private void BuildDisastersTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            bool optedIn = _mod.Settings.EnableOptInDisasters;

            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 214f, false);
            kit.CreateLabel(top, $"Opt-In Urban Disasters: {(optedIn ? "ENABLED (Player Opt-In)" : "DISABLED (Default Safe Mode)")}", 22f, 16f, w - 44f, 42f, 27f, TextAlignmentOptions.Left, false);
            kit.CreateButton(top, optedIn ? "Disable Disasters" : "Enable Opt-In Disasters", 22f, 68f, 340f, 54f, () => _mod.SetOptInDisasters(!optedIn), 22f);
            if (optedIn)
            {
                kit.CreateButton(top, "Drill: Storm", 384f, 68f, 200f, 54f, () => _mod.TriggerOptInDisasterDrill(UrbanDisasterType.StormWindDamage), 20f);
                kit.CreateButton(top, "Drill: Flood", 596f, 68f, 200f, 54f, () => _mod.TriggerOptInDisasterDrill(UrbanDisasterType.FlashFlood), 20f);
                kit.CreateButton(top, "Drill: Blackout", 808f, 68f, 220f, 54f, () => _mod.TriggerOptInDisasterDrill(UrbanDisasterType.HeatwaveBlackout), 20f);
                kit.CreateButton(top, "Repair All", 1044f, 68f, 200f, 54f, () => _mod.RepairAllDisasters(), 20f);
            }

            kit.CreateLabel(top, $"Active Disaster Alerts: {_mod.ActiveDisasters.Count}  |  Total Disasters Experienced: {_mod.Engine.DisastersTriggeredCount}  |  Map Bounds Safe: {_mod.MapInfo.WidthMeters:0}x{_mod.MapInfo.DepthMeters:0}m", 22f, 144f, w - 44f, 40f, 23f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 230f, w, h - 238f, out RectTransform listContent, 10f);
            if (_mod.ActiveDisasters.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 72f);
                kit.CreateLabel(emptyRow, optedIn ? "No active disaster zones. All city sectors clear." : "Disasters are disabled by default. Opt in above if you want weather-linked urban hazard events.", 18f, 14f, w - 60f, 44f, 23f, TextAlignmentOptions.Left, true);
                return;
            }

            for (int i = _mod.ActiveDisasters.Count - 1; i >= 0; i--)
            {
                UrbanDisasterEvent d = _mod.ActiveDisasters[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 100f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 96f, false);
                string coordText = d.AffectedCoordinates.Count > 0 ? $"({d.AffectedCoordinates[0].X:0}, {d.AffectedCoordinates[0].Z:0})" : "(0, 0)";
                kit.CreateLabel(row, $"{d.Type}  |  Severity: {ModUiHelpers.FormatBpPercent(d.SeverityBp)}  |  Epicenter: {coordText}  |  Repair Cost: {ModUiHelpers.FormatMinorCurrency(d.EstimatedRepairCostMinor)}", 18f, 12f, w - 76f, 36f, 24f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Road Damage: {ModUiHelpers.FormatBpPercent(d.RoadDamageBp)} | Bldg Damage: {ModUiHelpers.FormatBpPercent(d.BuildingDamageBp)} | Power Outage: {ModUiHelpers.FormatBpPercent(d.PowerOutageBp)} | Materials Needed: {d.RepairMaterialsUnits}", 18f, 50f, w - 76f, 36f, 21f, TextAlignmentOptions.Left, false);
            }
        }

        private static string FormatMultiplier(int bp)
        {
            return (bp / 10000.0).ToString("0.00", CultureInfo.InvariantCulture) + "x (" + (bp / 100) + "%)";
        }
    }
}
