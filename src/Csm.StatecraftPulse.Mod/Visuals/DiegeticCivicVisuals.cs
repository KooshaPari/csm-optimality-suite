using System;
using System.Collections.Generic;
using Csm.Optimality.Core.DynamicWorld;
using Csm.Optimality.Core.Statecraft;
using Csm.StatecraftPulse.Mod.NativeUI;
using UnityEngine;

namespace Csm.StatecraftPulse.Mod.Visuals
{
    /// <summary>
    /// Diegetic in-world visuals using Smoke.Register + VPIGPropManager (zero 2D billboard Marker/Label spam!):
    /// - Physical rally/protest smoke &amp; prop clusters on discontented districts / City Hall lots.
    /// - Festival celebration prop clusters on civic plazas / parks during active festivals.
    /// </summary>
    public sealed class DiegeticCivicVisuals
    {
        private readonly List<object> _activeSmokeOwners = new List<object>();
        private readonly List<object> _activePropOwners = new List<object>();
        private GameObject? _cachedPropPrefab;
        private bool _propLookupAttempted;

        public int ActiveRallyCount { get; private set; }
        public int ActiveFestivalCount { get; private set; }

        public void Sync(
            StatecraftState state,
            DynamicWorldDayResult? dayResult,
            StatecraftServiceRegistrar services,
            LotUnit[]? lots,
            bool enabled)
        {
            ClearAll();
            if (!enabled)
            {
                return;
            }

            // 1. Rally / protest zones when unrest is Protest or higher
            if (state.UnrestLevel >= UnrestLevel.Protest)
            {
                int smokeSpace = state.UnrestLevel >= UnrestLevel.Strike ? 4 : 2;
                int spawned = 0;

                // Prefer City Hall lots (slot 27) first
                foreach (KeyValuePair<int, int> kv in services.CustomLotSlots)
                {
                    if (kv.Value != StatecraftServiceRegistrar.CityHallSlot || lots == null)
                    {
                        continue;
                    }

                    if (kv.Key >= 0 && kv.Key < lots.Length && lots[kv.Key] != null && lots[kv.Key].data != null)
                    {
                        SpawnZone($"CsmRally_Lot_{kv.Key}", lots[kv.Key].data.center, smokeSpace, isRally: true);
                        spawned++;
                    }
                }

                // Otherwise pick discontented district centers
                for (int d = 0; d < state.Districts.Count && spawned < 3; d++)
                {
                    DistrictDefinition dz = state.Districts[d];
                    if (dz.Polygon == null || dz.Polygon.Count == 0) continue;

                    float cx = 0f;
                    float cz = 0f;
                    for (int v = 0; v < dz.Polygon.Count; v++)
                    {
                        cx += dz.Polygon[v].X;
                        cz += dz.Polygon[v].Z;
                    }

                    Vector3 pos = new Vector3(cx / dz.Polygon.Count, 1.5f, cz / dz.Polygon.Count);
                    SpawnZone($"CsmRally_Dist_{d}", pos, smokeSpace, isRally: true);
                    spawned++;
                }

                // Fallback: first built civic/park lot if no City Hall or district exists
                if (spawned == 0 && lots != null)
                {
                    for (int i = 0; i < lots.Length; i++)
                    {
                        LotUnit? lot = lots[i];
                        if (lot != null && lot.data != null && lot.data.state == LotState.Built &&
                            (lot.estate == EstateType.LEI || lot.estate == EstateType.POL))
                        {
                            SpawnZone($"CsmRally_Plaza_{i}", lot.data.center, smokeSpace, isRally: true);
                            spawned++;
                            break;
                        }
                    }
                }

                ActiveRallyCount = spawned;
            }

            // 2. Festival celebrations on civic plazas / parks
            if (dayResult != null && dayResult.ActiveFestival != null && lots != null)
            {
                int festSpawned = 0;
                for (int i = 0; i < lots.Length && festSpawned < 3; i++)
                {
                    LotUnit? lot = lots[i];
                    if (lot == null || lot.data == null || lot.data.state != LotState.Built)
                    {
                        continue;
                    }

                    if (lot.estate == EstateType.LEI ||
                        services.CustomLotSlots.ContainsKey(lot.data.lotIndex))
                    {
                        SpawnZone($"CsmFestival_{i}", lot.data.center, smokeSpace: 1, isRally: false);
                        festSpawned++;
                    }
                }

                ActiveFestivalCount = festSpawned;
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < _activeSmokeOwners.Count; i++)
            {
                try
                {
                    Smoke.Unregister(_activeSmokeOwners[i]);
                }
                catch
                {
                    // Ignore teardown errors.
                }
            }

            for (int i = 0; i < _activePropOwners.Count; i++)
            {
                try
                {
                    VPIGPropManager.Unregister(_activePropOwners[i]);
                }
                catch
                {
                    // Ignore teardown errors.
                }
            }

            _activeSmokeOwners.Clear();
            _activePropOwners.Clear();
            ActiveRallyCount = 0;
            ActiveFestivalCount = 0;
        }

        private void SpawnZone(string ownerKey, Vector3 center, int smokeSpace, bool isRally)
        {
            try
            {
                if (isRally && Smoke._ != null)
                {
                    Smoke.Register(ownerKey, center + new Vector3(0f, 1.5f, 0f), smokeSpace);
                    _activeSmokeOwners.Add(ownerKey);
                }

                GameObject? prefab = ResolvePropPrefab();
                if (prefab != null && VPIGPropManager._ != null)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float angle = k * 2.094395f;
                        Vector3 offset = new Vector3(Mathf.Cos(angle) * 3.5f, 0f, Mathf.Sin(angle) * 3.5f);
                        Matrix4x4 mat = Matrix4x4.TRS(center + offset, Quaternion.Euler(0f, k * 120f, 0f), Vector3.one);
                        string propOwner = $"{ownerKey}_P{k}";
                        VPIGPropManager.Register(propOwner, prefab, mat, 1);
                        _activePropOwners.Add(propOwner);
                    }
                }
            }
            catch
            {
                // Graceful fallback if Smoke or VPIGPropManager is unavailable in current frame.
            }
        }

        private GameObject? ResolvePropPrefab()
        {
            if (_propLookupAttempted)
            {
                return _cachedPropPrefab;
            }

            _propLookupAttempted = true;
            try
            {
                if (Assets._ != null)
                {
                    if (Assets._.slotTree != null && Assets._.slotTree.GetComponentInChildren<MeshFilter>(true) != null)
                    {
                        _cachedPropPrefab = Assets._.slotTree;
                    }
                    else if (Assets._.slotDefault != null && Assets._.slotDefault.GetComponentInChildren<MeshFilter>(true) != null)
                    {
                        _cachedPropPrefab = Assets._.slotDefault;
                    }
                }
            }
            catch
            {
                _cachedPropPrefab = null;
            }

            return _cachedPropPrefab;
        }
    }
}
