using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.CivicPulse.Mod.Bridge;
using Csm.CivicPulse.Mod.UI;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using TMPro;
using UnityEngine;

namespace Csm.CivicPulse.Mod
{
    public readonly struct TrafficSample
    {
        public float AverageCongestionPercent { get; }
        public float PeakCongestionPercent { get; }
        public int SampledNodes { get; }
        public int ActiveAgents { get; }
        public int VisibleAgents { get; }

        public TrafficSample(float avgPct, float peakPct, int sampledNodes, int activeAgents, int visibleAgents)
        {
            AverageCongestionPercent = avgPct;
            PeakCongestionPercent = peakPct;
            SampledNodes = sampledNodes;
            ActiveAgents = activeAgents;
            VisibleAgents = visibleAgents;
        }
    }

    public readonly struct MonthlyHistoryEntry
    {
        public int MonthIndex { get; }
        public int Year { get; }
        public int Population { get; }
        public long GdpMinor { get; }
        public double Balance { get; }
        public double MonthlyCashFlow { get; }
        public int UnemploymentBp { get; }
        public int ApprovalBp { get; }
        public float AvgCongestionPercent { get; }

        public MonthlyHistoryEntry(
            int monthIndex,
            int year,
            int population,
            long gdpMinor,
            double balance,
            double monthlyCashFlow,
            int unemploymentBp,
            int approvalBp,
            float avgCongestionPercent)
        {
            MonthIndex = monthIndex;
            Year = year;
            Population = population;
            GdpMinor = gdpMinor;
            Balance = balance;
            MonthlyCashFlow = monthlyCashFlow;
            UnemploymentBp = unemploymentBp;
            ApprovalBp = approvalBp;
            AvgCongestionPercent = avgCongestionPercent;
        }
    }

    /// <summary>
    /// Mod 2: CSM: Civic Pulse — InfoLoom-style macro telemetry, Causal Chain Inspector,
    /// CrossModBus Statecraft link, safe TrafficUpdated sampler, and loopback-only HTTP + MCP News Bridge.
    /// </summary>
    public sealed class CivicPulseMod : SGCodeMod
    {
        private const int MaxHistoryMonths = 120;
        private const int MaxRecentHeadlines = 25;
        private const int TrafficSampleFrameStride = 30;

        public static CivicPulseMod? Instance { get; private set; }

        public CivicPulseSettings Settings { get; private set; } = new CivicPulseSettings();
        public PlaysetStatus Playset { get; private set; } = new PlaysetStatus(Array.Empty<DetectedModInfo>(), false, false, false, false, true, "Initializing...");
        public LiveMapInfo MapInfo { get; private set; } = LiveMapInfo.DefaultVanilla;
        public ExtendedCityTelemetry LatestTelemetry { get; private set; }
        public TrafficSample LatestTraffic { get; private set; }
        public IReadOnlyList<CausalChain> LatestCausalAlerts { get; private set; } = Array.Empty<CausalChain>();
        public CityPulseSnapshot? LatestSnapshot { get; private set; }
        public StatecraftBusSnapshot? LatestStatecraftLink { get; private set; }
        public HeadlineIngressQueue HeadlineQueue { get; } = new HeadlineIngressQueue();
        public CivicPulseTcpServer? BridgeServer { get; private set; }
        public string LastBridgeError { get; private set; } = string.Empty;

        private readonly List<MonthlyHistoryEntry> _history = new List<MonthlyHistoryEntry>();
        private readonly List<IngressHeadline> _recentInjectedHeadlines = new List<IngressHeadline>();
        private readonly StatecraftState _fallbackStatecraftState = new StatecraftState();

        private SGModKey? _toggleWindowKey;
        private CivicPulseUI? _ui;
        private GameObject? _runnerHost;
        private CivicPulseSceneRunner? _runner;
        private Texture2D? _generatedIconTexture;
        private bool _eventsSubscribed;
        private int _trafficFrameCounter;
        private float _secondsSinceRefresh;

        public IReadOnlyList<IngressHeadline> RecentInjectedHeadlines => _recentInjectedHeadlines;
        public IReadOnlyList<MonthlyHistoryEntry> History => _history;

