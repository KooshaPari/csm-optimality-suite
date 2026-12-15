using System;
using System.Collections.Generic;
using System.IO;
using Csm.CivisMetropolis.Mod.Adapters;
using Csm.CivisMetropolis.Mod.Data;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Planning;
using Xunit;

namespace Csm.CivisMetropolis.Tests
{
    public sealed class CivisMetropolisContractTests
    {
        private static string DefaultRosterJsonPath =>
            Path.Combine(AppContext.BaseDirectory, "data", "packs", "modern-default", "roster.json");

        [Fact]
        public void ModernRosterCatalog_LoadsDefaultColdWarToModernCombinedArmsPack()
        {
            Assert.True(File.Exists(DefaultRosterJsonPath), "Expected modern-default roster.json in test output.");

            ModernRosterCatalog catalog = ModernRosterCatalog.LoadWithOverrides(DefaultRosterJsonPath, null);

            Assert.Equal("modern-default", catalog.ActivePackId);
            Assert.Empty(catalog.LoadWarnings);
            Assert.True(catalog.Count >= 16);

            // Verify every required Modern/Cold-War combined-arms class is present
            string[] expectedIds = new[]
            {
                "mbt_abrams_m1a2",
                "mbt_leopard_2a7",
                "mbt_t90m",
                "ifv_bradley_m2a4",
                "ifv_bmp3",
                "spg_pzh2000",
                "spg_2s19_msta",
                "sam_patriot_pac3",
                "sam_iris_t_slm",
                "sam_pantsir_s1",
                "sam_s300_pmu2",
                "drone_loitering_strike",
                "drone_male_recon",
                "air_interceptor_f16v",
                "nav_patrol_craft",
                "nav_landing_barge"
            };

            foreach (string id in expectedIds)
            {
                Assert.True(catalog.TryGetUnit(id, out RosterUnitEntry? entry), "Missing expected roster unit: " + id);
                Assert.NotNull(entry);
                Assert.True(entry!.RangeMeters > 0);
                Assert.True(entry.CostMinor > 0);
            }

            Assert.Equal(3, catalog.GetByCategory("MBT").Count);
            Assert.Equal(2, catalog.GetByCategory("IFV").Count);
            Assert.Equal(2, catalog.GetByCategory("SPG").Count);
            Assert.Equal(4, catalog.GetByCategory("SAM").Count);
            Assert.Equal(2, catalog.GetByCategory("Drone").Count);
            Assert.Single(catalog.GetByCategory("Interceptor"));
            Assert.Equal(2, catalog.GetByCategory("Naval").Count);
        }

        [Fact]
        public void ModernRosterCatalog_JsonOverrideSeam_SupportsAdditiveAndReplaceAllPacks()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "civis_pack_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // 1. Additive override pack modifying Abrams range and adding a custom sci-fi walker
                string additivePack = Path.Combine(tempDir, "01-starwars-override.json");
                File.WriteAllText(additivePack, @"{
  ""packId"": ""galactic-addon"",
  ""packName"": ""Galactic Expansion Override"",
  ""era"": ""SciFi"",
  ""replaceAll"": false,
  ""units"": [
    {
      ""id"": ""mbt_abrams_m1a2"",
      ""displayName"": ""M1A2 SEPv4 Upgraded"",
      ""rangeMeters"": 4200
    },
    {
      ""id"": ""walker_at_at"",
      ""displayName"": ""AT-AT Heavy Assault Walker"",
      ""category"": ""MBT"",
      ""era"": ""SciFi"",
      ""unitClass"": ""Armor"",
      ""domain"": ""Land"",
      ""armorFrontMm"": 1200,
      ""rangeMeters"": 4500,
      ""costMinor"": 1250000,
      ""upkeepMinor"": 80000
    }
  ]
}");

