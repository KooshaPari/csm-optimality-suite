using System;
using System.Collections.Generic;
using Csm.Optimality.Core.AntHill;
using Csm.Optimality.Core.Logistics;
using Csm.Optimality.Shared;
using UnityEngine;

namespace Csm.RealEconomy.Mod
{
    internal enum VehicleSilhouetteKind
    {
        FreightTruck = 0,
        CommuterSedan = 1,
        ServiceBus = 2
    }

    /// <summary>
    /// Procedural low-poly 3D vehicle mesh silhouettes (cab+trailer truck, sedan, service bus)
    /// + pooled HDRP-safe cloned-material renderer + multi-layer SGModDraw overlays:
    /// Resource Deposits, Supply Routes, Selected Agent Glowing A* Path, and Shortage Markers.
    /// </summary>
    internal sealed class PooledLogisticsRenderer : IDisposable
    {
        public const int MaxPooledVehicles = 160;
        public const float DefaultLodDistanceMeters = 3000f;

        private sealed class PooledVehicleSlot
        {
            public GameObject Root = null!;
            public MeshFilter MeshFilter = null!;
            public MeshRenderer Renderer = null!;
            public Material Material = null!;
            public VehicleSilhouetteKind Kind = VehicleSilhouetteKind.FreightTruck;
            public bool Active;
        }

        private readonly Dictionary<VehicleSilhouetteKind, Mesh> _meshCache =
            new Dictionary<VehicleSilhouetteKind, Mesh>();
        private readonly List<PooledVehicleSlot> _pool = new List<PooledVehicleSlot>();
        private readonly List<Material> _ownedMaterials = new List<Material>();

        private GameObject? _poolRoot;
        private SGModDraw? _depositDraw;
        private SGModDraw? _routeAndShortageDraw;
        private SGModDraw? _selectionDraw;
        private bool _disposed;

        public int ActiveVehicleMeshes { get; private set; }
        public int CulledVehicleMeshes { get; private set; }

        public PooledLogisticsRenderer()
        {
            _depositDraw = new SGModDraw { visible = false };
            _routeAndShortageDraw = new SGModDraw { visible = false };
            _selectionDraw = new SGModDraw { visible = false };
            _poolRoot = new GameObject("CsmRealEconomyVehiclePool");
            EnsurePoolCapacity(48);
        }

        public void UpdateFrame(
            AntHillAgentEngine agents,
            SplineRoadGraph graph,
            int selectedAgentId,
            int selectedLotId,
            AnnoWrProductionEngine production,
            bool render3DMeshes,
            bool showSelectedPath)
        {
            if (_disposed)
            {
                return;
            }

            UpdatePooledVehicles(agents, selectedAgentId, render3DMeshes);
            RedrawSelectionOverlay(agents, graph, production, selectedAgentId, selectedLotId, showSelectedPath);
        }

        public void RedrawDeposits(ResourceDepositGrid? deposits, bool showDeposits)
        {
            if (_disposed || _depositDraw == null)
            {
                return;
            }

            _depositDraw.Clear();
            _depositDraw.visible = showDeposits && deposits != null;
            if (!_depositDraw.visible || deposits == null)
            {
                return;
            }

            IReadOnlyList<ResourceDepositHotspot> spots = deposits.GetHotspots(minRichnessBp: 4200);
            int cap = Math.Min(spots.Count, 36);
            for (int i = 0; i < cap; i++)
            {
                ResourceDepositHotspot h = spots[i];
                float y = ModUiHelpers.SampleTerrainY(h.WorldX, h.WorldZ) + 2.5f;
                var center = new Vector3(h.WorldX, y, h.WorldZ);
                Color col = GetResourceColor(h.Resource);
                float radius = Mathf.Clamp(h.RadiusMeters * 0.45f, 35f, 220f);
                _depositDraw.Circle(center, radius, col, 2.8f);
                _depositDraw.Marker(center, col, 7f);
                _depositDraw.Label(
                    center + new Vector3(0f, 8f, 0f),
                    $"{GetShortResourceName(h.Resource)} ({h.PeakRichnessBp / 100}%)",
                    col);
            }
        }

