using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Logistics;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public sealed class ServicePlacementRouteTests
    {
        [Theory]
        [InlineData(23, "industry/district_heating_plant")]
        [InlineData(24, "landmarks/civic_logistics_hub")]
        [InlineData(25, "landmarks/civic_wte_plant")]
        [InlineData(26, "era/era_steam_rail_depot")]
        public void UnslottedServicesActivateExactVerifiedProps(int slot, string id)
        {
            var route = ServicePlacementRoute.Resolve(slot, -1, new[] { id }, true);
            Assert.Equal("Props", route.Tool);
            Assert.Equal(id, route.PropId);
            var calls = new List<string>();
            Assert.True(route.TryActivate(
                candidate => { Assert.Equal(id, candidate); calls.Add("resolve"); return 42; },
                tool => calls.Add(tool),
                index => calls.Add("prop:" + index),
                _ => throw new InvalidOperationException("Props must never select a service")));
            Assert.Equal(new[] { "resolve", "Props", "prop:42" }, calls);
        }

        [Theory]
        [InlineData(17, 23)]
        [InlineData(22, 5)]
        [InlineData(25, 7)]
        public void SlottedServicesSelectPhysicalServiceBeforeDepot(int slot, int physical)
        {
            var route = ServicePlacementRoute.Resolve(slot, physical, null, false);
            var calls = new List<string>();
            Assert.True(route.TryActivate(_ => throw new InvalidOperationException(),
                tool => calls.Add(tool), _ => throw new InvalidOperationException(),
                index => calls.Add("service:" + index)));
            Assert.Equal(new[] { "service:" + physical, "Depot" }, calls);
        }

        [Theory]
        [InlineData(25)]
        [InlineData(26)]
        public void MissingMatchingPropIsExplicitlyUnavailable(int slot)
        {
            var route = ServicePlacementRoute.Resolve(slot, -1, new[] { "industry/steel_mill" }, true);
            Assert.False(route.Available);
            Assert.False(route.TryActivate(_ => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException()));
        }

        [Fact]
        public void RuntimeResolutionMissDoesNotSwitchOrSelectAnything()
        {
            var route = ServicePlacementRoute.Resolve(25, -1, new[] { "pack/civic_wte_plant" }, false);
            Assert.False(route.TryActivate(_ => -1, _ => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException()));
        }

        [Theory]
        [InlineData(16)]
        [InlineData(27)]
        public void InvalidLogicalSlotsCannotRoute(int slot)
        {
            Assert.False(ServicePlacementRoute.Resolve(slot, 4, new[] { "pack/civic_wte_plant" }, true).Available);
        }

        [Fact]
        public void SixFreeSlotsRouteRemainingFourServicesThroughProps()
        {
            string[] ids = { "pack/district_heating_plant", "pack/civic_logistics_hub",
                "pack/civic_wte_plant", "era/era_steam_rail_depot" };
            for (int slot = 17; slot <= 26; slot++)
            {
                var route = ServicePlacementRoute.Resolve(slot, slot <= 22 ? slot - 17 : -1, ids, true);
                Assert.Equal(slot <= 22 ? "Depot" : "Props", route.Tool);
                Assert.True(route.Available);
            }
        }
    }
}
