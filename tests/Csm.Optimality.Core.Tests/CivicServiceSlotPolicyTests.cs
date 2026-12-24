using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Statecraft;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class CivicServiceSlotPolicyTests
    {
        [Theory]
        [InlineData(-1)]
        [InlineData(16)]
        [InlineData(17)]
        [InlineData(18)]
        [InlineData(19)]
        [InlineData(20)]
        [InlineData(21)]
        [InlineData(22)]
        [InlineData(29)]
        [InlineData(30)]
        [InlineData(32)]
        [InlineData(250)]
        public void OtherDlcAndConnectedCitySlotsAreNeverPhysicalCandidates(int slot)
        {
            Assert.True(CivicServiceSlotPolicy.IsReserved(slot));
            Assert.DoesNotContain(slot, CivicServiceSlotPolicy.Discover(256, _ => true));
        }

        [Fact]
        public void EmptyLeiPoolYieldsNoClaims() =>
            Assert.Empty(CivicServiceSlotPolicy.Discover(32, _ => false));

        [Fact]
        public void PreferredCivicPoolAvoidsConnectedCityDataCenter()
        {
            Assert.Equal(new[] { 27, 28, 31 }, CivicServiceSlotPolicy.Discover(32, _ => true));
            Assert.True(CivicServiceSlotPolicy.IsCivicPreferred(31));
            Assert.False(CivicServiceSlotPolicy.IsCivicPreferred(30));
        }

        [Fact]
        public void OccupiedPreferredSlotsFallBackOnlyToFreeLeiEntries()
        {
            var free = new HashSet<int> { 4, 7, 23, 28, 29, 30 };
            Assert.Equal(new[] { 28, 4, 7 }, CivicServiceSlotPolicy.Discover(32, free.Contains));
        }

        [Fact]
        public void ScarcityDoesNotFabricateOrDuplicateClaims()
        {
            Assert.Equal(new[] { 28 }, CivicServiceSlotPolicy.Discover(32, slot => slot == 28));
            Assert.Empty(CivicServiceSlotPolicy.Discover(32, slot => slot == 29 || slot == 30));
        }

        [Fact]
        public void DiscoveryNeverProbesPastArrayOrWorldGodLoopCeiling()
        {
            foreach (int length in new[] { 0, 1, 16, 27, 28, 31, 32, 64 })
            {
                var probes = new List<int>();
                int[] slots = CivicServiceSlotPolicy.Discover(length, slot =>
                {
                    Assert.InRange(slot, 0, Math.Min(length, 32) - 1);
                    probes.Add(slot);
                    return true;
                });
                Assert.InRange(slots.Length, 0, 3);
                Assert.All(slots, slot => Assert.False(CivicServiceSlotPolicy.IsReserved(slot)));
                Assert.Equal(slots.Length, new HashSet<int>(slots).Count);
            }
        }

        [Fact]
        public void DiscoveryIsDeterministicForRepeatedSceneRegistration()
        {
            Assert.Equal(CivicServiceSlotPolicy.Discover(32, _ => true),
                CivicServiceSlotPolicy.Discover(32, _ => true));
        }

        [Fact]
        public void CivicLogicalCourthouseStillResolvesPropWithoutClaimingPhysical30()
        {
            Assert.Equal("civic_courthouse", StatecraftCivicPrefabResolver.PropNameFor(30));
            Assert.True(CivicServiceSlotPolicy.IsReserved(30));
            Assert.DoesNotContain(30, CivicServiceSlotPolicy.Discover(32, _ => true));
        }
    }
}
