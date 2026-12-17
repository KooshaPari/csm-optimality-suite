using System;
using System.Collections.Generic;
using Csm.Optimality.Core.Eras;
using Csm.Optimality.Core.Logistics;
using Xunit;

namespace Csm.Optimality.Core.Tests
{
    public class EraProgressionTests
    {
        // ---------- Enums / catalog ----------

        [Fact]
        public void Era_EnumsHaveFiveErasAndSevenLevels()
        {
            Assert.Equal(0, (int)EraId.Era0_Encampment);
            Assert.Equal(4, (int)EraId.Era4_Contemporary);
            Assert.Equal(5, EraProgressionEngine.EraCount);
            Assert.Equal(0, (int)SettlementLevel.Encampment);
            Assert.Equal(6, (int)SettlementLevel.Megacity);
            Assert.Equal(7, EraProgressionEngine.SettlementLevelCount);
        }

        [Fact]
        public void Era_EachLevelMapsToAnEraInRange()
        {
            for (int level = 0; level < EraProgressionEngine.SettlementLevelCount; level++)
            {
                EraId era = EraProgressionEngine.EraForLevel((SettlementLevel)level);
                Assert.InRange((int)era, 0, 4);
            }
            Assert.Equal(EraId.Era0_Encampment, EraProgressionEngine.EraForLevel(SettlementLevel.Hamlet));
            Assert.Equal(EraId.Era1_Medieval, EraProgressionEngine.EraForLevel(SettlementLevel.Village));
            Assert.Equal(EraId.Era4_Contemporary, EraProgressionEngine.EraForLevel(SettlementLevel.Megacity));
        }

        // ---------- Monotonic progression ----------

        [Theory]
        [InlineData(0, 0, 0, EraId.Era0_Encampment, SettlementLevel.Encampment)]
        [InlineData(350, 1, 1, EraId.Era0_Encampment, SettlementLevel.Hamlet)]
        [InlineData(3000, 2, 2, EraId.Era1_Medieval, SettlementLevel.Village)]
        [InlineData(15000, 3, 4, EraId.Era2_EarlyIndustrial, SettlementLevel.Town)]
        [InlineData(50000, 3, 6, EraId.Era2_EarlyIndustrial, SettlementLevel.IndustrialCity)]
        [InlineData(150000, 4, 9, EraId.Era3_Mid20th, SettlementLevel.Metropolis)]
        [InlineData(450000, 4, 12, EraId.Era4_Contemporary, SettlementLevel.Megacity)]
        public void Era_EvaluateAdvancesMonotonically(
            int pop, int tier, int industries, EraId expectedEra, SettlementLevel expectedLevel)
        {
            EraProgressionResult result = EraProgressionEngine.EvaluateEraAndLevel(
                EraId.Era0_Encampment, pop, tier, industries);
            Assert.Equal(expectedEra, result.Era);
            Assert.Equal(expectedLevel, result.Level);
        }

        [Fact]
        public void Era_EvaluateNeverRegressesWhenMetricsFall()
        {
            EraProgressionResult advanced = EraProgressionEngine.EvaluateEraAndLevel(
                EraId.Era0_Encampment, 450000, 4, 12);
            Assert.Equal(EraId.Era4_Contemporary, advanced.Era);
            Assert.Equal(SettlementLevel.Megacity, advanced.Level);

            EraProgressionResult regressed = EraProgressionEngine.EvaluateEraAndLevel(
                advanced.Era, 0, 0, 0);
            Assert.Equal(EraId.Era4_Contemporary, regressed.Era);
            Assert.Equal(SettlementLevel.Megacity, regressed.Level);
        }

        [Fact]
        public void Era_EvaluateAllFiveErasAreReachable()
        {
            var seen = new HashSet<EraId>();
            int[] pops = { 0, 350, 3000, 15000, 50000, 150000, 450000 };
            int[] tiers = { 0, 1, 2, 3, 3, 4, 4 };
            int[] inds = { 0, 1, 2, 4, 6, 9, 12 };
            for (int i = 0; i < pops.Length; i++)
            {
                seen.Add(EraProgressionEngine.EvaluateEraAndLevel(
                    EraId.Era0_Encampment, pops[i], tiers[i], inds[i]).Era);
            }
            for (int e = 0; e < EraProgressionEngine.EraCount; e++)
            {
                Assert.Contains((EraId)e, seen);
            }
        }

