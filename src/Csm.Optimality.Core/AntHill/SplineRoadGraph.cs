using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.AntHill
{
    /// <summary>
    /// Zero-dependency 3D world position/direction vector (floats permitted strictly for spatial coordinates).
    /// </summary>
    public readonly struct Vec3F
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public Vec3F(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3F Zero => new Vec3F(0f, 0f, 0f);

        public static float Distance(Vec3F a, Vec3F b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        }

        public static float DistanceXZ(Vec3F a, Vec3F b)
        {
            float dx = a.X - b.X;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt((dx * dx) + (dz * dz));
        }

        public static Vec3F Lerp(Vec3F a, Vec3F b, float t)
        {
            float u = Math.Clamp(t, 0f, 1f);
            return new Vec3F(
                a.X + ((b.X - a.X) * u),
                a.Y + ((b.Y - a.Y) * u),
                a.Z + ((b.Z - a.Z) * u));
        }

        public static Vec3F Direction(Vec3F from, Vec3F to)
        {
            float dx = to.X - from.X;
            float dy = to.Y - from.Y;
            float dz = to.Z - from.Z;
            float len = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (len < 0.0001f)
            {
                return new Vec3F(0f, 0f, 1f);
            }

            return new Vec3F(dx / len, dy / len, dz / len);
        }
    }

    public sealed class RoadNode
    {
        public int NodeId { get; }
        public int JunctionIndex { get; }
        public Vec3F Position { get; }
        public int CongestionBp { get; internal set; }

        public RoadNode(int nodeId, int junctionIndex, Vec3F position, int congestionBp = 0)
        {
            NodeId = nodeId;
            JunctionIndex = junctionIndex;
            Position = position;
            CongestionBp = Math.Clamp(congestionBp, 0, 10000);
        }
    }

    public sealed class RoadEdge
    {
        public int EdgeId { get; }
        public int RoadSlotIndex { get; }
        public int FromNodeId { get; }
        public int ToNodeId { get; }
        public float LengthMeters { get; }
        public float SpeedLimitMps { get; }
        public int CongestionBp { get; internal set; }
        public Vec3F[] PolylinePoints { get; }

        public RoadEdge(
            int edgeId,
            int roadSlotIndex,
            int fromNodeId,
            int toNodeId,
            float lengthMeters,
            float speedLimitMps,
            Vec3F[] polylinePoints,
            int congestionBp = 0)
        {
            EdgeId = edgeId;
            RoadSlotIndex = roadSlotIndex;
            FromNodeId = fromNodeId;
            ToNodeId = toNodeId;
            LengthMeters = Math.Max(1f, lengthMeters);
            SpeedLimitMps = Math.Max(2f, speedLimitMps);
            PolylinePoints = polylinePoints != null && polylinePoints.Length >= 2
                ? polylinePoints
                : new[] { Vec3F.Zero, new Vec3F(1f, 0f, 0f) };
            CongestionBp = Math.Clamp(congestionBp, 0, 10000);
        }

        /// <summary>
        /// Effective travel speed dynamically reduced by live road congestion (down to 15% floor at 100% jam).
        /// </summary>
        public float EffectiveSpeedMps
        {
            get
            {
                // 0 bp -> 100% speed; 10_000 bp -> 15% speed (crawl in gridlock, never divide by zero).
                int factorBp = Math.Clamp(10000 - ((CongestionBp * 85) / 100), 1500, 10000);
                return Math.Max(1.2f, (SpeedLimitMps * factorBp) / 10000f);
            }
        }

        public float TravelTimeSeconds => LengthMeters / EffectiveSpeedMps;

        /// <summary>
        /// Samples exact 3D position and forward heading along the edge's spline polyline at progressBp (0..10_000).
        /// </summary>
        public void SamplePoseAtBp(int progressBp, out Vec3F position, out Vec3F forward)
        {
            int clampedBp = Math.Clamp(progressBp, 0, 10000);
            int count = PolylinePoints.Length;
            if (count == 2)
            {
                float t = clampedBp / 10000f;
                position = Vec3F.Lerp(PolylinePoints[0], PolylinePoints[1], t);
                forward = Vec3F.Direction(PolylinePoints[0], PolylinePoints[1]);
                return;
            }

            float scaled = (clampedBp / 10000f) * (count - 1);
            int seg = Math.Clamp((int)Math.Floor(scaled), 0, count - 2);
            float localT = scaled - seg;
            Vec3F a = PolylinePoints[seg];
            Vec3F b = PolylinePoints[seg + 1];
            position = Vec3F.Lerp(a, b, localT);
            forward = Vec3F.Direction(a, b);
        }
    }

    public readonly struct PathResult
    {
        public bool Found { get; }
        public int[] EdgeIds { get; }
        public int[] NodeIds { get; }
        public float TotalLengthMeters { get; }
        public float EstimatedSeconds { get; }
        public int BottleneckJunctionId { get; }
        public int BottleneckCongestionBp { get; }

        public PathResult(
            bool found,
            int[] edgeIds,
            int[] nodeIds,
            float totalLengthMeters,
            float estimatedSeconds,
            int bottleneckJunctionId,
            int bottleneckCongestionBp)
        {
            Found = found;
            EdgeIds = edgeIds ?? Array.Empty<int>();
            NodeIds = nodeIds ?? Array.Empty<int>();
            TotalLengthMeters = totalLengthMeters;
            EstimatedSeconds = estimatedSeconds;
            BottleneckJunctionId = bottleneckJunctionId;
            BottleneckCongestionBp = Math.Clamp(bottleneckCongestionBp, 0, 10000);
        }

        public static PathResult NotFound => new PathResult(false, Array.Empty<int>(), Array.Empty<int>(), 0f, 0f, -1, 0);
    }

    /// <summary>
    /// Pure zero-dependency deterministic directed road graph with congestion-aware A* pathfinder.
    /// Built directly from real CSM SGModEdit RoadSlots, JunctionSlots, and PointOn spline samples.
    /// </summary>
    public sealed class SplineRoadGraph
    {
        private readonly Dictionary<int, RoadNode> _nodes = new Dictionary<int, RoadNode>();
        private readonly Dictionary<int, RoadEdge> _edges = new Dictionary<int, RoadEdge>();
        private readonly Dictionary<int, List<int>> _outgoingEdgesByNode = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, List<int>> _edgesByRoadSlot = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, int> _nodeIdByJunction = new Dictionary<int, int>();

        private int _nextEdgeId = 1;
        private float _maxSpeedLimitMps = 25f;

        public int NodeCount => _nodes.Count;
        public int EdgeCount => _edges.Count;
        public int Revision { get; private set; }

        public IReadOnlyCollection<RoadNode> Nodes => _nodes.Values;
        public IReadOnlyCollection<RoadEdge> Edges => _edges.Values;

        public void Clear()
        {
            _nodes.Clear();
            _edges.Clear();
            _outgoingEdgesByNode.Clear();
            _edgesByRoadSlot.Clear();
            _nodeIdByJunction.Clear();
            _nextEdgeId = 1;
            _maxSpeedLimitMps = 25f;
            Revision++;
        }

        public RoadNode AddOrUpdateNode(int nodeId, int junctionIndex, Vec3F position, int congestionBp = 0)
        {
            var node = new RoadNode(nodeId, junctionIndex, position, congestionBp);
            _nodes[nodeId] = node;
            if (junctionIndex >= 0)
            {
                _nodeIdByJunction[junctionIndex] = nodeId;
            }

            if (!_outgoingEdgesByNode.ContainsKey(nodeId))
            {
                _outgoingEdgesByNode[nodeId] = new List<int>();
            }

            Revision++;
            return node;
        }

        public RoadEdge AddDirectedEdge(
            int roadSlotIndex,
            int fromNodeId,
            int toNodeId,
            float lengthMeters,
            float speedLimitMps,
            Vec3F[] polylinePoints,
            int congestionBp = 0)
        {
            if (!_nodes.ContainsKey(fromNodeId))
            {
                throw new ArgumentException($"Unknown fromNodeId {fromNodeId}.", nameof(fromNodeId));
            }

            if (!_nodes.ContainsKey(toNodeId))
            {
                throw new ArgumentException($"Unknown toNodeId {toNodeId}.", nameof(toNodeId));
            }

            int id = _nextEdgeId++;
            float clampedSpeed = Math.Max(2f, speedLimitMps);
            if (clampedSpeed > _maxSpeedLimitMps)
            {
                _maxSpeedLimitMps = clampedSpeed;
            }

            var edge = new RoadEdge(id, roadSlotIndex, fromNodeId, toNodeId, lengthMeters, clampedSpeed, polylinePoints, congestionBp);
            _edges[id] = edge;
            _outgoingEdgesByNode[fromNodeId].Add(id);

            if (!_edgesByRoadSlot.TryGetValue(roadSlotIndex, out List<int>? slotList))
            {
                slotList = new List<int>(2);
                _edgesByRoadSlot[roadSlotIndex] = slotList;
            }

            slotList.Add(id);
            Revision++;
            return edge;
        }

        public void AddBidirectionalRoad(
            int roadSlotIndex,
            int nodeA,
            int nodeB,
            float lengthMeters,
            float speedLimitMps,
            Vec3F[] polylineAToB,
            int congestionBp = 0)
        {
            Vec3F[] forward = polylineAToB != null && polylineAToB.Length >= 2
                ? polylineAToB
                : new[] { _nodes[nodeA].Position, _nodes[nodeB].Position };

            var reverse = new Vec3F[forward.Length];
            for (int i = 0; i < forward.Length; i++)
            {
                reverse[i] = forward[forward.Length - 1 - i];
            }

            AddDirectedEdge(roadSlotIndex, nodeA, nodeB, lengthMeters, speedLimitMps, forward, congestionBp);
            AddDirectedEdge(roadSlotIndex, nodeB, nodeA, lengthMeters, speedLimitMps, reverse, congestionBp);
        }

        public bool TryGetNode(int nodeId, out RoadNode? node)
        {
            return _nodes.TryGetValue(nodeId, out node);
        }

        public bool TryGetEdge(int edgeId, out RoadEdge? edge)
        {
            return _edges.TryGetValue(edgeId, out edge);
        }

        public bool TryGetNodeByJunction(int junctionIndex, out int nodeId)
        {
            return _nodeIdByJunction.TryGetValue(junctionIndex, out nodeId);
        }

        public void UpdateRoadCongestion(int roadSlotIndex, int congestionBp)
        {
            int clamped = Math.Clamp(congestionBp, 0, 10000);
            if (!_edgesByRoadSlot.TryGetValue(roadSlotIndex, out List<int>? edgeIds))
            {
                return;
            }

            for (int i = 0; i < edgeIds.Count; i++)
            {
                if (_edges.TryGetValue(edgeIds[i], out RoadEdge? edge) && edge != null)
                {
                    edge.CongestionBp = clamped;
                }
            }
        }

        public void UpdateJunctionCongestion(int junctionIndex, int congestionBp)
        {
            int clamped = Math.Clamp(congestionBp, 0, 10000);
            if (_nodeIdByJunction.TryGetValue(junctionIndex, out int nodeId) &&
                _nodes.TryGetValue(nodeId, out RoadNode? node) &&
                node != null)
            {
                node.CongestionBp = clamped;
            }
        }

        public int FindNearestNodeId(float x, float z)
        {
            int bestId = -1;
            float bestDistSq = float.PositiveInfinity;

            foreach (KeyValuePair<int, RoadNode> kv in _nodes)
            {
                RoadNode n = kv.Value;
                float dx = n.Position.X - x;
                float dz = n.Position.Z - z;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq < bestDistSq || (Math.Abs(dSq - bestDistSq) < 0.0001f && (bestId < 0 || n.NodeId < bestId)))
                {
                    bestDistSq = dSq;
                    bestId = n.NodeId;
                }
            }

            return bestId;
        }

        /// <summary>
        /// Finds the node furthest from the graph centroid (ideal for placing an automatic Border Customs gate).
        /// </summary>
        public int FindOutermostBorderNodeId()
        {
            if (_nodes.Count == 0)
            {
                return -1;
            }

            double cx = 0.0;
            double cz = 0.0;
            foreach (RoadNode n in _nodes.Values)
            {
                cx += n.Position.X;
                cz += n.Position.Z;
            }

            cx /= _nodes.Count;
            cz /= _nodes.Count;

            int bestId = -1;
            double bestDistSq = -1.0;
            foreach (RoadNode n in _nodes.Values)
            {
                double dx = n.Position.X - cx;
                double dz = n.Position.Z - cz;
                double dSq = (dx * dx) + (dz * dz);
                if (dSq > bestDistSq || (Math.Abs(dSq - bestDistSq) < 0.001 && (bestId < 0 || n.NodeId < bestId)))
                {
                    bestDistSq = dSq;
                    bestId = n.NodeId;
                }
            }

            return bestId;
        }

        /// <summary>
        /// Fast deterministic A* pathfinder minimizing congestion-weighted travel time.
        /// </summary>
        public PathResult FindPath(int startNodeId, int endNodeId)
        {
            if (!_nodes.TryGetValue(startNodeId, out RoadNode? startNode) ||
                !_nodes.TryGetValue(endNodeId, out RoadNode? endNode) ||
                startNode == null ||
                endNode == null)
            {
                return PathResult.NotFound;
            }

            if (startNodeId == endNodeId)
            {
                return new PathResult(true, Array.Empty<int>(), new[] { startNodeId }, 0f, 0f, startNode.JunctionIndex, startNode.CongestionBp);
            }

            var gScore = new Dictionary<int, float>(64) { [startNodeId] = 0f };
            var cameFromEdge = new Dictionary<int, int>(64);
            var cameFromNode = new Dictionary<int, int>(64);
            var closed = new HashSet<int>();
            var open = new MinHeap();

            float startH = EstimateHeuristicSeconds(startNode.Position, endNode.Position);
            open.Push(startNodeId, startH);

            while (open.Count > 0)
            {
                int current = open.Pop();
                if (!closed.Add(current))
                {
                    continue;
                }

                if (current == endNodeId)
                {
                    return ReconstructPath(startNodeId, endNodeId, cameFromNode, cameFromEdge);
                }

                if (!_outgoingEdgesByNode.TryGetValue(current, out List<int>? outEdges))
                {
                    continue;
                }

                float currentG = gScore[current];
                for (int i = 0; i < outEdges.Count; i++)
                {
                    int edgeId = outEdges[i];
                    RoadEdge edge = _edges[edgeId];
                    int neighbor = edge.ToNodeId;
                    if (closed.Contains(neighbor))
                    {
                        continue;
                    }

                    // Include small junction congestion delay on top of edge travel time.
                    RoadNode neighborNode = _nodes[neighbor];
                    float junctionDelaySec = (neighborNode.CongestionBp / 10000f) * 8f;
                    float tentativeG = currentG + edge.TravelTimeSeconds + junctionDelaySec;

                    if (!gScore.TryGetValue(neighbor, out float prevG) || tentativeG < prevG - 0.0001f)
                    {
                        gScore[neighbor] = tentativeG;
                        cameFromNode[neighbor] = current;
                        cameFromEdge[neighbor] = edgeId;
                        float f = tentativeG + EstimateHeuristicSeconds(neighborNode.Position, endNode.Position);
                        open.Push(neighbor, f);
                    }
                }
            }

            return PathResult.NotFound;
        }

        public IReadOnlyList<Vec3F> ExtractWaypoints(int[] edgeIds)
        {
            if (edgeIds == null || edgeIds.Length == 0)
            {
                return Array.Empty<Vec3F>();
            }

            var pts = new List<Vec3F>(edgeIds.Length * 4);
            for (int i = 0; i < edgeIds.Length; i++)
            {
                if (!_edges.TryGetValue(edgeIds[i], out RoadEdge? edge) || edge == null)
                {
                    continue;
                }

                int startIdx = (pts.Count > 0) ? 1 : 0;
                for (int p = startIdx; p < edge.PolylinePoints.Length; p++)
                {
                    pts.Add(edge.PolylinePoints[p]);
                }
            }

            return pts;
        }

        private float EstimateHeuristicSeconds(Vec3F from, Vec3F to)
        {
            return Vec3F.DistanceXZ(from, to) / Math.Max(5f, _maxSpeedLimitMps);
        }

        private PathResult ReconstructPath(
            int startNodeId,
            int endNodeId,
            Dictionary<int, int> cameFromNode,
            Dictionary<int, int> cameFromEdge)
        {
            var revEdges = new List<int>();
            var revNodes = new List<int> { endNodeId };

            int cursor = endNodeId;
            int guard = 0;
            while (cursor != startNodeId && guard++ < _nodes.Count + 4)
            {
                if (!cameFromNode.TryGetValue(cursor, out int prevNode) ||
                    !cameFromEdge.TryGetValue(cursor, out int viaEdge))
                {
                    return PathResult.NotFound;
                }

                revEdges.Add(viaEdge);
                revNodes.Add(prevNode);
                cursor = prevNode;
            }

            revEdges.Reverse();
            revNodes.Reverse();

            float totalLen = 0f;
            float totalSec = 0f;
            int bottleneckJunction = -1;
            int bottleneckCongestionBp = 0;

            for (int i = 0; i < revEdges.Count; i++)
            {
                RoadEdge edge = _edges[revEdges[i]];
                totalLen += edge.LengthMeters;
                totalSec += edge.TravelTimeSeconds;

                if (edge.CongestionBp > bottleneckCongestionBp && _nodes.TryGetValue(edge.ToNodeId, out RoadNode? toNode) && toNode != null)
                {
                    bottleneckCongestionBp = edge.CongestionBp;
                    bottleneckJunction = toNode.JunctionIndex >= 0 ? toNode.JunctionIndex : toNode.NodeId;
                }
            }

            for (int i = 0; i < revNodes.Count; i++)
            {
                RoadNode node = _nodes[revNodes[i]];
                if (node.CongestionBp > bottleneckCongestionBp)
                {
                    bottleneckCongestionBp = node.CongestionBp;
                    bottleneckJunction = node.JunctionIndex >= 0 ? node.JunctionIndex : node.NodeId;
                }
            }

            return new PathResult(
                true,
                revEdges.ToArray(),
                revNodes.ToArray(),
                totalLen,
                totalSec,
                bottleneckJunction,
                bottleneckCongestionBp);
        }

        /// <summary>
        /// Deterministic binary min-heap (netstandard2.1-compatible, tie-broken by lowest NodeId).
        /// </summary>
        private sealed class MinHeap
        {
            private readonly List<(int NodeId, float Priority)> _items = new List<(int, float)>(64);

            public int Count => _items.Count;

            public void Push(int nodeId, float priority)
            {
                _items.Add((nodeId, priority));
                int idx = _items.Count - 1;
                while (idx > 0)
                {
                    int parent = (idx - 1) >> 1;
                    if (!IsLess(_items[idx], _items[parent]))
                    {
                        break;
                    }

                    (_items[idx], _items[parent]) = (_items[parent], _items[idx]);
                    idx = parent;
                }
            }

            public int Pop()
            {
                int top = _items[0].NodeId;
                int lastIdx = _items.Count - 1;
                _items[0] = _items[lastIdx];
                _items.RemoveAt(lastIdx);

                int idx = 0;
                int count = _items.Count;
                while (true)
                {
                    int left = (idx << 1) + 1;
                    int right = left + 1;
                    int smallest = idx;

                    if (left < count && IsLess(_items[left], _items[smallest]))
                    {
                        smallest = left;
                    }

                    if (right < count && IsLess(_items[right], _items[smallest]))
                    {
                        smallest = right;
                    }

                    if (smallest == idx)
                    {
                        break;
                    }

                    (_items[idx], _items[smallest]) = (_items[smallest], _items[idx]);
                    idx = smallest;
                }

                return top;
            }

            private static bool IsLess((int NodeId, float Priority) a, (int NodeId, float Priority) b)
            {
                if (Math.Abs(a.Priority - b.Priority) > 0.0001f)
                {
                    return a.Priority < b.Priority;
                }

                return a.NodeId < b.NodeId;
            }
        }
    }
}
