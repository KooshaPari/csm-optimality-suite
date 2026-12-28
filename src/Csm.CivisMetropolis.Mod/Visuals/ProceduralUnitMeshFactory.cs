using System;
using System.Collections.Generic;
using UnityEngine;

namespace Csm.CivisMetropolis.Mod.Visuals
{
    /// <summary>
    /// Generates 5 distinct, crisp low-poly Unity Mesh silhouettes purely in code (zero external assets).
    /// All meshes are normalized roughly to [-0.5..+0.5] in local space facing +Z so PooledBattlefieldRenderer
    /// can scale and tint them cleanly with cloned HDRP-safe materials.
    /// </summary>
    internal static class ProceduralUnitMeshFactory
    {
        private static readonly Dictionary<UnitSilhouetteKind, Mesh> CachedMeshes =
            new Dictionary<UnitSilhouetteKind, Mesh>();

        public static Mesh GetOrCreateMesh(UnitSilhouetteKind kind)
        {
            if (CachedMeshes.TryGetValue(kind, out Mesh? existing) && existing != null)
            {
                return existing;
            }

            Mesh created = BuildMesh(kind);
            CachedMeshes[kind] = created;
            return created;
        }

        public static void DisposeCachedMeshes()
        {
            foreach (Mesh mesh in CachedMeshes.Values)
            {
                if (mesh != null)
                {
                    UnityEngine.Object.Destroy(mesh);
                }
            }

            CachedMeshes.Clear();
        }

        private static Mesh BuildMesh(UnitSilhouetteKind kind)
        {
            var builder = new LowPolyMeshBuilder();
            switch (kind)
            {
                case UnitSilhouetteKind.Tank:
                    BuildTank(builder);
                    break;
                case UnitSilhouetteKind.IfvApc:
                    BuildIfvApc(builder);
                    break;
                case UnitSilhouetteKind.SamLauncher:
                    BuildSamLauncher(builder);
                    break;
                case UnitSilhouetteKind.AircraftDrone:
                    BuildAircraftDrone(builder);
                    break;
                case UnitSilhouetteKind.NavalCraft:
                    BuildNavalCraft(builder);
                    break;
                default:
                    BuildIfvApc(builder);
                    break;
            }

            return builder.ToMesh("CivisSilhouette_" + kind);
        }

        /// <summary>
        /// 1. Tank: sloped hull + track sponsons + chamfered turret + forward cannon barrel.
        /// </summary>
        private static void BuildTank(LowPolyMeshBuilder b)
        {
            // Left & right track sponsons
            b.AddBox(new Vector3(-0.38f, -0.28f, 0.0f), new Vector3(0.20f, 0.24f, 0.94f));
            b.AddBox(new Vector3(0.38f, -0.28f, 0.0f), new Vector3(0.20f, 0.24f, 0.94f));

            // Sloped main hull (tapered front glacis)
            b.AddTaperedBox(
                center: new Vector3(0.0f, -0.14f, -0.02f),
                bottomSize: new Vector3(0.76f, 0.28f, 0.92f),
                topScaleX: 0.86f,
                topScaleZ: 0.78f);

            // Chamfered turret
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.14f, -0.04f),
                bottomSize: new Vector3(0.56f, 0.28f, 0.54f),
                topScaleX: 0.76f,
                topScaleZ: 0.72f);

            // Commander cupola
            b.AddBox(new Vector3(-0.10f, 0.31f, -0.10f), new Vector3(0.14f, 0.08f, 0.14f));

