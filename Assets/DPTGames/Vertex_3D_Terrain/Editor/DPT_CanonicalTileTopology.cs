using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public enum TileEdge
    {
        South_NegZ = 0,
        North_PosZ = 1,
        West_NegX = 2,
        East_PosX = 3
    }
    public enum PlanetFace
    {
        PosX = 0,
        NegX = 1,
        PosY = 2,
        NegY = 3,
        PosZ = 4,
        NegZ = 5
    }
    public enum TileCorner
    {
        SouthWest = 0,
        SouthEast = 1,
        NorthWest = 2,
        NorthEast = 3
    }

    public class CanonicalEdgeData
    {
        public int resolution;
        public int boundaryMultiplier;
        public int boundaryResolution;
        public int flatVertexCount;
        public int sharedVertexCount;
        public int[] sharedTriangles;
        public int[][] edgeNodeSharedIndices;
        public int[][][] edgeNodeFlatIndices;
        public HashSet<int> boundaryFlatIndices;
        public HashSet<int> boundaryTriangles;
    }

    public static class DPT_CanonicalTileTopology
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<(int resolution, int boundaryMultiplier), CanonicalEdgeData> _cache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<(int resolution, int boundaryMultiplier), long> _cacheUse = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static long _cacheClock;
        private const int MaximumCachedLayouts = 8;
        private const long MaximumCachedBytes = 32L * 1024 * 1024;

        private static long EstimateTopologyBytes(CanonicalEdgeData data)
        {
            long bytes = (long)data.sharedTriangles.Length * sizeof(int);
            foreach (int[] edge in data.edgeNodeSharedIndices) bytes += (long)edge.Length * sizeof(int) + 32;
            foreach (int[][] edge in data.edgeNodeFlatIndices)
            {
                bytes += (long)edge.Length * IntPtr.Size + 32;
                foreach (int[] node in edge) bytes += (long)node.Length * sizeof(int) + 32;
            }
            return bytes + (long)(data.boundaryFlatIndices.Count + data.boundaryTriangles.Count) * 32;
        }

        private static void TrimTopologyCache()
        {
            long bytes = 0;
            foreach (CanonicalEdgeData layout in _cache.Values) bytes += EstimateTopologyBytes(layout);
            while (_cache.Count > 1 && (_cache.Count > MaximumCachedLayouts || bytes > MaximumCachedBytes))
            {
                (int resolution, int boundaryMultiplier) oldest = default;
                long oldestUse = long.MaxValue;
                foreach (var entry in _cacheUse)
                    if (entry.Value < oldestUse) { oldest = entry.Key; oldestUse = entry.Value; }
                bytes -= EstimateTopologyBytes(_cache[oldest]);
                _cache.Remove(oldest);
                _cacheUse.Remove(oldest);
            }
        }

        public static CanonicalEdgeData GetTopology(int resolution, int boundaryMultiplier = 1)
        {
            resolution = Mathf.Clamp(resolution, 4, 1024);
            boundaryMultiplier = boundaryMultiplier >= 2 ? 2 : 1;
            (int resolution, int boundaryMultiplier) key = (resolution, boundaryMultiplier);
            if (_cache.TryGetValue(key, out CanonicalEdgeData cached))
            {
                _cacheUse[key] = ++_cacheClock;
                return cached;
            }

            CanonicalEdgeData data = BuildTopology(resolution, boundaryMultiplier);
            _cache[key] = data;
            _cacheUse[key] = ++_cacheClock;
            TrimTopologyCache();
            return data;
        }

        public static int[] GetNodeFlatIndices(int resolution, TileEdge edge, int nodeIndex, int boundaryMultiplier = 1)
        {
            CanonicalEdgeData topo = GetTopology(resolution, boundaryMultiplier);
            int edgeIdx = (int)edge;
            return edgeIdx >= 0 && edgeIdx < 4 && nodeIndex >= 0 && nodeIndex <= topo.boundaryResolution
                ? topo.edgeNodeFlatIndices[edgeIdx][nodeIndex]
                : Array.Empty<int>();
        }

        public static bool IsCanonicalMesh(Mesh mesh, int resolution, float width, float length)
        {
            if (mesh == null)
            {
                return false;
            }

            int boundaryMultiplier = DPT_SurfaceTileManager.GetBoundaryMultiplier(mesh);
            CanonicalEdgeData topo = GetTopology(resolution, boundaryMultiplier);

            int vertexCount = mesh.vertexCount;
            if (vertexCount != topo.flatVertexCount)
            {
                return false;
            }

            int[] triangles = mesh.triangles;
            if (triangles == null || triangles.Length != vertexCount)
            {
                return false;
            }

            Vector3[] verts = mesh.vertices;
            return verts != null &&
                   verts.Length == vertexCount &&
                   IsCanonicalVertexArray(verts, resolution, width, length, boundaryMultiplier);
        }

        public static bool IsCanonicalVertexArray(
            Vector3[] verts,
            int resolution,
            float width,
            float length,
            int boundaryMultiplier = 1)
        {
            if (verts == null)
            {
                return false;
            }

            CanonicalEdgeData topo = GetTopology(resolution, boundaryMultiplier);
            if (verts.Length != topo.flatVertexCount)
            {
                return false;
            }

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;
            float cellSpacing = Mathf.Max(width, length) / Mathf.Max(1, resolution);
            float maxTolSqr = cellSpacing * 0.8f * (cellSpacing * 0.8f);
            int edgeRes = topo.boundaryResolution;

            (TileEdge edge, int k, float expX, float expZ)[] testNodes = new[]
            {
                (TileEdge.South_NegZ, 0, -halfW, -halfL),
                (TileEdge.South_NegZ, edgeRes, halfW, -halfL),
                (TileEdge.North_PosZ, 0, -halfW, halfL),
                (TileEdge.North_PosZ, edgeRes, halfW, halfL),
                (TileEdge.South_NegZ, edgeRes / 2, 0f, -halfL),
                (TileEdge.North_PosZ, edgeRes / 2, 0f, halfL),
                (TileEdge.West_NegX, edgeRes / 2, -halfW, 0f),
                (TileEdge.East_PosX, edgeRes / 2, halfW, 0f)
            };

            for (int i = 0; i < testNodes.Length; i++)
            {
                (TileEdge edge, int k, float expX, float expZ) = testNodes[i];
                int[] flat = GetNodeFlatIndices(resolution, edge, k, boundaryMultiplier);
                if (flat == null || flat.Length == 0 || flat[0] >= verts.Length)
                {
                    return false;
                }

                Vector3 p = verts[flat[0]];
                float dx = p.x - expX;
                float dz = p.z - expZ;
                if ((dx * dx) + (dz * dz) > maxTolSqr)
                {
                    Vector2 p2D = new(p.x, p.z);
                    Vector2 exp2D = new(expX, expZ);
                    if (p2D.sqrMagnitude < 0.0001f || exp2D.sqrMagnitude < 0.0001f || Vector2.Dot(p2D.normalized, exp2D.normalized) < 0.85f)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        internal sealed class EdgeNodeLookup
        {
            internal bool canonicalChecked;
            internal int[] logicalByVertex;
            internal bool boundaryChecked;
            internal TopologicalEdgeData boundary;
            internal HashSet<int> fallbackBoundary;
        }

        internal sealed class TopologicalEdgeData
        {
            internal List<List<int>> groupVertices;
            internal List<Vector3> groupPositions;
            internal List<int>[] adjacency;
            internal HashSet<int> groups;
        }

        internal static List<int>[][] GetAllEdgeNodeVertexIndices(
            Mesh mesh, Vector3[] verts, int resolution, float width, float length,
            HashSet<int> excludedVertIndices = null)
        {
            EdgeNodeLookup lookup = new();
            List<int>[][] edges = new List<int>[4][];
            for (int edge = 0; edge < edges.Length; edge++)
                edges[edge] = GetEdgeNodeVertexIndicesInternal(mesh, verts, (TileEdge)edge,
                    resolution, width, length, excludedVertIndices, lookup);
            return edges;
        }

        public static List<int>[] GetEdgeNodeVertexIndices(
              Mesh mesh,
              Vector3[] verts,
              TileEdge edge,
              int resolution,
              float width,
              float length,
              HashSet<int> excludedVertIndices = null)
            => GetEdgeNodeVertexIndicesInternal(mesh, verts, edge, resolution, width, length, excludedVertIndices, null);

        internal static List<int>[] GetCompleteEdgeNodeVertexIndices(
            Mesh mesh, Vector3[] verts, TileEdge edge, int resolution, float width, float length,
            HashSet<int> excludedVertices = null, EdgeNodeLookup lookup = null)
        {
            (_, _, int baseResolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            var topology = GetTopology(baseResolution, DPT_SurfaceTileManager.GetBoundaryMultiplier(mesh));
            if (TryGetCanonicalEdgeNodes(mesh, verts, topology, edge, excludedVertices, out var canonical, lookup)) return canonical;
            return TryGetTopologicalEdgeNodeVertexIndices(mesh, verts, edge, resolution, width, length,
                excludedVertices, out var nodes, lookup, completeEdge: true) ? nodes : null;
        }
        internal static bool TryInferBoundaryResolution(Mesh mesh, Vector3[] vertices,
            float width, float length, out int resolution)
        {
            resolution = int.MaxValue;
            var lookup = new EdgeNodeLookup();
            foreach (TileEdge edge in new[] { TileEdge.South_NegZ, TileEdge.North_PosZ,
                TileEdge.West_NegX, TileEdge.East_PosX })
                if (TryGetTopologicalEdgeNodeVertexIndices(mesh, vertices, edge, 64, width, length,
                    null, out var nodes, lookup, completeEdge: true) && nodes.Length > 1)
                    resolution = Mathf.Min(resolution, nodes.Length - 1);
            return resolution != int.MaxValue;
        }

        private static List<int>[] GetEdgeNodeVertexIndicesInternal(
              Mesh mesh, Vector3[] verts, TileEdge edge, int resolution,
              float width, float length, HashSet<int> excludedVertIndices, EdgeNodeLookup lookup)
        {
            int requestedEdgeResolution = Mathf.Max(1, resolution);
            int nodeCount = requestedEdgeResolution + 1;
            List<int>[] result = new List<int>[nodeCount];

            if (verts == null || verts.Length == 0)
            {
                for (int k = 0; k < nodeCount; k++)
                {
                    result[k] = new List<int>();
                }
                return result;
            }

            int baseResolution = requestedEdgeResolution;
            int boundaryMultiplier = 1;
            if (mesh != null)
            {
                (_, _, int nominalResolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                if (nominalResolution >= 4)
                {
                    baseResolution = nominalResolution;
                }
                boundaryMultiplier = DPT_SurfaceTileManager.GetBoundaryMultiplier(mesh);
            }

            CanonicalEdgeData nativeTopology = GetTopology(baseResolution, boundaryMultiplier);
            if (requestedEdgeResolution == nativeTopology.boundaryResolution &&
                TryGetCanonicalEdgeNodes(mesh, verts, nativeTopology, edge, excludedVertIndices, out List<int>[] canonicalNodes, lookup))
            {
                return canonicalNodes;
            }
            if (mesh != null &&
                TryGetTopologicalEdgeNodeVertexIndices(
                    mesh,
                    verts,
                    edge,
                    requestedEdgeResolution,
                    width,
                    length,
                    excludedVertIndices,
                    out List<int>[] topologicalResult, lookup))
            {
                return topologicalResult;
            }

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;
            float baseCellSpacing = Mathf.Max(width, length) / Mathf.Max(1, baseResolution);
            float targetNodeSpacing = Mathf.Max(width, length) / Mathf.Max(1, requestedEdgeResolution);
            float edgeBand = baseCellSpacing * 0.40f;
            float spanTol = baseCellSpacing * 0.50f;
            float maxMatchDist = targetNodeSpacing * 0.45f;
            float weldGroupTol = targetNodeSpacing * 0.15f;
            float weldGroupTolSqr = weldGroupTol * weldGroupTol;

            HashSet<int> boundarySet = null;
            if (mesh != null)
            {
                boundarySet = lookup != null
                    ? lookup.fallbackBoundary ??= DPT_TileSeamLedger.ComputeTopologicalBoundaryVertices(mesh)
                    : DPT_TileSeamLedger.ComputeTopologicalBoundaryVertices(mesh);
            }
            bool hasBoundarySet = boundarySet != null && boundarySet.Count > 0;
            List<int> candidates = new();

            float nominalPerp = edge switch
            {
                TileEdge.South_NegZ => -halfL,
                TileEdge.North_PosZ => halfL,
                TileEdge.West_NegX => -halfW,
                TileEdge.East_PosX => halfW,
                _ => 0f
            };

            if (hasBoundarySet)
            {
                foreach (int vi in boundarySet)
                {
                    if (vi < 0 || vi >= verts.Length)
                    {
                        continue;
                    }

                    if (excludedVertIndices != null && excludedVertIndices.Contains(vi))
                    {
                        continue;
                    }

                    Vector3 p = verts[vi];
                    bool belongsToEdge = edge switch
                    {
                        TileEdge.South_NegZ => Mathf.Abs(p.z - (-halfL)) <= edgeBand && p.x >= -halfW - spanTol && p.x <= halfW + spanTol,
                        TileEdge.North_PosZ => Mathf.Abs(p.z - halfL) <= edgeBand && p.x >= -halfW - spanTol && p.x <= halfW + spanTol,
                        TileEdge.West_NegX => Mathf.Abs(p.x - (-halfW)) <= edgeBand && p.z >= -halfL - spanTol && p.z <= halfL + spanTol,
                        TileEdge.East_PosX => Mathf.Abs(p.x - halfW) <= edgeBand && p.z >= -halfL - spanTol && p.z <= halfL + spanTol,
                        _ => false
                    };

                    if (belongsToEdge)
                    {
                        candidates.Add(vi);
                    }
                }
            }
            else
            {
                float fallbackBand = baseCellSpacing * 0.35f;
                for (int v = 0; v < verts.Length; v++)
                {
                    if (excludedVertIndices != null && excludedVertIndices.Contains(v))
                    {
                        continue;
                    }

                    Vector3 p = verts[v];
                    bool isNearEdge = edge switch
                    {
                        TileEdge.South_NegZ => Mathf.Abs(p.z - (-halfL)) <= fallbackBand && p.x >= -halfW - spanTol && p.x <= halfW + spanTol,
                        TileEdge.North_PosZ => Mathf.Abs(p.z - halfL) <= fallbackBand && p.x >= -halfW - spanTol && p.x <= halfW + spanTol,
                        TileEdge.West_NegX => Mathf.Abs(p.x - (-halfW)) <= fallbackBand && p.z >= -halfL - spanTol && p.z <= halfL + spanTol,
                        TileEdge.East_PosX => Mathf.Abs(p.x - halfW) <= fallbackBand && p.z >= -halfL - spanTol && p.z <= halfL + spanTol,
                        _ => false
                    };

                    if (isNearEdge)
                    {
                        candidates.Add(v);
                    }
                }
            }

            bool isAlongX = edge is TileEdge.South_NegZ or TileEdge.North_PosZ;
            List<(Vector2 pos2D, float alongPos, List<int> indices)> clusters = new();
            HashSet<int> assigned = new();

            for (int ci = 0; ci < candidates.Count; ci++)
            {
                int vi = candidates[ci];
                if (assigned.Contains(vi))
                {
                    continue;
                }

                _ = assigned.Add(vi);

                Vector3 p = verts[vi];
                float along = isAlongX ? p.x : p.z;
                Vector2 p2D = new(p.x, p.z);
                List<int> group = new() { vi };

                for (int cj = ci + 1; cj < candidates.Count; cj++)
                {
                    int vj = candidates[cj];
                    if (assigned.Contains(vj))
                    {
                        continue;
                    }

                    if ((verts[vj] - p).sqrMagnitude <= weldGroupTolSqr)
                    {
                        group.Add(vj);
                        _ = assigned.Add(vj);
                    }
                }

                clusters.Add((p2D, along, group));
            }

            clusters.Sort((a, b) =>
            {
                int cmp = a.alongPos.CompareTo(b.alongPos);
                if (cmp != 0)
                {
                    return cmp;
                }
                float distA = isAlongX ? Mathf.Abs(a.pos2D.y - nominalPerp) : Mathf.Abs(a.pos2D.x - nominalPerp);
                float distB = isAlongX ? Mathf.Abs(b.pos2D.y - nominalPerp) : Mathf.Abs(b.pos2D.x - nominalPerp);
                return distA.CompareTo(distB);
            });

            HashSet<int> usedClusters = new();

            for (int k = 0; k < nodeCount; k++)
            {
                float u = (float)k / requestedEdgeResolution;
                float targetAlong = isAlongX ? (-halfW + (u * width)) : (-halfL + (u * length));
                Vector2 targetPos2D = isAlongX ? new Vector2(targetAlong, nominalPerp) : new Vector2(nominalPerp, targetAlong);

                int bestCluster = -1;
                float bestSqrDist = float.MaxValue;

                for (int ci = 0; ci < clusters.Count; ci++)
                {
                    if (usedClusters.Contains(ci))
                    {
                        continue;
                    }

                    float alongDiff = Mathf.Abs(clusters[ci].alongPos - targetAlong);
                    if (alongDiff > maxMatchDist)
                    {
                        continue;
                    }

                    float sqrDist = (clusters[ci].pos2D - targetPos2D).sqrMagnitude;
                    if (sqrDist < bestSqrDist)
                    {
                        bestSqrDist = sqrDist;
                        bestCluster = ci;
                    }
                }

                List<int> nodeList = new();
                if (bestCluster >= 0)
                {
                    _ = usedClusters.Add(bestCluster);
                    nodeList.AddRange(clusters[bestCluster].indices);
                }

                result[k] = nodeList;
            }

            return result;
        }
        private static bool TryGetCanonicalEdgeNodes(
            Mesh mesh, Vector3[] vertices, CanonicalEdgeData topology, TileEdge edge,
            HashSet<int> excludedVertices, out List<int>[] nodes, EdgeNodeLookup lookup = null)
        {
            nodes = null;
            int[] logicalByVertex;
            if (lookup == null)
                logicalByVertex = GetCanonicalLogicalVertices(mesh, vertices, topology);
            else
            {
                if (!lookup.canonicalChecked)
                {
                    lookup.logicalByVertex = GetCanonicalLogicalVertices(mesh, vertices, topology);
                    lookup.canonicalChecked = true;
                }
                logicalByVertex = lookup.logicalByVertex;
            }
            if (logicalByVertex == null) return false;

            int[] logicalToNode = new int[topology.sharedVertexCount];
            Array.Fill(logicalToNode, -1);
            int[] edgeNodes = topology.edgeNodeSharedIndices[(int)edge];
            nodes = new List<int>[edgeNodes.Length];
            for (int k = 0; k < edgeNodes.Length; k++)
            {
                logicalToNode[edgeNodes[k]] = k;
                nodes[k] = new List<int>(4);
            }
            for (int vertex = 0; vertex < logicalByVertex.Length; vertex++)
            {
                int logical = logicalByVertex[vertex];
                if (logical < 0) continue;
                int node = logicalToNode[logical];
                if (node >= 0 && (excludedVertices == null || !excludedVertices.Contains(vertex)))
                    nodes[node].Add(vertex);
            }
            return true;
        }

        private static int[] GetCanonicalLogicalVertices(Mesh mesh, Vector3[] vertices, CanonicalEdgeData topology)
        {
            if (mesh == null || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles ||
                mesh.GetIndexCount(0) != (uint)topology.sharedTriangles.Length) return null;

            int[] triangles = mesh.triangles;
            int[] logicalByVertex = new int[vertices.Length];
            int[] firstByLogical = new int[topology.sharedVertexCount];
            Array.Fill(logicalByVertex, -1);
            Array.Fill(firstByLogical, -1);
            for (int i = 0; i < triangles.Length; i++)
            {
                int vertex = triangles[i];
                int logical = topology.sharedTriangles[i];
                if (vertex < 0 || vertex >= vertices.Length) return null;
                if (logicalByVertex[vertex] >= 0 && logicalByVertex[vertex] != logical) return null;
                logicalByVertex[vertex] = logical;
                int first = firstByLogical[logical];
                if (first < 0) firstByLogical[logical] = vertex;
                else if (!vertices[first].Equals(vertices[vertex])) return null;
            }

            return logicalByVertex;
        }

        private static bool TryGetTopologicalEdgeNodeVertexIndices(
            Mesh mesh,
            Vector3[] verts,
            TileEdge edge,
            int requestedEdgeResolution,
            float width,
            float length,
            HashSet<int> excludedVertIndices,
            out List<int>[] result, EdgeNodeLookup lookup = null, bool completeEdge = false)
        {
            result = null;
            TopologicalEdgeData boundary;
            if (lookup == null)
                boundary = BuildTopologicalEdgeData(mesh, verts, requestedEdgeResolution, width, length);
            else
            {
                if (!lookup.boundaryChecked)
                {
                    lookup.boundary = BuildTopologicalEdgeData(mesh, verts, requestedEdgeResolution, width, length);
                    lookup.boundaryChecked = true;
                }
                boundary = lookup.boundary;
            }
            if (boundary == null) return false;
            List<List<int>> groupVertices = boundary.groupVertices;
            List<Vector3> groupPositions = boundary.groupPositions;
            List<int>[] boundaryAdjacency = boundary.adjacency;
            HashSet<int> boundaryGroups = boundary.groups;

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;

            Vector2 startTarget;
            Vector2 endTarget;
            switch (edge)
            {
                case TileEdge.South_NegZ:
                    startTarget = new Vector2(-halfW, -halfL);
                    endTarget = new Vector2(halfW, -halfL);
                    break;
                case TileEdge.North_PosZ:
                    startTarget = new Vector2(-halfW, halfL);
                    endTarget = new Vector2(halfW, halfL);
                    break;
                case TileEdge.West_NegX:
                    startTarget = new Vector2(-halfW, -halfL);
                    endTarget = new Vector2(-halfW, halfL);
                    break;
                case TileEdge.East_PosX:
                    startTarget = new Vector2(halfW, -halfL);
                    endTarget = new Vector2(halfW, halfL);
                    break;
                default:
                    return false;
            }

            int FindClosestBoundaryGroup(Vector2 target, int disallow = -1)
            {
                int best = -1;
                float bestDist = float.MaxValue;
                foreach (int group in boundaryGroups)
                {
                    if (group == disallow)
                    {
                        continue;
                    }

                    Vector3 p = groupPositions[group];
                    float dx = p.x - target.x;
                    float dz = p.z - target.y;
                    float dist = (dx * dx) + (dz * dz);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        best = group;
                    }
                }
                return best;
            }

            int start = FindClosestBoundaryGroup(startTarget);
            int end = FindClosestBoundaryGroup(endTarget, start);
            if (start < 0 || end < 0 || start == end)
            {
                return false;
            }
            HashSet<int> otherCorners = new();
            if (completeEdge)
                foreach (Vector2 corner in new[] { new Vector2(-halfW, -halfL), new Vector2(halfW, -halfL),
                    new Vector2(-halfW, halfL), new Vector2(halfW, halfL) })
                    if (corner != startTarget && corner != endTarget)
                        otherCorners.Add(FindClosestBoundaryGroup(corner));

            int[] parent = new int[groupVertices.Count];
            Array.Fill(parent, -1);
            Queue<int> queue = new();
            parent[start] = start;
            queue.Enqueue(start);

            while (queue.Count > 0 && parent[end] < 0)
            {
                int current = queue.Dequeue();
                List<int> neighbors = boundaryAdjacency[current];
                if (neighbors == null)
                {
                    continue;
                }

                for (int i = 0; i < neighbors.Count; i++)
                {
                    int next = neighbors[i];
                    if (next < 0 || next >= parent.Length || parent[next] >= 0 || otherCorners.Contains(next))
                    {
                        continue;
                    }

                    parent[next] = current;
                    queue.Enqueue(next);
                    if (next == end)
                    {
                        break;
                    }
                }
            }

            if (parent[end] < 0)
            {
                return false;
            }

            List<int> path = new();
            int walk = end;
            while (true)
            {
                path.Add(walk);
                if (walk == start)
                {
                    break;
                }

                walk = parent[walk];
                if (walk < 0)
                {
                    return false;
                }
            }
            path.Reverse();

            int nodeCount = completeEdge ? path.Count : requestedEdgeResolution + 1;
            if (path.Count < nodeCount)
            {
                return false;
            }

            result = new List<int>[nodeCount];
            int previousPathIndex = -1;
            for (int k = 0; k < nodeCount; k++)
            {
                int pathIndex = path.Count == nodeCount
                    ? k
                    : Mathf.RoundToInt((k / (float)requestedEdgeResolution) * (path.Count - 1));

                pathIndex = Mathf.Clamp(pathIndex, previousPathIndex + 1, path.Count - (nodeCount - k));
                previousPathIndex = pathIndex;

                List<int> sourceIndices = groupVertices[path[pathIndex]];
                List<int> node = new(sourceIndices.Count);
                for (int i = 0; i < sourceIndices.Count; i++)
                {
                    int vi = sourceIndices[i];
                    if (excludedVertIndices == null || !excludedVertIndices.Contains(vi))
                    {
                        node.Add(vi);
                    }
                }
                result[k] = node;
            }

            return true;
        }

        private static TopologicalEdgeData BuildTopologicalEdgeData(
            Mesh mesh, Vector3[] verts, int requestedEdgeResolution, float width, float length)
        {
            if (mesh == null || verts == null || verts.Length == 0 || requestedEdgeResolution < 1)
            {
                return null;
            }

            int[] tris = mesh.triangles;
            if (tris == null || tris.Length < 3)
            {
                return null;
            }
            float baseSpacing = Mathf.Max(width, length) / Mathf.Max(1, requestedEdgeResolution);
            float weldTolerance = Mathf.Clamp(baseSpacing * 0.001f, 0.00001f, 0.001f);
            float inverseTolerance = 1f / weldTolerance;

            Vector3Int PositionKey(Vector3 p)
            {
                return new Vector3Int(
                    Mathf.RoundToInt(p.x * inverseTolerance),
                    Mathf.RoundToInt(p.y * inverseTolerance),
                    Mathf.RoundToInt(p.z * inverseTolerance));
            }

            Dictionary<Vector3Int, int> keyToGroup = new();
            List<List<int>> groupVertices = new();
            List<Vector3> groupPositions = new();
            int[] vertexToGroup = new int[verts.Length];

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3Int key = PositionKey(verts[i]);
                if (!keyToGroup.TryGetValue(key, out int group))
                {
                    group = groupVertices.Count;
                    keyToGroup[key] = group;
                    groupVertices.Add(new List<int>(4));
                    groupPositions.Add(verts[i]);
                }

                groupVertices[group].Add(i);
                vertexToGroup[i] = group;
            }

            long EdgeKey(int a, int b)
            {
                return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            }

            Dictionary<long, int> edgeCounts = new(tris.Length, DPT_EdgeKeyComparer.Instance);
            Dictionary<long, (int a, int b)> edgeEnds = new(tris.Length, DPT_EdgeKeyComparer.Instance);

            void CountEdge(int a, int b)
            {
                if (a == b)
                {
                    return;
                }

                long key = EdgeKey(a, b);
                edgeCounts[key] = edgeCounts.TryGetValue(key, out int count) ? count + 1 : 1;
                if (!edgeEnds.ContainsKey(key))
                {
                    edgeEnds[key] = (a, b);
                }
            }

            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int vi0 = tris[i];
                int vi1 = tris[i + 1];
                int vi2 = tris[i + 2];
                if (vi0 < 0 || vi0 >= vertexToGroup.Length ||
                    vi1 < 0 || vi1 >= vertexToGroup.Length ||
                    vi2 < 0 || vi2 >= vertexToGroup.Length)
                {
                    continue;
                }

                int g0 = vertexToGroup[vi0];
                int g1 = vertexToGroup[vi1];
                int g2 = vertexToGroup[vi2];
                CountEdge(g0, g1);
                CountEdge(g1, g2);
                CountEdge(g2, g0);
            }

            List<int>[] boundaryAdjacency = new List<int>[groupVertices.Count];
            HashSet<int> boundaryGroups = new();

            void AddNeighbor(int a, int b)
            {
                boundaryAdjacency[a] ??= new List<int>(2);
                if (!boundaryAdjacency[a].Contains(b))
                {
                    boundaryAdjacency[a].Add(b);
                }
            }

            foreach (KeyValuePair<long, int> pair in edgeCounts)
            {
                if (pair.Value != 1 || !edgeEnds.TryGetValue(pair.Key, out (int a, int b) ends))
                {
                    continue;
                }

                _ = boundaryGroups.Add(ends.a);
                _ = boundaryGroups.Add(ends.b);
                AddNeighbor(ends.a, ends.b);
                AddNeighbor(ends.b, ends.a);
            }

            if (boundaryGroups.Count < 4)
            {
                return null;
            }

            return new TopologicalEdgeData { groupVertices = groupVertices, groupPositions = groupPositions,
                adjacency = boundaryAdjacency, groups = boundaryGroups };
        }

        public static bool IsBorderVertex(int flatIndex, int totalVertexCount)
        {
            if (totalVertexCount <= 0 || flatIndex < 0)
            {
                return false;
            }

            int quadCount = Mathf.Max(1, totalVertexCount / 6);
            int res = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(quadCount)), 4, 512);
            int[] standardResolutions = { 512, 256, 128, 96, 64, 48, 32, 16, 8 };
            for (int i = 0; i < standardResolutions.Length; i++)
            {
                int r = standardResolutions[i];
                if (r * r * 6 <= totalVertexCount)
                {
                    res = r;
                    break;
                }
            }
            CanonicalEdgeData topo = GetTopology(res);
            return topo.boundaryFlatIndices != null && topo.boundaryFlatIndices.Contains(flatIndex);
        }

        public static bool IsBorderVertex(int flatIndex, Mesh mesh)
        {
            if (mesh == null || flatIndex < 0 || flatIndex >= mesh.vertexCount) return false;
            (float width, float length, int res) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            Vector3[] vertices = mesh.vertices;
            CanonicalEdgeData topology = GetTopology(res, DPT_SurfaceTileManager.GetBoundaryMultiplier(mesh));
            return IsBorderVertex(flatIndex, vertices, topology, width, length);
        }

        internal static bool IsBorderVertex(int flatIndex, IReadOnlyList<Vector3> vertices, CanonicalEdgeData topology, float width, float length)
        {
            if (vertices == null || flatIndex < 0 || flatIndex >= vertices.Count) return false;
            if (vertices.Count == topology.flatVertexCount)
                return topology.boundaryFlatIndices != null && topology.boundaryFlatIndices.Contains(flatIndex);
            Vector3 p = vertices[flatIndex];
            float cellSpacing = Mathf.Max(width, length) / Mathf.Max(1, topology.resolution);
            float edgeTol = Mathf.Clamp(cellSpacing * 0.35f, 0.05f, 0.35f);
            return Mathf.Abs(Mathf.Abs(p.x) - width * 0.5f) <= edgeTol || Mathf.Abs(Mathf.Abs(p.z) - length * 0.5f) <= edgeTol;
        }

        public static TileEdge GetOppositeEdge(TileEdge edge)
        {
            return edge switch
            {
                TileEdge.South_NegZ => TileEdge.North_PosZ,
                TileEdge.North_PosZ => TileEdge.South_NegZ,
                TileEdge.West_NegX => TileEdge.East_PosX,
                TileEdge.East_PosX => TileEdge.West_NegX,
                _ => edge,
            };
        }
        public static bool TryGetAdjacentEdges(Vector3 posA, Vector3 posB, float tileSize, out TileEdge edgeA, out TileEdge edgeB)
        {
            return TryGetAdjacentEdges(posA, posB, tileSize, Quaternion.identity, out edgeA, out edgeB);
        }
        public static bool TryGetAdjacentEdges(Vector3 posA, Vector3 posB, float tileSize, Quaternion faceRotation, out TileEdge edgeA, out TileEdge edgeB)
        {
            Vector3 worldDiff = posB - posA;
            Vector3 diff = Quaternion.Inverse(faceRotation) * worldDiff;
            float tol = Mathf.Max(0.5f, tileSize * 0.25f);

            bool alignedZ = Mathf.Abs(diff.z) <= tol;
            bool alignedX = Mathf.Abs(diff.x) <= tol;

            if (alignedZ && Mathf.Abs(Mathf.Abs(diff.x) - tileSize) <= tol)
            {
                if (diff.x > 0f)
                {
                    edgeA = TileEdge.East_PosX;
                    edgeB = TileEdge.West_NegX;
                    return true;
                }
                else
                {
                    edgeA = TileEdge.West_NegX;
                    edgeB = TileEdge.East_PosX;
                    return true;
                }
            }

            if (alignedX && Mathf.Abs(Mathf.Abs(diff.z) - tileSize) <= tol)
            {
                if (diff.z > 0f)
                {
                    edgeA = TileEdge.North_PosZ;
                    edgeB = TileEdge.South_NegZ;
                    return true;
                }
                else
                {
                    edgeA = TileEdge.South_NegZ;
                    edgeB = TileEdge.North_PosZ;
                    return true;
                }
            }

            edgeA = default;
            edgeB = default;
            return false;
        }
        public static Quaternion GetPlanetFaceRotation(PlanetFace face)
        {
            return face switch
            {
                PlanetFace.PosY => Quaternion.LookRotation(Vector3.forward, Vector3.up),
                PlanetFace.NegY => Quaternion.LookRotation(-Vector3.forward, -Vector3.up),
                PlanetFace.PosX => Quaternion.LookRotation(Vector3.up, Vector3.right),
                PlanetFace.NegX => Quaternion.LookRotation(Vector3.up, -Vector3.right),
                PlanetFace.PosZ => Quaternion.LookRotation(Vector3.up, Vector3.forward),
                PlanetFace.NegZ => Quaternion.LookRotation(Vector3.up, -Vector3.forward),
                _ => Quaternion.identity,
            };
        }

        private readonly struct CrossFaceLink
        {
            public readonly PlanetFace neighborFace;
            public readonly TileEdge neighborEdge;
            public readonly bool reversed;

            public CrossFaceLink(PlanetFace neighborFace, TileEdge neighborEdge, bool reversed)
            {
                this.neighborFace = neighborFace;
                this.neighborEdge = neighborEdge;
                this.reversed = reversed;
            }
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<(PlanetFace, TileEdge), CrossFaceLink> _crossFaceTable = new()
        {
            [(PlanetFace.PosY, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.NegZ, TileEdge.North_PosZ, false),
            [(PlanetFace.PosY, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.PosZ, TileEdge.North_PosZ, true),
            [(PlanetFace.PosY, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.NegX, TileEdge.North_PosZ, true),
            [(PlanetFace.PosY, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.PosX, TileEdge.North_PosZ, false),

            [(PlanetFace.NegY, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.PosZ, TileEdge.South_NegZ, true),
            [(PlanetFace.NegY, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.NegZ, TileEdge.South_NegZ, false),
            [(PlanetFace.NegY, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.NegX, TileEdge.South_NegZ, false),
            [(PlanetFace.NegY, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.PosX, TileEdge.South_NegZ, true),

            [(PlanetFace.PosX, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.NegY, TileEdge.East_PosX, true),
            [(PlanetFace.PosX, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.PosY, TileEdge.East_PosX, false),
            [(PlanetFace.PosX, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.NegZ, TileEdge.East_PosX, false),
            [(PlanetFace.PosX, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.PosZ, TileEdge.West_NegX, false),

            [(PlanetFace.NegX, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.NegY, TileEdge.West_NegX, false),
            [(PlanetFace.NegX, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.PosY, TileEdge.West_NegX, true),
            [(PlanetFace.NegX, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.PosZ, TileEdge.East_PosX, false),
            [(PlanetFace.NegX, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.NegZ, TileEdge.West_NegX, false),

            [(PlanetFace.PosZ, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.NegY, TileEdge.South_NegZ, true),
            [(PlanetFace.PosZ, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.PosY, TileEdge.North_PosZ, true),
            [(PlanetFace.PosZ, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.PosX, TileEdge.East_PosX, false),
            [(PlanetFace.PosZ, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.NegX, TileEdge.West_NegX, false),

            [(PlanetFace.NegZ, TileEdge.South_NegZ)] = new CrossFaceLink(PlanetFace.NegY, TileEdge.North_PosZ, false),
            [(PlanetFace.NegZ, TileEdge.North_PosZ)] = new CrossFaceLink(PlanetFace.PosY, TileEdge.South_NegZ, false),
            [(PlanetFace.NegZ, TileEdge.West_NegX)] = new CrossFaceLink(PlanetFace.NegX, TileEdge.East_PosX, false),
            [(PlanetFace.NegZ, TileEdge.East_PosX)] = new CrossFaceLink(PlanetFace.PosX, TileEdge.West_NegX, false),
        };
        public static bool TryGetCrossFaceNeighbor(PlanetFace face, TileEdge edge, out PlanetFace neighborFace, out TileEdge neighborEdge, out bool reversed)
        {
            if (_crossFaceTable.TryGetValue((face, edge), out CrossFaceLink link))
            {
                neighborFace = link.neighborFace;
                neighborEdge = link.neighborEdge;
                reversed = link.reversed;
                return true;
            }

            neighborFace = default;
            neighborEdge = default;
            reversed = false;
            return false;
        }
        public static int[] GetCornerFlatIndices(int resolution, TileCorner corner, int boundaryMultiplier = 1)
        {
            int edgeResolution = resolution * (boundaryMultiplier >= 2 ? 2 : 1);
            return corner switch
            {
                TileCorner.SouthWest => GetNodeFlatIndices(resolution, TileEdge.South_NegZ, 0, boundaryMultiplier),
                TileCorner.SouthEast => GetNodeFlatIndices(resolution, TileEdge.South_NegZ, edgeResolution, boundaryMultiplier),
                TileCorner.NorthWest => GetNodeFlatIndices(resolution, TileEdge.North_PosZ, 0, boundaryMultiplier),
                TileCorner.NorthEast => GetNodeFlatIndices(resolution, TileEdge.North_PosZ, edgeResolution, boundaryMultiplier),
                _ => Array.Empty<int>(),
            };
        }
        public static List<int> GetCornerVertexIndices(Mesh mesh, Vector3[] verts, TileCorner corner, int resolution, float width, float length)
        {
            int edgeResolution = DPT_SurfaceTileManager.GetBoundaryResolution(mesh, resolution);
            (TileEdge edge, int k) = corner switch
            {
                TileCorner.SouthWest => (TileEdge.South_NegZ, 0),
                TileCorner.SouthEast => (TileEdge.South_NegZ, edgeResolution),
                TileCorner.NorthWest => (TileEdge.North_PosZ, 0),
                TileCorner.NorthEast => (TileEdge.North_PosZ, edgeResolution),
                _ => (TileEdge.South_NegZ, 0),
            };

            List<int>[] nodes = GetEdgeNodeVertexIndices(mesh, verts, edge, edgeResolution, width, length);
            return nodes != null && k < nodes.Length ? nodes[k] : new List<int>();
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<(PlanetFace, TileCorner), int> _cornerIdTable = new()
        {
            [(PlanetFace.PosY, TileCorner.SouthWest)] = 0,
            [(PlanetFace.NegX, TileCorner.NorthEast)] = 0,
            [(PlanetFace.NegZ, TileCorner.NorthWest)] = 0,

            [(PlanetFace.PosY, TileCorner.SouthEast)] = 1,
            [(PlanetFace.PosX, TileCorner.NorthWest)] = 1,
            [(PlanetFace.NegZ, TileCorner.NorthEast)] = 1,

            [(PlanetFace.PosY, TileCorner.NorthWest)] = 2,
            [(PlanetFace.NegX, TileCorner.NorthWest)] = 2,
            [(PlanetFace.PosZ, TileCorner.NorthEast)] = 2,

            [(PlanetFace.PosY, TileCorner.NorthEast)] = 3,
            [(PlanetFace.PosX, TileCorner.NorthEast)] = 3,
            [(PlanetFace.PosZ, TileCorner.NorthWest)] = 3,

            [(PlanetFace.NegY, TileCorner.SouthWest)] = 4,
            [(PlanetFace.NegX, TileCorner.SouthWest)] = 4,
            [(PlanetFace.PosZ, TileCorner.SouthEast)] = 4,

            [(PlanetFace.NegY, TileCorner.SouthEast)] = 5,
            [(PlanetFace.PosX, TileCorner.SouthEast)] = 5,
            [(PlanetFace.PosZ, TileCorner.SouthWest)] = 5,

            [(PlanetFace.NegY, TileCorner.NorthWest)] = 6,
            [(PlanetFace.NegX, TileCorner.SouthEast)] = 6,
            [(PlanetFace.NegZ, TileCorner.SouthWest)] = 6,

            [(PlanetFace.NegY, TileCorner.NorthEast)] = 7,
            [(PlanetFace.PosX, TileCorner.SouthWest)] = 7,
            [(PlanetFace.NegZ, TileCorner.SouthEast)] = 7,
        };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly (PlanetFace face, TileCorner corner)[][] _cornerGroups =
        {
            new[] { (PlanetFace.PosY, TileCorner.SouthWest), (PlanetFace.NegX, TileCorner.NorthEast), (PlanetFace.NegZ, TileCorner.NorthWest) },
            new[] { (PlanetFace.PosY, TileCorner.SouthEast), (PlanetFace.PosX, TileCorner.NorthWest), (PlanetFace.NegZ, TileCorner.NorthEast) },
            new[] { (PlanetFace.PosY, TileCorner.NorthWest), (PlanetFace.NegX, TileCorner.NorthWest), (PlanetFace.PosZ, TileCorner.NorthEast) },
            new[] { (PlanetFace.PosY, TileCorner.NorthEast), (PlanetFace.PosX, TileCorner.NorthEast), (PlanetFace.PosZ, TileCorner.NorthWest) },
            new[] { (PlanetFace.NegY, TileCorner.SouthWest), (PlanetFace.NegX, TileCorner.SouthWest), (PlanetFace.PosZ, TileCorner.SouthEast) },
            new[] { (PlanetFace.NegY, TileCorner.SouthEast), (PlanetFace.PosX, TileCorner.SouthEast), (PlanetFace.PosZ, TileCorner.SouthWest) },
            new[] { (PlanetFace.NegY, TileCorner.NorthWest), (PlanetFace.NegX, TileCorner.SouthEast), (PlanetFace.NegZ, TileCorner.SouthWest) },
            new[] { (PlanetFace.NegY, TileCorner.NorthEast), (PlanetFace.PosX, TileCorner.SouthWest), (PlanetFace.NegZ, TileCorner.SouthEast) },
        };

        public static bool TryGetCubeCornerId(PlanetFace face, TileCorner corner, out int cubeCornerId)
        {
            return _cornerIdTable.TryGetValue((face, corner), out cubeCornerId);
        }
        public static (PlanetFace face, TileCorner corner)[] GetFaceCornersForCubeCorner(int cubeCornerId)
        {
            return cubeCornerId >= 0 && cubeCornerId < _cornerGroups.Length ? _cornerGroups[cubeCornerId] : null;
        }

        private static CanonicalEdgeData BuildTopology(int resolution, int boundaryMultiplier)
        {
            boundaryMultiplier = boundaryMultiplier >= 2 ? 2 : 1;

            int xVertCount = resolution + 1;
            int baseSharedVertexCount = xVertCount * xVertCount;
            int boundaryResolution = resolution * boundaryMultiplier;

            int[][] edgeNodeSharedIndices = new int[4][];
            List<int> triangles = new((resolution * resolution * 6) + (boundaryMultiplier > 1 ? resolution * 12 : 0));

            if (boundaryMultiplier == 1)
            {
                for (int e = 0; e < 4; e++)
                {
                    edgeNodeSharedIndices[e] = new int[resolution + 1];
                }

                for (int k = 0; k <= resolution; k++)
                {
                    edgeNodeSharedIndices[(int)TileEdge.South_NegZ][k] = k;
                    edgeNodeSharedIndices[(int)TileEdge.North_PosZ][k] = (resolution * xVertCount) + k;
                    edgeNodeSharedIndices[(int)TileEdge.West_NegX][k] = k * xVertCount;
                    edgeNodeSharedIndices[(int)TileEdge.East_PosX][k] = (k * xVertCount) + resolution;
                }

                for (int z = 0; z < resolution; z++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        int botLeft = (z * xVertCount) + x;
                        int botRight = botLeft + 1;
                        int topLeft = ((z + 1) * xVertCount) + x;
                        int topRight = topLeft + 1;

                        bool flip = (x + z) % 2 == 1;
                        if (flip)
                        {
                            triangles.Add(botLeft);
                            triangles.Add(topLeft);
                            triangles.Add(topRight);

                            triangles.Add(botLeft);
                            triangles.Add(topRight);
                            triangles.Add(botRight);
                        }
                        else
                        {
                            triangles.Add(botLeft);
                            triangles.Add(topLeft);
                            triangles.Add(botRight);

                            triangles.Add(botRight);
                            triangles.Add(topLeft);
                            triangles.Add(topRight);
                        }
                    }
                }
            }
            else
            {
                int southMidStart = baseSharedVertexCount;
                int northMidStart = southMidStart + resolution;
                int westMidStart = northMidStart + resolution;
                int eastMidStart = westMidStart + resolution;

                for (int e = 0; e < 4; e++)
                {
                    edgeNodeSharedIndices[e] = new int[boundaryResolution + 1];
                }

                for (int k = 0; k <= boundaryResolution; k++)
                {
                    bool isBaseNode = (k & 1) == 0;
                    int baseK = k / 2;
                    int segment = k / 2;

                    if (isBaseNode)
                    {
                        edgeNodeSharedIndices[(int)TileEdge.South_NegZ][k] = baseK;
                        edgeNodeSharedIndices[(int)TileEdge.North_PosZ][k] = (resolution * xVertCount) + baseK;
                        edgeNodeSharedIndices[(int)TileEdge.West_NegX][k] = baseK * xVertCount;
                        edgeNodeSharedIndices[(int)TileEdge.East_PosX][k] = (baseK * xVertCount) + resolution;
                    }
                    else
                    {
                        edgeNodeSharedIndices[(int)TileEdge.South_NegZ][k] = southMidStart + segment;
                        edgeNodeSharedIndices[(int)TileEdge.North_PosZ][k] = northMidStart + segment;
                        edgeNodeSharedIndices[(int)TileEdge.West_NegX][k] = westMidStart + segment;
                        edgeNodeSharedIndices[(int)TileEdge.East_PosX][k] = eastMidStart + segment;
                    }
                }

                static void AddFan(List<int> dst, List<int> polygon, int anchorSharedIndex)
                {
                    int anchorPos = polygon.IndexOf(anchorSharedIndex);
                    if (anchorPos < 0)
                    {
                        anchorPos = 0;
                    }

                    int count = polygon.Count;
                    int anchor = polygon[anchorPos];
                    for (int i = 1; i < count - 1; i++)
                    {
                        int b = polygon[(anchorPos + i) % count];
                        int c = polygon[(anchorPos + i + 1) % count];
                        dst.Add(anchor);
                        dst.Add(b);
                        dst.Add(c);
                    }
                }

                for (int z = 0; z < resolution; z++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        int botLeft = (z * xVertCount) + x;
                        int botRight = botLeft + 1;
                        int topLeft = ((z + 1) * xVertCount) + x;
                        int topRight = topLeft + 1;

                        bool west = x == 0;
                        bool east = x == resolution - 1;
                        bool south = z == 0;
                        bool north = z == resolution - 1;
                        bool isBoundaryCell = west || east || south || north;

                        if (!isBoundaryCell)
                        {
                            bool flip = (x + z) % 2 == 1;
                            if (flip)
                            {
                                triangles.Add(botLeft);
                                triangles.Add(topLeft);
                                triangles.Add(topRight);

                                triangles.Add(botLeft);
                                triangles.Add(topRight);
                                triangles.Add(botRight);
                            }
                            else
                            {
                                triangles.Add(botLeft);
                                triangles.Add(topLeft);
                                triangles.Add(botRight);

                                triangles.Add(botRight);
                                triangles.Add(topLeft);
                                triangles.Add(topRight);
                            }
                            continue;
                        }

                        int westMid = west ? westMidStart + z : -1;
                        int eastMid = east ? eastMidStart + z : -1;
                        int southMid = south ? southMidStart + x : -1;
                        int northMid = north ? northMidStart + x : -1;
                        if (south && !north && !west && !east)
                        {
                            triangles.Add(botLeft); triangles.Add(topLeft); triangles.Add(southMid);
                            triangles.Add(southMid); triangles.Add(topLeft); triangles.Add(topRight);
                            triangles.Add(southMid); triangles.Add(topRight); triangles.Add(botRight);
                            continue;
                        }
                        if (north && !south && !west && !east)
                        {
                            triangles.Add(botLeft); triangles.Add(topLeft); triangles.Add(northMid);
                            triangles.Add(botLeft); triangles.Add(northMid); triangles.Add(botRight);
                            triangles.Add(northMid); triangles.Add(topRight); triangles.Add(botRight);
                            continue;
                        }
                        if (west && !east && !south && !north)
                        {
                            triangles.Add(botLeft); triangles.Add(westMid); triangles.Add(botRight);
                            triangles.Add(westMid); triangles.Add(topRight); triangles.Add(botRight);
                            triangles.Add(westMid); triangles.Add(topLeft); triangles.Add(topRight);
                            continue;
                        }
                        if (east && !west && !south && !north)
                        {
                            triangles.Add(botLeft); triangles.Add(topLeft); triangles.Add(eastMid);
                            triangles.Add(botLeft); triangles.Add(eastMid); triangles.Add(botRight);
                            triangles.Add(topLeft); triangles.Add(topRight); triangles.Add(eastMid);
                            continue;
                        }
                        List<int> polygon = new(6) { botLeft };
                        if (west) polygon.Add(westMid);
                        polygon.Add(topLeft);
                        if (north) polygon.Add(northMid);
                        polygon.Add(topRight);
                        if (east) polygon.Add(eastMid);
                        polygon.Add(botRight);
                        if (south) polygon.Add(southMid);

                        int anchor = west && south ? topRight
                            : west && north ? botRight
                            : east && south ? topLeft
                            : east && north ? botLeft
                            : polygon[0];

                        AddFan(triangles, polygon, anchor);
                    }
                }
            }

            int totalSharedVerts = boundaryMultiplier == 1
                ? baseSharedVertexCount
                : baseSharedVertexCount + (4 * resolution);

            int[] triangleArray = triangles.ToArray();
            int flatCount = triangleArray.Length;
            int triCount = flatCount / 3;

            List<int>[] sharedToFlat = new List<int>[totalSharedVerts];
            for (int i = 0; i < totalSharedVerts; i++)
            {
                sharedToFlat[i] = new List<int>(6);
            }

            for (int i = 0; i < flatCount; i++)
            {
                int sharedIndex = triangleArray[i];
                if (sharedIndex >= 0 && sharedIndex < sharedToFlat.Length)
                {
                    sharedToFlat[sharedIndex].Add(i);
                }
            }

            int[][][] edgeNodeFlatIndices = new int[4][][];
            HashSet<int> boundaryFlatIndices = new();

            for (int e = 0; e < 4; e++)
            {
                edgeNodeFlatIndices[e] = new int[boundaryResolution + 1][];

                for (int k = 0; k <= boundaryResolution; k++)
                {
                    int sharedIdx = edgeNodeSharedIndices[e][k];
                    int[] flatIndices = sharedToFlat[sharedIdx].ToArray();
                    edgeNodeFlatIndices[e][k] = flatIndices;
                    for (int f = 0; f < flatIndices.Length; f++)
                    {
                        _ = boundaryFlatIndices.Add(flatIndices[f]);
                    }
                }
            }

            HashSet<int> boundaryTriangles = new();
            for (int t = 0; t < triCount; t++)
            {
                int i0 = t * 3;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                if (boundaryFlatIndices.Contains(i0) ||
                    boundaryFlatIndices.Contains(i1) ||
                    boundaryFlatIndices.Contains(i2))
                {
                    _ = boundaryTriangles.Add(t);
                }
            }

            return new CanonicalEdgeData
            {
                resolution = resolution,
                boundaryMultiplier = boundaryMultiplier,
                boundaryResolution = boundaryResolution,
                flatVertexCount = flatCount,
                sharedVertexCount = totalSharedVerts,
                sharedTriangles = triangleArray,
                edgeNodeSharedIndices = edgeNodeSharedIndices,
                edgeNodeFlatIndices = edgeNodeFlatIndices,
                boundaryFlatIndices = boundaryFlatIndices,
                boundaryTriangles = boundaryTriangles
            };
        }
    }
}
