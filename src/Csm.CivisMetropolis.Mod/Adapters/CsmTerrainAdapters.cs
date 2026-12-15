using System;
using System.Collections.Generic;
using Csm.Optimality.Shared;
using UnityEngine;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Air;
using Wsii.Civis.Core.Naval;

namespace Csm.CivisMetropolis.Mod.Adapters
{
    /// <summary>
    /// Implements Wsii.Civis.Core.ITerrainWorldSize using MapBoundsResolver.ReadLive(),
    /// scaling dynamically from 8.192 km vanilla maps (16x16) to Meridian 27.648 km (54x54).
    /// </summary>
    public sealed class CsmTerrainWorldSize : ITerrainWorldSize
    {
        public LiveMapInfo MapInfo { get; }
        public DynamicTerrainWorldSize DynamicSize { get; }

        public int Width => DynamicSize.Width;
        public int Height => DynamicSize.Height;

        public CsmTerrainWorldSize(LiveMapInfo mapInfo)
        {
            MapInfo = mapInfo;
            DynamicSize = new DynamicTerrainWorldSize(
                mapInfo.WidthMeters,
                mapInfo.DepthMeters,
                mapInfo.TileSizeMeters);
        }

        public static CsmTerrainWorldSize CaptureLive()
        {
            return new CsmTerrainWorldSize(MapBoundsResolver.ReadLive());
        }
    }

    /// <summary>
    /// Implements Wsii.Civis.Core.ITerrainHeightField using SGModEdit.GroundHeight(Vector3)
    /// with Raycaster._.GetTerrainHeightAt fallback. Converts CombatPoint centimeters to Unity meters
    /// and returns deterministic integer centimeters.
    /// </summary>
    public sealed class CsmTerrainHeightField : ITerrainHeightField
    {
        private const float DefaultFallbackHeightMeters = 40f;

        public long HeightCm(CombatPoint point)
        {
            float xMeters = point.XCm * 0.01f;
            float zMeters = point.YCm * 0.01f;
            float yMeters = SampleGroundHeightMeters(xMeters, zMeters);
            return (long)Math.Round(yMeters * 100.0);
        }

        public static float SampleGroundHeightMeters(float xMeters, float zMeters)
        {
            try
            {
                var probe = new Vector3(xMeters, 0f, zMeters);
                float h = SGModEdit.GroundHeight(probe);
                if (!float.IsNaN(h) && !float.IsInfinity(h))
                {
                    return h;
                }
            }
            catch
            {
                // Fall through to Raycaster terrain sample.
            }

            try
            {
                if (Raycaster._ != null)
                {
                    float h = Raycaster._.GetTerrainHeightAt(new Vector3(xMeters, 0f, zMeters));
                    if (!float.IsNaN(h) && !float.IsInfinity(h))
                    {
                        return h;
                    }
                }
            }
            catch
            {
                // Fallback when terrain is not ready.
            }

            return DefaultFallbackHeightMeters;
        }
    }

    /// <summary>
    /// Implements Wsii.Civis.Core.IUrbanCoverSampler by sampling nearby built LotManager.lots
    /// around the combat point and converting urban structure density into 0..5000 bp cover.
    /// </summary>
    public sealed class CsmUrbanCoverSampler : IUrbanCoverSampler
    {
        private const float SampleRadiusMeters = 85f;
        private const float SampleRadiusSq = SampleRadiusMeters * SampleRadiusMeters;

