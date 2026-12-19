using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Csm.Optimality.Core.CivicPulse;

namespace Csm.StatecraftPulse.Mod.Bridge
{
    /// <summary>
    /// Pure-BCL loopback-only (127.0.0.1) HTTP/1.1 + lightweight JSON-RPC 2.0 MCP server.
    /// - Uses TcpListener bound strictly to IPAddress.Loopback (no HttpListener / no Windows URLACL admin rights).
    /// - Zero Unity API calls on listener/worker threads: reads atomic volatile JSON snapshots swapped on the main thread
    ///   and enqueues incoming headlines into the thread-safe HeadlineIngressQueue.
    /// </summary>
    public sealed class CivicPulseTcpServer : IDisposable
    {
        public const string ProtocolVersion = "2024-11-05";
        public const string ServiceName = "csm-civic-pulse";
        public const string ServiceVersion = "0.1.0";
        private const int MaxHeaderBytes = 16 * 1024;
        private const int MaxBodyBytes = 64 * 1024;
        private const int SocketTimeoutMs = 5000;

        private readonly HeadlineIngressQueue _ingressQueue;
        private readonly Action<string>? _logCallback;
        private readonly object _lifecycleGate = new object();

        private TcpListener? _listener;
        private Thread? _acceptThread;
        private volatile bool _running;
        private volatile bool _disposed;
        private volatile bool _allowHeadlineInjection = true;
        private volatile bool _statecraftLinked;
        private volatile string _latestSnapshotJson = "{\"status\":\"warming_up\"}";
        private volatile string _latestCausalJson = "{\"alerts\":[]}";
        private volatile string _latestHistoryJson = "{\"months\":[]}";
        private volatile string _latestStatecraftSummaryJson = "{\"linked\":false}";
        private volatile string _latestCrossDlcJson = "{\"logistics\":null,\"governance\":null}";
        private volatile string _lastRequestSummary = "None";

        private long _totalRequests;
        private int _boundPort;

        public bool IsRunning => _running;
        public int BoundPort => Volatile.Read(ref _boundPort);
        public long TotalRequests => Interlocked.Read(ref _totalRequests);
        public string LastRequestSummary => _lastRequestSummary;
        public HeadlineIngressQueue IngressQueue => _ingressQueue;

        public bool AllowHeadlineInjection
        {
            get => _allowHeadlineInjection;
            set => _allowHeadlineInjection = value;
        }

        public CivicPulseTcpServer(HeadlineIngressQueue ingressQueue, Action<string>? logCallback = null)
        {
            _ingressQueue = ingressQueue ?? throw new ArgumentNullException(nameof(ingressQueue));
            _logCallback = logCallback;
        }

        public void UpdateSnapshots(
            string snapshotJson,
            string causalJson,
            string historyJson,
            string statecraftSummaryJson,
            string crossDlcJson,
            bool statecraftLinked)
        {
            if (!string.IsNullOrEmpty(snapshotJson)) _latestSnapshotJson = snapshotJson;
            if (!string.IsNullOrEmpty(causalJson)) _latestCausalJson = causalJson;
            if (!string.IsNullOrEmpty(historyJson)) _latestHistoryJson = historyJson;
            if (!string.IsNullOrEmpty(statecraftSummaryJson)) _latestStatecraftSummaryJson = statecraftSummaryJson;
            if (!string.IsNullOrEmpty(crossDlcJson)) _latestCrossDlcJson = crossDlcJson;
            _statecraftLinked = statecraftLinked;
        }

