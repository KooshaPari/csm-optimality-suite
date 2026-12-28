using System;
using Csm.CivisMetropolis.Mod.Data;
using Csm.CivisMetropolis.Mod.Visuals;
using Wsii.Civis.Core;
using Xunit;

namespace Csm.CivisMetropolis.Tests
{
    public sealed class BattlefieldVisualsTests
    {
        [Theory]
        [InlineData(UnitClass.Armor, Domain.Land, "MBT", 0, UnitSilhouetteKind.Tank)]
        [InlineData(UnitClass.Artillery, Domain.Land, "SPG", 0, UnitSilhouetteKind.Tank)]
        [InlineData(UnitClass.Infantry, Domain.Land, "IFV", 0, UnitSilhouetteKind.IfvApc)]
        [InlineData(UnitClass.Artillery, Domain.Land, "SAM", 4200, UnitSilhouetteKind.SamLauncher)]
        [InlineData(UnitClass.Artillery, Domain.Land, null, 2500, UnitSilhouetteKind.SamLauncher)]
        [InlineData(UnitClass.Fighter, Domain.Air, "Interceptor", 3600, UnitSilhouetteKind.AircraftDrone)]
        [InlineData(UnitClass.CAS, Domain.Air, "Drone", 1400, UnitSilhouetteKind.AircraftDrone)]
        [InlineData(UnitClass.PatrolCraft, Domain.Sea, "Naval", 2200, UnitSilhouetteKind.NavalCraft)]
        [InlineData(UnitClass.LandingCraft, Domain.Sea, "Naval", 800, UnitSilhouetteKind.NavalCraft)]
        public void ResolveSilhouette_MapsAllFiveDistinctUnitClassesCorrectly(
            UnitClass unitClass,
            Domain domain,
            string? category,
            int radarRadiusMeters,
            UnitSilhouetteKind expected)
        {
            UnitSilhouetteKind actual = BattlefieldVisualMath.ResolveSilhouette(
                unitClass,
                domain,
                category,
                radarRadiusMeters);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void ModernDefaultRoster_CoversAllFiveProceduralSilhouettes()
        {
            ModernRosterCatalog catalog = ModernRosterCatalog.LoadWithOverrides(System.IO.Path.Combine(AppContext.BaseDirectory, "data", "packs", "modern-default", "roster.json"), null);
            bool[] seen = new bool[5];

            foreach (RosterUnitEntry entry in catalog.AllUnits)
            {
                UnitSilhouetteKind sil = BattlefieldVisualMath.ResolveSilhouette(
                    entry.UnitClass,
                    entry.Domain,
                    entry.Category,
                    entry.RadarRadiusMeters);
                seen[(int)sil] = true;
            }

            for (int i = 0; i < seen.Length; i++)
            {
                Assert.True(seen[i], $"Expected default roster to map at least one unit to silhouette {(UnitSilhouetteKind)i}.");
            }
        }

        [Fact]
        public void GenerateParabolicArcPoints_ProducesSymmetricParabolaWithApexAtMidpoint()
        {
            var start = new Vec3(0f, 10f, 0f);
            var end = new Vec3(1000f, 10f, 0f);

            Vec3[] pts = BattlefieldVisualMath.GenerateParabolicArcPoints(
                start,
                end,
                segments: 10,
                apexMultiplier: 0.16f,
                minApexMeters: 18f,
                maxApexMeters: 260f,
                baseElevationOffset: 4f);

            Assert.Equal(11, pts.Length);
            Assert.InRange(Math.Abs(pts[0].X - start.X), 0f, 0.001f);
            Assert.InRange(Math.Abs(pts[0].Y - (start.Y + 4f)), 0f, 0.001f);
            Assert.InRange(Math.Abs(pts[10].X - end.X), 0f, 0.001f);
            Assert.InRange(Math.Abs(pts[10].Y - (end.Y + 4f)), 0f, 0.001f);

            // Midpoint (index 5) hits exact peak: 10 + 160 + 4 = 174m
            Assert.InRange(Math.Abs(pts[5].X - 500f), 0f, 0.001f);
            Assert.InRange(Math.Abs(pts[5].Y - 174f), 0f, 0.01f);
            Assert.True(pts[5].Y > pts[2].Y);
            Assert.True(pts[5].Y > pts[8].Y);
            // Symmetry check
            Assert.InRange(Math.Abs(pts[2].Y - pts[8].Y), 0f, 0.01f);
        }

        [Fact]
        public void GenerateTracerTrailPoints_AndSmokeRingPoints_AreBoundedAndValid()
        {
            var start = new Vec3(100f, 20f, 100f);
            var end = new Vec3(600f, 20f, 400f);

            Vec3[] tracer = BattlefieldVisualMath.GenerateTracerTrailPoints(
                start,
                end,
                headProgress01: 0.6f,
                tailSpan01: 0.3f,
                segments: 6);

            Assert.Equal(7, tracer.Length);
            Assert.True(tracer[6].X > tracer[0].X);
            Assert.True(tracer[3].Y > 24f);

            var center = new Vec3(250f, 35f, 250f);
            Vec3[] ring = BattlefieldVisualMath.GenerateSmokeRingPoints(center, radiusMeters: 15f, segments: 12);
            Assert.Equal(12, ring.Length);

            for (int i = 0; i < ring.Length; i++)
            {
                float dx = ring[i].X - center.X;
                float dz = ring[i].Z - center.Z;
                float dist = (float)Math.Sqrt((dx * dx) + (dz * dz));
                Assert.InRange(Math.Abs(dist - 15f), 0f, 0.01f);
                Assert.Equal(center.Y, ring[i].Y);
            }

            Assert.True(BattlefieldVisualMath.IsWithinLodDistance(start, end, 1000f));
            Assert.False(BattlefieldVisualMath.IsWithinLodDistance(start, end, 200f));
        }
    }
}