        public int CoverBp(CombatPoint point)
        {
            try
            {
                LotUnit[]? lots = LotManager.lots;
                if (lots == null || lots.Length == 0)
                {
                    return 0;
                }

                int limit = lots.Length;
                if (LotManager._ != null && LotManager._.nextAvailableIndex > 0 && LotManager._.nextAvailableIndex < limit)
                {
                    limit = LotManager._.nextAvailableIndex;
                }

                float xMeters = point.XCm * 0.01f;
                float zMeters = point.YCm * 0.01f;
                int densityScore = 0;

                for (int i = 0; i < limit; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null)
                    {
                        continue;
                    }

                    LotData ld = lot.data;
                    if (ld.state != LotState.Built && ld.state != LotState.Upgrading)
                    {
                        continue;
                    }

                    float dx = ld.center.x - xMeters;
                    float dz = ld.center.z - zMeters;
                    if ((dx * dx) + (dz * dz) <= SampleRadiusSq)
                    {
                        densityScore += ld.floorsReal >= 4 ? 2 : 1;
                        if (densityScore >= 10)
                        {
                            break;
                        }
                    }
                }

                return LandCombatEngine.EvaluateUrbanCoverBp(densityScore, garrisonedInFort: false);
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>
    /// Implements Wsii.Civis.Core.Air.ITerrainFlightAvoidance by querying live ground height
    /// plus a safe integer minimum above-ground clearance (AGL).
    /// </summary>
    public sealed class CsmTerrainFlightAvoidance : ITerrainFlightAvoidance
    {
        public const long DefaultClearanceAglCm = 6000L; // 60 m minimum terrain clearance

        private readonly ITerrainHeightField _heightField;
        private readonly long _clearanceAglCm;

        public CsmTerrainFlightAvoidance(ITerrainHeightField heightField, long clearanceAglCm = DefaultClearanceAglCm)
        {
            _heightField = heightField ?? throw new ArgumentNullException(nameof(heightField));
            _clearanceAglCm = clearanceAglCm > 0L ? clearanceAglCm : DefaultClearanceAglCm;
        }

        public long MinimumAltitudeCm(CombatPoint point)
        {
            long groundCm = _heightField.HeightCm(point);
            return checked(Math.Max(0L, groundCm) + _clearanceAglCm);
        }
    }

    /// <summary>
    /// Implements Wsii.Civis.Core.Naval.INavalWaterDepth against Citystate Metropolis terrain elevation.
    /// </summary>
    public sealed class CsmNavalWaterDepth : INavalWaterDepth
    {
        private readonly ITerrainHeightField _heightField;
        private readonly long _waterLevelCm;

        public CsmNavalWaterDepth(ITerrainHeightField heightField, float waterLevelMeters = 32f)
        {
            _heightField = heightField ?? throw new ArgumentNullException(nameof(heightField));
            _waterLevelCm = (long)Math.Round(waterLevelMeters * 100.0);
        }

        public int DepthCm(CombatPoint point)
        {
            long groundCm = _heightField.HeightCm(point);
            long depth = _waterLevelCm - groundCm;
            if (depth <= 0L)
            {
                return 0;
            }

            return depth > int.MaxValue ? int.MaxValue : (int)depth;
        }
    }

    /// <summary>
    /// Implements Wsii.Civis.Core.Naval.IShorelineSampler for amphibious landing barge beachhead detection.
    /// </summary>
    public sealed class CsmShorelineSampler : IShorelineSampler
    {
        private readonly ITerrainHeightField _heightField;

        public CsmShorelineSampler(ITerrainHeightField heightField)
        {
            _heightField = heightField ?? throw new ArgumentNullException(nameof(heightField));
        }

        public int SlopeBp(CombatPoint point)
        {
            const long stepCm = 1600L; // 16m probe baseline
            long hC = _heightField.HeightCm(point);
            long hX = _heightField.HeightCm(new CombatPoint(point.XCm + stepCm, point.YCm));
            long hY = _heightField.HeightCm(new CombatPoint(point.XCm, point.YCm + stepCm));
            long maxDiff = Math.Max(Math.Abs(hX - hC), Math.Abs(hY - hC));
            long slope = CombatMath.MulDiv(maxDiff, CivisConstants.BasisPointsMax, stepCm);
            return (int)CombatMath.Clamp(slope, 0L, CivisConstants.BasisPointsMax);
        }

        public bool IsBlocked(CombatPoint point)
        {
            return false;
        }
    }

    /// <summary>
    /// Lightweight air-defense registration ledger capturing SAM batteries, threats, and attack packages.
    /// </summary>
    public sealed class CsmAirDefenseRegistrationSink : IAirDefenseRegistrationSink
    {
        public readonly List<string> RegisteredThreats = new List<string>();
        public readonly List<string> RegisteredWeapons = new List<string>();
        public readonly List<string> RegisteredDefenses = new List<string>();
        public readonly List<string> RegisteredPackages = new List<string>();

        public void RegisterThreat(string threatId, uint ownerPolityId)
        {
            if (!string.IsNullOrEmpty(threatId))
            {
                RegisteredThreats.Add(ownerPolityId + ":" + threatId);
            }
        }

        public void RegisterWeapon(string weaponId, uint ownerPolityId)
        {
            if (!string.IsNullOrEmpty(weaponId))
            {
                RegisteredWeapons.Add(ownerPolityId + ":" + weaponId);
            }
        }

        public void RegisterDefense(string defenseId, uint siteId, uint ownerPolityId)
        {
            if (!string.IsNullOrEmpty(defenseId))
            {
                RegisteredDefenses.Add(ownerPolityId + "@" + siteId + ":" + defenseId);
            }
        }

        public void RegisterAttackPackage(string packageId, uint ownerPolityId)
        {
            if (!string.IsNullOrEmpty(packageId))
            {
                RegisteredPackages.Add(ownerPolityId + ":" + packageId);
            }
        }
    }
}
