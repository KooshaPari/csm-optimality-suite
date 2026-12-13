using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Csm.CivicPulse.Mod.Bridge;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.CivicPulse.Bridge.Tests
{
    public sealed class CivicPulseTcpServerTests : IDisposable
    {
        private readonly HeadlineIngressQueue _queue;
        private readonly CivicPulseTcpServer _server;
        private readonly HttpClient _http;
        private readonly string _baseUrl;

        public CivicPulseTcpServerTests()
        {
            _queue = new HeadlineIngressQueue(maxPerWindow: 4, rateLimitWindowMs: 60_000L);
            _server = new CivicPulseTcpServer(_queue);

            var engine = new StatecraftEngine(42UL);
            var macro = new CityMacroInput(
                population: 85000,
                lowClassCount: 30000,
                middleClassCount: 42000,
                upperClassCount: 13000,
                unemploymentBp: 950,
                averageTaxBp: 1850,
                debtToGdpBp: 5200,
                reservesMinor: 250_000_00L,
                gdpMinor: 120_000_000_00L,
                averageQoLBp: 6100,
                educationBp: 6400,
                securityBp: 6700,
                rentAffordabilityBp: 4200,
                monthIndex: 24,
                year: 2027);
            engine.StepMonth(macro);
            var snapshot = new CityPulseSnapshot(macro, engine.State, new MapBounds(-4096f, 4096f, -4096f, 4096f));

            _server.UpdateSnapshots(
                snapshotJson: snapshot.ToJson(),
                causalJson: "{\"count\":1,\"alerts\":[{\"id\":\"high-unemployment\",\"title\":\"Elevated Unemployment\",\"severity\":\"Warning\"}]}",
                historyJson: "{\"count\":1,\"months\":[{\"monthIndex\":24,\"year\":2027,\"population\":85000}]}",
                statecraftSummaryJson: "{\"linked\":true,\"governmentType\":\"CivicRepublic\",\"approvalBp\":5200}",
                statecraftLinked: true);

            bool started = _server.Start(0, out string err);
            Assert.True(started, $"Failed to start loopback server on ephemeral port: {err}");
            Assert.True(_server.BoundPort > 0);

            _baseUrl = $"http://127.0.0.1:{_server.BoundPort}";
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public void Dispose()
        {
            _http.Dispose();
            _server.Dispose();
        }

        [Fact]
        public async Task HealthAndReadEndpoints_ReturnValidJson()
        {
            using HttpResponseMessage healthResp = await _http.GetAsync(_baseUrl + "/health");
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
            using JsonDocument healthDoc = JsonDocument.Parse(await healthResp.Content.ReadAsStringAsync());
            Assert.True(healthDoc.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal("127.0.0.1", healthDoc.RootElement.GetProperty("bind").GetString());
            Assert.Equal(_server.BoundPort, healthDoc.RootElement.GetProperty("port").GetInt32());
            Assert.True(healthDoc.RootElement.GetProperty("statecraftLinked").GetBoolean());

            using HttpResponseMessage snapResp = await _http.GetAsync(_baseUrl + "/api/v1/snapshot");
            Assert.Equal(HttpStatusCode.OK, snapResp.StatusCode);
            using JsonDocument snapDoc = JsonDocument.Parse(await snapResp.Content.ReadAsStringAsync());
            Assert.Equal(85000, snapDoc.RootElement.GetProperty("macro").GetProperty("population").GetInt32());

            using HttpResponseMessage causalResp = await _http.GetAsync(_baseUrl + "/api/v1/causal");
            Assert.Equal(HttpStatusCode.OK, causalResp.StatusCode);
            using JsonDocument causalDoc = JsonDocument.Parse(await causalResp.Content.ReadAsStringAsync());
            Assert.Equal(1, causalDoc.RootElement.GetProperty("count").GetInt32());

            using HttpResponseMessage histResp = await _http.GetAsync(_baseUrl + "/api/v1/history");
            Assert.Equal(HttpStatusCode.OK, histResp.StatusCode);
            using JsonDocument histDoc = JsonDocument.Parse(await histResp.Content.ReadAsStringAsync());
            Assert.Equal(24, histDoc.RootElement.GetProperty("months")[0].GetProperty("monthIndex").GetInt32());

            using HttpResponseMessage missingResp = await _http.GetAsync(_baseUrl + "/api/v1/nonexistent");
            Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);
        }

        [Fact]
        public async Task PostHeadline_EnqueuesSanitizedHeadline_RespectsDisableAndRateLimit()
        {
            var payload = new StringContent(
                "{\"title\":\"Transit Strike\tAverted\\nToday\",\"body\":\"Council and union signed a 3-year pact.\",\"source\":\"metro-wire\"}",
                Encoding.UTF8,
                "application/json");
            using HttpResponseMessage resp = await _http.PostAsync(_baseUrl + "/api/v1/news/headline", payload);
            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);

            Assert.True(_queue.TryDequeue(out IngressHeadline headline));
            Assert.Equal("Transit Strike Averted Today", headline.Title);
            Assert.Equal("Council and union signed a 3-year pact.", headline.Body);
            Assert.Equal("metro-wire", headline.Source);

            // Empty title -> 400
            using HttpResponseMessage badResp = await _http.PostAsync(
                _baseUrl + "/api/v1/news/headline",
                new StringContent("{\"title\":\"   \",\"body\":\"Valid body\"}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

            // Disabled injection -> 403
            _server.AllowHeadlineInjection = false;
            using HttpResponseMessage forbiddenResp = await _http.PostAsync(
                _baseUrl + "/api/v1/news/headline",
                new StringContent("{\"title\":\"Blocked\",\"body\":\"Should fail\"}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);
            _server.AllowHeadlineInjection = true;

            // Fill remaining rate-limit window (3 more allowed, 4th triggers 429)
            for (int i = 0; i < 3; i++)
            {
                using HttpResponseMessage ok = await _http.PostAsync(
                    _baseUrl + "/api/v1/news/headline",
                    new StringContent($"{{\"title\":\"Headline {i}\",\"body\":\"Body {i}\"}}", Encoding.UTF8, "application/json"));
                Assert.Equal(HttpStatusCode.Accepted, ok.StatusCode);
            }

            using HttpResponseMessage limited = await _http.PostAsync(
                _baseUrl + "/api/v1/news/headline",
                new StringContent("{\"title\":\"Over limit\",\"body\":\"Too many\"}", Encoding.UTF8, "application/json"));
            Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        }

        [Fact]
        public async Task McpJsonRpc_InitializeToolsListAndAllFourToolCallsWorkEndToEnd()
        {
            // 1. initialize
            using JsonDocument initDoc = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}");
            Assert.Equal("2.0", initDoc.RootElement.GetProperty("jsonrpc").GetString());
            Assert.Equal(1, initDoc.RootElement.GetProperty("id").GetInt32());
            Assert.Equal(CivicPulseTcpServer.ProtocolVersion, initDoc.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString());

            // 2. tools/list
            using JsonDocument listDoc = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
            JsonElement tools = listDoc.RootElement.GetProperty("result").GetProperty("tools");
            Assert.Equal(4, tools.GetArrayLength());

            // 3. tools/call: get_city_snapshot
            using JsonDocument snapCall = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":\"snap\",\"method\":\"tools/call\",\"params\":{\"name\":\"get_city_snapshot\",\"arguments\":{}}}");
            Assert.False(snapCall.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
            string snapText = snapCall.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            using JsonDocument parsedSnap = JsonDocument.Parse(snapText);
            Assert.Equal(85000, parsedSnap.RootElement.GetProperty("macro").GetProperty("population").GetInt32());

            // 4. tools/call: get_causal_diagnostics
            using JsonDocument causalCall = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"get_causal_diagnostics\",\"arguments\":{}}}");
            string causalText = causalCall.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            Assert.Contains("high-unemployment", causalText);

            // 5. tools/call: get_statecraft_summary
            using JsonDocument scCall = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"get_statecraft_summary\",\"arguments\":{}}}");
            string scText = scCall.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            Assert.Contains("CivicRepublic", scText);

            // 6. tools/call: inject_city_headline
            using JsonDocument injCall = await PostMcpAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"inject_city_headline\",\"arguments\":{\"title\":\"MCP Breaking News\",\"body\":\"City reaches 85k residents!\",\"source\":\"ai-analyst\"}}}");
            Assert.False(injCall.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
            Assert.True(_queue.TryDequeue(out IngressHeadline queued));
            Assert.Equal("MCP Breaking News", queued.Title);
            Assert.Equal("ai-analyst", queued.Source);

            // 7. Unknown method -> -32601
            using JsonDocument unknownDoc = await PostMcpAsync("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"no/such/method\"}");
            Assert.Equal(-32601, unknownDoc.RootElement.GetProperty("error").GetProperty("code").GetInt32());

            // 8. Malformed JSON -> -32700
            using JsonDocument parseErrDoc = await PostMcpAsync("{not valid json");
            Assert.Equal(-32700, parseErrDoc.RootElement.GetProperty("error").GetProperty("code").GetInt32());
        }

        private async Task<JsonDocument> PostMcpAsync(string rawJson)
        {
            using HttpResponseMessage resp = await _http.PostAsync(
                _baseUrl + "/mcp",
                new StringContent(rawJson, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            string body = await resp.Content.ReadAsStringAsync();
            return JsonDocument.Parse(body);
        }
    }
}