        public bool Start(int port, out string error)
        {
            if (port < 0 || port > 65535)
            {
                error = $"Invalid TCP port {port}.";
                return false;
            }

            lock (_lifecycleGate)
            {
                if (_disposed)
                {
                    error = "Server is disposed.";
                    return false;
                }

                StopLocked();

                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, port);
                    // ADV-7: bind loopback 127.0.0.1:18642 exclusively. Do NOT set ReuseAddress; that would
                    // allow a second process to hijack the MCP endpoint. ExclusiveAddressUse guarantees a
                    // clean single-owner bind failure instead of a silent port share.
                    listener.Server.ExclusiveAddressUse = true;
                    listener.Start(backlog: 32);

                    int actualPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                    _listener = listener;
                    Volatile.Write(ref _boundPort, actualPort);
                    _running = true;

                    _acceptThread = new Thread(AcceptLoop)
                    {
                        Name = "CivicPulseTcpAccept",
                        IsBackground = true
                    };
                    _acceptThread.Start(listener);

                    error = string.Empty;
                    LogSafe($"Listening on http://127.0.0.1:{actualPort} (loopback only).");
                    return true;
                }
                catch (Exception ex)
                {
                    StopLocked();
                    error = ex.Message;
                    LogSafe($"Failed to bind 127.0.0.1:{port}: {ex.Message}");
                    return false;
                }
            }
        }

        public void Stop()
        {
            lock (_lifecycleGate)
            {
                StopLocked();
            }
        }

        public void Dispose()
        {
            lock (_lifecycleGate)
            {
                _disposed = true;
                StopLocked();
            }
        }

        private void StopLocked()
        {
            _running = false;
            Volatile.Write(ref _boundPort, 0);

            if (_listener != null)
            {
                try
                {
                    _listener.Stop();
                }
                catch
                {
                    // Ignore shutdown socket errors.
                }

                _listener = null;
            }

            if (_acceptThread != null && _acceptThread.IsAlive && Thread.CurrentThread != _acceptThread)
            {
                try
                {
                    _acceptThread.Join(1000);
                }
                catch
                {
                    // Best-effort join.
                }
            }

            _acceptThread = null;
        }

        private void AcceptLoop(object? state)
        {
            TcpListener? listener = state as TcpListener;
            if (listener == null)
            {
                return;
            }

            while (_running)
            {
                TcpClient? client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    if (!_running) break;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (!_running) break;
                    continue;
                }

                if (client != null)
                {
                    TcpClient captured = client;
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(captured));
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = SocketTimeoutMs;
                    client.SendTimeout = SocketTimeoutMs;

                    using (NetworkStream stream = client.GetStream())
                    {
                        if (!TryReadHttpRequest(stream, out string method, out string path, out string body, out int parseErrorStatus, out string parseErrorMsg))
                        {
                            if (parseErrorStatus > 0)
                            {
                                WriteJsonResponse(stream, parseErrorStatus, StatusReason(parseErrorStatus), BuildErrorJson(parseErrorMsg));
                            }

                            return;
                        }

                        Interlocked.Increment(ref _totalRequests);
                        _lastRequestSummary = $"{method} {path}";

                        RouteRequest(method, path, body, out int statusCode, out string responseJson);
                        WriteJsonResponse(stream, statusCode, StatusReason(statusCode), responseJson);
                    }
                }
                catch
                {
                    // Never allow a client socket exception to bubble to the thread pool.
                }
            }
        }

        private void RouteRequest(string method, string rawPath, string body, out int statusCode, out string responseJson)
        {
            string path = StripQuery(rawPath);

            if (string.Equals(method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                statusCode = 200;
                responseJson = "{\"ok\":true}";
                return;
            }

            if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = 200;
                    responseJson = BuildHealthJson();
                    return;
                }

                if (string.Equals(path, "/api/v1/snapshot", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = 200;
                    responseJson = _latestSnapshotJson;
                    return;
                }

                if (string.Equals(path, "/api/v1/causal", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = 200;
                    responseJson = _latestCausalJson;
                    return;
                }

                if (string.Equals(path, "/api/v1/history", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = 200;
                    responseJson = _latestHistoryJson;
                    return;
                }

                if (string.Equals(path, "/api/v1/cross-dlc", StringComparison.OrdinalIgnoreCase))
                {
                    statusCode = 200;
                    responseJson = _latestCrossDlcJson;
                    return;
                }

                statusCode = 404;
                responseJson = BuildErrorJson($"Unknown route: GET {path}");
                return;
            }

            if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(path, "/api/v1/news/headline", StringComparison.OrdinalIgnoreCase))
                {
                    HandleHeadlinePost(body, out statusCode, out responseJson);
                    return;
                }

                if (string.Equals(path, "/mcp", StringComparison.OrdinalIgnoreCase))
                {
                    HandleMcpPost(body, out statusCode, out responseJson);
                    return;
                }

                statusCode = 404;
                responseJson = BuildErrorJson($"Unknown route: POST {path}");
                return;
            }

            statusCode = 405;
            responseJson = BuildErrorJson($"Method not allowed: {method}");
        }

        private void HandleHeadlinePost(string body, out int statusCode, out string responseJson)
        {
            if (!_allowHeadlineInjection)
            {
                statusCode = 403;
                responseJson = "{\"accepted\":false,\"error\":\"Headline injection is disabled in Civic Pulse settings.\"}";
                return;
            }

            if (!MiniJson.TryParseObject(body, out Dictionary<string, object?>? obj) || obj == null)
            {
                statusCode = 400;
                responseJson = "{\"accepted\":false,\"error\":\"Request body must be a valid JSON object.\"}";
                return;
            }

            string? title = GetString(obj, "title");
            string? textBody = GetString(obj, "body");
            string? source = GetString(obj, "source");

            if (_ingressQueue.TryEnqueue(title, textBody, source, out string enqueueError))
            {
                statusCode = 202;
                responseJson = $"{{\"accepted\":true,\"queuedCount\":{_ingressQueue.Count.ToString(CultureInfo.InvariantCulture)}}}";
                return;
            }

            bool isRateLimited = enqueueError.IndexOf("Rate limit", StringComparison.OrdinalIgnoreCase) >= 0;
            statusCode = isRateLimited ? 429 : 400;
            responseJson = "{\"accepted\":false,\"error\":" + JsonEscape(enqueueError) + "}";
        }

        private void HandleMcpPost(string body, out int statusCode, out string responseJson)
        {
            statusCode = 200;

            if (!MiniJson.TryParseObject(body, out Dictionary<string, object?>? req) || req == null)
            {
                responseJson = BuildJsonRpcError("null", -32700, "Parse error: invalid JSON-RPC 2.0 payload.");
                return;
            }

            string idJson = req.TryGetValue("id", out object? idVal) ? SerializeJsonRpcId(idVal) : "null";
            string? method = GetString(req, "method");
            if (string.IsNullOrEmpty(method))
            {
                responseJson = BuildJsonRpcError(idJson, -32600, "Invalid Request: missing 'method'.");
                return;
            }

            if (string.Equals(method, "initialize", StringComparison.Ordinal))
            {
                string result =
                    "{\"protocolVersion\":" + JsonEscape(ProtocolVersion) +
                    ",\"capabilities\":{\"tools\":{}}" +
                    ",\"serverInfo\":{\"name\":" + JsonEscape(ServiceName) + ",\"version\":" + JsonEscape(ServiceVersion) + "}}";
                responseJson = BuildJsonRpcResult(idJson, result);
                return;
            }

            if (string.Equals(method, "notifications/initialized", StringComparison.Ordinal) ||
                string.Equals(method, "ping", StringComparison.Ordinal))
            {
                responseJson = BuildJsonRpcResult(idJson, "{}");
                return;
            }

            if (string.Equals(method, "tools/list", StringComparison.Ordinal))
            {
                string toolsJson =
                    "{\"tools\":[" +
                    "{\"name\":\"get_city_snapshot\",\"description\":\"Returns the latest live Citystate Metropolis macro, utility, traffic, and Statecraft telemetry snapshot JSON.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}}," +
                    "{\"name\":\"get_causal_diagnostics\",\"description\":\"Returns ranked live CausalChain diagnostic alerts explaining root causes of city issues.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}}," +
                    "{\"name\":\"get_statecraft_summary\",\"description\":\"Returns political compass, government type, approval breakdown, voter blocs, Central Bank, and district status from CSM: Statecraft.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}}," +
            "{\"name\":\"get_cross_dlc_status\",\"description\":\"Returns cross-DLC era logistics shortage alerts and governance maturity status shared between DLC 1, 2 and 3.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}}," +
                    "{\"name\":\"inject_city_headline\",\"description\":\"Submits a sanitized news headline into the in-game CSM News ticker and notification toast queue.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"title\":{\"type\":\"string\",\"description\":\"Short headline title (max 120 chars)\"},\"body\":{\"type\":\"string\",\"description\":\"News body text (max 1000 chars)\"},\"source\":{\"type\":\"string\",\"description\":\"Optional source tag (max 48 chars)\"}},\"required\":[\"title\",\"body\"],\"additionalProperties\":false}}" +
                    "]}";
                responseJson = BuildJsonRpcResult(idJson, toolsJson);
                return;
            }

            if (string.Equals(method, "tools/call", StringComparison.Ordinal))
            {
                Dictionary<string, object?>? p = GetObject(req, "params");
                string? toolName = p != null ? GetString(p, "name") : null;
                Dictionary<string, object?>? args = p != null ? GetObject(p, "arguments") : null;

                if (string.IsNullOrEmpty(toolName))
                {
                    responseJson = BuildJsonRpcError(idJson, -32602, "Invalid params: missing tool 'name'.");
                    return;
                }

                switch (toolName)
                {
                    case "get_city_snapshot":
                        responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(_latestSnapshotJson, isError: false));
                        return;

                    case "get_causal_diagnostics":
                        responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(_latestCausalJson, isError: false));
                        return;

                    case "get_statecraft_summary":
                        responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(_latestStatecraftSummaryJson, isError: false));
                        return;

                    case "get_cross_dlc_status":
                        responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(_latestCrossDlcJson, isError: false));
                        return;

                    case "inject_city_headline":
                        if (!_allowHeadlineInjection)
                        {
                            responseJson = BuildJsonRpcResult(
                                idJson,
                                BuildMcpToolTextResult("{\"accepted\":false,\"error\":\"Headline injection is disabled in settings.\"}", isError: true));
                            return;
                        }

                        string? title = args != null ? GetString(args, "title") : null;
                        string? hBody = args != null ? GetString(args, "body") : null;
                        string? source = args != null ? GetString(args, "source") : "mcp";
                        if (_ingressQueue.TryEnqueue(title, hBody, source, out string err))
                        {
                            string okPayload = $"{{\"accepted\":true,\"queuedCount\":{_ingressQueue.Count.ToString(CultureInfo.InvariantCulture)}}}";
                            responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(okPayload, isError: false));
                        }
                        else
                        {
                            string failPayload = "{\"accepted\":false,\"error\":" + JsonEscape(err) + "}";
                            responseJson = BuildJsonRpcResult(idJson, BuildMcpToolTextResult(failPayload, isError: true));
                        }

                        return;

                    default:
                        responseJson = BuildJsonRpcError(idJson, -32602, $"Unknown MCP tool: {toolName}");
                        return;
                }
            }

            responseJson = BuildJsonRpcError(idJson, -32601, $"Method not found: {method}");
        }

        private string BuildHealthJson()
        {
            return "{" +
                "\"ok\":true," +
                "\"service\":" + JsonEscape(ServiceName) + "," +
                "\"version\":" + JsonEscape(ServiceVersion) + "," +
                "\"bind\":\"127.0.0.1\"," +
                "\"port\":" + BoundPort.ToString(CultureInfo.InvariantCulture) + "," +
                "\"requests\":" + TotalRequests.ToString(CultureInfo.InvariantCulture) + "," +
                "\"queuedHeadlines\":" + _ingressQueue.Count.ToString(CultureInfo.InvariantCulture) + "," +
                "\"statecraftLinked\":" + (_statecraftLinked ? "true" : "false") + "," +
                "\"crossDlcAvailable\":" + (_latestCrossDlcJson.Contains("\"logistics\":null") && _latestCrossDlcJson.Contains("\"governance\":null") ? "false" : "true") + "," +
                "\"allowHeadlineInjection\":" + (_allowHeadlineInjection ? "true" : "false") +
                "}";
        }

        private static string BuildMcpToolTextResult(string textContent, bool isError)
        {
            return "{\"content\":[{\"type\":\"text\",\"text\":" + JsonEscape(textContent) + "}],\"isError\":" + (isError ? "true" : "false") + "}";
        }

        private static string BuildJsonRpcResult(string idJson, string resultJson)
        {
            return "{\"jsonrpc\":\"2.0\",\"id\":" + idJson + ",\"result\":" + resultJson + "}";
        }

        private static string BuildJsonRpcError(string idJson, int code, string message)
        {
            return "{\"jsonrpc\":\"2.0\",\"id\":" + idJson + ",\"error\":{\"code\":" +
                code.ToString(CultureInfo.InvariantCulture) + ",\"message\":" + JsonEscape(message) + "}}";
        }

        private static string BuildErrorJson(string message)
        {
            return "{\"ok\":false,\"error\":" + JsonEscape(message) + "}";
        }

        private static string SerializeJsonRpcId(object? idVal)
        {
            if (idVal == null) return "null";
            if (idVal is string s) return JsonEscape(s);
            if (idVal is long l) return l.ToString(CultureInfo.InvariantCulture);
            if (idVal is double d) return d.ToString("R", CultureInfo.InvariantCulture);
            if (idVal is bool b) return b ? "true" : "false";
            return JsonEscape(idVal.ToString() ?? string.Empty);
        }

        private static bool TryReadHttpRequest(
            NetworkStream stream,
            out string method,
            out string path,
            out string body,
            out int errorStatus,
            out string errorMessage)
        {
            method = string.Empty;
            path = string.Empty;
            body = string.Empty;
            errorStatus = 0;
            errorMessage = string.Empty;

            using (var ms = new MemoryStream())
            {
                byte[] buffer = new byte[4096];
                int headerEndIndex = -1;

                while (headerEndIndex < 0)
                {
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        return false;
                    }

                    ms.Write(buffer, 0, read);
                    if (ms.Length > MaxHeaderBytes + MaxBodyBytes)
                    {
                        errorStatus = 413;
                        errorMessage = "Request too large.";
                        return false;
                    }

                    byte[] current = ms.GetBuffer();
                    int len = (int)ms.Length;
                    headerEndIndex = FindHeaderTerminator(current, len);
                    if (headerEndIndex < 0 && len > MaxHeaderBytes)
                    {
                        errorStatus = 431;
                        errorMessage = "Request headers too large.";
                        return false;
                    }
                }

                byte[] initialBytes = ms.ToArray();
                string headerText = Encoding.ASCII.GetString(initialBytes, 0, headerEndIndex);
                string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0)
                {
                    errorStatus = 400;
                    errorMessage = "Empty HTTP request.";
                    return false;
                }

                string[] requestLine = lines[0].Split(' ');
                if (requestLine.Length < 2)
                {
                    errorStatus = 400;
                    errorMessage = "Malformed HTTP request line.";
                    return false;
                }

                method = requestLine[0].Trim();
                path = requestLine[1].Trim();

                int contentLength = 0;
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon <= 0) continue;
                    string key = lines[i].Substring(0, colon).Trim();
                    if (string.Equals(key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = lines[i].Substring(colon + 1).Trim();
                        if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength) || contentLength < 0)
                        {
                            errorStatus = 400;
                            errorMessage = "Invalid Content-Length header.";
                            return false;
                        }
                    }
                }

                if (contentLength > MaxBodyBytes)
                {
                    errorStatus = 413;
                    errorMessage = $"Request body exceeds {MaxBodyBytes} bytes.";
                    return false;
                }

                int bodyStart = headerEndIndex + 4;
                int alreadyReadBody = initialBytes.Length - bodyStart;
                if (contentLength > 0)
                {
                    byte[] bodyBytes = new byte[contentLength];
                    int copied = Math.Min(alreadyReadBody, contentLength);
                    if (copied > 0)
                    {
                        Buffer.BlockCopy(initialBytes, bodyStart, bodyBytes, 0, copied);
                    }

                    int offset = copied;
                    while (offset < contentLength)
                    {
                        int read = stream.Read(bodyBytes, offset, contentLength - offset);
                        if (read <= 0)
                        {
                            errorStatus = 400;
                            errorMessage = "Unexpected EOF while reading HTTP request body.";
                            return false;
                        }

                        offset += read;
                    }

                    body = Encoding.UTF8.GetString(bodyBytes, 0, contentLength);
                }

                return true;
            }
        }

        private static int FindHeaderTerminator(byte[] buf, int length)
        {
            for (int i = 0; i <= length - 4; i++)
            {
                if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n')
                {
                    return i;
                }
            }

            return -1;
        }

        private static void WriteJsonResponse(NetworkStream stream, int statusCode, string reason, string jsonBody)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            string header =
                $"HTTP/1.1 {statusCode.ToString(CultureInfo.InvariantCulture)} {reason}\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                $"Content-Length: {bodyBytes.Length.ToString(CultureInfo.InvariantCulture)}\r\n" +
                "Cache-Control: no-store\r\n" +
                "Connection: close\r\n\r\n";

            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        private static string StripQuery(string rawPath)
        {
            int q = rawPath.IndexOf('?');
            return q >= 0 ? rawPath.Substring(0, q) : rawPath;
        }

        private static string StatusReason(int code)
        {
            switch (code)
            {
                case 200: return "OK";
                case 202: return "Accepted";
                case 400: return "Bad Request";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 413: return "Payload Too Large";
                case 429: return "Too Many Requests";
                case 431: return "Request Header Fields Too Large";
                default: return "Internal Server Error";
            }
        }

        private static string? GetString(Dictionary<string, object?> dict, string key)
        {
            return dict.TryGetValue(key, out object? v) ? v as string : null;
        }

        private static Dictionary<string, object?>? GetObject(Dictionary<string, object?> dict, string key)
        {
            return dict.TryGetValue(key, out object? v) ? v as Dictionary<string, object?> : null;
        }

        private void LogSafe(string message)
        {
            try
            {
                _logCallback?.Invoke(message);
            }
            catch
            {
                // Ignore logging failures.
            }
        }

        public static string JsonEscape(string? value)
        {
            var sb = new StringBuilder((value?.Length ?? 0) + 8);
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
            return sb.ToString();
        }

        /// <summary>
        /// Zero-dependency pure-BCL RFC 8259 JSON parser (compatible with both netstandard2.1 and net8.0).
        /// </summary>
        private sealed class MiniJson
        {
            private readonly string _src;
            private int _pos;

            private MiniJson(string src)
            {
                _src = src;
                _pos = 0;
            }

            public static bool TryParseObject(string? json, out Dictionary<string, object?>? result)
            {
                result = null;
                if (string.IsNullOrWhiteSpace(json))
                {
                    return false;
                }

                try
                {
                    var parser = new MiniJson(json!);
                    parser.SkipWhitespace();
                    object? val = parser.ParseValue();
                    parser.SkipWhitespace();
                    if (parser._pos != parser._src.Length)
                    {
                        return false;
                    }

                    result = val as Dictionary<string, object?>;
                    return result != null;
                }
                catch
                {
                    return false;
                }
            }

            private object? ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _src.Length) throw new FormatException("Unexpected end of JSON.");

                char c = _src[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { ExpectLiteral("true"); return true; }
                if (c == 'f') { ExpectLiteral("false"); return false; }
                if (c == 'n') { ExpectLiteral("null"); return null; }
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();

                throw new FormatException($"Unexpected character '{c}' at position {_pos}.");
            }

            private Dictionary<string, object?> ParseObject()
            {
                var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
                _pos++; // '{'
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != '"') throw new FormatException("Expected property name.");
                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != ':') throw new FormatException("Expected ':'.");
                    _pos++;
                    object? value = ParseValue();
                    dict[key] = value;

                    SkipWhitespace();
                    if (_pos >= _src.Length) throw new FormatException("Unterminated object.");
                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        return dict;
                    }

                    if (_src[_pos] != ',') throw new FormatException("Expected ',' or '}'.");
                    _pos++;
                }
            }

            private List<object?> ParseArray()
            {
                var list = new List<object?>();
                _pos++; // '['
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos >= _src.Length) throw new FormatException("Unterminated array.");
                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }

                    if (_src[_pos] != ',') throw new FormatException("Expected ',' or ']'.");
                    _pos++;
                }
            }

            private string ParseString()
            {
                _pos++; // '"'
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\')
                    {
                        if (_pos >= _src.Length) throw new FormatException("Unterminated escape.");
                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length) throw new FormatException("Invalid unicode escape.");
                                string hex = _src.Substring(_pos, 4);
                                sb.Append((char)Convert.ToInt32(hex, 16));
                                _pos += 4;
                                break;
                            default:
                                throw new FormatException($"Unknown escape '\\{esc}'.");
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                throw new FormatException("Unterminated string.");
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                if (_src[_pos] == '-') _pos++;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-')) _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }

                string token = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                {
                    return l;
                }

                return double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private void ExpectLiteral(string lit)
            {
                if (_pos + lit.Length > _src.Length || string.CompareOrdinal(_src, _pos, lit, 0, lit.Length) != 0)
                {
                    throw new FormatException($"Expected '{lit}'.");
                }

                _pos += lit.Length;
            }

            private void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}

