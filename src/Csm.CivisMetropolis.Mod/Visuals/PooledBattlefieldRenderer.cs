using System;
using System.Collections.Generic;
using Csm.CivisMetropolis.Mod.Adapters;
using Csm.CivisMetropolis.Mod.Data;
using UnityEngine;
using Wsii.Civis.Core;

namespace Csm.CivisMetropolis.Mod.Visuals
{
    /// <summary>
    /// Single-draw-call SGModDraw tactical overlays + HDRP-safe cloned-material (Assets._.construction)
    /// pooled 3D procedural silhouette unit renderer + parabolic ballistic artillery/SAM arc trails
    /// and explosion flash / rising smoke ring VFX with hard active-VFX cap &amp; distance LOD culling.
    /// </summary>
    internal sealed class PooledBattlefieldRenderer : IDisposable
    {
        public const int MaxPooledUnits = 128;
        public const float DefaultUnitLodDistanceMeters = 3500f;
        public const float DefaultVfxLodDistanceMeters = 2500f;

        private sealed class PooledVfxSlot
        {
            public GameObject Root = null!;
            public Renderer Renderer = null!;
            public Material Material = null!;
            public Vector3 OriginPos;
            public float RemainingSeconds;
            public float TotalSeconds;
            public float BaseScale;
            public bool IsSmoke;
            public bool Active;
        }

        private sealed class PooledBallisticArcSlot
        {
            public Vec3 Start;
            public Vec3 End;
            public Color Color;
            public float ApexMultiplier;
            public float RemainingSeconds;
            public float TotalSeconds;
            public bool Active;
        }

        private sealed class PooledUnitSlot
        {
            public GameObject Root = null!;
            public MeshFilter MeshFilter = null!;
            public Renderer Renderer = null!;
            public Material Material = null!;
            public UnitSilhouetteKind CurrentSilhouette = UnitSilhouetteKind.IfvApc;
            public bool Active;
        }

        private SGModDraw? _tacticalDraw;
        private SGModDraw? _vfxDraw;
        private GameObject? _poolRoot;
        private readonly List<PooledUnitSlot> _unitPool = new List<PooledUnitSlot>();
        private readonly List<PooledVfxSlot> _vfxPool = new List<PooledVfxSlot>();
        private readonly List<PooledBallisticArcSlot> _arcPool = new List<PooledBallisticArcSlot>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private bool _disposed;

        public int MaxActiveVfx { get; set; } = 24;
        public float UnitLodDistanceMeters { get; set; } = DefaultUnitLodDistanceMeters;
        public float VfxLodDistanceMeters { get; set; } = DefaultVfxLodDistanceMeters;

        public int ActivePooledUnitMeshes { get; private set; }
        public int ActiveVfxCount { get; private set; }
        public int ActiveBallisticArcCount { get; private set; }
        public int CulledUnitCount { get; private set; }
        public int DroppedVfxCount { get; private set; }

        public PooledBattlefieldRenderer(int maxActiveVfx = 24)
        {
            MaxActiveVfx = Math.Clamp(maxActiveVfx, 4, 64);
            _tacticalDraw = new SGModDraw { visible = true };
            _vfxDraw = new SGModDraw { visible = true };
            _poolRoot = new GameObject("CsmCivisBattlefieldPool");
            InitializePools();
        }

        private void InitializePools()
        {
            if (_poolRoot == null)
            {
                return;
            }

            // Pre-allocate HDRP-safe procedural silhouette unit pool (lazily expanded up to MaxPooledUnits)
            PreallocateUnits(24);
            // Pre-allocate hard-capped explosion/smoke VFX pool + ballistic arc tracer pool
            PreallocateVfx(MaxActiveVfx);
            PreallocateArcs(MaxActiveVfx);
        }