        // ---------- Outside Connections mode gate ----------

        [Theory]
        [InlineData(0, 1)] // Era0: Ped/Cart
        [InlineData(1, 2)] // Era1: +Ship
        [InlineData(2, 3)] // Era2: +Train
        [InlineData(3, 5)] // Era3: +Vehicle/Highway +Plane
        [InlineData(4, 6)] // Era4: all six including Subway
        public void Era_OutsideModesGatedCumulativelyPerEra(int era, int expectedCount)
        {
            IReadOnlyList<OutsideConnectionMode> modes =
                EraProgressionEngine.GetAllowedOutsideModes((EraId)era);
            Assert.Equal(expectedCount, modes.Count);
        }

        [Fact]
        public void Era_OutsideModes_AlwaysIncludePedestrianAndNeverRegress()
        {
            OutsideConnectionMode[] previous = Array.Empty<OutsideConnectionMode>();
            for (int e = 0; e < EraProgressionEngine.EraCount; e++)
            {
                IReadOnlyList<OutsideConnectionMode> modes =
                    EraProgressionEngine.GetAllowedOutsideModes((EraId)e);
                Assert.True(EraProgressionEngine.IsOutsideModeAllowed(
                    (EraId)e, OutsideConnectionMode.PedBikeBorderGate));
                foreach (OutsideConnectionMode m in previous)
                {
                    Assert.True(EraProgressionEngine.IsOutsideModeAllowed((EraId)e, m));
                }
                previous = new List<OutsideConnectionMode>(modes).ToArray();
            }
        }

        [Fact]
        public void Era_OutsideModes_SubwayOnlyInContemporaryEra()
        {
            for (int e = 0; e < (int)EraId.Era4_Contemporary; e++)
            {
                Assert.False(EraProgressionEngine.IsOutsideModeAllowed(
                    (EraId)e, OutsideConnectionMode.SubwayBorderPortal));
            }
            Assert.True(EraProgressionEngine.IsOutsideModeAllowed(
                EraId.Era4_Contemporary, OutsideConnectionMode.SubwayBorderPortal));
            Assert.True(EraProgressionEngine.IsOutsideModeAllowed(
                EraId.Era3_Mid20th, OutsideConnectionMode.HighwayCustoms));
            Assert.True(EraProgressionEngine.IsOutsideModeAllowed(
                EraId.Era3_Mid20th, OutsideConnectionMode.AirspaceCargoGateway));
        }

        // ---------- Era material recipes + zero-soft-lock bootstrap ----------