        public void RedrawRoutesAndShortages(
            AnnoWrProductionEngine production,
            AntHillAgentEngine agents,
            SplineRoadGraph graph,
            bool showRoutes,
            bool showShortages)
        {
            if (_disposed || _routeAndShortageDraw == null)
            {
                return;
            }

            _routeAndShortageDraw.Clear();
            _routeAndShortageDraw.visible = showRoutes || showShortages;
            if (!_routeAndShortageDraw.visible)
            {
                return;
            }

            if (showRoutes)
            {
                IReadOnlyList<FreightTruck> trucks = agents.FreightTrucks;
                int routeCap = Math.Min(trucks.Count, 24);
                for (int i = 0; i < routeCap; i++)
                {
                    FreightTruck t = trucks[i];
                    if (!t.IsActive) continue;

                    Color routeCol = t.IsDelayed
                        ? new Color(0.98f, 0.34f, 0.16f, 0.85f)
                        : t.IsImportFromCustoms
                            ? new Color(0.28f, 0.78f, 0.96f, 0.85f)
                            : t.IsExportToCustoms
                                ? new Color(0.24f, 0.90f, 0.56f, 0.85f)
                                : new Color(0.96f, 0.74f, 0.22f, 0.85f);

                    IReadOnlyList<Vec3F> waypoints = graph.ExtractWaypoints(t.EdgeIds);
                    if (waypoints.Count >= 2)
                    {
                        var pts = new List<Vector3>(waypoints.Count);
                        for (int p = 0; p < waypoints.Count; p++)
                        {
                            pts.Add(ToElevatedWorldPos(waypoints[p], 1.8f));
                        }

                        _routeAndShortageDraw.Polyline(pts, routeCol, 2.6f, closed: false);
                    }
                    else if (production.TryGetFacility(t.OriginLotId, out FacilityNode? o) && o != null &&
                             production.TryGetFacility(t.DestinationLotId, out FacilityNode? d) && d != null)
                    {
                        Vector3 p0 = new Vector3(o.WorldX, ModUiHelpers.SampleTerrainY(o.WorldX, o.WorldZ) + 2f, o.WorldZ);
                        Vector3 p1 = new Vector3(d.WorldX, ModUiHelpers.SampleTerrainY(d.WorldX, d.WorldZ) + 2f, d.WorldZ);
                        _routeAndShortageDraw.Line(p0, p1, routeCol, 2.5f);
                    }
                }
            }

            if (showShortages)
            {
                Color red = new Color(1.0f, 0.20f, 0.20f, 1f);
                int markerCount = 0;
                foreach (FacilityNode f in production.Facilities.Values)
                {
                    if (!f.PrimaryMissingGood.HasValue || markerCount >= 32)
                    {
                        continue;
                    }

                    if (f.Role != FacilityRole.ResidentialConsumer &&
                        f.Role != FacilityRole.MarketCommercial &&
                        f.Role != FacilityRole.Factory &&
                        f.Role != FacilityRole.Refinery &&
                        f.Role != FacilityRole.ConstructionSite)
                    {
                        continue;
                    }

                    if (f.NeedSatisfactionBp >= 8800 && f.Role == FacilityRole.ResidentialConsumer)
                    {
                        continue;
                    }

                    float y = ModUiHelpers.SampleTerrainY(f.WorldX, f.WorldZ) + 4f;
                    var pos = new Vector3(f.WorldX, y, f.WorldZ);
                    _routeAndShortageDraw.Circle(pos, 14f, red, 3.0f);
                    _routeAndShortageDraw.Marker(pos + new Vector3(0f, 4f, 0f), red, 8f);
                    string goodName = LogisticsCatalog.GetSpec(f.PrimaryMissingGood.Value).DisplayName;
                    _routeAndShortageDraw.Label(pos + new Vector3(0f, 11f, 0f), $"NEED: {goodName}", red);
                    markerCount++;
                }
            }
        }