        private void PreallocateUnits(int targetCount)
        {
            if (_poolRoot == null)
            {
                return;
            }

            int capped = Math.Min(targetCount, MaxPooledUnits);
            while (_unitPool.Count < capped)
            {
                var go = new GameObject("CivisUnitMesh_" + _unitPool.Count);
                go.transform.SetParent(_poolRoot.transform, false);

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = ProceduralUnitMeshFactory.GetOrCreateMesh(UnitSilhouetteKind.IfvApc);

                MeshRenderer rend = go.AddComponent<MeshRenderer>();
                Material mat = CreateHdrpSafeMaterial(new Color(0.24f, 0.56f, 0.88f, 1f));
                rend.sharedMaterial = mat;
                go.SetActive(false);

                _unitPool.Add(new PooledUnitSlot
                {
                    Root = go,
                    MeshFilter = mf,
                    Renderer = rend,
                    Material = mat,
                    CurrentSilhouette = UnitSilhouetteKind.IfvApc,
                    Active = false
                });
            }
        }

        private void PreallocateArcs(int targetCount)
        {
            int capped = Math.Clamp(targetCount, 4, 64);
            while (_arcPool.Count < capped)
            {
                _arcPool.Add(new PooledBallisticArcSlot { Active = false });
            }
        }

        private void PreallocateVfx(int targetCount)
        {
            if (_poolRoot == null)
            {
                return;
            }

            int capped = Math.Clamp(targetCount, 4, 64);
            while (_vfxPool.Count < capped)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "CivisVfx_" + _vfxPool.Count;
                go.transform.SetParent(_poolRoot.transform, false);
                Collider? col = go.GetComponent<Collider>();
                if (col != null)
                {
                    UnityEngine.Object.Destroy(col);
                }

                Renderer rend = go.GetComponent<Renderer>();
                Material mat = CreateHdrpSafeMaterial(new Color(0.98f, 0.52f, 0.14f, 1f));
                rend.sharedMaterial = mat;
                go.SetActive(false);

                _vfxPool.Add(new PooledVfxSlot
                {
                    Root = go,
                    Renderer = rend,
                    Material = mat,
                    Active = false
                });
            }
        }

        /// <summary>
        /// Clones Assets._.construction (verified HDRP game material) so meshes never render invisible in HDRP builds.
        /// </summary>
        private Material CreateHdrpSafeMaterial(Color initialColor)
        {
            Material mat;
            try
            {
                if (Assets._ != null && Assets._.construction != null)
                {
                    mat = new Material(Assets._.construction);
                }
                else
                {
                    Shader? fallback = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                    mat = fallback != null ? new Material(fallback) : new Material(Shader.Find("Sprites/Default"));
                }
            }
            catch
            {
                Shader? fallback = Shader.Find("Sprites/Default");
                mat = new Material(fallback);
            }

            mat.color = initialColor;
            _ownedMaterials.Add(mat);
            return mat;
        }

        /// <summary>
        /// Spawns a pooled explosion or smoke VFX strictly enforcing the hard active-VFX cap and distance LOD culling.
        /// </summary>
        public bool TrySpawnVfx(Vector3 worldPos, bool isSmoke, float durationSeconds = 1.6f, float baseScale = 12f)
        {
            if (_disposed)
            {
                return false;
            }

            Vector3 camPos = GetCameraPosition();
            float maxDist = Math.Max(200f, VfxLodDistanceMeters);
            if ((worldPos - camPos).sqrMagnitude > maxDist * maxDist)
            {
                DroppedVfxCount++;
                return false;
            }

            int cap = Math.Clamp(MaxActiveVfx, 4, _vfxPool.Count);
            for (int i = 0; i < cap; i++)
            {
                PooledVfxSlot slot = _vfxPool[i];
                if (slot.Active)
                {
                    continue;
                }

                slot.Active = true;
                slot.IsSmoke = isSmoke;
                slot.OriginPos = worldPos;
                slot.TotalSeconds = Math.Max(0.25f, durationSeconds);
                slot.RemainingSeconds = slot.TotalSeconds;
                slot.BaseScale = Math.Max(2f, baseScale);
                slot.Material.color = isSmoke
                    ? new Color(0.28f, 0.28f, 0.30f, 1f)
                    : new Color(1.00f, 0.62f, 0.14f, 1f);
                slot.Root.transform.position = worldPos;
                slot.Root.transform.localScale = Vector3.one * slot.BaseScale;
                slot.Root.SetActive(true);
                ActiveVfxCount++;
                return true;
            }

            DroppedVfxCount++;
            return false;
        }

