using System.Collections.Generic;
using Csm.Optimality.Core.Statecraft;
using Csm.Optimality.Shared;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class Dlc2PrefabAndCivisWarfareTests
    {
        private const string ManifestId = "c5a70001e4b84d92a31c7f8e2b6d904a";
        private static readonly string[] AllPackAProps =
        {
            ManifestId + "/civic_city_hall",
            ManifestId + "/civic_central_bank",
            ManifestId + "/civic_courthouse"
        };

        [Fact]
        public void Slots27To30MapToVerifiedPackAPropNames()
        {
            Assert.Equal("civic_city_hall", StatecraftCivicPrefabResolver.PropNameFor(27));
            Assert.Equal("civic_central_bank", StatecraftCivicPrefabResolver.PropNameFor(28));
            Assert.Equal(string.Empty, StatecraftCivicPrefabResolver.PropNameFor(29)); // Connected City reserved
            Assert.Equal("civic_courthouse", StatecraftCivicPrefabResolver.PropNameFor(30));
            Assert.Equal(string.Empty, StatecraftCivicPrefabResolver.PropNameFor(26));
            Assert.Equal(string.Empty, StatecraftCivicPrefabResolver.PropNameFor(31));
        }

        [Fact]
        public void ResolvePreservesFullVerbatimRegisteredContentId()
        {
            var loaded = new HashSet<string>(AllPackAProps);
            StatecraftCivicPrefabBinding hall = StatecraftCivicPrefabResolver.Resolve(27, loaded);
            Assert.True(hall.IsCustom);
            Assert.Equal(ManifestId + "/civic_city_hall", hall.PropId);

            StatecraftCivicPrefabBinding bank = StatecraftCivicPrefabResolver.Resolve(28, loaded);
            Assert.Equal(ManifestId + "/civic_central_bank", bank.PropId);

            StatecraftCivicPrefabBinding court = StatecraftCivicPrefabResolver.Resolve(30, loaded);
            Assert.Equal(ManifestId + "/civic_courthouse", court.PropId);

            // Slot 29 is owned by Connected City (Cell Towers) and must never resolve as DLC 2.
            Assert.False(StatecraftCivicPrefabResolver.IsDlc2Slot(29));
        }

        [Fact]
        public void AbsentOrDisabledPackFallsBackToVanillaForEverySlot()
        {
            for (int slot = 27; slot <= 30; slot++)
            {
                Assert.False(StatecraftCivicPrefabResolver.Resolve(slot, null).IsCustom);
                Assert.Equal(string.Empty, StatecraftCivicPrefabResolver.Resolve(slot, null).PropId);
                Assert.False(StatecraftCivicPrefabResolver.Resolve(slot, new string[0]).IsCustom);
            }

            var unrelated = new HashSet<string> { "c5a70001e4b84d92a31c7f8e2b6d904a/civic_clinic" };
            for (int slot = 27; slot <= 30; slot++)
            {
                Assert.False(StatecraftCivicPrefabResolver.Resolve(slot, unrelated).IsCustom);
            }
        }

        [Fact]
        public void InvalidSlotsNeverBind()
        {
            var loaded = new HashSet<string>(AllPackAProps);
            foreach (int slot in new[] { 16, 17, 26, 29, 31 })
            {
                Assert.False(StatecraftCivicPrefabResolver.IsDlc2Slot(slot));
                Assert.False(StatecraftCivicPrefabResolver.Resolve(slot, loaded).IsCustom);
                Assert.Equal(string.Empty, StatecraftCivicPrefabResolver.Resolve(slot, loaded).PropId);
            }
        }

        [Fact]
        public void NormalizationAndKnownPropFilterMatchDlc2Set()
        {
            Assert.Equal("civic_city_hall",
                StatecraftCivicPrefabResolver.NormalizePropId(ManifestId + "/civic_city_hall"));
            Assert.True(StatecraftCivicPrefabResolver.IsKnownDlc2Prop("civic_courthouse"));
            Assert.False(StatecraftCivicPrefabResolver.IsKnownDlc2Prop("civic_logistics_hub"));
            Assert.False(StatecraftCivicPrefabResolver.IsKnownDlc2Prop("sgiii:prop:Tree_01"));
            Assert.False(StatecraftCivicPrefabResolver.IsKnownDlc2Prop(string.Empty));
        }

        [Fact]
        public void CivisWarfareBusPublishGetClearRoundtrip()
        {
            CrossModBus.ClearCityCivisWarfare();
            CivisWarfareBusSnapshot neutral = CrossModBus.GetCivisWarfareSnapshot();
            Assert.Equal(0, neutral.ActiveConflictSeverityBp);
            Assert.Equal(0L, neutral.SupplyDemandUnits);
            Assert.Equal(0, neutral.MobilizedRatioBp);
            Assert.Equal("Peace", neutral.DiplomacyState);
            Assert.Equal(0L, neutral.UpdatedAtUnixMs);

            var published = new CivisWarfareBusSnapshot(6250, -340L, 4200, "Tension", 1700000000123L);
            CrossModBus.PublishCivisWarfare(published);
            CivisWarfareBusSnapshot read = CrossModBus.GetCivisWarfareSnapshot();
            Assert.Equal(6250, read.ActiveConflictSeverityBp);
            Assert.Equal(-340L, read.SupplyDemandUnits);
            Assert.Equal(4200, read.MobilizedRatioBp);
            Assert.Equal("Tension", read.DiplomacyState);
            Assert.Equal(1700000000123L, read.UpdatedAtUnixMs);

            CrossModBus.ClearCityCivisWarfare();
            Assert.Equal("Peace", CrossModBus.GetCivisWarfareSnapshot().DiplomacyState);
            Assert.Equal(0, CrossModBus.GetCivisWarfareSnapshot().ActiveConflictSeverityBp);
        }

        [Fact]
        public void CivisWarfareBpFieldsAreSaturatedAndDiplomacyDefaultsToPeace()
        {
            var high = new CivisWarfareBusSnapshot(15000, 1L, 20000, null!, 5L);
            Assert.Equal(10000, high.ActiveConflictSeverityBp);
            Assert.Equal(10000, high.MobilizedRatioBp);
            Assert.Equal("Peace", high.DiplomacyState);

            var low = new CivisWarfareBusSnapshot(-5, 0L, -10, "War", 5L);
            Assert.Equal(0, low.ActiveConflictSeverityBp);
            Assert.Equal(0, low.MobilizedRatioBp);
            Assert.Equal("War", low.DiplomacyState);
        }
    }
}
