using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.CivicPulse.Mod.Bridge;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Csm.CivicPulse.Mod.UI
{
    /// <summary>
    /// Native SGModUIResources tabbed window for CSM: Civic Pulse:
    ///   1. Overview (InfoLoom-style demographics, LC/MC/UC, employment, fiscal/debt/reserves/inflation, utilities, traffic, Meridian bounds)
    ///   2. Causal Inspector (live ranked CausalChain cards)
    ///   3. Statecraft Link (political compass, approval, unrest, districts if Statecraft loaded)
    ///   4. MCP & News Bridge (loopback URL, request count, recent injected headlines, test-headline button)
    /// </summary>
    internal sealed class CivicPulseUI : IDisposable
    {
        private enum Tab
        {
            Overview = 0,
            CausalInspector = 1,
            StatecraftLink = 2,
            McpBridge = 3
        }

        private const float WindowWidth = 1760f;
        private const float WindowHeight = 1220f;
        private const float Padding = 28f;

        private readonly CivicPulseMod _mod;
        private RectTransform? _windowRect;
        private RectTransform? _windowContent;
        private RectTransform? _bodyHost;
        private Button[]? _tabButtons;
        private Tab _activeTab = Tab.Overview;

        public bool IsOpen => _windowRect != null && _windowRect.gameObject.activeSelf;

        public CivicPulseUI(CivicPulseMod mod)
        {
            _mod = mod;
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (SGModUIResources._ == null)
            {
                return;
            }

            if (_windowRect == null)
            {
                BuildShell();
            }

            if (_windowRect != null)
            {
                _windowRect.gameObject.SetActive(true);
                RebuildActiveTab();
            }
        }

        public void Close()
        {
            if (_windowRect != null)
            {
                SGModUIResources.CloseWindow(_windowRect.gameObject, null);
                _windowRect = null;
                _windowContent = null;
                _bodyHost = null;
                _tabButtons = null;
            }
        }

        public void RefreshIfOpen()
        {
            if (IsOpen)
            {
                RebuildActiveTab();
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void BuildShell()
        {
            SGModUIResources kit = SGModUIResources._;
            _windowRect = kit.CreateWindow(
                $"{ModBuildInfo.CivicPulseTitle}  v{ModBuildInfo.Version}",
                WindowWidth,
                WindowHeight,
                out _windowContent,
                OnWindowClosed);

            float contentW = WindowWidth - (Padding * 2f);
            float tabW = (contentW - 36f) / 4f;
            float tabY = 18f;

            string[] labels = new[] { "Overview", "Causal Inspector", "Statecraft Link", "MCP & News Bridge" };
            _tabButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                _tabButtons[i] = kit.CreateButton(
                    _windowContent,
                    labels[i],
                    Padding + (i * (tabW + 12f)),
                    tabY,
                    tabW,
                    64f,
                    () => SelectTab((Tab)idx),
                    28f);
            }

            _bodyHost = SGModUIResources.CreateContainer(
                _windowContent,
                "CivicPulseBody",
                Padding,
                tabY + 80f,
                contentW,
                WindowHeight - 200f);

            UpdateTabColors();
        }

        private void OnWindowClosed()
        {
            _windowRect = null;
            _windowContent = null;
            _bodyHost = null;
            _tabButtons = null;
        }

        private void SelectTab(Tab tab)
        {
            _activeTab = tab;
            UpdateTabColors();
            RebuildActiveTab();
        }

        private void UpdateTabColors()
        {
            if (_tabButtons == null || SGModUIResources._ == null)
            {
                return;
            }

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                SGModUIResources._.SetButtonColors(_tabButtons[i], i == (int)_activeTab);
            }
        }

        private void ClearBody()
        {
            if (_bodyHost == null) return;
            for (int i = _bodyHost.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_bodyHost.GetChild(i).gameObject);
            }
        }

        private void RebuildActiveTab()
        {
            if (_bodyHost == null || SGModUIResources._ == null)
            {
                return;
            }

            ClearBody();
            switch (_activeTab)
            {
                case Tab.Overview:
                    BuildOverviewTab(_bodyHost);
                    break;
                case Tab.CausalInspector:
                    BuildCausalTab(_bodyHost);
                    break;
                case Tab.StatecraftLink:
                    BuildStatecraftLinkTab(_bodyHost);
                    break;
                case Tab.McpBridge:
                    BuildMcpBridgeTab(_bodyHost);
                    break;
            }
        }

        private void BuildOverviewTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);
            float colW = (w - 24f) * 0.5f;

            ExtendedCityTelemetry ext = _mod.LatestTelemetry;
            CityMacroInput m = ext.Macro;
            TrafficSample traffic = _mod.LatestTraffic;
            LiveMapInfo map = _mod.MapInfo;

            // Left column: Demographics, Employment, Fiscal
            RectTransform left = kit.CreatePanel(host, 0f, 0f, colW, h - 12f, false);
            float y = 18f;
            kit.CreateLabel(left, $"Demographics & Labor  (Year {m.Year}, Month {m.MonthIndex}, Day {ext.DayOfMonth + 1})", 20f, y, colW - 40f, 44f, 30f, TextAlignmentOptions.Left, false);
            y += 52f;

            int classTotal = Math.Max(1, m.LowClassCount + m.MiddleClassCount + m.UpperClassCount);
            kit.CreateLabel(left, $"Population: {m.Population:N0}   |   Built Lots: {ext.ActiveBuiltLots:N0}", 20f, y, colW - 40f, 38f, 26f, TextAlignmentOptions.Left, false); y += 42f;
            kit.CreateLabel(left, $"  Lower Class (LC):  {m.LowClassCount:N0}  ({(m.LowClassCount * 100.0 / classTotal).ToString("0.0", CultureInfo.InvariantCulture)}%)", 20f, y, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Middle Class (MC): {m.MiddleClassCount:N0}  ({(m.MiddleClassCount * 100.0 / classTotal).ToString("0.0", CultureInfo.InvariantCulture)}%)", 20f, y, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); y += 38f;
            kit.CreateLabel(left, $"  Upper Class (UC):  {m.UpperClassCount:N0}  ({(m.UpperClassCount * 100.0 / classTotal).ToString("0.0", CultureInfo.InvariantCulture)}%)", 20f, y, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); y += 46f;

            kit.CreateLabel(left, $"Workforce: {ext.ActiveWorkforce:N0}   |   Unemployed: {ext.UnemployedWorkforce:N0} ({ModUiHelpers.FormatBpPercent(m.UnemploymentBp)})", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(left, $"Business Jobs: {ext.BusinessJobs:N0}   |   Filled Workers: {ext.BusinessWorkers:N0}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false); y += 54f;

            kit.CreateLabel(left, "Fiscal, Debt, Reserves & Inflation", 20f, y, colW - 40f, 42f, 30f, TextAlignmentOptions.Left, false); y += 48f;
            kit.CreateLabel(left, $"Treasury Balance: {ModUiHelpers.FormatCurrency(ext.Balance)}   |   Cash Flow: {ModUiHelpers.FormatCurrency(ext.MonthlyCashFlow)}/mo", 20f, y, colW - 40f, 38f, 25f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(left, $"Tax Revenue: {ModUiHelpers.FormatCurrency(ext.TotalTaxRevenue)}   |   Expenses: {ModUiHelpers.FormatCurrency(ext.TotalExpenses)}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(left, $"City GDP: {ModUiHelpers.FormatMinorCurrency(m.GdpMinor)}   |   Avg Tax: {ModUiHelpers.FormatBpPercent(m.AverageTaxBp)}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(left, $"Debt: {ModUiHelpers.FormatCurrency(ext.DebtTotal)} ({ModUiHelpers.FormatBpPercent(m.DebtToGdpBp)} GDP)   |   Reserves: {ModUiHelpers.FormatCurrency(ext.ReservesTotal)}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(left, $"CSM Inflation: {ext.InflationRatePercent.ToString("0.00", CultureInfo.InvariantCulture)}%   |   QoL: {ModUiHelpers.FormatBpPercent(m.AverageQoLBp)}   |   Edu: {ModUiHelpers.FormatBpPercent(m.EducationBp)}", 20f, y, colW - 40f, 38f, 24f, TextAlignmentOptions.Left, false);

            // Right column: Utilities, Traffic, Map Bounds, Playset
            RectTransform right = kit.CreatePanel(host, colW + 24f, 0f, colW, h - 12f, false);
            float ry = 18f;
            kit.CreateLabel(right, "Utilities (PowerWaterWaste)", 20f, ry, colW - 40f, 44f, 30f, TextAlignmentOptions.Left, false); ry += 50f;
            kit.CreateLabel(right, $"  Power: {ext.PowerConsumption:0} / {ext.PowerCapacity:0}  (Rel: {ext.PowerReliability:0.0}%)", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 38f;
            kit.CreateLabel(right, $"  Water: {ext.WaterConsumption:0} / {ext.WaterCapacity:0}  (Rel: {ext.WaterReliability:0.0}%)", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 38f;
            kit.CreateLabel(right, $"  Waste: {ext.WasteConsumption:0} / {ext.WasteCapacity:0}  (Rel: {ext.WasteReliability:0.0}%)", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 38f;
            kit.CreateLabel(right, $"  Trash Piles: {ext.TrashPileCount:N0}   |   Landfill Fill: {ext.LandfillFill:0.0}%", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 54f;

            kit.CreateLabel(right, "Traffic & Mobility (TrafficUpdated Safe Sample)", 20f, ry, colW - 40f, 42f, 30f, TextAlignmentOptions.Left, false); ry += 48f;
            kit.CreateLabel(right, $"  Avg Congestion: {traffic.AverageCongestionPercent:0.0}%   |   Peak: {traffic.PeakCongestionPercent:0.0}%", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 38f;
            kit.CreateLabel(right, $"  Active Agents: {traffic.ActiveAgents:N0}   |   Visible: {traffic.VisibleAgents:N0}   |   Hours Lost: {ext.TrafficHoursLost:0.0}", 20f, ry, colW - 40f, 36f, 24f, TextAlignmentOptions.Left, false); ry += 54f;

            kit.CreateLabel(right, "Live Map Bounds & Meridian Scale", 20f, ry, colW - 40f, 42f, 30f, TextAlignmentOptions.Left, false); ry += 48f;
            string scaleTag = map.IsMeridianScale ? "MERIDIAN EXTENDED MAP" : "VANILLA 8.192 KM MAP";
            kit.CreateLabel(right, $"  Extent: {map.WidthMeters:0}m x {map.DepthMeters:0}m  ({map.TerrainsPerRow}x{map.TerrainsPerRow} = {map.TileCount} tiles) [{scaleTag}]", 20f, ry, colW - 40f, 38f, 23f, TextAlignmentOptions.Left, false); ry += 40f;
            kit.CreateLabel(right, $"  X: [{map.Bounds.MinX:0}, {map.Bounds.MaxX:0}]   Z: [{map.Bounds.MinZ:0}, {map.Bounds.MaxZ:0}]", 20f, ry, colW - 40f, 36f, 23f, TextAlignmentOptions.Left, false); ry += 50f;

            kit.CreateLabel(right, "Detected Playset (Soft-Stacking 2A)", 20f, ry, colW - 40f, 40f, 28f, TextAlignmentOptions.Left, false); ry += 44f;
            kit.CreateLabel(right, _mod.Playset.SummaryLine, 20f, ry, colW - 40f, 96f, 22f, TextAlignmentOptions.Left, true);
        }

        private void BuildCausalTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            IReadOnlyList<CausalChain> chains = _mod.LatestCausalAlerts;
            kit.CreateLabel(host, $"Live Ranked Causal Diagnostics — {chains.Count} Active Chain(s)", 0f, 4f, w, 46f, 30f, TextAlignmentOptions.Left, false);

            kit.CreateScrollList(host, 0f, 58f, w, h - 66f, out RectTransform listContent, 14f);

            if (chains.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(emptyRow, 0f, 0f, w - 36f, 90f, false);
                kit.CreateLabel(emptyRow, "All macro, fiscal, housing, and stability indicators are within nominal bands. No active causal crisis chains.", 20f, 20f, w - 80f, 52f, 26f, TextAlignmentOptions.Left, true);
                return;
            }

            for (int i = 0; i < chains.Count; i++)
            {
                CausalChain c = chains[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 204f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 198f, false);

                string sevBadge = c.Severity.ToString().ToUpperInvariant();
                kit.CreateLabel(row, $"[{sevBadge}]  {c.Title}   (Impact: {ModUiHelpers.FormatBpPercent(c.ImpactScoreBp)})", 18f, 10f, w - 76f, 40f, 28f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, $"Root Cause: {c.RootCause}", 18f, 52f, w - 76f, 36f, 23f, TextAlignmentOptions.Left, false);

                var steps = new StringBuilder();
                steps.Append("Chain: ");
                for (int j = 0; j < c.ChainSteps.Count; j++)
                {
                    if (j > 0) steps.Append(" -> ");
                    steps.Append(c.ChainSteps[j]);
                }

                kit.CreateLabel(row, steps.ToString(), 18f, 90f, w - 76f, 48f, 22f, TextAlignmentOptions.Left, true);
                kit.CreateLabel(row, $"Suggested Action: {c.SuggestedAction}", 18f, 144f, w - 76f, 42f, 22f, TextAlignmentOptions.Left, true);
            }
        }

        private void BuildStatecraftLinkTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            RectTransform panel = kit.CreatePanel(host, 0f, 0f, w, h - 12f, false);
            float y = 24f;

            StatecraftBusSnapshot? link = _mod.LatestStatecraftLink;
            if (link == null)
            {
                kit.CreateLabel(panel, "Statecraft Cross-Mod Link: STANDALONE MODE", 28f, y, w - 56f, 48f, 34f, TextAlignmentOptions.Left, false);
                y += 64f;
                kit.CreateLabel(
                    panel,
                    "CSM: Statecraft is not currently loaded (or no city tick has completed yet). " +
                    "CSM: Civic Pulse runs cleanly in standalone mode and will automatically link via CrossModBus whenever CSM: Statecraft is active.",
                    28f, y, w - 56f, 120f, 26f, TextAlignmentOptions.Left, true);
                return;
            }

            StatecraftState s = link.StateCopy;
            ApprovalBreakdown app = link.Approval;
            kit.CreateLabel(panel, "Statecraft Cross-Mod Link: CONNECTED", 28f, y, w - 56f, 48f, 34f, TextAlignmentOptions.Left, false); y += 60f;
            kit.CreateLabel(panel, $"Government Type: {PoliticalCompass.GetDisplayName(s.Compass.GovernmentType)}   |   Coalition: {s.RulingCoalition}   |   Next Election: {(s.IsAutocracy ? "Suspended" : s.MonthsUntilElection + " mo")}", 28f, y, w - 56f, 42f, 27f, TextAlignmentOptions.Left, false); y += 48f;
            kit.CreateLabel(panel, $"Political Compass: Econ {ModUiHelpers.FormatSignedBpPercent(s.Compass.EconomicAxisBp)}  |  Civil Liberties {ModUiHelpers.FormatSignedBpPercent(s.Compass.CivilLibertiesAxisBp)}  |  Active Laws: {s.CountActiveNonNeutralPolicies()}/36", 28f, y, w - 56f, 42f, 26f, TextAlignmentOptions.Left, false); y += 48f;
            kit.CreateLabel(panel, $"Approval: {ModUiHelpers.FormatBpPercent(app.TotalApprovalBp)}  |  Unrest: {s.UnrestLevel} ({ModUiHelpers.FormatBpPercent(s.UnrestScoreBp)})  |  Credit: {s.CentralBank.CreditRating}  |  Gini: {(s.GiniBp / 10000.0).ToString("0.000", CultureInfo.InvariantCulture)}", 28f, y, w - 56f, 42f, 26f, TextAlignmentOptions.Left, false); y += 60f;

            kit.CreateLabel(panel, "8-Factor Approval Breakdown", 28f, y, w - 56f, 42f, 30f, TextAlignmentOptions.Left, false); y += 46f;
            IReadOnlyList<ApprovalFactor> factors = app.GetNamedFactors();
            for (int i = 0; i < factors.Count; i++)
            {
                ApprovalFactor f = factors[i];
                float fx = (i % 2 == 0) ? 28f : (w * 0.5f);
                float fy = y + ((i / 2) * 42f);
                kit.CreateLabel(panel, $"  {f.Name}: {ModUiHelpers.FormatSignedBpPercent(f.DeltaBp)}", fx, fy, (w * 0.5f) - 48f, 38f, 25f, TextAlignmentOptions.Left, false);
            }

            y += 196f;
            kit.CreateLabel(panel, $"Painted Districts Linked: {link.Districts.Count}", 28f, y, w - 56f, 40f, 28f, TextAlignmentOptions.Left, false); y += 46f;
            for (int i = 0; i < link.Districts.Count && i < 6; i++)
            {
                DistrictDefinition d = link.Districts[i];
                kit.CreateLabel(panel, $"  • {d.Name} ({d.Polygon.Count} pts, Tax {ModUiHelpers.FormatSignedBpPercent(d.Ordinances.TaxSurchargeBp)})", 28f, y, w - 56f, 36f, 24f, TextAlignmentOptions.Left, false);
                y += 38f;
            }
        }

        private void BuildMcpBridgeTab(RectTransform host)
        {
            SGModUIResources kit = SGModUIResources._;
            float w = host.rect.width > 10f ? host.rect.width : (WindowWidth - (Padding * 2f));
            float h = host.rect.height > 10f ? host.rect.height : (WindowHeight - 200f);

            CivicPulseTcpServer? server = _mod.BridgeServer;
            bool running = server != null && server.IsRunning;
            int port = running ? server!.BoundPort : _mod.Settings.Port;

            RectTransform top = kit.CreatePanel(host, 0f, 0f, w, 300f, false);
            float y = 18f;
            kit.CreateLabel(top, $"Loopback HTTP & MCP News Bridge — {(running ? "RUNNING (127.0.0.1 ONLY)" : "STOPPED")}", 22f, y, w - 44f, 44f, 30f, TextAlignmentOptions.Left, false); y += 50f;
            kit.CreateLabel(top, $"Base URL: http://127.0.0.1:{port}   |   MCP Endpoint: POST http://127.0.0.1:{port}/mcp", 22f, y, w - 44f, 38f, 25f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(top, "REST Routes: GET /health, GET /api/v1/snapshot, GET /api/v1/causal, GET /api/v1/history, POST /api/v1/news/headline", 22f, y, w - 44f, 38f, 23f, TextAlignmentOptions.Left, false); y += 40f;
            kit.CreateLabel(top, $"Requests Served: {(server != null ? server.TotalRequests : 0)}   |   Last Request: {(server != null ? server.LastRequestSummary : "None")}   |   Headline Injection: {(_mod.Settings.AllowHeadlineInjection ? "Enabled" : "Disabled")}", 22f, y, w - 44f, 38f, 24f, TextAlignmentOptions.Left, false); y += 50f;

            kit.CreateButton(top, "Send Test Headline to News Ticker", 22f, y, 480f, 62f, () => _mod.EnqueueTestHeadline(), 26f);

            kit.CreateLabel(host, $"Recent Injected Headlines ({_mod.RecentInjectedHeadlines.Count})", 0f, 316f, w, 42f, 28f, TextAlignmentOptions.Left, false);
            kit.CreateScrollList(host, 0f, 366f, w, h - 374f, out RectTransform listContent, 10f);

            IReadOnlyList<IngressHeadline> headlines = _mod.RecentInjectedHeadlines;
            if (headlines.Count == 0)
            {
                RectTransform emptyRow = SGModUIResources.AddRow(listContent, 72f);
                kit.CreateLabel(emptyRow, "No headlines injected yet. POST to /api/v1/news/headline, call MCP inject_city_headline, or click Send Test Headline.", 16f, 12f, w - 60f, 48f, 24f, TextAlignmentOptions.Left, true);
                return;
            }

            for (int i = headlines.Count - 1; i >= 0; i--)
            {
                IngressHeadline hItem = headlines[i];
                RectTransform row = SGModUIResources.AddRow(listContent, 96f);
                kit.CreatePanel(row, 0f, 0f, w - 36f, 92f, false);
                kit.CreateLabel(row, $"[{hItem.Source}] {hItem.Title}", 18f, 10f, w - 76f, 36f, 25f, TextAlignmentOptions.Left, false);
                kit.CreateLabel(row, hItem.Body, 18f, 46f, w - 76f, 40f, 21f, TextAlignmentOptions.Left, true);
            }
        }
    }
}