            // Main cannon barrel extending forward along +Z
            b.AddBox(new Vector3(0.0f, 0.15f, 0.46f), new Vector3(0.08f, 0.08f, 0.68f));
        }

        /// <summary>
        /// 2. IFV / APC: armored box hull with sloped nose + compact autocannon turret.
        /// </summary>
        private static void BuildIfvApc(LowPolyMeshBuilder b)
        {
            // Lower armored chassis + wheel skirts
            b.AddBox(new Vector3(0.0f, -0.26f, 0.0f), new Vector3(0.78f, 0.24f, 0.94f));

            // Armored troop compartment box hull
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.02f, -0.04f),
                bottomSize: new Vector3(0.76f, 0.34f, 0.88f),
                topScaleX: 0.88f,
                topScaleZ: 0.86f);

            // Compact offset autocannon turret
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.27f, 0.08f),
                bottomSize: new Vector3(0.36f, 0.18f, 0.36f),
                topScaleX: 0.78f,
                topScaleZ: 0.78f);

            // Autocannon barrel
            b.AddBox(new Vector3(0.0f, 0.28f, 0.40f), new Vector3(0.05f, 0.05f, 0.42f));
        }

        /// <summary>
        /// 3. SAM Launcher: heavy truck cab + flatbed chassis + angled quad missile canisters.
        /// </summary>
        private static void BuildSamLauncher(LowPolyMeshBuilder b)
        {
            // Truck flatbed chassis
            b.AddBox(new Vector3(0.0f, -0.28f, 0.0f), new Vector3(0.70f, 0.20f, 0.98f));

            // Forward armored truck cab (+Z)
            b.AddTaperedBox(
                center: new Vector3(0.0f, -0.04f, 0.32f),
                bottomSize: new Vector3(0.64f, 0.32f, 0.32f),
                topScaleX: 0.90f,
                topScaleZ: 0.84f);

            // Turntable pedestal on rear bed
            b.AddBox(new Vector3(0.0f, -0.10f, -0.18f), new Vector3(0.52f, 0.16f, 0.42f));

            // Quad angled missile canisters elevated at ~38 degrees
            Quaternion launchTilt = Quaternion.Euler(-38f, 0f, 0f);
            Vector3 canisterSize = new Vector3(0.13f, 0.13f, 0.68f);
            float[] xOffsets = new float[] { -0.22f, -0.075f, 0.075f, 0.22f };
            for (int i = 0; i < xOffsets.Length; i++)
            {
                b.AddOrientedBox(new Vector3(xOffsets[i], 0.22f, -0.14f), canisterSize, launchTilt);
            }
        }

        /// <summary>
        /// 4. Aircraft / Drone: sleek fuselage + swept wings + tailplane &amp; vertical stabilizer.
        /// </summary>
        private static void BuildAircraftDrone(LowPolyMeshBuilder b)
        {
            // Central fuselage
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.0f, 0.0f),
                bottomSize: new Vector3(0.20f, 0.16f, 0.96f),
                topScaleX: 0.72f,
                topScaleZ: 0.86f);

            // Pointed nose cone (+Z)
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.0f, 0.54f),
                bottomSize: new Vector3(0.16f, 0.12f, 0.24f),
                topScaleX: 0.28f,
                topScaleZ: 0.30f);

            // Swept main wings (left & right)
            b.AddOrientedBox(new Vector3(-0.34f, -0.02f, -0.04f), new Vector3(0.56f, 0.05f, 0.28f), Quaternion.Euler(0f, 22f, 0f));
            b.AddOrientedBox(new Vector3(0.34f, -0.02f, -0.04f), new Vector3(0.56f, 0.05f, 0.28f), Quaternion.Euler(0f, -22f, 0f));

            // Horizontal tailplane
            b.AddBox(new Vector3(0.0f, 0.02f, -0.42f), new Vector3(0.46f, 0.04f, 0.16f));

            // Vertical tail stabilizer
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.16f, -0.40f),
                bottomSize: new Vector3(0.05f, 0.24f, 0.22f),
                topScaleX: 0.65f,
                topScaleZ: 0.55f);
        }

        /// <summary>
        /// 5. Naval Craft: pointed bow hull + flat deck + stepped superstructure bridge + radar mast.
        /// </summary>
        private static void BuildNavalCraft(LowPolyMeshBuilder b)
        {
            // Main hull body
            b.AddTaperedBox(
                center: new Vector3(0.0f, -0.18f, -0.06f),
                bottomSize: new Vector3(0.54f, 0.26f, 0.84f),
                topScaleX: 1.08f,
                topScaleZ: 1.0f);

            // Pointed bow (+Z)
            b.AddWedgeBow(
                center: new Vector3(0.0f, -0.18f, 0.48f),
                width: 0.56f,
                height: 0.26f,
                length: 0.28f);

            // Stepped superstructure deckhouse
            b.AddTaperedBox(
                center: new Vector3(0.0f, 0.08f, -0.04f),
                bottomSize: new Vector3(0.38f, 0.26f, 0.44f),
                topScaleX: 0.82f,
                topScaleZ: 0.78f);

            // Bridge tower + radar mast
            b.AddBox(new Vector3(0.0f, 0.27f, 0.02f), new Vector3(0.24f, 0.14f, 0.18f));
            b.AddBox(new Vector3(0.0f, 0.42f, -0.02f), new Vector3(0.05f, 0.20f, 0.05f));
        }

        private sealed class LowPolyMeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>(128);
            private readonly List<int> _tris = new List<int>(192);

            public void AddBox(Vector3 center, Vector3 size)
            {
                AddOrientedBox(center, size, Quaternion.identity);
            }

            public void AddOrientedBox(Vector3 center, Vector3 size, Quaternion rotation)
            {
                Vector3 h = size * 0.5f;
                Vector3[] corners = new Vector3[8]
                {
                    center + (rotation * new Vector3(-h.x, -h.y, -h.z)),
                    center + (rotation * new Vector3( h.x, -h.y, -h.z)),
                    center + (rotation * new Vector3( h.x, -h.y,  h.z)),
                    center + (rotation * new Vector3(-h.x, -h.y,  h.z)),
                    center + (rotation * new Vector3(-h.x,  h.y, -h.z)),
                    center + (rotation * new Vector3( h.x,  h.y, -h.z)),
                    center + (rotation * new Vector3( h.x,  h.y,  h.z)),
                    center + (rotation * new Vector3(-h.x,  h.y,  h.z))
                };

                AddHexahedron(corners);
            }

            public void AddTaperedBox(Vector3 center, Vector3 bottomSize, float topScaleX, float topScaleZ)
            {
                Vector3 hb = bottomSize * 0.5f;
                float tx = hb.x * topScaleX;
                float tz = hb.z * topScaleZ;

                Vector3[] corners = new Vector3[8]
                {
                    center + new Vector3(-hb.x, -hb.y, -hb.z),
                    center + new Vector3( hb.x, -hb.y, -hb.z),
                    center + new Vector3( hb.x, -hb.y,  hb.z),
                    center + new Vector3(-hb.x, -hb.y,  hb.z),
                    center + new Vector3(-tx,    hb.y, -tz),
                    center + new Vector3( tx,    hb.y, -tz),
                    center + new Vector3( tx,    hb.y,  tz),
                    center + new Vector3(-tx,    hb.y,  tz)
                };

                AddHexahedron(corners);
            }

            public void AddWedgeBow(Vector3 center, float width, float height, float length)
            {
                float hw = width * 0.5f;
                float hh = height * 0.5f;
                float hl = length * 0.5f;

                Vector3 bl = center + new Vector3(-hw, -hh, -hl);
                Vector3 br = center + new Vector3( hw, -hh, -hl);
                Vector3 tl = center + new Vector3(-hw,  hh, -hl);
                Vector3 tr = center + new Vector3( hw,  hh, -hl);
                Vector3 bTip = center + new Vector3(0f, -hh, hl);
                Vector3 tTip = center + new Vector3(0f,  hh, hl);

                // Top triangle
                AddTri(tl, tr, tTip);
                // Bottom triangle
                AddTri(br, bl, bTip);
                // Port side quad
                AddQuad(bl, tl, tTip, bTip);
                // Starboard side quad
                AddQuad(bTip, tTip, tr, br);
                // Rear quad
                AddQuad(br, tr, tl, bl);
            }

            private void AddHexahedron(Vector3[] c)
            {
                // Top (+Y)
                AddQuad(c[4], c[7], c[6], c[5]);
                // Bottom (-Y)
                AddQuad(c[0], c[1], c[2], c[3]);
                // Front (+Z)
                AddQuad(c[3], c[2], c[6], c[7]);
                // Back (-Z)
                AddQuad(c[1], c[0], c[4], c[5]);
                // Left (-X)
                AddQuad(c[0], c[3], c[7], c[4]);
                // Right (+X)
                AddQuad(c[2], c[1], c[5], c[6]);
            }

            private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int idx = _verts.Count;
                _verts.Add(a);
                _verts.Add(b);
                _verts.Add(c);
                _verts.Add(d);

                _tris.Add(idx);
                _tris.Add(idx + 1);
                _tris.Add(idx + 2);
                _tris.Add(idx);
                _tris.Add(idx + 2);
                _tris.Add(idx + 3);
            }

            private void AddTri(Vector3 a, Vector3 b, Vector3 c)
            {
                int idx = _verts.Count;
                _verts.Add(a);
                _verts.Add(b);
                _verts.Add(c);

                _tris.Add(idx);
                _tris.Add(idx + 1);
                _tris.Add(idx + 2);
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