                ModernRosterCatalog overridden = ModernRosterCatalog.LoadWithOverrides(DefaultRosterJsonPath, tempDir);
                Assert.Empty(overridden.LoadWarnings);
                Assert.Equal("galactic-addon", overridden.ActivePackId);
                Assert.True(overridden.TryGetUnit("mbt_abrams_m1a2", out RosterUnitEntry? abrams));
                Assert.Equal("M1A2 SEPv4 Upgraded", abrams!.DisplayName);
                Assert.Equal(4200, abrams.RangeMeters);
                Assert.True(overridden.TryGetUnit("walker_at_at", out RosterUnitEntry? walker));
                Assert.Equal(UnitClass.Armor, walker!.UnitClass);
                Assert.True(overridden.TryGetUnit("sam_patriot_pac3", out _)); // base units preserved

                // 2. Full-conversion pack with replaceAll=true
                string fullConversionDir = Path.Combine(tempDir, "replace");
                Directory.CreateDirectory(fullConversionDir);
                File.WriteAllText(Path.Combine(fullConversionDir, "01-total-conversion.json"), @"{
  ""packId"": ""clone-wars-total"",
  ""packName"": ""Clone Wars Total Conversion"",
  ""era"": ""SciFi"",
  ""replaceAll"": true,
  ""units"": [
    {
      ""id"": ""tx130_saber"",
      ""displayName"": ""TX-130 Saber-Class Fighter Tank"",
      ""category"": ""MBT"",
      ""unitClass"": ""Armor"",
      ""domain"": ""Land"",
      ""rangeMeters"": 3600
    }
  ]
}");

