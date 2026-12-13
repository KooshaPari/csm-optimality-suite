using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Csm.Optimality.Core.Statecraft;

namespace Csm.Optimality.Core.CivicPulse
{
    /// <summary>
    /// 2D world map bounds for Mod 2 telemetry overlays. (Floats permitted strictly for 2D geometry.)
    /// </summary>
    public readonly struct MapBounds
    {
        public float MinX { get; }
        public float MaxX { get; }
        public float MinZ { get; }
        public float MaxZ { get; }

        public MapBounds(float minX, float maxX, float minZ, float maxZ)
        {
            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
        }
    }

    public readonly struct DetectedModInfo
    {
        public string Id { get; }
        public string Name { get; }
        public string Version { get; }
        public bool SoftCompatible { get; }

        public DetectedModInfo(string id, string name, string version, bool softCompatible)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Version = version ?? throw new ArgumentNullException(nameof(version));
            SoftCompatible = softCompatible;
        }
    }

    public enum CausalSeverity
    {
        Info = 0,
        Watch = 1,
        Warning = 2,
        Critical = 3
    }

    public sealed class CausalChain
    {
        public string Id { get; }
        public string Title { get; }
        public CausalSeverity Severity { get; }
        public string RootCause { get; }
        public IReadOnlyList<string> ChainSteps { get; }
        public string SuggestedAction { get; }
        public int ImpactScoreBp { get; }

        public CausalChain(
            string id,
            string title,
            CausalSeverity severity,
            string rootCause,
            IReadOnlyList<string> chainSteps,
            string suggestedAction,
            int impactScoreBp)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Severity = severity;
            RootCause = rootCause ?? throw new ArgumentNullException(nameof(rootCause));
            ChainSteps = chainSteps ?? throw new ArgumentNullException(nameof(chainSteps));
            SuggestedAction = suggestedAction ?? throw new ArgumentNullException(nameof(suggestedAction));
            ImpactScoreBp = Math.Clamp(impactScoreBp, 0, 10000);
        }
    }

    public readonly struct IngressHeadline
    {
        public string Title { get; }
        public string Body { get; }
        public string Source { get; }
        public long EnqueuedAtUnixMs { get; }

        public IngressHeadline(string title, string body, string source, long enqueuedAtUnixMs)
        {
            Title = title;
            Body = body;
            Source = source;
            EnqueuedAtUnixMs = enqueuedAtUnixMs;
        }
    }

    /// <summary>
    /// Thread-safe, sanitized, rate-limited ingress queue bridging loopback HTTP/MCP callers into CSM News._.
    /// </summary>
    public sealed class HeadlineIngressQueue
    {
        private readonly object _gate = new object();
        private readonly Queue<IngressHeadline> _queue = new Queue<IngressHeadline>();
        private readonly Queue<long> _recentEnqueueTimestampsMs = new Queue<long>();
        private readonly Func<long> _utcMillisProvider;

        public int MaxTitleLength { get; }
        public int MaxBodyLength { get; }
        public int MaxSourceLength { get; }
        public int MaxQueueCapacity { get; }
        public int MaxPerWindow { get; }
        public long RateLimitWindowMs { get; }

        public HeadlineIngressQueue(
            int maxTitleLength = 120,
            int maxBodyLength = 1000,
            int maxSourceLength = 48,
            int maxQueueCapacity = 64,
            int maxPerWindow = 10,
            long rateLimitWindowMs = 60_000L,
            Func<long>? utcMillisProvider = null)
        {
            if (maxTitleLength <= 0) throw new ArgumentOutOfRangeException(nameof(maxTitleLength));
            if (maxBodyLength <= 0) throw new ArgumentOutOfRangeException(nameof(maxBodyLength));
            if (maxSourceLength <= 0) throw new ArgumentOutOfRangeException(nameof(maxSourceLength));
            if (maxQueueCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(maxQueueCapacity));
            if (maxPerWindow <= 0) throw new ArgumentOutOfRangeException(nameof(maxPerWindow));
            if (rateLimitWindowMs <= 0L) throw new ArgumentOutOfRangeException(nameof(rateLimitWindowMs));

            MaxTitleLength = maxTitleLength;
            MaxBodyLength = maxBodyLength;
            MaxSourceLength = maxSourceLength;
            MaxQueueCapacity = maxQueueCapacity;
            MaxPerWindow = maxPerWindow;
            RateLimitWindowMs = rateLimitWindowMs;
            _utcMillisProvider = utcMillisProvider ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _queue.Count;
                }
            }
        }

        public bool TryEnqueue(string? title, string? body, string? source, out string error)
        {
            string cleanTitle = SanitizeSingleLine(title);
            if (cleanTitle.Length == 0)
            {
                error = "Title must not be empty after sanitization.";
                return false;
            }

            if (cleanTitle.Length > MaxTitleLength)
            {
                error = $"Title exceeds maximum length of {MaxTitleLength} characters.";
                return false;
            }

            string cleanBody = SanitizeMultiLine(body);
            if (cleanBody.Length == 0)
            {
                error = "Body must not be empty after sanitization.";
                return false;
            }

            if (cleanBody.Length > MaxBodyLength)
            {
                error = $"Body exceeds maximum length of {MaxBodyLength} characters.";
                return false;
            }

            string cleanSource = SanitizeSingleLine(source);
            if (cleanSource.Length == 0)
            {
                cleanSource = "civic-pulse";
            }

            if (cleanSource.Length > MaxSourceLength)
            {
                error = $"Source exceeds maximum length of {MaxSourceLength} characters.";
                return false;
            }

            lock (_gate)
            {
                long nowMs = _utcMillisProvider();
                long cutoffMs = nowMs - RateLimitWindowMs;
                while (_recentEnqueueTimestampsMs.Count > 0 && _recentEnqueueTimestampsMs.Peek() <= cutoffMs)
                {
                    _recentEnqueueTimestampsMs.Dequeue();
                }

                if (_recentEnqueueTimestampsMs.Count >= MaxPerWindow)
                {
                    error = $"Rate limit exceeded: max {MaxPerWindow} headlines per {RateLimitWindowMs} ms.";
                    return false;
                }

                if (_queue.Count >= MaxQueueCapacity)
                {
                    error = $"Ingress queue is full ({MaxQueueCapacity} items).";
                    return false;
                }

                _recentEnqueueTimestampsMs.Enqueue(nowMs);
                _queue.Enqueue(new IngressHeadline(cleanTitle, cleanBody, cleanSource, nowMs));
                error = string.Empty;
                return true;
            }
        }

        public bool TryDequeue(out IngressHeadline headline)
        {
            lock (_gate)
            {
                if (_queue.Count > 0)
                {
                    headline = _queue.Dequeue();
                    return true;
                }

                headline = default;
                return false;
            }
        }

        public IReadOnlyList<IngressHeadline> DrainAll()
        {
            lock (_gate)
            {
                if (_queue.Count == 0)
                {
                    return Array.Empty<IngressHeadline>();
                }

                var drained = new IngressHeadline[_queue.Count];
                int idx = 0;
                while (_queue.Count > 0)
                {
                    drained[idx++] = _queue.Dequeue();
                }

                return Array.AsReadOnly(drained);
            }
        }

        private static string SanitizeSingleLine(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var sb = new StringBuilder(raw!.Length);
            bool lastWasSpace = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '\r' || c == '\n' || c == '\t')
                {
                    if (!lastWasSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        lastWasSpace = true;
                    }

                    continue;
                }

                if (c < 0x20 || c == 0x7F)
                {
                    continue;
                }

                sb.Append(c);
                lastWasSpace = c == ' ';
            }

            return sb.ToString().Trim();
        }

        private static string SanitizeMultiLine(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var sb = new StringBuilder(raw!.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '\r')
                {
                    continue;
                }

                if (c == '\n')
                {
                    sb.Append('\n');
                    continue;
                }

                if (c == '\t')
                {
                    sb.Append(' ');
                    continue;
                }

                if (c < 0x20 || c == 0x7F)
                {
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString().Trim();
        }
    }

    /// <summary>
    /// Complete serializable macro telemetry + Statecraft + causal alert snapshot for Mod 2 (CSM: Civic Pulse).
    /// Includes a pure-BCL deterministic JSON serializer (zero external dependencies).
    /// </summary>
    public sealed class CityPulseSnapshot
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; } = CurrentSchemaVersion;
        public CityMacroInput Macro { get; }
        public GovernmentType GovernmentType { get; }
        public string GovernmentTypeName { get; }
        public int EconomicAxisBp { get; }
        public int CivilLibertiesAxisBp { get; }
        public ApprovalBreakdown Approval { get; }
        public VoterBlocShares VoterBlocs { get; }
        public RulingCoalition RulingCoalition { get; }
        public int MonthsUntilElection { get; }
        public bool IsAutocracy { get; }
        public int PolicyRateBp { get; }
        public int AnnualizedInflationBp { get; }
        public long MonthlyMoneyPrintMinor { get; }
        public long CumulativePrintedMinor { get; }
        public CreditRating CreditRating { get; }
        public int GiniBp { get; }
        public UnrestLevel UnrestLevel { get; }
        public int UnrestScoreBp { get; }
        public int ActiveNonNeutralPolicies { get; }
        public IReadOnlyList<DetectedModInfo> DetectedMods { get; }
        public MapBounds MapBounds { get; }
        public IReadOnlyList<CausalChain> CausalAlerts { get; }
        public IReadOnlyList<NewsEvent> RecentNews { get; }

        public CityPulseSnapshot(
            CityMacroInput macro,
            StatecraftState state,
            MapBounds mapBounds,
            IReadOnlyList<DetectedModInfo>? detectedMods = null,
            IReadOnlyList<CausalChain>? causalAlerts = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            Macro = macro;
            GovernmentType = state.Compass.GovernmentType;
            GovernmentTypeName = PoliticalCompass.GetDisplayName(state.Compass.GovernmentType);
            EconomicAxisBp = state.Compass.EconomicAxisBp;
            CivilLibertiesAxisBp = state.Compass.CivilLibertiesAxisBp;
            Approval = state.Approval;
            VoterBlocs = state.VoterBlocs;
            RulingCoalition = state.RulingCoalition;
            MonthsUntilElection = state.MonthsUntilElection;
            IsAutocracy = state.IsAutocracy;
            PolicyRateBp = state.CentralBank.PolicyRateBp;
            AnnualizedInflationBp = state.CentralBank.AnnualizedInflationBp;
            MonthlyMoneyPrintMinor = state.CentralBank.MonthlyMoneyPrintMinor;
            CumulativePrintedMinor = state.CentralBank.CumulativePrintedMinor;
            CreditRating = state.CentralBank.CreditRating;
            GiniBp = state.GiniBp;
            UnrestLevel = state.UnrestLevel;
            UnrestScoreBp = state.UnrestScoreBp;
            ActiveNonNeutralPolicies = state.CountActiveNonNeutralPolicies();
            MapBounds = mapBounds;
            DetectedMods = detectedMods ?? Array.Empty<DetectedModInfo>();
            CausalAlerts = causalAlerts ?? CausalAnalyzer.Analyze(macro, state);
            RecentNews = state.RecentNews.ToArray();
        }

        public string ToJson()
        {
            var sb = new StringBuilder(2048);
            sb.Append('{');
            AppendPropInt(sb, "schemaVersion", SchemaVersion, first: true);
            AppendPropInt(sb, "monthIndex", Macro.MonthIndex);
            AppendPropInt(sb, "year", Macro.Year);

            sb.Append(",\"macro\":{");
            AppendPropInt(sb, "population", Macro.Population, first: true);
            AppendPropInt(sb, "lowClassCount", Macro.LowClassCount);
            AppendPropInt(sb, "middleClassCount", Macro.MiddleClassCount);
            AppendPropInt(sb, "upperClassCount", Macro.UpperClassCount);
            AppendPropInt(sb, "unemploymentBp", Macro.UnemploymentBp);
            AppendPropInt(sb, "averageTaxBp", Macro.AverageTaxBp);
            AppendPropInt(sb, "debtToGdpBp", Macro.DebtToGdpBp);
            AppendPropLong(sb, "reservesMinor", Macro.ReservesMinor);
            AppendPropLong(sb, "gdpMinor", Macro.GdpMinor);
            AppendPropInt(sb, "averageQoLBp", Macro.AverageQoLBp);
            AppendPropInt(sb, "educationBp", Macro.EducationBp);
            AppendPropInt(sb, "securityBp", Macro.SecurityBp);
            AppendPropInt(sb, "rentAffordabilityBp", Macro.RentAffordabilityBp);
            sb.Append('}');

            sb.Append(",\"statecraft\":{");
            AppendPropString(sb, "governmentType", GovernmentType.ToString(), first: true);
            AppendPropString(sb, "governmentTypeName", GovernmentTypeName);
            AppendPropInt(sb, "economicAxisBp", EconomicAxisBp);
            AppendPropInt(sb, "civilLibertiesAxisBp", CivilLibertiesAxisBp);
            AppendPropString(sb, "rulingCoalition", RulingCoalition.ToString());
            AppendPropInt(sb, "monthsUntilElection", MonthsUntilElection);
            AppendPropBool(sb, "isAutocracy", IsAutocracy);
            AppendPropInt(sb, "policyRateBp", PolicyRateBp);
            AppendPropInt(sb, "annualizedInflationBp", AnnualizedInflationBp);
            AppendPropLong(sb, "monthlyMoneyPrintMinor", MonthlyMoneyPrintMinor);
            AppendPropLong(sb, "cumulativePrintedMinor", CumulativePrintedMinor);
            AppendPropString(sb, "creditRating", CreditRating.ToString());
            AppendPropInt(sb, "giniBp", GiniBp);
            AppendPropString(sb, "unrestLevel", UnrestLevel.ToString());
            AppendPropInt(sb, "unrestScoreBp", UnrestScoreBp);
            AppendPropInt(sb, "activeNonNeutralPolicies", ActiveNonNeutralPolicies);

            sb.Append(",\"approval\":{");
            AppendPropInt(sb, "baseBp", Approval.BaseApprovalBp, first: true);
            AppendPropInt(sb, "totalBp", Approval.TotalApprovalBp);
            AppendPropInt(sb, "unclampedBp", Approval.UnclampedTotalBp);
            AppendPropInt(sb, "economyBp", Approval.EconomyFactorBp);
            AppendPropInt(sb, "taxBurdenBp", Approval.TaxBurdenFactorBp);
            AppendPropInt(sb, "inflationBp", Approval.InflationFactorBp);
            AppendPropInt(sb, "qualityOfLifeBp", Approval.QualityOfLifeFactorBp);
            AppendPropInt(sb, "housingAffordabilityBp", Approval.HousingAffordabilityFactorBp);
            AppendPropInt(sb, "securityBp", Approval.SecurityFactorBp);
            AppendPropInt(sb, "inequalityBp", Approval.InequalityFactorBp);
            AppendPropInt(sb, "policyAlignmentBp", Approval.PolicyAlignmentFactorBp);
            sb.Append('}');

            sb.Append(",\"voterBlocs\":{");
            AppendPropInt(sb, "leftBp", VoterBlocs.LeftBp, first: true);
            AppendPropInt(sb, "centerBp", VoterBlocs.CenterBp);
            AppendPropInt(sb, "rightBp", VoterBlocs.RightBp);
            AppendPropInt(sb, "libertarianBp", VoterBlocs.LibertarianBp);
            AppendPropInt(sb, "authoritarianBp", VoterBlocs.AuthoritarianBp);
            sb.Append("}}");

            sb.Append(",\"mapBounds\":{");
            AppendPropFloat(sb, "minX", MapBounds.MinX, first: true);
            AppendPropFloat(sb, "maxX", MapBounds.MaxX);
            AppendPropFloat(sb, "minZ", MapBounds.MinZ);
            AppendPropFloat(sb, "maxZ", MapBounds.MaxZ);
            sb.Append('}');

            sb.Append(",\"detectedMods\":[");
            for (int i = 0; i < DetectedMods.Count; i++)
            {
                if (i > 0) sb.Append(',');
                DetectedModInfo m = DetectedMods[i];
                sb.Append('{');
                AppendPropString(sb, "id", m.Id, first: true);
                AppendPropString(sb, "name", m.Name);
                AppendPropString(sb, "version", m.Version);
                AppendPropBool(sb, "softCompatible", m.SoftCompatible);
                sb.Append('}');
            }

            sb.Append("],\"causalAlerts\":[");
            for (int i = 0; i < CausalAlerts.Count; i++)
            {
                if (i > 0) sb.Append(',');
                CausalChain c = CausalAlerts[i];
                sb.Append('{');
                AppendPropString(sb, "id", c.Id, first: true);
                AppendPropString(sb, "title", c.Title);
                AppendPropString(sb, "severity", c.Severity.ToString());
                AppendPropString(sb, "rootCause", c.RootCause);
                sb.Append(",\"chainSteps\":[");
                for (int j = 0; j < c.ChainSteps.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    AppendJsonString(sb, c.ChainSteps[j]);
                }

                sb.Append(']');
                AppendPropString(sb, "suggestedAction", c.SuggestedAction);
                AppendPropInt(sb, "impactScoreBp", c.ImpactScoreBp);
                sb.Append('}');
            }

            sb.Append("],\"recentNews\":[");
            for (int i = 0; i < RecentNews.Count; i++)
            {
                if (i > 0) sb.Append(',');
                NewsEvent n = RecentNews[i];
                sb.Append('{');
                AppendPropString(sb, "id", n.Id, first: true);
                AppendPropString(sb, "category", n.Category.ToString());
                AppendPropInt(sb, "monthIndex", n.MonthIndex);
                AppendPropInt(sb, "year", n.Year);
                AppendPropString(sb, "title", n.Title);
                AppendPropString(sb, "body", n.Body);
                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendPropInt(StringBuilder sb, string name, int value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendJsonString(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendPropLong(StringBuilder sb, string name, long value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendJsonString(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendPropFloat(StringBuilder sb, string name, float value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendJsonString(sb, name);
            sb.Append(':');
            sb.Append(float.IsNaN(value) || float.IsInfinity(value) ? "0" : value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void AppendPropBool(StringBuilder sb, string name, bool value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendJsonString(sb, name);
            sb.Append(value ? ":true" : ":false");
        }

        private static void AppendPropString(StringBuilder sb, string name, string value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendJsonString(sb, name);
            sb.Append(':');
            AppendJsonString(sb, value);
        }

        private static void AppendJsonString(StringBuilder sb, string? value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value!.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }

                            break;
                    }
                }
            }

            sb.Append('"');
        }
    }
}