        private void RedrawSelectionOverlay(
            AntHillAgentEngine agents,
            SplineRoadGraph graph,
            AnnoWrProductionEngine production,
            int selectedAgentId,
            int selectedLotId,
            bool showSelectedPath)
        {
            if (_selectionDraw == null)
            {
                return;
            }

            _selectionDraw.Clear();
            if (!showSelectedPath || (selectedAgentId <= 0 && selectedLotId == -1))
            {
                _selectionDraw.visible = false;
                return;
            }

            bool drewAny = false;
            if (selectedAgentId > 0)
            {
                AgentInspectionReport? report = agents.InspectAgent(selectedAgentId, graph);
                if (report != null)
                {
                    drewAny = true;
                    Color glow = report.IsDelayed
                        ? new Color(1.0f, 0.35f, 0.12f, 1f)
                        : new Color(0.18f, 0.98f, 0.92f, 1f);

                    if (report.ActivePathWaypoints.Count >= 2)
                    {
                        var pts = new List<Vector3>(report.ActivePathWaypoints.Count);
                        for (int i = 0; i < report.ActivePathWaypoints.Count; i++)
                        {
                            pts.Add(ToElevatedWorldPos(report.ActivePathWaypoints[i], 2.8f));
                        }

                        _selectionDraw.Polyline(pts, glow, 5.2f, closed: false);
                    }

                    Vector3 agentPos = ToElevatedWorldPos(report.WorldPosition, 2.5f);
                    _selectionDraw.Circle(agentPos, 10f, glow, 3.5f);
                    _selectionDraw.Marker(agentPos + new Vector3(0f, 5f, 0f), glow, 9f);
                    _selectionDraw.Label(
                        agentPos + new Vector3(0f, 12f, 0f),
                        $"{report.Title}\n{report.CargoOrScheduleSummary}",
                        glow);
                }
            }

            if (selectedLotId != -1 && production.TryGetFacility(selectedLotId, out FacilityNode? lot) && lot != null)
            {
                drewAny = true;
                Color gold = new Color(1.0f, 0.85f, 0.22f, 1f);
                float y = ModUiHelpers.SampleTerrainY(lot.WorldX, lot.WorldZ) + 2.5f;
                var pos = new Vector3(lot.WorldX, y, lot.WorldZ);
                _selectionDraw.Circle(pos, 18f, gold, 3.2f);
                _selectionDraw.Label(pos + new Vector3(0f, 10f, 0f), $"{lot.Label} [{lot.Role}]", gold);
            }

            _selectionDraw.visible = drewAny;
        }