        public override void OnLoad()
        {
            Instance = this;
            Settings = SGModSettings.Load<CivicPulseSettings>(this) ?? new CivicPulseSettings();
            Settings.Port = Math.Clamp(Settings.Port, 1024, 65535);
            string? portOverride = Environment.GetEnvironmentVariable("CSM_CIVIC_PULSE_PORT");
            if (portOverride != null)
            {
                if (!int.TryParse(portOverride, out int port) || port < 1024 || port > 65535)
                    throw new InvalidOperationException("CSM_CIVIC_PULSE_PORT must be 1024..65535");
                Settings.Port = port;
            }
            Settings.RefreshIntervalSeconds = Mathf.Clamp(Settings.RefreshIntervalSeconds, 0.5f, 30f);

            Playset = PlaysetDetector.Detect();
            _toggleWindowKey = SGModAPI.RegisterKey(this, "civic_pulse_toggle", "Civic Pulse Window", KeyCode.None);

            BridgeServer = new CivicPulseTcpServer(HeadlineQueue, msg => Log($"[Bridge] {msg}"));
            BridgeServer.AllowHeadlineInjection = Settings.AllowHeadlineInjection;
            SyncBridgeServerState();

            if (!_eventsSubscribed)
            {
                SGModAPI.DayPassed += OnDayPassed;
                SGModAPI.MonthStarted += OnMonthStarted;
                SGModAPI.TrafficUpdated += OnTrafficUpdated;
                _eventsSubscribed = true;
            }

            Log($"{ModBuildInfo.CivicPulseTitle} v{ModBuildInfo.Version} loaded. Bridge={(BridgeServer.IsRunning ? $"http://127.0.0.1:{BridgeServer.BoundPort}" : "Stopped")}. {Playset.SummaryLine}");
        }

        public override void OnSceneReady()
        {
            _history.Clear();
            _recentInjectedHeadlines.Clear();
            LatestTraffic = default;
            LatestCausalAlerts = Array.Empty<CausalChain>();
            LatestSnapshot = null;
            LatestStatecraftLink = null;
            _trafficFrameCounter = 0;
            _secondsSinceRefresh = 0f;

            DisposeSceneResources();

            _ui = new CivicPulseUI(this);

            _runnerHost = new GameObject("CsmCivicPulseSceneRunner");
            _runner = _runnerHost.AddComponent<CivicPulseSceneRunner>();
            _runner.Bind(this);

            Sprite icon = ModUiHelpers.LoadOrCreateToolbarIcon(
                Folder,
                new Color(0.18f, 0.72f, 0.88f, 1f),
                new Color(0.62f, 0.96f, 1.00f, 1f),
                out _generatedIconTexture);
            SGModAPI.AddToolButton(icon, "CSM: Civic Pulse (Ctrl+Shift+2)", ToggleWindow);
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            MapInfo = MapBoundsResolver.ReadLive();
            Playset = PlaysetDetector.Detect();
            RefreshTelemetryAndBridge(recordHistory: true);
            Log($"City ready (loadedFromSave={loadedFromSave}, map={MapInfo.WidthMeters:0}x{MapInfo.DepthMeters:0}m, Meridian={MapInfo.IsMeridianScale}, StatecraftLinked={CrossModBus.IsStatecraftLoaded}).");
        }

        public override void OnSceneUnloading()
        {
            DisposeSceneResources();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            ui.AddHeader($"{ModBuildInfo.CivicPulseTitle} v{ModBuildInfo.Version} — Load Proof & Bridge");
            ui.AddText($"Status: LOADED OK  |  Hotkey: Ctrl+Shift+2 (rebindable)  |  {Playset.SummaryLine}");
            string bridgeUrl = BridgeServer != null && BridgeServer.IsRunning
                ? $"LIVE at http://127.0.0.1:{BridgeServer.BoundPort}  (Requests: {BridgeServer.TotalRequests}, Last: {BridgeServer.LastRequestSummary})"
                : (string.IsNullOrEmpty(LastBridgeError) ? "STOPPED" : $"STOPPED ({LastBridgeError})");
            ui.AddText($"Loopback HTTP/MCP Bridge: {bridgeUrl}");
            ui.AddText($"Statecraft Cross-Mod Link: {(CrossModBus.IsStatecraftLoaded ? "CONNECTED" : "Standalone Mode")}");

            ui.AddHeader("Loopback HTTP & MCP Settings (127.0.0.1 Only)");
            ui.AddToggle("Enable Loopback HTTP/MCP Bridge (127.0.0.1)", Settings.EnableHttpMcpBridge, v =>
            {
                Settings.EnableHttpMcpBridge = v;
                SGModSettings.Save(this, Settings);
                SyncBridgeServerState();
            });

            ui.AddInput("Loopback TCP Port (1024-65535)", Settings.Port.ToString(CultureInfo.InvariantCulture), raw =>
            {
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                    parsed >= 1024 && parsed <= 65535)
                {
                    Settings.Port = parsed;
                    SGModSettings.Save(this, Settings);
                    SyncBridgeServerState();
                }
            }, TMP_InputField.ContentType.IntegerNumber);

            ui.AddToggle("Allow News Headline Injection (POST /api/v1/news/headline & MCP)", Settings.AllowHeadlineInjection, v =>
            {
                Settings.AllowHeadlineInjection = v;
                SGModSettings.Save(this, Settings);
                if (BridgeServer != null)
                {
                    BridgeServer.AllowHeadlineInjection = v;
                }
            });

            ui.AddSlider("Telemetry Refresh Interval (seconds)", 1f, 15f, Settings.RefreshIntervalSeconds, v =>
            {
                Settings.RefreshIntervalSeconds = Mathf.Clamp(v, 1f, 15f);
                SGModSettings.Save(this, Settings);
            }, wholeNumbers: true);

            ui.AddButton("Restart Loopback Bridge", () =>
            {
                SyncBridgeServerState();
                SGModAPI.Notify(
                    BridgeServer != null && BridgeServer.IsRunning
                        ? $"[Civic Pulse] Bridge active on 127.0.0.1:{BridgeServer.BoundPort}"
                        : $"[Civic Pulse] Bridge stopped ({LastBridgeError})",
                    4f);
            });
        }

