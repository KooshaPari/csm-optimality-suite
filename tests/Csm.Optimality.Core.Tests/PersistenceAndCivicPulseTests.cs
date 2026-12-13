using System.Collections.Generic;
using System.Text.Json;
using Csm.Optimality.Core.CivicPulse;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class PersistenceAndCivicPulseTests
    {
        [Fact]
        public void KeyedSaveCodec_RoundTripAndDeterministicSortedKeyHash()
        {
            var blockA = new KeyedSaveBlock();
            blockA.SetInt32("zeta", 99);
            blockA.SetString("alpha", "hello world");
            blockA.SetInt64("mid", 1234567890123L);
            blockA.SetBool("flag", true);
            blockA.SetBytes("raw", new byte[] { 1, 2, 3, 255 });

            // Insert in reverse order — sorted-key serialization must produce identical bytes & SHA-256
            var blockB = new KeyedSaveBlock();
            blockB.SetBytes("raw", new byte[] { 1, 2, 3, 255 });
            blockB.SetBool("flag", true);
            blockB.SetInt64("mid", 1234567890123L);
            blockB.SetString("alpha", "hello world");
            blockB.SetInt32("zeta", 99);

            byte[] bytesA = KeyedSaveCodec.Encode(blockA);
            byte[] bytesB = KeyedSaveCodec.Encode(blockB);

            Assert.Equal(bytesA, bytesB);
            Assert.Equal(KeyedSaveCodec.ComputeSha256Hex(bytesA), KeyedSaveCodec.ComputeBlockSha256Hex(blockB));

            string b64 = KeyedSaveCodec.EncodeBase64(blockA);
            KeyedSaveBlock decoded = KeyedSaveCodec.DecodeBase64(b64, SaveReadMode.StrictTagMismatch);

            Assert.Equal(1, decoded.SaveVersion);
            Assert.True(decoded.TryGetInt32("zeta", out int zeta, SaveReadMode.StrictTagMismatch));
            Assert.Equal(99, zeta);
            Assert.True(decoded.TryGetString("alpha", out string alpha, SaveReadMode.StrictTagMismatch));
            Assert.Equal("hello world", alpha);
            Assert.True(decoded.TryGetInt64("mid", out long mid, SaveReadMode.StrictTagMismatch));
            Assert.Equal(1234567890123L, mid);
            Assert.True(decoded.TryGetBool("flag", out bool flag, SaveReadMode.StrictTagMismatch));
            Assert.True(flag);
            Assert.True(decoded.TryGetBytes("raw", out byte[] raw, SaveReadMode.StrictTagMismatch));
            Assert.Equal(new byte[] { 1, 2, 3, 255 }, raw);
        }

        [Fact]
        public void KeyedSaveCodec_UnknownKeySkippedInProduction_RejectedInStrictMode()
        {
            var block = new KeyedSaveBlock();
            block.SetInt32("known_a", 7);
            block.SetString("future_mod_key_v2", "experimental");

            byte[] bytes = KeyedSaveCodec.Encode(block);
            KeyedSaveBlock decoded = KeyedSaveCodec.Decode(bytes, SaveReadMode.LenientProduction);

            var known = new HashSet<string> { "known_a" };

            // Production mode ignores unknown keys cleanly
            decoded.ValidateKnownKeys(known, null, SaveReadMode.LenientProduction);
            Assert.True(decoded.TryGetInt32("known_a", out int val, SaveReadMode.LenientProduction));
            Assert.Equal(7, val);

            // Strict mode throws on unknown keys
            Assert.Throws<SaveDecodeException>(() =>
                decoded.ValidateKnownKeys(known, null, SaveReadMode.StrictTagMismatch));

            // Strict mode throws on type-tag mismatch (asking for Int32 on a String key)
            Assert.Throws<SaveDecodeException>(() =>
                decoded.TryGetInt32("future_mod_key_v2", out _, SaveReadMode.StrictTagMismatch));

            // Lenient production mode returns false on type-tag mismatch without crashing
            Assert.False(decoded.TryGetInt32("future_mod_key_v2", out _, SaveReadMode.LenientProduction));
        }

        [Fact]
        public void CausalAnalyzer_ExplainsAllSixCrisisCategories_AndProducesValidSnapshotJson()
        {
            var engine = new StatecraftEngine(808UL);
            engine.SetMonthlyMoneyPrint(60_000_000L);

            var crisis = new CityMacroInput(
                population: 150_000,
                lowClassCount: 110_000,
                middleClassCount: 25_000,
                upperClassCount: 15_000,
                unemploymentBp: 1500,
                averageTaxBp: 3800,
                debtToGdpBp: 13500,
                reservesMinor: -500_000_000L,
                gdpMinor: 3_600_000_000L,
                averageQoLBp: 2400,
                educationBp: 3200,
                securityBp: 3000,
                rentAffordabilityBp: 2000,
                monthIndex: 1,
                year: 2028);

            for (int m = 1; m <= 6; m++)
            {
                engine.StepMonth(new CityMacroInput(
                    crisis.Population, crisis.LowClassCount, crisis.MiddleClassCount, crisis.UpperClassCount,
                    crisis.UnemploymentBp, crisis.AverageTaxBp, crisis.DebtToGdpBp, crisis.ReservesMinor,
                    crisis.GdpMinor, crisis.AverageQoLBp, crisis.EducationBp, crisis.SecurityBp,
                    crisis.RentAffordabilityBp, m, 2028));
            }

            IReadOnlyList<CausalChain> chains = CausalAnalyzer.Analyze(crisis, engine.State);
            Assert.True(chains.Count >= 5);
            Assert.Contains(chains, c => c.Id == "causal_fiscal_drift");
            Assert.Contains(chains, c => c.Id == "causal_inflation_surge");
            Assert.Contains(chains, c => c.Id == "causal_approval_drop");
            Assert.Contains(chains, c => c.Id == "causal_unrest_escalation");
            Assert.Contains(chains, c => c.Id == "causal_housing_squeeze");
            Assert.Contains(chains, c => c.Id == "causal_labor_mobility_stall");

            // Ranking: non-increasing severity
            for (int i = 1; i < chains.Count; i++)
            {
                Assert.True(chains[i - 1].Severity >= chains[i].Severity);
            }

            // Build CityPulseSnapshot with special characters to test JSON escaping & validity
            var mods = new DetectedModInfo[]
            {
                new DetectedModInfo("csm.statecraft", "CSM: \"Statecraft\"\\Core", "0.1.0", true)
            };

            var snapshot = new CityPulseSnapshot(
                crisis,
                engine.State,
                new MapBounds(-500f, 500f, -500f, 500f),
                mods,
                chains);

            string json = snapshot.ToJson();
            using JsonDocument doc = JsonDocument.Parse(json);
            Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(150_000, doc.RootElement.GetProperty("macro").GetProperty("population").GetInt32());
            Assert.Equal("CSM: \"Statecraft\"\\Core", doc.RootElement.GetProperty("detectedMods")[0].GetProperty("name").GetString());
            Assert.True(doc.RootElement.GetProperty("causalAlerts").GetArrayLength() >= 5);
        }

        [Fact]
        public void HeadlineIngressQueue_SanitizesValidatesAndRateLimits()
        {
            long fakeClockMs = 1_000_000L;
            var queue = new HeadlineIngressQueue(
                maxTitleLength: 40,
                maxBodyLength: 100,
                maxSourceLength: 20,
                maxQueueCapacity: 5,
                maxPerWindow: 3,
                rateLimitWindowMs: 10_000L,
                utcMillisProvider: () => fakeClockMs);

            // Control-character stripping and whitespace normalization
            Assert.True(queue.TryEnqueue("Breaking:\u0000\u0007 Tax\nCut!", "Line1\r\nLine2\u0001\u001F", "mcp\tbridge", out string err1));
            Assert.Equal(string.Empty, err1);
            Assert.True(queue.TryDequeue(out IngressHeadline item1));
            Assert.Equal("Breaking: Tax Cut!", item1.Title);
            Assert.Equal("Line1\nLine2", item1.Body);
            Assert.Equal("mcp bridge", item1.Source);

            // Rejects empty after sanitization
            Assert.False(queue.TryEnqueue("\u0000\u0007  ", "Valid body", "src", out string emptyErr));
            Assert.Contains("empty", emptyErr);

            // Rejects over-length title
            Assert.False(queue.TryEnqueue(new string('A', 41), "Valid body", "src", out string lenErr));
            Assert.Contains("maximum length", lenErr);

            // Rate limit: 1 already used in current window; 2 more succeed, 4th fails until window advances
            Assert.True(queue.TryEnqueue("Headline 2", "Body 2", "src", out _));
            Assert.True(queue.TryEnqueue("Headline 3", "Body 3", "src", out _));
            Assert.False(queue.TryEnqueue("Headline 4", "Body 4", "src", out string rateErr));
            Assert.Contains("Rate limit", rateErr);

            // Advance clock past window -> succeeds again
            fakeClockMs += 10_001L;
            Assert.True(queue.TryEnqueue("Headline 4", "Body 4", "src", out _));

            IReadOnlyList<IngressHeadline> drained = queue.DrainAll();
            Assert.Equal(3, drained.Count);
            Assert.Equal(0, queue.Count);
        }
    }
}