        private void UpdatePooledVehicles(
            AntHillAgentEngine agents,
            int selectedAgentId,
            bool render3DMeshes)
        {
            if (!render3DMeshes || _poolRoot == null)
            {
                DeactivateRange(0);
                ActiveVehicleMeshes = 0;
                CulledVehicleMeshes = 0;
                return;
            }

            Vector3 camPos = GetCameraPosition();
            bool hasCam = camPos.sqrMagnitude > 0.01f;
            float maxDistSq = DefaultLodDistanceMeters * DefaultLodDistanceMeters;

            int desiredCount = agents.FreightTrucks.Count + agents.ServiceDispatches.Count + agents.ActiveCommuterTransitCount;
            if (desiredCount > _pool.Count && _pool.Count < MaxPooledVehicles)
            {
                EnsurePoolCapacity(Math.Min(MaxPooledVehicles, desiredCount));
            }

            int cursor = 0;
            int culled = 0;

            // 1. Freight Trucks
            IReadOnlyList<FreightTruck> trucks = agents.FreightTrucks;
            for (int i = 0; i < trucks.Count && cursor < _pool.Count; i++)
            {
                FreightTruck t = trucks[i];
                if (!t.IsActive) continue;

                Vector3 wp = ToVehicleWorldPos(t.Position, 0.55f);
                if (hasCam && (wp - camPos).sqrMagnitude > maxDistSq)
                {
                    culled++;
                    continue;
                }

                Color col = t.AgentId == selectedAgentId
                    ? new Color(0.18f, 0.98f, 0.92f, 1f)
                    : t.IsDelayed
                        ? new Color(0.95f, 0.26f, 0.16f, 1f)
                        : t.IsImportFromCustoms
                            ? new Color(0.24f, 0.72f, 0.95f, 1f)
                            : t.IsExportToCustoms
                                ? new Color(0.22f, 0.86f, 0.48f, 1f)
                                : new Color(0.95f, 0.66f, 0.16f, 1f);

                PlaceSlot(_pool[cursor++], VehicleSilhouetteKind.FreightTruck, wp, t.Forward, new Vector3(2.8f, 3.1f, 7.6f), col);
            }

            // 2. Service Dispatches / Guest Worker Buses
            IReadOnlyList<ServiceDispatch> services = agents.ServiceDispatches;
            for (int i = 0; i < services.Count && cursor < _pool.Count; i++)
            {
                ServiceDispatch s = services[i];
                if (!s.IsActive) continue;

                Vector3 wp = ToVehicleWorldPos(s.Position, 0.55f);
                if (hasCam && (wp - camPos).sqrMagnitude > maxDistSq)
                {
                    culled++;
                    continue;
                }

                Color col = s.AgentId == selectedAgentId
                    ? new Color(0.18f, 0.98f, 0.92f, 1f)
                    : s.Kind == ServiceDispatchKind.GuestWorkerBus
                        ? new Color(0.96f, 0.86f, 0.24f, 1f)
                        : new Color(0.94f, 0.94f, 0.98f, 1f);

                PlaceSlot(_pool[cursor++], VehicleSilhouetteKind.ServiceBus, wp, s.Forward, new Vector3(2.7f, 3.0f, 8.8f), col);
            }

            // 3. Active 24h Commuters
            IReadOnlyList<PersistentCommuter> commuters = agents.Commuters;
            for (int i = 0; i < commuters.Count && cursor < _pool.Count; i++)
            {
                PersistentCommuter c = commuters[i];
                if (!c.IsInTransit) continue;

                Vector3 wp = ToVehicleWorldPos(c.Position, 0.45f);
                if (hasCam && (wp - camPos).sqrMagnitude > maxDistSq)
                {
                    culled++;
                    continue;
                }

                Color col = c.AgentId == selectedAgentId
                    ? new Color(0.18f, 0.98f, 0.92f, 1f)
                    : c.Tier == ResidentialTier.UpperClass
                        ? new Color(0.66f, 0.54f, 0.96f, 1f)
                        : c.Tier == ResidentialTier.MidClass
                            ? new Color(0.32f, 0.82f, 0.74f, 1f)
                            : new Color(0.62f, 0.74f, 0.86f, 1f);

                PlaceSlot(_pool[cursor++], VehicleSilhouetteKind.CommuterSedan, wp, c.Forward, new Vector3(2.1f, 1.7f, 4.6f), col);
            }

            DeactivateRange(cursor);
            ActiveVehicleMeshes = cursor;
            CulledVehicleMeshes = culled;
        }

        private void PlaceSlot(
            PooledVehicleSlot slot,
            VehicleSilhouetteKind kind,
            Vector3 worldPos,
            Vec3F forward,
            Vector3 scale,
            Color color)
        {
            if (slot.Kind != kind)
            {
                slot.Kind = kind;
                slot.MeshFilter.sharedMesh = GetOrCreateMesh(kind);
            }

            slot.Root.transform.position = worldPos;
            Vector3 fwd = new Vector3(forward.X, 0f, forward.Z);
            if (fwd.sqrMagnitude > 0.0001f)
            {
                slot.Root.transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            }

            slot.Root.transform.localScale = scale;
            SetMaterialColor(slot.Material, color);

            if (!slot.Active)
            {
                slot.Active = true;
                slot.Root.SetActive(true);
            }
        }