        [Fact]
        public void Era_MaterialRecipes_MatchEachEraChain()
        {
            EraMaterialRequirement r0 = EraProgressionEngine.GetEraMaterialRequirement(EraId.Era0_Encampment, 1, false);
            Assert.True(r0.Requires(LogisticsGood.Timber));
            Assert.True(r0.Requires(LogisticsGood.Stone));

            EraMaterialRequirement r1 = EraProgressionEngine.GetEraMaterialRequirement(EraId.Era1_Medieval, 2, false);
            Assert.True(r1.Requires(LogisticsGood.Lumber));
            Assert.True(r1.Requires(LogisticsGood.IronOre));

            EraMaterialRequirement r2 = EraProgressionEngine.GetEraMaterialRequirement(EraId.Era2_EarlyIndustrial, 3, false);
            Assert.True(r2.Requires(LogisticsGood.Steel));
            Assert.True(r2.Requires(LogisticsGood.Concrete));

            EraMaterialRequirement r3 = EraProgressionEngine.GetEraMaterialRequirement(EraId.Era3_Mid20th, 5, false);
            Assert.True(r3.Requires(LogisticsGood.Steel));
            Assert.True(r3.Requires(LogisticsGood.ConstructionPrefabs));

            EraMaterialRequirement r4 = EraProgressionEngine.GetEraMaterialRequirement(EraId.Era4_Contemporary, 10, false);
            Assert.True(r4.Requires(LogisticsGood.Machinery));
            Assert.True(r4.Requires(LogisticsGood.ConstructionPrefabs));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void Era_StarterBootstrap_Era0AndEra1NeedOnlyRawMaterials(int era)
        {
            EraMaterialRequirement req = EraProgressionEngine.GetEraMaterialRequirement(
                (EraId)era, 8, true);
            Assert.True(req.IsStarterBootstrap);
            Assert.Equal(2, req.RequiredGoods.Count);
            Assert.True(req.Requires(LogisticsGood.Timber));
            Assert.True(req.Requires(LogisticsGood.Stone));
            Assert.False(req.Requires(LogisticsGood.ConstructionPrefabs));
            Assert.False(req.Requires(LogisticsGood.Machinery));
        }

        [Fact]
        public void Era_BootstrapFlagIgnoredInModernEras()
        {
            EraMaterialRequirement req = EraProgressionEngine.GetEraMaterialRequirement(
                EraId.Era4_Contemporary, 1, true);
            Assert.False(req.IsStarterBootstrap);
        }

        // ---------- Floor cap & style gate ----------

        [Theory]
        [InlineData(0, 2)]
        [InlineData(1, 3)]
        [InlineData(2, 4)]
        [InlineData(3, 8)]
        [InlineData(4, 14)]
        [InlineData(5, 24)]
        [InlineData(6, 60)]
        public void Era_AllSevenLevelsHaveRequiredFloorCaps(int level, int expectedCap)
        {
            Assert.Equal(expectedCap, EraProgressionEngine.GetMaxAllowedFloors(
                EraId.Era4_Contemporary, (SettlementLevel)level, -1));
        }

        [Fact]
        public void Era_MaturityTierIntersectsFloorCap()
        {
            int capped = EraProgressionEngine.GetMaxAllowedFloors(
                EraId.Era4_Contemporary, SettlementLevel.Megacity, 1);
            Assert.Equal(8, capped);

            int uncapped = EraProgressionEngine.GetMaxAllowedFloors(
                EraId.Era4_Contemporary, SettlementLevel.Megacity, 4);
            Assert.Equal(60, uncapped);
        }

        [Fact]
        public void Era_EraCeilingCapsEarlyEraFloorHeight()
        {
            int era0 = EraProgressionEngine.GetMaxAllowedFloors(
                EraId.Era0_Encampment, SettlementLevel.Megacity, -1);
            Assert.Equal(3, era0);
        }

        // ---------- Backward compatibility ----------

        [Fact]
        public void Era_DisabledProgressionAlwaysResolvesToContemporary()
        {
            Assert.Equal(EraId.Era4_Contemporary, EraProgressionEngine.ResolveStartingEra(false, 0));
            Assert.Equal(EraId.Era4_Contemporary, EraProgressionEngine.ResolveStartingEra(false, 1));
            Assert.Equal(EraId.Era4_Contemporary, EraProgressionEngine.ResolveStartingEra(false, 4));
        }

        [Fact]
        public void Era_EnabledProgressionHonorsStartAndClampsOutOfRange()
        {
            Assert.Equal(EraId.Era0_Encampment, EraProgressionEngine.ResolveStartingEra(true, 0));
            Assert.Equal(EraId.Era1_Medieval, EraProgressionEngine.ResolveStartingEra(true, 1));
            Assert.Equal(EraId.Era0_Encampment, EraProgressionEngine.ResolveStartingEra(true, -5));
            Assert.Equal(EraId.Era4_Contemporary, EraProgressionEngine.ResolveStartingEra(true, 99));
        }

        [Fact]
        public void Era_BackwardCompatibleFloorCapsMatchModernLevelCaps()
        {
            for (int lvl = 0; lvl < EraProgressionEngine.SettlementLevelCount; lvl++)
            {
                Assert.Equal(
                    EraProgressionEngine.GetMaxAllowedFloors(EraId.Era4_Contemporary, (SettlementLevel)lvl, -1),
                    EraProgressionEngine.GetBackwardCompatibleMaxFloors((SettlementLevel)lvl));
            }
        }
    }
}