        public void ToggleWindow()
        {
            _ui?.Toggle();
        }

        public void EnqueueTestHeadline()
        {
            string title = "Civic Pulse Diagnostic Bulletin";
            string body = $"Live telemetry active — Pop {LatestTelemetry.Macro.Population}, Approval {(LatestStatecraftLink != null ? ModUiHelpers.FormatBpPercent(LatestStatecraftLink.Approval.TotalApprovalBp) : "N/A")}.";
            if (HeadlineQueue.TryEnqueue(title, body, "civic-pulse-ui", out string err))
            {
                DrainHeadlineIngressQueue();
                _ui?.RefreshIfOpen();
            }
            else
            {
                SGModAPI.Notify($"[Civic Pulse] Test headline rejected: {err}", 4f);
            }
        }

        internal void OnFrameUpdate(float deltaTime)
        {
            bool combo = ModUiHelpers.IsCtrlShiftHotkeyDown(KeyCode.Alpha2);
            bool rebound = _toggleWindowKey != null && _toggleWindowKey.key != KeyCode.None && _toggleWindowKey.Down;
            if (combo || rebound)
            {
                ToggleWindow();
            }

            // Always drain any newly arrived HTTP/MCP headlines promptly on the main thread
            if (HeadlineQueue.Count > 0)
            {
                DrainHeadlineIngressQueue();
            }

            _secondsSinceRefresh += deltaTime;
            float interval = Math.Max(0.5f, Settings.RefreshIntervalSeconds);
            if (_secondsSinceRefresh >= interval)
            {
                _secondsSinceRefresh = 0f;
                if (World._ != null && World._.cityRunning)
                {
                    RefreshTelemetryAndBridge(recordHistory: false);
                }
            }
        }

        /// <summary>
        /// ONLY safe window to read TrafficManager native arrays and managed congestion arrays (Burst safety contract).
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
                TrafficManager? tm = TrafficManager._;
                if (tm == null)
                {
                    return;
                }