        private void DeactivateRange(int startIndex)
        {
            for (int i = startIndex; i < _pool.Count; i++)
            {
                if (_pool[i].Active)
                {
                    _pool[i].Active = false;
                    _pool[i].Root.SetActive(false);
                }
            }
        }

        private void EnsurePoolCapacity(int targetCount)
        {
            if (_poolRoot == null) return;
            int capped = Math.Min(targetCount, MaxPooledVehicles);
            while (_pool.Count < capped)
            {
                var go = new GameObject("LogisticsVehicle_" + _pool.Count);
                go.transform.SetParent(_poolRoot.transform, false);

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = GetOrCreateMesh(VehicleSilhouetteKind.FreightTruck);

                MeshRenderer rend = go.AddComponent<MeshRenderer>();
                Material mat = CreateHdrpSafeMaterial(new Color(0.95f, 0.66f, 0.16f, 1f));
                rend.sharedMaterial = mat;
                go.SetActive(false);

                _pool.Add(new PooledVehicleSlot
                {
                    Root = go,
                    MeshFilter = mf,
                    Renderer = rend,
                    Material = mat,
                    Kind = VehicleSilhouetteKind.FreightTruck,
                    Active = false
                });
            }
        }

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
                    Shader? fallback = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
                    mat = new Material(fallback);
                }
            }
            catch
            {
                Shader? fallback = Shader.Find("Sprites/Default");
                mat = new Material(fallback);
            }

            SetMaterialColor(mat, initialColor);
            _ownedMaterials.Add(mat);
            return mat;
        }

        private static void SetMaterialColor(Material mat, Color color)
        {
            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
        }

        private Mesh GetOrCreateMesh(VehicleSilhouetteKind kind)
        {
            if (_meshCache.TryGetValue(kind, out Mesh? existing) && existing != null)
            {
                return existing;
            }

            var b = new SimpleMeshBuilder();
            switch (kind)
            {
                case VehicleSilhouetteKind.FreightTruck:
                    // Chassis + rear cargo container + forward cab + hood
                    b.AddBox(new Vector3(0f, -0.18f, -0.02f), new Vector3(0.84f, 0.20f, 0.94f));
                    b.AddBox(new Vector3(0f, 0.18f, -0.14f), new Vector3(0.88f, 0.54f, 0.64f));
                    b.AddBox(new Vector3(0f, 0.08f, 0.30f), new Vector3(0.78f, 0.42f, 0.24f));
                    b.AddBox(new Vector3(0f, -0.02f, 0.44f), new Vector3(0.72f, 0.24f, 0.14f));
                    break;

                case VehicleSilhouetteKind.ServiceBus:
                    // Long coach body + roof AC/beacon module
                    b.AddBox(new Vector3(0f, 0.04f, 0f), new Vector3(0.84f, 0.56f, 0.94f));
                    b.AddBox(new Vector3(0f, 0.36f, 0.10f), new Vector3(0.50f, 0.12f, 0.42f));
                    break;

                default: // CommuterSedan
                    b.AddBox(new Vector3(0f, -0.10f, 0f), new Vector3(0.82f, 0.28f, 0.92f));
                    b.AddBox(new Vector3(0f, 0.16f, -0.04f), new Vector3(0.68f, 0.26f, 0.48f));
                    break;
            }

            Mesh mesh = b.ToMesh("CsmLogistics_" + kind);
            _meshCache[kind] = mesh;
            return mesh;
        }

        private static Vector3 ToElevatedWorldPos(Vec3F v, float offsetY)
        {
            float terrainY = ModUiHelpers.SampleTerrainY(v.X, v.Z);
            float y = Math.Max(v.Y, terrainY) + offsetY;
            return new Vector3(v.X, y, v.Z);
        }

        private static Vector3 ToVehicleWorldPos(Vec3F v, float offsetY)
        {
            float terrainY = ModUiHelpers.SampleTerrainY(v.X, v.Z);
            float y = (v.Y > 0.05f ? v.Y : terrainY) + offsetY;
            return new Vector3(v.X, y, v.Z);
        }

        private static Vector3 GetCameraPosition()
        {
            try
            {
                if (Raycaster.mainCamera != null)
                {
                    return Raycaster.mainCamera.transform.position;
                }
            }
            catch
            {
                // Ignore if camera is unavailable
            }

            return Vector3.zero;
        }

        private static Color GetResourceColor(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return new Color(0.45f, 0.88f, 0.26f, 0.95f);
                case NaturalResourceType.TimberForest: return new Color(0.14f, 0.62f, 0.28f, 0.95f);
                case NaturalResourceType.CoalSeam: return new Color(0.48f, 0.48f, 0.54f, 0.95f);
                case NaturalResourceType.IronOre: return new Color(0.88f, 0.50f, 0.22f, 0.95f);
                case NaturalResourceType.CrudeOil: return new Color(0.76f, 0.34f, 0.88f, 0.95f);
                case NaturalResourceType.StoneAggregate: return new Color(0.84f, 0.80f, 0.66f, 0.95f);
                default: return Color.white;
            }
        }

        private static string GetShortResourceName(NaturalResourceType resource)
        {
            switch (resource)
            {
                case NaturalResourceType.FertileSoil: return "Fertile Soil";
                case NaturalResourceType.TimberForest: return "Timber";
                case NaturalResourceType.CoalSeam: return "Coal";
                case NaturalResourceType.IronOre: return "Iron Ore";
                case NaturalResourceType.CrudeOil: return "Crude Oil";
                case NaturalResourceType.StoneAggregate: return "Stone";
                default: return resource.ToString();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_depositDraw != null) { _depositDraw.Clear(); _depositDraw.Dispose(); _depositDraw = null; }
            if (_routeAndShortageDraw != null) { _routeAndShortageDraw.Clear(); _routeAndShortageDraw.Dispose(); _routeAndShortageDraw = null; }
            if (_selectionDraw != null) { _selectionDraw.Clear(); _selectionDraw.Dispose(); _selectionDraw = null; }

            if (_poolRoot != null)
            {
                UnityEngine.Object.Destroy(_poolRoot);
                _poolRoot = null;
            }
            _pool.Clear();

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) UnityEngine.Object.Destroy(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();

            foreach (Mesh m in _meshCache.Values)
            {
                if (m != null) UnityEngine.Object.Destroy(m);
            }
            _meshCache.Clear();
        }

        private sealed class SimpleMeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>(128);
            private readonly List<int> _tris = new List<int>(192);

            public void AddBox(Vector3 center, Vector3 size)
            {
                Vector3 h = size * 0.5f;
                Vector3 p0 = center + new Vector3(-h.x, -h.y, -h.z);
                Vector3 p1 = center + new Vector3(h.x, -h.y, -h.z);
                Vector3 p2 = center + new Vector3(h.x, -h.y, h.z);
                Vector3 p3 = center + new Vector3(-h.x, -h.y, h.z);
                Vector3 p4 = center + new Vector3(-h.x, h.y, -h.z);
                Vector3 p5 = center + new Vector3(h.x, h.y, -h.z);
                Vector3 p6 = center + new Vector3(h.x, h.y, h.z);
                Vector3 p7 = center + new Vector3(-h.x, h.y, h.z);

                AddQuad(p4, p5, p6, p7); // top
                AddQuad(p3, p2, p1, p0); // bottom
                AddQuad(p3, p7, p6, p2); // +Z front
                AddQuad(p1, p5, p4, p0); // -Z back
                AddQuad(p2, p6, p5, p1); // +X right
                AddQuad(p0, p4, p7, p3); // -X left
            }

            private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
                _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2);
                _tris.Add(i); _tris.Add(i + 2); _tris.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetTriangles(_tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