        /// <summary>
        /// Spawns a pooled parabolic ballistic artillery or SAM tracer arc strictly enforcing
        /// the hard active-VFX cap and distance LOD culling.
        /// </summary>
        public bool TrySpawnBallisticArc(
            Vector3 start,
            Vector3 end,
            bool isSamTrail,
            float durationSeconds = 1.4f)
        {
            if (_disposed)
            {
                return false;
            }

            Vector3 camPos = GetCameraPosition();
            Vector3 mid = (start + end) * 0.5f;
            float maxDist = Math.Max(200f, VfxLodDistanceMeters);
            if ((mid - camPos).sqrMagnitude > maxDist * maxDist)
            {
                DroppedVfxCount++;
                return false;
            }

            int cap = Math.Clamp(MaxActiveVfx, 4, _arcPool.Count);
            int totalActive = ActiveVfxCount + ActiveBallisticArcCount;
            if (totalActive >= MaxActiveVfx)
            {
                DroppedVfxCount++;
                return false;
            }

            for (int i = 0; i < cap; i++)
            {
                PooledBallisticArcSlot slot = _arcPool[i];
                if (slot.Active)
                {
                    continue;
                }

                slot.Active = true;
                slot.Start = new Vec3(start.x, start.y, start.z);
                slot.End = new Vec3(end.x, end.y, end.z);
                slot.Color = isSamTrail
                    ? new Color(0.32f, 0.94f, 1.00f, 0.95f)
                    : new Color(1.00f, 0.56f, 0.16f, 0.95f);
                slot.ApexMultiplier = isSamTrail ? 0.26f : 0.16f;
                slot.TotalSeconds = Math.Max(0.35f, durationSeconds);
                slot.RemainingSeconds = slot.TotalSeconds;
                ActiveBallisticArcCount++;
                return true;
            }

            DroppedVfxCount++;
            return false;
        }

