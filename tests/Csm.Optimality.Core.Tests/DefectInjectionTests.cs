using System;
using System.Text;
using Csm.Optimality.Core.Persistence;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    /// <summary>
    /// Explicit defect-injection self-tests proving that conservation breaks and corrupted save tags
    /// are deterministically detected and rejected rather than silently swallowed.
    /// </summary>
    public sealed class DefectInjectionTests
    {
        [Fact]
        public void DefectInjection_BrokenConservationInApprovalAndVoterBlocs_IsCaughtImmediately()
        {
            // 1. Inject a conservation defect into ApprovalBreakdown (TotalApprovalBp disagrees with Base + 8 factors)
            var validApproval = new ApprovalBreakdown(
                baseApprovalBp: 5000,
                economyFactorBp: 200,
                taxBurdenFactorBp: -100,
                inflationFactorBp: 150,
                qualityOfLifeFactorBp: 300,
                housingAffordabilityFactorBp: -50,
                securityFactorBp: 100,
                inequalityFactorBp: 50,
                policyAlignmentFactorBp: 150);
            Assert.True(validApproval.VerifyConservation());
            Assert.Equal(5800, validApproval.TotalApprovalBp);

            var corruptedApproval = new ApprovalBreakdown(
                baseApprovalBp: 5000,
                economyFactorBp: 200,
                taxBurdenFactorBp: -100,
                inflationFactorBp: 150,
                qualityOfLifeFactorBp: 300,
                housingAffordabilityFactorBp: -50,
                securityFactorBp: 100,
                inequalityFactorBp: 50,
                policyAlignmentFactorBp: 150,
                unclampedTotalBp: 5800,
                totalApprovalBp: 5801); // <- injected +1 bp conservation drift!

            Assert.False(corruptedApproval.VerifyConservation());

            // 2. Inject a conservation defect into VoterBlocShares (sum != 10_000 bp)
            var validBlocs = VoterBlocShares.Normalize(21, 33, 19, 17, 10);
            Assert.True(validBlocs.IsValid);

            var driftedBlocs = new VoterBlocShares(2000, 3000, 2000, 1500, 1499); // sum = 9999 != 10000
            Assert.False(driftedBlocs.IsValid);
            Assert.Equal(9999, driftedBlocs.SumBp);
        }

        [Fact]
        public void DefectInjection_CorruptedSaveWireTagAndTamperedHash_AreCaughtDeterministically()
        {
            var block = new KeyedSaveBlock();
            block.SetInt32("tax_rate_bp", 2150);

            byte[] encoded = KeyedSaveCodec.Encode(block);

            // 1. Tamper a single byte without updating SHA-256 -> rejected in BOTH modes
            byte[] tampered = (byte[])encoded.Clone();
            tampered[12] ^= 0xFF;
            Assert.Throws<SaveDecodeException>(() =>
                KeyedSaveCodec.Decode(tampered, SaveReadMode.LenientProduction));
            Assert.Throws<SaveDecodeException>(() =>
                KeyedSaveCodec.Decode(tampered, SaveReadMode.StrictTagMismatch));

            // 2. Locate "tax_rate_bp" key bytes, corrupt its wire KeyedValueKind tag from 0x01 (Int32) to 0xFE (unknown),
            //    and reseal the SHA-256 footer so only the corrupted wire tag is under test.
            byte[] keyBytes = Encoding.UTF8.GetBytes("tax_rate_bp");
            int keyOffset = IndexOfSubsequence(encoded, keyBytes);
            Assert.True(keyOffset > 0);

            int tagOffset = keyOffset + keyBytes.Length;
            Assert.Equal((byte)KeyedValueKind.Int32, encoded[tagOffset]);

            byte[] corruptedTagPayload = (byte[])encoded.Clone();
            corruptedTagPayload[tagOffset] = 0xFE; // invalid/unknown future wire tag
            byte[] resealed = KeyedSaveCodec.ResealSha256Footer(corruptedTagPayload);

            // StrictTagMismatch MUST throw SaveDecodeException!
            SaveDecodeException ex = Assert.Throws<SaveDecodeException>(() =>
                KeyedSaveCodec.Decode(resealed, SaveReadMode.StrictTagMismatch));
            Assert.Contains("0xFE", ex.Message);

            // LenientProduction safely skips the unknown tag without crashing and preserves version key
            KeyedSaveBlock lenientDecoded = KeyedSaveCodec.Decode(resealed, SaveReadMode.LenientProduction);
            Assert.Equal(1, lenientDecoded.SaveVersion);
            Assert.False(lenientDecoded.ContainsKey("tax_rate_bp"));
        }

        private static int IndexOfSubsequence(byte[] haystack, byte[] needle)
        {
            for (int i = 0; i <= haystack.Length - needle.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }

                if (match) return i;
            }

            return -1;
        }
    }
}