                ModernRosterCatalog replaced = ModernRosterCatalog.LoadWithOverrides(DefaultRosterJsonPath, fullConversionDir);
                Assert.Equal(1, replaced.Count);
                Assert.True(replaced.TryGetUnit("tx130_saber", out _));
                Assert.False(replaced.TryGetUnit("mbt_abrams_m1a2", out _));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void BinaryKeyedWriterAndReader_AtomicSaveLoadRoundtrip_PreservesExactWorldChecksumAndInvariants()
        {
            string tempSaveDir = Path.Combine(Path.GetTempPath(), "civis_save_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempSaveDir);
            try
            {
                var world = new CivisWorldState();
                DynamicTerrainWorldSize size = DynamicTerrainWorldSize.Meridian27Km();
                size.ConfigureWorld(world, recenterPlayerHq: true);

                // Spawn a neutral neighbor polity, a player FOB, a treaty, and a unit
                AdmitSpawnNeutralLord(world, "Freehold of Valen", size.PickOuterRingTile(0), seq: 1);
                AdmitPlaceSite(world, 0, SiteType.FOB, "FOB Alpha", new TileCoord(32, 27), seq: 2);
                AdmitSignTreaty(world, 0, 1, TreatyType.Trade, seq: 3);
                AdmitSpawnUnit(world, 0, UnitClass.Armor, new TileCoord(27, 27), seq: 4);

                world.CurrentTick = 720;
                world.RunDiplomacyCadence(force: true);
                world.AssertAllInvariants();

                string expectedChecksum = world.ComputeStateChecksum();

                // Atomic save to disk & reload through BinaryKeyedWriter / BinaryKeyedReader
                CivisWorldPersistence.SaveWorldAtomic(tempSaveDir, world);
                string expectedFile = Path.Combine(tempSaveDir, CivisWorldPersistence.DefaultSaveFileName);
                Assert.True(File.Exists(expectedFile));

                CivisWorldState? loaded = CivisWorldPersistence.LoadWorldOrNull(
                    tempSaveDir,
                    CivisWorldPersistence.DefaultSaveFileName,
                    strictTagCheck: true);

                Assert.NotNull(loaded);
                Assert.Equal(expectedChecksum, loaded!.ComputeStateChecksum());
                Assert.Equal(world.WorldSizeMeters, loaded.WorldSizeMeters);
                Assert.Equal(world.GridDimension, loaded.GridDimension);
                Assert.Equal(world.Polities.Count, loaded.Polities.Count);
                Assert.Equal(world.Sites.Count, loaded.Sites.Count);
                Assert.Equal(world.Units.Count, loaded.Units.Count);
                Assert.Equal(world.Relations.Count, loaded.Relations.Count);

                loaded.AssertAllInvariants();
                List<PostLoadFinding> findings = size.ValidateWorldBounds(loaded);
                Assert.False(PostLoadValidation.HasErrors(findings), "PostLoadValidation reported errors after roundtrip.");
            }
            finally
            {
                if (Directory.Exists(tempSaveDir))
                {
                    Directory.Delete(tempSaveDir, recursive: true);
                }
            }
        }

        [Theory]
        [InlineData(8192f, 8192f, 512f, 16, false)]
        [InlineData(27648f, 27648f, 512f, 54, true)]
        public void DynamicTerrainWorldSize_ScalesCleanlyAcrossVanilla8KmAndMeridian27Km(
            float widthMeters,
            float depthMeters,
            float tileMeters,
            int expectedGridDim,
            bool expectedMeridian)
        {
            var terrainSize = new DynamicTerrainWorldSize(widthMeters, depthMeters, tileMeters);
            Assert.Equal(expectedGridDim, terrainSize.Width);
            Assert.Equal(expectedGridDim, terrainSize.Height);
            Assert.Equal(expectedMeridian, terrainSize.IsMeridianScale);

            WorldGrid grid = terrainSize.CreateWorldGrid();
            Assert.Equal(expectedGridDim, grid.Width);
            Assert.Equal(expectedGridDim, grid.Height);

            var world = new CivisWorldState();
            terrainSize.ConfigureWorld(world, recenterPlayerHq: true);
            Assert.Equal(widthMeters, world.WorldSizeMeters);
            Assert.Equal(expectedGridDim, world.GridDimension);

            // Player HQ must be centered inside [0, expectedGridDim - 1]
            BaseSiteState hq = world.Sites[world.Polities[0].HqSiteId];
            Assert.Equal(expectedGridDim / 2, hq.Tile.X);
            Assert.Equal(expectedGridDim / 2, hq.Tile.Y);
            Assert.True(grid.Contains(hq.Tile));

            // Spawn 4 neutral outer-ring polities and verify every tile stays strictly inside WorldGrid
            for (int i = 0; i < 4; i++)
            {
                TileCoord ringTile = terrainSize.PickOuterRingTile(i);
                Assert.True(grid.Contains(ringTile));
                AdmitSpawnNeutralLord(world, "Lord-" + i, ringTile, seq: i + 1);
            }

            List<PostLoadFinding> findings = terrainSize.ValidateWorldBounds(world);
            Assert.False(PostLoadValidation.HasErrors(findings));
            world.AssertAllInvariants();
        }

        [Fact]
        public void Peaceful100DayMultiPolityCoexistence_HasZeroWaveTimersAndZeroSpontaneousWars()
        {
            var world = new CivisWorldState();
            DynamicTerrainWorldSize size = DynamicTerrainWorldSize.Meridian27Km();
            size.ConfigureWorld(world, recenterPlayerHq: true);

            // Spawn 3 neutral-by-default neighboring Lords spaced cleanly on the outer ring
            AdmitSpawnNeutralLord(world, "Freehold of Valen", size.PickOuterRingTile(0), seq: 1);
            AdmitSpawnNeutralLord(world, "Northern March", size.PickOuterRingTile(1), seq: 2);
            AdmitSpawnNeutralLord(world, "Port League", size.PickOuterRingTile(2), seq: 3);

            var planner = new LordAiPlannerSystem(world);

            // Simulate 100 full continuous in-game days (100 * 240 ticks)
            for (int day = 1; day <= 100; day++)
            {
                world.CurrentTick = (long)day * CivisConstants.DiplomacyCadenceTicks;
                world.RunDiplomacyCadence(force: false);
                planner.Tick(world.CurrentTick);
            }

            Assert.Equal(4, world.Polities.Count);
            foreach (DiplomaticRelationState rel in world.Relations.Values)
            {
                Assert.NotEqual(DiplomaticState.ActiveConflict, rel.State);
                Assert.Equal(DiplomaticState.Cooperative, rel.State);
                Assert.True(rel.Standing >= 0, $"Expected peaceful standing >= 0 for {rel.Pair}, got {rel.Standing}");
            }

            world.AssertAllInvariants();
        }

        [Fact]
        public void ConvoyService_EscrowCustodyRoadClosureAndInterdictionStarvation_PreserveInvariants()
        {
            var world = new CivisWorldState();
            DynamicTerrainWorldSize size = DynamicTerrainWorldSize.Vanilla8Km();
            size.ConfigureWorld(world, recenterPlayerHq: true);

            uint hqSiteId = world.Polities[0].HqSiteId;
            AdmitPlaceSite(world, 0, SiteType.FOB, "FOB West", new TileCoord(4, 8), seq: 1);
            uint fobSiteId = world.NextSiteId - 1;
            world.Sites[fobSiteId].SupplyLevelBp = 0;
            Assert.False(ConvoyService.CanSiteSpawnOrRearm(world, fobSiteId));

            // Add road route from HQ -> FOB (2 travel ticks)
            world.Routes.AddEdge("road_hq_fob", hqSiteId, fobSiteId, travelTicks: 2, isWaterRoute: false);

            long cashBefore = world.Ledger.Balance("polity:0", "cash");
            SliceConvoyState convoy1 = ConvoyService.DispatchSupplyConvoy(world, 0, hqSiteId, fobSiteId, "food", 20);
            Assert.Equal(ConvoyStatus.InTransit, convoy1.Status);
            Assert.True(convoy1.EscrowMinor > 0);
            Assert.Equal(cashBefore - convoy1.EscrowMinor, world.Ledger.Balance("polity:0", "cash"));
            Assert.Equal(convoy1.EscrowMinor, world.Ledger.Balance("polity:0", "escrow"));
            world.AssertAllInvariants();

            // Close road -> convoy enters Held state (never teleports!)
            world.Routes.SetEdgeClosed("road_hq_fob", true);
            ConvoyService.AdvanceTick(world);
            Assert.Equal(ConvoyStatus.Held, convoy1.Status);
            Assert.Equal(0, world.Sites[fobSiteId].SupplyLevelBp);

            // Reopen road -> convoy delivers physical FIFO stock and settles escrow
            world.Routes.SetEdgeClosed("road_hq_fob", false);
            for (int t = 0; t < 8; t++)
            {
                world.CurrentTick++;
                ConvoyService.AdvanceTick(world);
            }

            Assert.True(convoy1.Status == ConvoyStatus.Returning || convoy1.Status == ConvoyStatus.Returned);
            Assert.Equal(0L, world.Ledger.Balance("polity:0", "escrow"));
            Assert.True(world.Sites[fobSiteId].SupplyLevelBp > 0);
            Assert.True(ConvoyService.CanSiteSpawnOrRearm(world, fobSiteId));
            world.AssertAllInvariants();

            // Second FOB: dispatch supply convoy and interdict it -> destination stays starved at 0 supply
            AdmitPlaceSite(world, 0, SiteType.FOB, "FOB East", new TileCoord(12, 8), seq: 2);
            uint fobEastId = world.NextSiteId - 1;
            world.Sites[fobEastId].SupplyLevelBp = 0;
            world.Routes.AddEdge("road_hq_east", hqSiteId, fobEastId, travelTicks: 3, isWaterRoute: false);

            AdmitSpawnRaider(world, "Road Raiders", size.PickOuterRingTile(3), seq: 3);
            uint raiderId = world.NextPolityId - 1;

            SliceConvoyState convoy2 = ConvoyService.DispatchSupplyConvoy(world, 0, hqSiteId, fobEastId, "food", 15);
            bool interdicted = ConvoyService.InterdictConvoy(world, convoy2.ConvoyId, raiderId);
            Assert.True(interdicted);
            Assert.Equal(ConvoyStatus.Interdicted, convoy2.Status);
            Assert.Equal(0, world.Sites[fobEastId].SupplyLevelBp);
            Assert.False(ConvoyService.CanSiteSpawnOrRearm(world, fobEastId));
            world.AssertAllInvariants();
        }

        [Fact]
        public void TacticalAuthorityRegistry_EnforcesAntiX4Guarantee_AndPublishesCrossModSummary()
        {
            var tactical = new TacticalAuthorityRegistry();
            tactical.GetOrCreate(5001, "mbt_abrams_m1a2");
            tactical.GetOrCreate(5002, "ifv_bradley_m2a4");
            tactical.GetOrCreate(5003, "sam_patriot_pac3");

            // Taking direct control of unit 5001 must NOT stall sibling battalions 5002 & 5003
            tactical.SetUnitAuthority(5001, DirectControlAuthority.PlayerDirect);
            Assert.Equal(5001u, tactical.ActiveDirectUnitId);
            Assert.Equal(DirectControlAuthority.PlayerDirect, tactical.GetOrCreate(5001).Authority);
            Assert.Equal(DirectControlAuthority.AiDoctrine, tactical.GetOrCreate(5002).Authority);
            Assert.Equal(DirectControlAuthority.AiDoctrine, tactical.GetOrCreate(5003).Authority);
            Assert.Equal(2, tactical.CountAutonomousSiblings(5001));

            // Switching PlayerDirect to 5002 returns 5001 to PlayerRts while 5003 remains AiDoctrine
            tactical.SetUnitAuthority(5002, DirectControlAuthority.PlayerDirect);
            Assert.Equal(5002u, tactical.ActiveDirectUnitId);
            Assert.Equal(DirectControlAuthority.PlayerRts, tactical.GetOrCreate(5001).Authority);
            Assert.Equal(DirectControlAuthority.PlayerDirect, tactical.GetOrCreate(5002).Authority);
            Assert.Equal(DirectControlAuthority.AiDoctrine, tactical.GetOrCreate(5003).Authority);

            // Global WCON switch
            tactical.SetGlobalWcon(WeaponControlOrder.Hold);
            Assert.Equal(WeaponControlOrder.Hold, tactical.GetOrCreate(5003).Wcon);

            // Cross-mod summary publish & AppDomain slot
            var world = new CivisWorldState();
            ModernRosterCatalog roster = ModernRosterCatalog.LoadWithOverrides(DefaultRosterJsonPath, null);
            CivisWarfareSummary summary = CivisCrossModPublisher.BuildAndPublish(
                world, roster, tactical, roadCongestionPct: 18.5f, modVersion: "0.1.0", coreVersion: "1.0.0");

            string json = CivisCrossModPublisher.GetLatestJson();
            Assert.Contains("\"activeRosterPack\":\"modern-default\"", json, StringComparison.Ordinal);
            Assert.Contains("\"globalWcon\":\"Hold\"", json, StringComparison.Ordinal);
            Assert.Contains("\"activeDirectUnitId\":5002", json, StringComparison.Ordinal);
            Assert.Equal(json, AppDomain.CurrentDomain.GetData(CivisCrossModPublisher.AppDomainJsonSlot) as string);
            Assert.Equal(summary.StateChecksum, world.ComputeStateChecksum());
        }

        [Fact]
        public void CivisBudgetApplySystem_AppliesMonthlyDefenseUpkeepConservatively()
        {
            var world = new CivisWorldState();
            var budget = new CivisBudgetApplySystem(world.Ledger);

            long cashBefore = world.Ledger.Balance("polity:0", "cash");
            long netDelta = budget.ApplyUpkeep(
                ownerId: "polity:0",
                baseUpkeepMinor: 10000L,
                standingPayrollMinor: 45000L,
                siteUpkeepMinor: 15000L,
                tradeRevenueMinor: 0L,
                serviceLevelBp: CivisConstants.BasisPointsMax,
                tick: 240L,
                memo: "monthly_test");

            Assert.Equal(-70000L, netDelta);
            Assert.Equal(cashBefore - 70000L, world.Ledger.Balance("polity:0", "cash"));
            world.AssertAllInvariants();
        }

        private static void AdmitSpawnNeutralLord(CivisWorldState world, string name, TileCoord tile, int seq)
        {
            var cmd = new CivisCommandEnvelope
            {
                CityId = world.CityId,
                CommandId = "test_spawn_lord_" + seq,
                ActorKind = CommandActorKind.God,
                ActorId = "test_god",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "god.spawn_polity",
                Name = name,
                PolityType = PolityType.Lord,
                TileX = tile.X,
                TileY = tile.Y,
                AggressionBp = 2500,
                PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled,
                TreasuryMinor = 50000000L
            };
            CommandAdmissionResult res = world.AdmitAndApply(cmd);
            Assert.Equal(CommandAdmissionStatus.Accepted, res.Status);
        }

        private static void AdmitSpawnRaider(CivisWorldState world, string name, TileCoord tile, int seq)
        {
            var cmd = new CivisCommandEnvelope
            {
                CityId = world.CityId,
                CommandId = "test_spawn_raider_" + seq,
                ActorKind = CommandActorKind.God,
                ActorId = "test_god",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "god.spawn_polity",
                Name = name,
                PolityType = PolityType.Raider,
                TileX = tile.X,
                TileY = tile.Y,
                AggressionBp = 8000,
                PolityFlags = PolityFlags.AiEnabled,
                TreasuryMinor = 10000000L
            };
            CommandAdmissionResult res = world.AdmitAndApply(cmd);
            Assert.Equal(CommandAdmissionStatus.Accepted, res.Status);
        }

        private static void AdmitPlaceSite(CivisWorldState world, uint polityId, SiteType siteType, string name, TileCoord tile, int seq)
        {
            var cmd = new CivisCommandEnvelope
            {
                CityId = world.CityId,
                CommandId = "test_place_site_" + seq,
                ActorKind = CommandActorKind.God,
                ActorId = "test_god",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "god.place_base_site",
                SourcePolityId = polityId,
                SiteType = siteType,
                Name = name,
                TileX = tile.X,
                TileY = tile.Y
            };
            CommandAdmissionResult res = world.AdmitAndApply(cmd);
            Assert.Equal(CommandAdmissionStatus.Accepted, res.Status);
        }

        private static void AdmitSignTreaty(CivisWorldState world, uint a, uint b, TreatyType type, int seq)
        {
            var cmd = new CivisCommandEnvelope
            {
                CityId = world.CityId,
                CommandId = "test_treaty_" + seq,
                ActorKind = CommandActorKind.Player,
                ActorId = "mayor_0",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "diplomacy.propose_treaty",
                SourcePolityId = a,
                TargetPolityId = b,
                TreatyType = type
            };
            CommandAdmissionResult res = world.AdmitAndApply(cmd);
            Assert.Equal(CommandAdmissionStatus.Accepted, res.Status);
        }

        private static void AdmitSpawnUnit(CivisWorldState world, uint polityId, UnitClass unitClass, TileCoord tile, int seq)
        {
            var cmd = new CivisCommandEnvelope
            {
                CityId = world.CityId,
                CommandId = "test_unit_" + seq,
                ActorKind = CommandActorKind.Player,
                ActorId = "mayor_0",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "god.spawn_unit",
                SourcePolityId = polityId,
                UnitClass = unitClass,
                TileX = tile.X,
                TileY = tile.Y,
                Order = UnitOrder.Hold
            };
            CommandAdmissionResult res = world.AdmitAndApply(cmd);
            Assert.Equal(CommandAdmissionStatus.Accepted, res.Status);
        }
    }
}