        public void TickVfx(float deltaTime)
        {
            if (_disposed || deltaTime <= 0f)
            {
                return;
            }

            _vfxDraw?.Clear();

            int active = 0;
            for (int i = 0; i < _vfxPool.Count; i++)
            {
                PooledVfxSlot slot = _vfxPool[i];
                if (!slot.Active)
                {
                    continue;
                }

                slot.RemainingSeconds -= deltaTime;
                if (slot.RemainingSeconds <= 0f)
                {
                    slot.Active = false;
                    slot.Root.SetActive(false);
                    continue;
                }

                float progress = 1f - (slot.RemainingSeconds / slot.TotalSeconds);
                float scale = slot.IsSmoke
                    ? slot.BaseScale * (0.7f + (progress * 1.4f))
                    : slot.BaseScale * (0.45f + (Mathf.Sin(progress * Mathf.PI) * 1.25f));
                slot.Root.transform.localScale = Vector3.one * scale;

                if (slot.IsSmoke)
                {
                    slot.Root.transform.position += Vector3.up * (deltaTime * 6f);
                }
                else
                {
                    // Explosion flash cools from bright yellow-orange to deep ember
                    slot.Material.color = Color.Lerp(
                        new Color(1.00f, 0.88f, 0.36f, 1f),
                        new Color(0.92f, 0.24f, 0.08f, 1f),
                        progress);
                }

                // Draw rising smoke ring around active explosion/smoke VFX via SGModDraw.Polyline
                if (_vfxDraw != null)
                {
                    float ringRadius = slot.BaseScale * (0.65f + (progress * 1.9f));
                    float ringY = slot.OriginPos.y + 3f + (progress * (slot.IsSmoke ? 28f : 18f));
                    Vec3[] ringPts = BattlefieldVisualMath.GenerateSmokeRingPoints(
                        new Vec3(slot.OriginPos.x, ringY, slot.OriginPos.z),
                        ringRadius,
                        segments: 12);
                    Color ringCol = slot.IsSmoke
                        ? new Color(0.32f, 0.32f, 0.35f, Math.Max(0.15f, 0.80f * (1f - progress)))
                        : new Color(0.55f, 0.42f, 0.32f, Math.Max(0.15f, 0.85f * (1f - progress)));
                    _vfxDraw.Polyline(ToUnityVectors(ringPts), ringCol, 2.6f, closed: true);
                }

                active++;
            }

            ActiveVfxCount = active;

            int activeArcs = 0;
            for (int i = 0; i < _arcPool.Count; i++)
            {
                PooledBallisticArcSlot arc = _arcPool[i];
                if (!arc.Active)
                {
                    continue;
                }

                arc.RemainingSeconds -= deltaTime;
                if (arc.RemainingSeconds <= 0f)
                {
                    arc.Active = false;
                    continue;
                }

                float progress = 1f - (arc.RemainingSeconds / arc.TotalSeconds);
                if (_vfxDraw != null)
                {
                    Vec3[] tracerPts = BattlefieldVisualMath.GenerateTracerTrailPoints(
                        arc.Start,
                        arc.End,
                        headProgress01: progress,
                        tailSpan01: 0.38f,
                        segments: 6,
                        apexMultiplier: arc.ApexMultiplier);
                    _vfxDraw.Polyline(ToUnityVectors(tracerPts), arc.Color, 3.2f, closed: false);
                }

                activeArcs++;
            }

            ActiveBallisticArcCount = activeArcs;
            if (_vfxDraw != null)
            {
                _vfxDraw.visible = active > 0 || activeArcs > 0;
            }
        }

