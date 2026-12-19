using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class PackPrefabBindingTests
    {
        private static readonly string[] AllDlc1Props =
        {
            "concrete_plant",
            "brickworks",
            "steel_mill",
            "timber_yard",
            "grain_silo",
            "rail_freight_terminal",
            "district_heating_plant",
            "civic_logistics_hub",
            "civic_wte_plant"
        };

        [Fact]
        public void NineVerifiedBaselinePropsCoverSlots17To25()
        {
            for (int slot = 17; slot <= 25; slot++)
            {
                Assert.False(string.IsNullOrEmpty(PackPrefabResolver.BaselinePropIdFor(slot)),
                    $"slot {slot} must map to a verified prop id");
            }

            Assert.Equal("concrete_plant", PackPrefabResolver.BaselinePropIdFor(17));
            Assert.Equal("brickworks", PackPrefabResolver.BaselinePropIdFor(18));
            Assert.Equal("steel_mill", PackPrefabResolver.BaselinePropIdFor(19));
            Assert.Equal("timber_yard", PackPrefabResolver.BaselinePropIdFor(20));
            Assert.Equal("grain_silo", PackPrefabResolver.BaselinePropIdFor(21));
            Assert.Equal("rail_freight_terminal", PackPrefabResolver.BaselinePropIdFor(22));
            Assert.Equal("district_heating_plant", PackPrefabResolver.BaselinePropIdFor(23));
            Assert.Equal("civic_logistics_hub", PackPrefabResolver.BaselinePropIdFor(24));
            Assert.Equal("civic_wte_plant", PackPrefabResolver.BaselinePropIdFor(25));
            Assert.Equal(string.Empty, PackPrefabResolver.BaselinePropIdFor(26));
        }

        [Fact]
        public void EveryBaselineSlotBindsCustomPropWhenPackLoaded()
        {
            var loaded = new HashSet<string>(AllDlc1Props);
            for (int slot = 17; slot <= 25; slot++)
            {
                PackPrefabBinding binding = PackPrefabResolver.Resolve(slot, loaded);
                Assert.True(binding.IsCustom, $"slot {slot} should bind custom prefab");
                Assert.Equal(PackPrefabResolver.BaselinePropIdFor(slot), binding.PropId);
                Assert.False(binding.IsEraPreferred);
            }
        }

        [Fact]
        public void AbsentPackFallsBackToVanillaForEverySlot()
        {
            for (int slot = PackPrefabResolver.FirstSlot; slot <= PackPrefabResolver.LastSlot; slot++)
            {
                PackPrefabBinding nullBinding = PackPrefabResolver.Resolve(slot, null);
                Assert.False(nullBinding.IsCustom);
                Assert.Equal(string.Empty, nullBinding.PropId);

                PackPrefabBinding emptyBinding = PackPrefabResolver.Resolve(slot, new string[0]);
                Assert.False(emptyBinding.IsCustom);
                Assert.Equal(string.Empty, emptyBinding.PropId);
            }
        }

        [Fact]
        public void MissingBaselinePropFallsBackToVanilla()
        {
            var partial = new HashSet<string> { "brickworks" };
            PackPrefabBinding binding = PackPrefabResolver.Resolve(17, partial);
            Assert.False(binding.IsCustom);
            Assert.Equal(string.Empty, binding.PropId);
        }

        [Fact]
        public void EraHintsPreferredOnlyWhenHintPropLoaded()
        {
            var loaded = new HashSet<string>(AllDlc1Props) { "era_river_timber_quay", "era_steam_rail_depot" };
            PackPrefabBinding quay = PackPrefabResolver.Resolve(20, loaded, eraHintsLoaded: true);
            Assert.Equal("era_river_timber_quay", quay.PropId);
            Assert.True(quay.IsEraPreferred);

            PackPrefabBinding depot = PackPrefabResolver.Resolve(26, loaded, eraHintsLoaded: true);
            Assert.Equal("era_steam_rail_depot", depot.PropId);
            Assert.True(depot.IsEraPreferred);

            PackPrefabBinding baselineSlot20 = PackPrefabResolver.Resolve(20, loaded, eraHintsLoaded: false);
            Assert.Equal("timber_yard", baselineSlot20.PropId);
            Assert.False(baselineSlot20.IsEraPreferred);
        }

        [Fact]
        public void EraHintsNotLoadedKeepBaselineOrVanilla()
        {
            var loaded = new HashSet<string>(AllDlc1Props);
            PackPrefabBinding slot20 = PackPrefabResolver.Resolve(20, loaded, eraHintsLoaded: true);
            Assert.Equal("timber_yard", slot20.PropId);
            Assert.False(slot20.IsEraPreferred);

            PackPrefabBinding slot26 = PackPrefabResolver.Resolve(26, loaded, eraHintsLoaded: true);
            Assert.False(slot26.IsCustom);
            Assert.Equal(string.Empty, slot26.PropId);
        }

        [Fact]
        public void EraFlexSlotStaysVanillaWhenOnlyCorePackLoaded()
        {
            var loaded = new HashSet<string>(AllDlc1Props) { "era_steam_rail_depot" };
            PackPrefabBinding binding = PackPrefabResolver.Resolve(26, loaded, eraHintsLoaded: false);
            Assert.False(binding.IsCustom);
            Assert.Equal(string.Empty, binding.PropId);
        }

        [Fact]
        public void RuntimeContentIdsNormalizeToVerifiedPropNames()
        {
            // SGModPackage.ContentID format: <mod manifest id>/<item name> (verified via ilspycmd).
            Assert.Equal("concrete_plant", PackPrefabResolver.NormalizePropId("c6f60001e4b84d92a31c7f8e2b6f0001/concrete_plant"));
            Assert.Equal("era_river_timber_quay", PackPrefabResolver.NormalizePropId("e0a10001e4b84d92a31c7f8e2b6f0001/era_river_timber_quay"));
            Assert.Equal("civic_wte_plant", PackPrefabResolver.NormalizePropId("civic_wte_plant"));
            Assert.Equal(string.Empty, PackPrefabResolver.NormalizePropId("sgiii:prop:Tree_01"));
            Assert.Equal(string.Empty, PackPrefabResolver.NormalizePropId(null));
            Assert.Equal(string.Empty, PackPrefabResolver.NormalizePropId(string.Empty));
        }

        [Fact]
        public void OnlyKnownDlc1PropNamesPassTheRuntimeCatalogFilter()
        {
            Assert.True(PackPrefabResolver.IsKnownDlc1Prop("concrete_plant"));
            Assert.True(PackPrefabResolver.IsKnownDlc1Prop("civic_logistics_hub"));
            Assert.True(PackPrefabResolver.IsKnownDlc1Prop("era_steam_rail_depot"));
            Assert.False(PackPrefabResolver.IsKnownDlc1Prop("Tree_01"));
            Assert.False(PackPrefabResolver.IsKnownDlc1Prop("some_other_mod_prop"));
            Assert.False(PackPrefabResolver.IsKnownDlc1Prop(string.Empty));
        }

        [Fact]
        public void EraHintsDetectedOnlyFromVerifiedEraProps()
        {
            Assert.True(PackPrefabResolver.HasEraHints(new HashSet<string> { "timber_yard", "era_river_timber_quay" }));
            Assert.True(PackPrefabResolver.HasEraHints(new HashSet<string> { "era_steam_rail_depot" }));
            Assert.False(PackPrefabResolver.HasEraHints(new HashSet<string>(AllDlc1Props)));
            Assert.False(PackPrefabResolver.HasEraHints(null));
        }

        [Fact]
        public void ResolveReturnsFullRuntimeContentIdForBinding()
        {
            var loaded = new HashSet<string>
            {
                "c6f60001e4b84d92a31c7f8e2b6f0001/concrete_plant",
                "c6f60001e4b84d92a31c7f8e2b6f0001/brickworks",
                "e0a10001e4b84d92a31c7f8e2b6f0001/era_river_timber_quay"
            };
            PackPrefabBinding plant = PackPrefabResolver.Resolve(17, loaded);
            Assert.Equal("c6f60001e4b84d92a31c7f8e2b6f0001/concrete_plant", plant.PropId);
            PackPrefabBinding quay = PackPrefabResolver.Resolve(20, loaded, eraHintsLoaded: true);
            Assert.Equal("e0a10001e4b84d92a31c7f8e2b6f0001/era_river_timber_quay", quay.PropId);
            Assert.True(quay.IsEraPreferred);
            Assert.True(PackPrefabResolver.HasEraHints(loaded));
        }

        [Fact]
        public void OutOfRangeSlotsAreNeverBound()
        {
            Assert.False(PackPrefabResolver.IsDlc1Slot(16));
            Assert.False(PackPrefabResolver.IsDlc1Slot(27));
            var loaded = new HashSet<string>(AllDlc1Props) { "era_steam_rail_depot" };
            Assert.False(PackPrefabResolver.Resolve(16, loaded).IsCustom);
            Assert.False(PackPrefabResolver.Resolve(27, loaded).IsCustom);
            Assert.Equal(string.Empty, PackPrefabResolver.BaselinePropIdFor(16));
        }
    }
}