                float sum = 0f;
                float peak = 0f;
                int nonZeroNodes = 0;

                float[]? congestion = TrafficManager.allNodeCongestion;
                if (congestion != null && congestion.Length > 0)
                {
                    int len = congestion.Length;
                    int stride = len > 4096 ? (len / 2048) : 1;
                    for (int i = 0; i < len; i += stride)
                    {
                        float c = congestion[i];
                        if (float.IsNaN(c) || float.IsInfinity(c) || c <= 0f)
                        {
                            continue;
                        }

                        float pct = c <= 1.0f ? c * 100f : Math.Min(100f, c);
                        sum += pct;
                        if (pct > peak) peak = pct;
                        nonZeroNodes++;
                    }
                }

                int activeAgents = 0;
                if (TrafficManager.allAgents.IsCreated)
                {
                    activeAgents = Math.Max(0, Math.Min(tm.allAgents_nextAvailableIndex, TrafficManager.allAgents.Length));
                }

                int visibleAgents = TrafficManager.visibleAgents.IsCreated ? TrafficManager.visibleAgents.Length : 0;
                float avgPct = nonZeroNodes > 0 ? (sum / nonZeroNodes) : 0f;

                LatestTraffic = new TrafficSample(avgPct, peak, nonZeroNodes, activeAgents, visibleAgents);
            }
            catch
            {
                // Keep traffic frame callback non-throwing.
            }
        }

        private void OnDayPassed()
        {
            RefreshTelemetryAndBridge(recordHistory: false);
            DrainHeadlineIngressQueue();
        }

        private void OnMonthStarted()
        {
            RefreshTelemetryAndBridge(recordHistory: true);
            DrainHeadlineIngressQueue();
        }

        private void RefreshTelemetryAndBridge(bool recordHistory)
        {
            LatestTelemetry = CityMacroCollector.Collect();
            LatestStatecraftLink = CrossModBus.TryGetStatecraftSnapshot();

            StatecraftState effectiveState = LatestStatecraftLink != null
                ? LatestStatecraftLink.StateCopy
                : _fallbackStatecraftState;

            var baseAlerts = CausalAnalyzer.Analyze(LatestTelemetry.Macro, effectiveState);
            var externalAlerts = CrossModBus.GetExternalCausalAlerts();
            if (externalAlerts.Count > 0)
            {
                var combined = new List<CausalChain>(baseAlerts.Count + externalAlerts.Count);
                for (int i = 0; i < baseAlerts.Count; i++) combined.Add(baseAlerts[i]);
                for (int i = 0; i < externalAlerts.Count; i++) combined.Add(externalAlerts[i]);
                LatestCausalAlerts = Array.AsReadOnly(combined.ToArray());
            }
            else
            {
                LatestCausalAlerts = baseAlerts;
            }
            LatestSnapshot = new CityPulseSnapshot(
                LatestTelemetry.Macro,
                effectiveState,
                MapInfo.Bounds,
                Playset.DetectedMods,
                LatestCausalAlerts);

            if (recordHistory)
            {
                var entry = new MonthlyHistoryEntry(
                    LatestTelemetry.Macro.MonthIndex,
                    LatestTelemetry.Macro.Year,
                    LatestTelemetry.Macro.Population,
                    LatestTelemetry.Macro.GdpMinor,
                    LatestTelemetry.Balance,
                    LatestTelemetry.MonthlyCashFlow,
                    LatestTelemetry.Macro.UnemploymentBp,
                    effectiveState.Approval.TotalApprovalBp,
                    LatestTraffic.AverageCongestionPercent);

                if (_history.Count == 0 || _history[_history.Count - 1].MonthIndex != entry.MonthIndex)
                {
                    _history.Add(entry);
                    if (_history.Count > MaxHistoryMonths)
                    {
                        _history.RemoveAt(0);
                    }
                }
            }

            if (BridgeServer != null)
            {
                string snapshotJson = BuildEnrichedSnapshotJson(LatestSnapshot, LatestTelemetry, LatestTraffic, MapInfo);
                string causalJson = BuildCausalJson(LatestCausalAlerts);
                string historyJson = BuildHistoryJson(_history);
                string statecraftJson = BuildStatecraftSummaryJson(LatestStatecraftLink, effectiveState);
                BridgeServer.UpdateSnapshots(snapshotJson, causalJson, historyJson, statecraftJson, LatestStatecraftLink != null);
            }

            if (_ui != null && _ui.IsOpen)
            {
                _ui.RefreshIfOpen();
            }
        }

        private void DrainHeadlineIngressQueue()
        {
            IReadOnlyList<IngressHeadline> drained = HeadlineQueue.DrainAll();
            if (drained.Count == 0)
            {
                return;
            }

            for (int i = 0; i < drained.Count; i++)
            {
                IngressHeadline h = drained[i];
                _recentInjectedHeadlines.Add(h);
                if (_recentInjectedHeadlines.Count > MaxRecentHeadlines)
                {
                    _recentInjectedHeadlines.RemoveAt(0);
                }

                ModUiHelpers.PublishHeadline(h.Source, h.Title, h.Body);
            }

            if (_ui != null && _ui.IsOpen)
            {
                _ui.RefreshIfOpen();
            }
        }

        private void SyncBridgeServerState()
        {
            if (BridgeServer == null)
            {
                return;
            }

            BridgeServer.AllowHeadlineInjection = Settings.AllowHeadlineInjection;
            if (Settings.EnableHttpMcpBridge)
            {
                if (!BridgeServer.Start(Settings.Port, out string err))
                {
                    LastBridgeError = err;
                    LogWarning($"Civic Pulse loopback bridge could not bind port {Settings.Port}: {err}");
                }
                else
                {
                    LastBridgeError = string.Empty;
                }
            }
            else
            {
                BridgeServer.Stop();
                LastBridgeError = string.Empty;
            }
        }

        private void DisposeSceneResources()
        {
            _ui?.Dispose();
            _ui = null;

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

        private static string BuildEnrichedSnapshotJson(
            CityPulseSnapshot coreSnapshot,
            ExtendedCityTelemetry ext,
            TrafficSample traffic,
            LiveMapInfo mapInfo)
        {
            string coreJson = coreSnapshot.ToJson();
            var sb = new StringBuilder(coreJson.Length + 512);
            sb.Append("{\"core\":").Append(coreJson);
            sb.Append(",\"live\":{");
            sb.Append("\"dayOfMonth\":").Append(ext.DayOfMonth.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"activeBuiltLots\":").Append(ext.ActiveBuiltLots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"balance\":").Append(ext.Balance.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"monthlyCashFlow\":").Append(ext.MonthlyCashFlow.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"totalTaxRevenue\":").Append(ext.TotalTaxRevenue.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"totalExpenses\":").Append(ext.TotalExpenses.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"debtTotal\":").Append(ext.DebtTotal.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"reservesTotal\":").Append(ext.ReservesTotal.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"inflationRatePct\":").Append(ext.InflationRatePercent.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"activeWorkforce\":").Append(ext.ActiveWorkforce.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"unemployedWorkforce\":").Append(ext.UnemployedWorkforce.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"businessJobs\":").Append(ext.BusinessJobs.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"businessWorkers\":").Append(ext.BusinessWorkers.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"utilities\":{");
            sb.Append("\"powerCap\":").Append(ext.PowerCapacity.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"powerUse\":").Append(ext.PowerConsumption.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"powerRel\":").Append(ext.PowerReliability.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"waterCap\":").Append(ext.WaterCapacity.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"waterUse\":").Append(ext.WaterConsumption.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"waterRel\":").Append(ext.WaterReliability.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"wasteCap\":").Append(ext.WasteCapacity.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"wasteUse\":").Append(ext.WasteConsumption.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"wasteRel\":").Append(ext.WasteReliability.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"trashPiles\":").Append(ext.TrashPileCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"landfillFill\":").Append(ext.LandfillFill.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append("},\"traffic\":{");
            sb.Append("\"avgCongestionPct\":").Append(traffic.AverageCongestionPercent.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"peakCongestionPct\":").Append(traffic.PeakCongestionPercent.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"activeAgents\":").Append(traffic.ActiveAgents.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"visibleAgents\":").Append(traffic.VisibleAgents.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"hoursLost\":").Append(ext.TrafficHoursLost.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append("},\"map\":{");
            sb.Append("\"widthMeters\":").Append(mapInfo.WidthMeters.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"depthMeters\":").Append(mapInfo.DepthMeters.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"terrainsPerRow\":").Append(mapInfo.TerrainsPerRow.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"tileCount\":").Append(mapInfo.TileCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"isMeridianScale\":").Append(mapInfo.IsMeridianScale ? "true" : "false");
            sb.Append("}}}");
            return sb.ToString();
        }

        private static string BuildCausalJson(IReadOnlyList<CausalChain> chains)
        {
            var sb = new StringBuilder(512);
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
                sb.Append(",\"chainSteps\":[");
                for (int j = 0; j < c.ChainSteps.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    sb.Append(CivicPulseTcpServer.JsonEscape(c.ChainSteps[j]));
                }

                sb.Append("],\"suggestedAction\":").Append(CivicPulseTcpServer.JsonEscape(c.SuggestedAction));
                sb.Append(",\"impactScoreBp\":").Append(c.ImpactScoreBp.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static string BuildHistoryJson(IReadOnlyList<MonthlyHistoryEntry> entries)
        {
            var sb = new StringBuilder(512);
            sb.Append("{\"count\":").Append(entries.Count.ToString(CultureInfo.InvariantCulture)).Append(",\"months\":[");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) sb.Append(',');
                MonthlyHistoryEntry e = entries[i];
                sb.Append('{');
                sb.Append("\"monthIndex\":").Append(e.MonthIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"year\":").Append(e.Year.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"population\":").Append(e.Population.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"gdpMinor\":").Append(e.GdpMinor.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"balance\":").Append(e.Balance.ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append(",\"monthlyCashFlow\":").Append(e.MonthlyCashFlow.ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append(",\"unemploymentBp\":").Append(e.UnemploymentBp.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"approvalBp\":").Append(e.ApprovalBp.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"avgCongestionPct\":").Append(e.AvgCongestionPercent.ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static string BuildStatecraftSummaryJson(StatecraftBusSnapshot? link, StatecraftState state)
        {
            var sb = new StringBuilder(512);
            sb.Append('{');
            sb.Append("\"linked\":").Append(link != null ? "true" : "false");
            sb.Append(",\"governmentType\":").Append(CivicPulseTcpServer.JsonEscape(state.Compass.GovernmentType.ToString()));
            sb.Append(",\"governmentTypeName\":").Append(CivicPulseTcpServer.JsonEscape(PoliticalCompass.GetDisplayName(state.Compass.GovernmentType)));
            sb.Append(",\"economicAxisBp\":").Append(state.Compass.EconomicAxisBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"civilLibertiesAxisBp\":").Append(state.Compass.CivilLibertiesAxisBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"approvalBp\":").Append(state.Approval.TotalApprovalBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rulingCoalition\":").Append(CivicPulseTcpServer.JsonEscape(state.RulingCoalition.ToString()));
            sb.Append(",\"monthsUntilElection\":").Append(state.MonthsUntilElection.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"isAutocracy\":").Append(state.IsAutocracy ? "true" : "false");
            sb.Append(",\"creditRating\":").Append(CivicPulseTcpServer.JsonEscape(state.CentralBank.CreditRating.ToString()));
            sb.Append(",\"annualizedInflationBp\":").Append(state.CentralBank.AnnualizedInflationBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"giniBp\":").Append(state.GiniBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"unrestLevel\":").Append(CivicPulseTcpServer.JsonEscape(state.UnrestLevel.ToString()));
            sb.Append(",\"unrestScoreBp\":").Append(state.UnrestScoreBp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"activePolicies\":").Append(state.CountActiveNonNeutralPolicies().ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"districtCount\":").Append(state.Districts.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
            return sb.ToString();
        }
    }

    internal sealed class CivicPulseSceneRunner : MonoBehaviour
    {
        private CivicPulseMod? _mod;

        public void Bind(CivicPulseMod mod)
        {
            _mod = mod;
        }

        private void Update()
        {
            if (_mod == null)
            {
                return;
            }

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