        /// <summary>
        /// Rebuilds single-draw-call SGModDraw tactical overlays and updates pooled HDRP unit meshes with LOD culling.
        /// </summary>
        public void Redraw(
            CivisWorldState world,
            ModernRosterCatalog roster,
            TacticalAuthorityRegistry tactical,
            CivisOverlayFlags overlays)
        {
            if (_disposed || _tacticalDraw == null || world == null)
            {
                return;
            }

            _tacticalDraw.Clear();
            bool anyOverlay = overlays.ShowBorders || overlays.ShowSupplyRoutes || overlays.ShowRadarRings || overlays.ShowUnits;
            _tacticalDraw.visible = anyOverlay;

            TileGrid tileGrid = world.GetTileGrid();
            float halfTile = tileGrid.TileSizeMeters * 0.48f;
            Vector3 camPos = GetCameraPosition();

            // 1. Polity borders & territory labels
            if (overlays.ShowBorders)
            {
                foreach (PolityState polity in world.Polities.Values)
                {
                    Color polityColor = ParsePolityColor(polity);
                    foreach (TileCoord tile in polity.OwnedTiles)
                    {
                        Vec3 c = tileGrid.TileToWorldCenter(tile, 0f);
                        float y0 = CsmTerrainHeightField.SampleGroundHeightMeters(c.X - halfTile, c.Z - halfTile) + 2.5f;
                        float y1 = CsmTerrainHeightField.SampleGroundHeightMeters(c.X + halfTile, c.Z - halfTile) + 2.5f;
                        float y2 = CsmTerrainHeightField.SampleGroundHeightMeters(c.X + halfTile, c.Z + halfTile) + 2.5f;
                        float y3 = CsmTerrainHeightField.SampleGroundHeightMeters(c.X - halfTile, c.Z + halfTile) + 2.5f;

                        var ring = new Vector3[]
                        {
                            new Vector3(c.X - halfTile, y0, c.Z - halfTile),
                            new Vector3(c.X + halfTile, y1, c.Z - halfTile),
                            new Vector3(c.X + halfTile, y2, c.Z + halfTile),
                            new Vector3(c.X - halfTile, y3, c.Z + halfTile)
                        };
                        _tacticalDraw.Polyline(ring, polityColor, 4.5f, closed: true);
                    }
                }
            }

            // 2. Physical on-map base sites (HQ, FOB, Airfield, NavalBase, SupplyDepot, Fort, RaiderCamp)
            if (overlays.ShowBorders || overlays.ShowSupplyRoutes || overlays.ShowRadarRings)
            {
                foreach (BaseSiteState site in world.Sites.Values)
                {
                    Vector3 pos = ResolveSiteWorldPos(site, tileGrid);
                    Color siteColor = world.Polities.TryGetValue(site.OwnerPolityId, out PolityState? owner)
                        ? ParsePolityColor(owner)
                        : Color.white;

                    if (overlays.ShowBorders)
                    {
                        float markerSize = site.Type == SiteType.MainHQ ? 26f : 16f;
                        _tacticalDraw.Marker(pos + (Vector3.up * 2f), siteColor, markerSize);
                        string tag = $"{site.Name} [{site.Type}] Sup:{site.SupplyLevelBp / 100}%";
                        _tacticalDraw.Label(pos + (Vector3.up * 18f), tag, siteColor);
                    }

                    if (overlays.ShowRadarRings &&
                        (site.Type == SiteType.Airfield || site.Type == SiteType.MainHQ || site.Type == SiteType.Fort))
                    {
                        float radius = site.Type == SiteType.Airfield ? 2600f : 1600f;
                        Color ringColor = new Color(siteColor.r, siteColor.g, siteColor.b, 0.65f);
                        _tacticalDraw.Circle(pos + (Vector3.up * 3f), radius, ringColor, 3f);
                    }
                }
            }

            // 3. Road-coupled supply & trade convoy routes
            if (overlays.ShowSupplyRoutes)
            {
                foreach (RouteEdge edge in world.Routes.Edges.Values)
                {
                    if (edge.EdgeId.EndsWith("#rev", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!world.Sites.TryGetValue(edge.FromSiteId, out BaseSiteState? fromSite) ||
                        !world.Sites.TryGetValue(edge.ToSiteId, out BaseSiteState? toSite))
                    {
                        continue;
                    }

                    Vector3 a = ResolveSiteWorldPos(fromSite, tileGrid) + (Vector3.up * 3.5f);
                    Vector3 b = ResolveSiteWorldPos(toSite, tileGrid) + (Vector3.up * 3.5f);
                    Color routeColor = edge.IsClosed
                        ? new Color(0.95f, 0.22f, 0.22f, 0.9f)
                        : (edge.IsWaterRoute
                            ? new Color(0.22f, 0.72f, 0.96f, 0.85f)
                            : new Color(0.96f, 0.82f, 0.24f, 0.85f));
                    _tacticalDraw.Line(a, b, routeColor, 3.5f);
                }

                foreach (SliceConvoyState convoy in world.Convoys.Values)
                {
                    if (convoy.Status != ConvoyStatus.InTransit &&
                        convoy.Status != ConvoyStatus.Held &&
                        convoy.Status != ConvoyStatus.Returning)
                    {
                        continue;
                    }

                    if (!world.Sites.TryGetValue(convoy.OriginSiteId, out BaseSiteState? orig) ||
                        !world.Sites.TryGetValue(convoy.DestSiteId, out BaseSiteState? dest))
                    {
                        continue;
                    }

                    Vector3 a = ResolveSiteWorldPos(orig, tileGrid);
                    Vector3 b = ResolveSiteWorldPos(dest, tileGrid);
                    float progress = convoy.Status == ConvoyStatus.Returning ? 0.25f : 0.55f;
                    Vector3 mid = Vector3.Lerp(a, b, progress) + (Vector3.up * 6f);
                    Color cCol = convoy.Status == ConvoyStatus.Held
                        ? new Color(0.98f, 0.35f, 0.20f, 1f)
                        : new Color(0.32f, 0.96f, 0.56f, 1f);
                    _tacticalDraw.Marker(mid, cCol, 12f);
                    _tacticalDraw.Label(mid + (Vector3.up * 10f), $"Convoy #{convoy.ConvoyId} ({convoy.Status})", cCol);
                }
            }

            // 4. Pooled HDRP units + SAM radar rings + active engagement arcs
            UpdatePooledUnitsAndArcs(world, roster, tactical, overlays, tileGrid, camPos);
        }

        private void UpdatePooledUnitsAndArcs(
            CivisWorldState world,
            ModernRosterCatalog roster,
            TacticalAuthorityRegistry tactical,
            CivisOverlayFlags overlays,
            TileGrid tileGrid,
            Vector3 camPos)
        {
            for (int i = 0; i < _unitPool.Count; i++)
            {
                _unitPool[i].Active = false;
                _unitPool[i].Root.SetActive(false);
            }

            ActivePooledUnitMeshes = 0;
            CulledUnitCount = 0;

            if (!overlays.ShowUnits && !overlays.ShowRadarRings)
            {
                return;
            }

            float lodSq = Math.Max(400f, UnitLodDistanceMeters);
            lodSq *= lodSq;

            int poolIndex = 0;
            var unitPositions = new Dictionary<uint, Vector3>(world.Units.Count);

            foreach (UnitGroupState unit in world.Units.Values)
            {
                Vector3 pos = ResolveUnitWorldPos(unit, world, tileGrid);
                unitPositions[unit.UnitId] = pos;

                Color unitColor = world.Polities.TryGetValue(unit.PolityId, out PolityState? owner)
                    ? ParsePolityColor(owner)
                    : new Color(0.8f, 0.8f, 0.8f, 1f);

                UnitTacticalState tac = tactical.GetOrCreate(unit.UnitId);
                RosterUnitEntry? entry = null;
                roster.TryGetUnit(tac.RosterId, out entry);

                if (overlays.ShowRadarRings && _tacticalDraw != null && entry != null && entry.RadarRadiusMeters > 0)
                {
                    Color samCol = new Color(0.25f, 0.92f, 0.95f, 0.72f);
                    _tacticalDraw.Circle(pos + (Vector3.up * 4f), entry.RadarRadiusMeters, samCol, 3f);
                }

                if (!overlays.ShowUnits)
                {
                    continue;
                }

                if (_tacticalDraw != null)
                {
                    float markerSize = tac.Authority == DirectControlAuthority.PlayerDirect ? 18f : 11f;
                    Color markerCol = tac.Authority == DirectControlAuthority.PlayerDirect
                        ? new Color(1f, 0.92f, 0.25f, 1f)
                        : unitColor;
                    _tacticalDraw.Marker(pos + (Vector3.up * 2f), markerCol, markerSize);
                }

                float distSq = (pos - camPos).sqrMagnitude;
                if (distSq > lodSq || poolIndex >= MaxPooledUnits)
                {
                    CulledUnitCount++;
                    continue;
                }

                if (poolIndex >= _unitPool.Count)
                {
                    PreallocateUnits(Math.Min(MaxPooledUnits, _unitPool.Count + 16));
                }

                PooledUnitSlot slot = _unitPool[poolIndex++];
                UnitSilhouetteKind silhouette = BattlefieldVisualMath.ResolveSilhouette(
                    unit.Class,
                    unit.Domain,
                    entry?.Category,
                    entry?.RadarRadiusMeters ?? 0);
                if (slot.CurrentSilhouette != silhouette)
                {
                    slot.MeshFilter.sharedMesh = ProceduralUnitMeshFactory.GetOrCreateMesh(silhouette);
                    slot.CurrentSilhouette = silhouette;
                }

                slot.Active = true;
                slot.Material.color = unitColor;
                slot.Root.transform.position = pos + (Vector3.up * GetUnitHalfHeight(unit.Domain));
                slot.Root.transform.localScale = GetUnitScale(silhouette);
                slot.Root.SetActive(true);
                ActivePooledUnitMeshes++;
            }

            // Active engagement arcs between units of warring polities within range
            if (overlays.ShowUnits && _tacticalDraw != null && world.Units.Count >= 2)
            {
                int arcsDrawn = 0;
                int maxArcs = Math.Min(24, MaxActiveVfx);
                foreach (UnitGroupState a in world.Units.Values)
                {
                    if (arcsDrawn >= maxArcs)
                    {
                        break;
                    }

                    if (!unitPositions.TryGetValue(a.UnitId, out Vector3 posA))
                    {
                        continue;
                    }

                    UnitTacticalState tacA = tactical.GetOrCreate(a.UnitId);
                    roster.TryGetUnit(tacA.RosterId, out RosterUnitEntry? entryA);
                    UnitSilhouetteKind silA = BattlefieldVisualMath.ResolveSilhouette(
                        a.Class,
                        a.Domain,
                        entryA?.Category,
                        entryA?.RadarRadiusMeters ?? 0);
                    bool isSamArc = silA == UnitSilhouetteKind.SamLauncher;

                    foreach (UnitGroupState b in world.Units.Values)
                    {
                        if (b.UnitId <= a.UnitId || b.PolityId == a.PolityId)
                        {
                            continue;
                        }

                        var pair = new PolityPair(a.PolityId, b.PolityId);
                        if (!world.Relations.TryGetValue(pair, out DiplomaticRelationState? rel) ||
                            rel.State != DiplomaticState.ActiveConflict)
                        {
                            continue;
                        }

                        if (!unitPositions.TryGetValue(b.UnitId, out Vector3 posB))
                        {
                            continue;
                        }

                        Color arcColor = isSamArc
                            ? new Color(0.28f, 0.92f, 1.00f, 0.92f)
                            : new Color(1.00f, 0.38f, 0.16f, 0.90f);
                        DrawEngagementArc(posA, posB, arcColor, isSamArc ? 0.26f : 0.16f);
                        TrySpawnBallisticArc(posA, posB, isSamArc, durationSeconds: 1.35f);
                        arcsDrawn++;
                        if (arcsDrawn >= maxArcs)
                        {
                            break;
                        }
                    }
                }
            }
        }

        private void DrawEngagementArc(Vector3 start, Vector3 end, Color color, float apexMultiplier = 0.16f)
        {
            if (_tacticalDraw == null)
            {
                return;
            }

            Vec3[] pts = BattlefieldVisualMath.GenerateParabolicArcPoints(
                new Vec3(start.x, start.y, start.z),
                new Vec3(end.x, end.y, end.z),
                segments: 10,
                apexMultiplier: apexMultiplier);
            _tacticalDraw.Polyline(ToUnityVectors(pts), color, 2.5f, closed: false);
        }

        private static Vector3[] ToUnityVectors(Vec3[] src)
        {
            var dst = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                dst[i] = new Vector3(src[i].X, src[i].Y, src[i].Z);
            }

            return dst;
        }

