using System;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.Visuals
{
    /// <summary>
    /// Five distinct procedural 3D low-poly unit silhouettes for CSM: Civis Metropolis.
    /// </summary>
    public enum UnitSilhouetteKind
    {
        Tank = 0,
        IfvApc = 1,
        SamLauncher = 2,
        AircraftDrone = 3,
        NavalCraft = 4
    }

    /// <summary>
    /// Pure-C# battlefield visual mapping and ballistic trajectory math (zero UnityEngine dependency)
    /// so silhouette classification and parabolic arc generation are headlessly unit-tested on net8.0.
    /// </summary>
    public static class BattlefieldVisualMath
    {
        /// <summary>
        /// Deterministically maps a unit's class, domain, optional roster category, and radar radius
        /// to one of the 5 procedural 3D silhouettes.
        /// </summary>
        public static UnitSilhouetteKind ResolveSilhouette(
            UnitClass unitClass,
            Domain domain,
            string? rosterCategory = null,
            int radarRadiusMeters = 0)
        {
            if (domain == Domain.Air ||
                unitClass == UnitClass.Fighter ||
                unitClass == UnitClass.CAS ||
                unitClass == UnitClass.Recon ||
                string.Equals(rosterCategory, "Drone", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rosterCategory, "Interceptor", StringComparison.OrdinalIgnoreCase))
            {
                return UnitSilhouetteKind.AircraftDrone;
            }

            if (domain == Domain.Sea ||
                unitClass == UnitClass.PatrolCraft ||
                unitClass == UnitClass.LandingCraft ||
                string.Equals(rosterCategory, "Naval", StringComparison.OrdinalIgnoreCase))
            {
                return UnitSilhouetteKind.NavalCraft;
            }

            if (string.Equals(rosterCategory, "SAM", StringComparison.OrdinalIgnoreCase) ||
                (unitClass == UnitClass.Artillery && radarRadiusMeters > 0))
            {
                return UnitSilhouetteKind.SamLauncher;
            }

            if (unitClass == UnitClass.Armor ||
                unitClass == UnitClass.Artillery ||
                string.Equals(rosterCategory, "MBT", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rosterCategory, "SPG", StringComparison.OrdinalIgnoreCase))
            {
                return UnitSilhouetteKind.Tank;
            }

            return UnitSilhouetteKind.IfvApc;
        }

        /// <summary>
        /// Generates a smooth parabolic ballistic arc from <paramref name="start"/> to <paramref name="end"/>.
        /// Uses exact parabola 4*t*(1-t) so endpoints sit at start/end + baseElevationOffset and midpoint hits peak apex.
        /// </summary>
        public static Vec3[] GenerateParabolicArcPoints(
            Vec3 start,
            Vec3 end,
            int segments = 10,
            float apexMultiplier = 0.16f,
            float minApexMeters = 18f,
            float maxApexMeters = 260f,
            float baseElevationOffset = 4f)
        {
            int segs = Math.Clamp(segments, 2, 64);
            float dx = end.X - start.X;
            float dy = end.Y - start.Y;
            float dz = end.Z - start.Z;
            float dist = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            float apex = Math.Clamp(dist * Math.Max(0.01f, apexMultiplier), minApexMeters, Math.Max(minApexMeters, maxApexMeters));

            var points = new Vec3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float parabola = 4f * t * (1f - t);
                float x = start.X + (dx * t);
                float z = start.Z + (dz * t);
                float y = start.Y + (dy * t) + (parabola * apex) + baseElevationOffset;
                points[i] = new Vec3(x, y, z);
            }

            return points;
        }

        /// <summary>
        /// Extracts a moving tracer sub-segment along a parabolic ballistic arc for animated artillery/SAM trails.
        /// </summary>
        public static Vec3[] GenerateTracerTrailPoints(
            Vec3 start,
            Vec3 end,
            float headProgress01,
            float tailSpan01 = 0.35f,
            int segments = 6,
            float apexMultiplier = 0.16f,
            float minApexMeters = 18f,
            float maxApexMeters = 260f,
            float baseElevationOffset = 4f)
        {
            int segs = Math.Clamp(segments, 2, 32);
            float head = Math.Clamp(headProgress01, 0.02f, 1f);
            float tail = Math.Clamp(head - Math.Clamp(tailSpan01, 0.05f, 1f), 0f, head);

            float dx = end.X - start.X;
            float dy = end.Y - start.Y;
            float dz = end.Z - start.Z;
            float dist = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            float apex = Math.Clamp(dist * Math.Max(0.01f, apexMultiplier), minApexMeters, Math.Max(minApexMeters, maxApexMeters));

            var points = new Vec3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float t = tail + ((head - tail) * u);
                float parabola = 4f * t * (1f - t);
                float x = start.X + (dx * t);
                float z = start.Z + (dz * t);
                float y = start.Y + (dy * t) + (parabola * apex) + baseElevationOffset;
                points[i] = new Vec3(x, y, z);
            }

            return points;
        }

        /// <summary>
        /// Generates a closed horizontal ring of points around <paramref name="center"/> for rising explosion smoke rings.
        /// </summary>
        public static Vec3[] GenerateSmokeRingPoints(Vec3 center, float radiusMeters, int segments = 12)
        {
            int segs = Math.Clamp(segments, 6, 32);
            float r = Math.Max(0.5f, radiusMeters);
            var ring = new Vec3[segs];
            float step = (2f * (float)Math.PI) / segs;

            for (int i = 0; i < segs; i++)
            {
                float angle = i * step;
                float x = center.X + ((float)Math.Cos(angle) * r);
                float z = center.Z + ((float)Math.Sin(angle) * r);
                ring[i] = new Vec3(x, center.Y, z);
            }

            return ring;
        }

        public static bool IsWithinLodDistance(Vec3 a, Vec3 b, float maxDistanceMeters)
        {
            float maxDist = Math.Max(1f, maxDistanceMeters);
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return ((dx * dx) + (dy * dy) + (dz * dz)) <= (maxDist * maxDist);
        }
    }
}