        private static Vector3 ResolveSiteWorldPos(BaseSiteState site, TileGrid grid)
        {
            float x = Math.Abs(site.WorldPosition.X) > 0.01f || Math.Abs(site.WorldPosition.Z) > 0.01f
                ? site.WorldPosition.X
                : grid.TileToWorldCenter(site.Tile, 0f).X;
            float z = Math.Abs(site.WorldPosition.X) > 0.01f || Math.Abs(site.WorldPosition.Z) > 0.01f
                ? site.WorldPosition.Z
                : grid.TileToWorldCenter(site.Tile, 0f).Z;
            float y = CsmTerrainHeightField.SampleGroundHeightMeters(x, z);
            return new Vector3(x, y, z);
        }

        private static Vector3 ResolveUnitWorldPos(UnitGroupState unit, CivisWorldState world, TileGrid grid)
        {
            float x;
            float z;
            if (world.Combat != null && world.Combat.Units.TryGetValue(unit.UnitId, out CombatUnitState? combat))
            {
                x = combat.Position.XCm * 0.01f;
                z = combat.Position.YCm * 0.01f;
            }
            else if (Math.Abs(unit.WorldPosition.X) > 0.01f || Math.Abs(unit.WorldPosition.Z) > 0.01f)
            {
                x = unit.WorldPosition.X;
                z = unit.WorldPosition.Z;
            }
            else
            {
                Vec3 c = grid.TileToWorldCenter(unit.Tile, 0f);
                x = c.X;
                z = c.Z;
            }

            float y = CsmTerrainHeightField.SampleGroundHeightMeters(x, z);
            if (unit.Domain == Domain.Air)
            {
                y += 110f;
            }

            return new Vector3(x, y, z);
        }

        private static float GetUnitHalfHeight(Domain domain)
        {
            return domain == Domain.Air ? 2.5f : 3.2f;
        }

        private static Vector3 GetUnitScale(UnitSilhouetteKind silhouette)
        {
            switch (silhouette)
            {
                case UnitSilhouetteKind.Tank: return new Vector3(8.5f, 5.2f, 12.5f);
                case UnitSilhouetteKind.SamLauncher: return new Vector3(7.5f, 7.2f, 14.0f);
                case UnitSilhouetteKind.AircraftDrone: return new Vector3(14.0f, 4.0f, 16.0f);
                case UnitSilhouetteKind.NavalCraft: return new Vector3(12.0f, 7.0f, 26.0f);
                default: return new Vector3(7.0f, 5.0f, 10.0f);
            }
        }

        private static Color ParsePolityColor(PolityState polity)
        {
            if (polity.Type == PolityType.Player)
            {
                return new Color(0.22f, 0.72f, 0.96f, 0.95f);
            }

            if (polity.Type == PolityType.Raider)
            {
                return new Color(0.92f, 0.24f, 0.24f, 0.95f);
            }

            if (!string.IsNullOrEmpty(polity.ColorHex) && ColorUtility.TryParseHtmlString(polity.ColorHex, out Color parsed))
            {
                parsed.a = 0.95f;
                return parsed;
            }

            Color[] palette = new Color[]
            {
                new Color(0.28f, 0.84f, 0.54f, 0.95f),
                new Color(0.92f, 0.70f, 0.22f, 0.95f),
                new Color(0.76f, 0.46f, 0.94f, 0.95f),
                new Color(0.94f, 0.48f, 0.34f, 0.95f)
            };
            return palette[(int)(polity.PolityId % (uint)palette.Length)];
        }

        private static Vector3 GetCameraPosition()
        {
            try
            {
                if (Raycaster.mainCamera != null)
                {
                    return Raycaster.mainCamera.transform.position;
                }

                if (Camera.main != null)
                {
                    return Camera.main.transform.position;
                }
            }
            catch
            {
                // Ignore if camera is unavailable during transition.
            }

            return Vector3.zero;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_tacticalDraw != null)
            {
                _tacticalDraw.Dispose();
                _tacticalDraw = null;
            }

            if (_vfxDraw != null)
            {
                _vfxDraw.Dispose();
                _vfxDraw = null;
            }

            if (_poolRoot != null)
            {
                UnityEngine.Object.Destroy(_poolRoot);
                _poolRoot = null;
            }

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    UnityEngine.Object.Destroy(_ownedMaterials[i]);
                }
            }

            _ownedMaterials.Clear();
            _unitPool.Clear();
            _vfxPool.Clear();
            _arcPool.Clear();
            ProceduralUnitMeshFactory.DisposeCachedMeshes();
            ActivePooledUnitMeshes = 0;
            ActiveVfxCount = 0;
            ActiveBallisticArcCount = 0;
        }
    }
}
