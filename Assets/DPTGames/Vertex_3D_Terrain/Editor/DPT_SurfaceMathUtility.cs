using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_SurfaceMathUtility
    {
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<EntityId, int> _connectivityVersions = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static double _lastSubdivideCheckTime = -1.0;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static Vector3? _lastSubdivideCheckWorldPos = null;
        private const double SubdivideThrottleSeconds = 0.04;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<EntityId, (int indexCount, int vertexCount, int[] triangles)> _meshTriangleCache = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector3> s_RebuildVerts = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector3> s_RebuildNormals = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector4> s_RebuildTangents = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector2> s_RebuildUVs = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Color32> s_RebuildColors = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector4> s_RebuildUV2 = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector4> s_RebuildUV3 = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<long, int> s_IndexEdgeMidpoints = new(2048, DPT_EdgeKeyComparer.Instance);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<long, Vector3> s_SpatialMidpointPositions = new(2048, DPT_EdgeKeyComparer.Instance);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly HashSet<int> s_SplitReps = new(2048);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<int> s_OverflowTris = new(4096);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<int> s_OverflowTriParents = new(2048);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector3> s_NormVerts = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector3> s_NormNormals = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector4> s_NormTangents = new(32768);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<int> s_LocalTris = new(512);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Vector3> s_LocalFaceNormals = new(512);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<Vector3Int, List<int>> s_PosToFaceIdx = new(1024);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<List<int>> s_PosToFacePool = new(1024);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int s_PosToFacePoolIdx = 0;

        public static int[] GetCachedTriangles(Mesh mesh)
        {
            if (mesh == null)
            {
                return Array.Empty<int>();
            }

            int indexCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) : 0;
            if (indexCount == 0)
            {
                return Array.Empty<int>();
            }

            EntityId id = mesh.GetEntityId();
            if (_meshTriangleCache.TryGetValue(id, out (int indexCount, int vertexCount, int[] triangles) cached) &&
                cached.indexCount == indexCount && cached.vertexCount == mesh.vertexCount && cached.triangles != null)
            {
                return cached.triangles;
            }

            int[] tris = mesh.triangles;
            _meshTriangleCache[id] = (indexCount, mesh.vertexCount, tris);
            return tris;
        }

        public static void InvalidateMeshTriangleCache(Mesh mesh)
        {
            if (mesh != null)
            {
                _ = _meshTriangleCache.Remove(mesh.GetEntityId());
            }
        }

        public static void ResetSubdivideThrottle()
        {
            _lastSubdivideCheckTime = -1.0;
            _lastSubdivideCheckWorldPos = null;
        }
        public static float SmoothStep(float from, float to, float t)
        {
            t = Mathf.Clamp01((t - from) / (to - from));
            return t * t * (3f - (2f * t));
        }

        public static float Remap(float value, float inMin, float inMax, float outMin, float outMax)
        {
            float t = Mathf.InverseLerp(inMin, inMax, value);
            return Mathf.Lerp(outMin, outMax, t);
        }

        public static float CalculateGradientT(Vector3 start, Vector3 end, Vector3 pos, float sharpness, float strength)
        {
            Vector3 dir = end - start;
            float len = dir.magnitude;
            if (len < 0.0001f)
            {
                return 0f;
            }

            Vector3 normDir = dir / len;
            float proj = Vector3.Dot(pos - start, normDir);
            float t = Mathf.Clamp01(proj / len);
            if (sharpness is > 1.01f or < 0.99f)
            {
                float p = Mathf.Max(0.01f, sharpness);
                t = Mathf.Pow(t, p);
            }
            return Mathf.Clamp01(t * strength);
        }
        public static void RelaxVertexSpacing(Mesh mesh, Vector3 worldCenter, float radius, Transform meshTransform, float relaxStrength = 0.45f, bool isSmooth = true)
        {
            if (mesh == null)
            {
                return;
            }

            if (!isSmooth)
            {
                _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, meshTransform);
            }

            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] tris = mesh.triangles;
            int count = verts.Length;
            if (tris == null || tris.Length < 3 || count == 0)
            {
                return;
            }

            if (normals == null || normals.Length != count)
            {
                normals = CalculateTerrainNormals(verts, tris, isSmooth);
                mesh.normals = normals;
            }

            Matrix4x4 l2w = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = meshTransform != null ? meshTransform.worldToLocalMatrix : Matrix4x4.identity;

            float sqrRad = radius * radius;
            Dictionary<Vector3Int, List<int>> posGroups = BuildPositionVertexGroupMap(verts, 0.001f);
            float invTol = 1000f;
            _ = tris.Length / 3;
            Vector3Int[] triKeys = new Vector3Int[tris.Length];
            for (int i = 0; i < tris.Length; i++)
            {
                Vector3 p = verts[tris[i]];
                triKeys[i] = new Vector3Int(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));
            }
            Dictionary<Vector3Int, Dictionary<Vector3Int, float>> cotWeights = new();

            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3Int kA = triKeys[t];
                Vector3Int kB = triKeys[t + 1];
                Vector3Int kC = triKeys[t + 2];

                if (kA == kB || kB == kC || kC == kA)
                {
                    continue;
                }

                Vector3 pA = l2w.MultiplyPoint3x4(verts[tris[t]]);
                Vector3 pB = l2w.MultiplyPoint3x4(verts[tris[t + 1]]);
                Vector3 pC = l2w.MultiplyPoint3x4(verts[tris[t + 2]]);

                Vector3 vAB = pB - pA;
                Vector3 vBC = pC - pB;
                Vector3 vCA = pA - pC;
                float crossC = Vector3.Cross(-vCA, vBC).magnitude;
                float cotC = crossC > 1e-5f ? Mathf.Clamp(Vector3.Dot(-vCA, vBC) / crossC, 0f, 10f) : 0f;
                float crossA = Vector3.Cross(vAB, -vCA).magnitude;
                float cotA = crossA > 1e-5f ? Mathf.Clamp(Vector3.Dot(vAB, -vCA) / crossA, 0f, 10f) : 0f;
                float crossB = Vector3.Cross(-vAB, vBC).magnitude;
                float cotB = crossB > 1e-5f ? Mathf.Clamp(Vector3.Dot(-vAB, vBC) / crossB, 0f, 10f) : 0f;

                AddCotWeight(cotWeights, kA, kB, cotC);
                AddCotWeight(cotWeights, kB, kA, cotC);

                AddCotWeight(cotWeights, kB, kC, cotA);
                AddCotWeight(cotWeights, kC, kB, cotA);

                AddCotWeight(cotWeights, kC, kA, cotB);
                AddCotWeight(cotWeights, kA, kC, cotB);
            }

            Dictionary<(Vector3Int, Vector3Int), int> edgeTriCounts = new(tris.Length);
            static (Vector3Int, Vector3Int) EdgeKey(Vector3Int a, Vector3Int b)
            {
                return a.x < b.x || (a.x == b.x && (a.y < b.y || (a.y == b.y && a.z <= b.z))) ? (a, b) : (b, a);
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                (Vector3Int, Vector3Int) eAB = EdgeKey(triKeys[t], triKeys[t + 1]);
                (Vector3Int, Vector3Int) eBC = EdgeKey(triKeys[t + 1], triKeys[t + 2]);
                (Vector3Int, Vector3Int) eCA = EdgeKey(triKeys[t + 2], triKeys[t]);
                edgeTriCounts[eAB] = edgeTriCounts.TryGetValue(eAB, out int c1) ? c1 + 1 : 1;
                edgeTriCounts[eBC] = edgeTriCounts.TryGetValue(eBC, out int c2) ? c2 + 1 : 1;
                edgeTriCounts[eCA] = edgeTriCounts.TryGetValue(eCA, out int c3) ? c3 + 1 : 1;
            }

            HashSet<Vector3Int> boundaryKeys = new();
            foreach (KeyValuePair<(Vector3Int, Vector3Int), int> kvp in edgeTriCounts)
            {
                if (kvp.Value == 1)
                {
                    _ = boundaryKeys.Add(kvp.Key.Item1);
                    _ = boundaryKeys.Add(kvp.Key.Item2);
                }
            }

            Vector3[] relaxedVerts = (Vector3[])verts.Clone();
            bool verticesChanged = false;

            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                Vector3Int key = kvp.Key;
                if (boundaryKeys.Contains(key))
                {
                    continue;
                }
                List<int> groupIndices = kvp.Value;
                Vector3 samplePos = verts[groupIndices[0]];
                Vector3 wPos = l2w.MultiplyPoint3x4(samplePos);
                float distSqr = (wPos - worldCenter).sqrMagnitude;
                if (distSqr > sqrRad)
                {
                    continue;
                }

                if (!cotWeights.TryGetValue(key, out Dictionary<Vector3Int, float> neighborWeights) || neighborWeights.Count < 2)
                {
                    continue;
                }

                float normDist = Mathf.Sqrt(distSqr) / radius;
                float falloff = Mathf.SmoothStep(1.0f, 0.0f, normDist);

                Vector3 weightedCentroid = Vector3.zero;
                float totalWeight = 0f;

                foreach (KeyValuePair<Vector3Int, float> nw in neighborWeights)
                {
                    Vector3Int nk = nw.Key;
                    float w = nw.Value;
                    if (w <= 0.0001f)
                    {
                        continue;
                    }

                    if (posGroups.TryGetValue(nk, out List<int> nList) && nList.Count > 0)
                    {
                        weightedCentroid += l2w.MultiplyPoint3x4(verts[nList[0]]) * w;
                        totalWeight += w;
                    }
                }

                if (totalWeight < 0.001f)
                {
                    continue;
                }

                weightedCentroid /= totalWeight;

                Vector3 disp = weightedCentroid - wPos;
                int repIdx = groupIndices[0];
                Vector3 norm = (normals != null && repIdx < normals.Length && normals[repIdx].sqrMagnitude > 0.001f)
                    ? l2w.MultiplyVector(normals[repIdx]).normalized
                    : Vector3.up;

                Vector3 tangentDisp = disp - (Vector3.Dot(disp, norm) * norm);
                Vector3 newWPos = wPos + (tangentDisp * (relaxStrength * falloff * 0.5f));
                Vector3 localPos = w2l.MultiplyPoint3x4(newWPos);

                for (int g = 0; g < groupIndices.Count; g++)
                {
                    int idx = groupIndices[g];

                    if ((relaxedVerts[idx] - localPos).sqrMagnitude > 1e-12f)
                    {
                        relaxedVerts[idx] = localPos;
                        verticesChanged = true;
                    }
                }
            }

            if (verticesChanged)
            {
                mesh.vertices = relaxedVerts;
                mesh.normals = CalculateTerrainNormals(relaxedVerts, tris, isSmooth);
                InvalidateConnectivityCache(mesh);
            }
        }

        private static void AddCotWeight(Dictionary<Vector3Int, Dictionary<Vector3Int, float>> cotMap, Vector3Int from, Vector3Int to, float weight)
        {
            if (from == to)
            {
                return;
            }

            if (!cotMap.TryGetValue(from, out Dictionary<Vector3Int, float> map))
            {
                map = new Dictionary<Vector3Int, float>();
                cotMap[from] = map;
            }
            map[to] = map.TryGetValue(to, out float existing) ? existing + weight : weight;
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<EntityId,
            (int triCount,
             int vertCount,
             bool isSmooth,
             int[] repIdx,
             Dictionary<long, int> edgeCounts)>
            _connectivityCache = new();

        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterConnectivityCacheInvalidation()
        {
            UnityEditor.EditorApplication.hierarchyChanged -= HandleMathHierarchyChanged;
            UnityEditor.EditorApplication.hierarchyChanged += HandleMathHierarchyChanged;
            UnityEditor.Undo.undoRedoPerformed -= ClearAllMathCaches;
            UnityEditor.Undo.undoRedoPerformed += ClearAllMathCaches;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleMathSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += HandleMathSceneClosing;
            UnityEditor.EditorApplication.playModeStateChanged -= HandleMathPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleMathPlayModeChanged;
        }

        private static void HandleMathHierarchyChanged()
        {
            if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) ClearAllMathCaches();
        }

        private static void HandleMathPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            ClearAllMathCaches();
            ResetSubdivideThrottle();
        }

        private static void HandleMathSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            ClearAllMathCaches();
        }

        public static void ClearAllMathCaches()
        {
            DPT_BrushMeshCache.Invalidate();
            _connectivityCache.Clear();
            _connectivityVersions.Clear();
            _meshTriangleCache.Clear();
            s_PosToFaceIdx.Clear();
            s_PosToFacePool.Clear();
            s_PosToFacePoolIdx = 0;
        }

        public static void InvalidateConnectivityCache(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            DPT_BrushMeshCache.Invalidate(mesh);
            EntityId id = mesh.GetEntityId();

            _connectivityVersions[id] = _connectivityVersions.TryGetValue(id, out int version) ? version + 1 : 1;

            _ = _connectivityCache.Remove(id);
            InvalidateMeshTriangleCache(mesh);
        }

        private static (int[] repIdx, Dictionary<long, int> edgeCounts)
        GetOrBuildConnectivity(
            Mesh mesh,
            Vector3[] verts,
            int[] tris,
            bool isSmooth)
        {
            EntityId entityId = mesh.GetEntityId();

            if (_connectivityCache.TryGetValue(entityId, out (int triCount, int vertCount, bool isSmooth, int[] repIdx, Dictionary<long, int> edgeCounts) cached) &&
                cached.triCount == tris.Length &&
                cached.vertCount == verts.Length &&
                cached.isSmooth == isSmooth)
            {
                return (cached.repIdx, cached.edgeCounts);
            }

            (int[] repIdx, Dictionary<long, int> edgeCounts) =
                BuildConnectivityFast(verts, tris);

            _connectivityCache[entityId] =
                (tris.Length, verts.Length, isSmooth, repIdx, edgeCounts);

            return (repIdx, edgeCounts);
        }

        private static (int[] repIdx, Dictionary<long, int> edgeCounts) BuildConnectivityFast(Vector3[] verts, int[] tris)
        {
            int vertCount = verts.Length;
            int bucketCount = Mathf.ClosestPowerOfTwo(Mathf.Max(1024, vertCount * 2));
            int mask = bucketCount - 1;

            int[] head = new int[bucketCount];
            System.Array.Fill(head, -1);
            int[] next = new int[vertCount];
            Vector3Int[] keys = new Vector3Int[vertCount];
            float invTol = 1000f;

            for (int i = 0; i < vertCount; i++)
            {
                Vector3 p = verts[i];
                Vector3Int k = new(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));
                keys[i] = k;
                int hash = ((k.x * 73856093) ^ (k.y * 19349663) ^ (k.z * 83492791)) & mask;
                next[i] = head[hash];
                head[hash] = i;
            }

            int[] repIdx = new int[vertCount];
            System.Array.Fill(repIdx, -1);

            for (int i = 0; i < vertCount; i++)
            {
                if (repIdx[i] != -1)
                {
                    continue;
                }

                Vector3Int k = keys[i];
                int hash = ((k.x * 73856093) ^ (k.y * 19349663) ^ (k.z * 83492791)) & mask;
                int curr = head[hash];
                int rep = i;

                while (curr != -1)
                {
                    if (keys[curr] == k && curr < rep)
                    {
                        rep = curr;
                    }
                    curr = next[curr];
                }

                curr = head[hash];
                while (curr != -1)
                {
                    if (keys[curr] == k)
                    {
                        repIdx[curr] = rep;
                    }
                    curr = next[curr];
                }
            }

            Dictionary<long, int> edgeCounts = new(tris.Length, DPT_EdgeKeyComparer.Instance);

            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = repIdx[tris[t]];
                int b = repIdx[tris[t + 1]];
                int c = repIdx[tris[t + 2]];

                if (a != b)
                {
                    long e01 = MakeEdgeKey(a, b);
                    edgeCounts[e01] = edgeCounts.TryGetValue(e01, out int c01) ? c01 + 1 : 1;
                }

                if (b != c)
                {
                    long e12 = MakeEdgeKey(b, c);
                    edgeCounts[e12] = edgeCounts.TryGetValue(e12, out int c12) ? c12 + 1 : 1;
                }

                if (c != a)
                {
                    long e20 = MakeEdgeKey(c, a);
                    edgeCounts[e20] = edgeCounts.TryGetValue(e20, out int c20) ? c20 + 1 : 1;
                }
            }

            return (repIdx, edgeCounts);
        }

        private static bool SubdivideThrottleGateOpen(Vector3? worldPos = null, float radius = 0f)
        {
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            bool distanceTriggered = false;
            if (worldPos.HasValue && radius > 0.05f && _lastSubdivideCheckWorldPos.HasValue)
            {
                float dist = Vector3.Distance(worldPos.Value, _lastSubdivideCheckWorldPos.Value);
                if (dist >= radius * 0.18f)
                {
                    distanceTriggered = true;
                }
            }

            if (!distanceTriggered && (now - _lastSubdivideCheckTime < SubdivideThrottleSeconds))
            {
                return false;
            }

            _lastSubdivideCheckTime = now;
            if (worldPos.HasValue)
            {
                _lastSubdivideCheckWorldPos = worldPos.Value;
            }
            return true;
        }

        public static HashSet<int> GetBoundaryVertexIndices(
            Mesh mesh,
            CanonicalEdgeData topo,
            Transform meshTransform,
            Vector3[] origVerts,
            Vector3? localCenter = null,
            float localReachSqr = 0f)
        {
            HashSet<int> boundaryVerts = new();
            if (mesh == null || origVerts == null || origVerts.Length == 0)
            {
                return boundaryVerts;
            }

            bool filterDist = localCenter.HasValue && localReachSqr > 0f;
            Vector3 lc = filterDist ? localCenter.Value : Vector3.zero;

            List<TileSeam> seams = meshTransform != null ? DPT_TileSeamLedger.GetSeamsForTile(meshTransform.gameObject) : null;
            bool hasSeams = seams != null && seams.Count > 0;

            if (hasSeams)
            {
                GameObject go = meshTransform.gameObject;
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    if (seam == null)
                    {
                        continue;
                    }

                    bool isA = seam.tileAGo == go;
                    bool isB = seam.tileBGo == go;
                    if (!isA && !isB)
                    {
                        continue;
                    }

                    void AddNodeIndices(List<SeamNode> nodes)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        for (int n = 0; n < nodes.Count; n++)
                        {
                            List<int> idxs = isA ? nodes[n].vertIndicesA : nodes[n].vertIndicesB;
                            if (idxs == null)
                            {
                                continue;
                            }

                            for (int k = 0; k < idxs.Count; k++)
                            {
                                int vi = idxs[k];
                                if (vi >= 0 && vi < origVerts.Length)
                                {
                                    if (filterDist && (origVerts[vi] - lc).sqrMagnitude > localReachSqr)
                                    {
                                        continue;
                                    }
                                    _ = boundaryVerts.Add(vi);
                                }
                            }
                        }
                    }
                    AddNodeIndices(seam.nodes);
                    AddNodeIndices(seam.featureNodes);
                }
            }
            if (meshTransform != null &&
                (DPT_SurfaceTileManager.IsPlanetoidTile(meshTransform.gameObject) ||
                 DPT_SurfaceTileManager.IsIslandTile(meshTransform.gameObject)))
            {
                return boundaryVerts;
            }

            (float width, float length, int approxRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            if (topo != null && topo.boundaryFlatIndices != null && origVerts.Length == approxRes * approxRes * 6)
            {
                foreach (int flatIdx in topo.boundaryFlatIndices)
                {
                    if (flatIdx >= 0 && flatIdx < origVerts.Length)
                    {
                        if (filterDist && (origVerts[flatIdx] - lc).sqrMagnitude > localReachSqr)
                        {
                            continue;
                        }
                        _ = boundaryVerts.Add(flatIdx);
                    }
                }
            }
            else if (!hasSeams && boundaryVerts.Count == 0)
            {
                HashSet<int> openBoundarySet = DPT_TileSeamLedger.ComputeTopologicalBoundaryVertices(mesh);
                if (openBoundarySet != null && openBoundarySet.Count > 0)
                {
                    float halfW = width * 0.5f;
                    float halfL = length * 0.5f;
                    float cellSpacing = width / Mathf.Max(1, approxRes);
                    float edgeTol = Mathf.Clamp(cellSpacing * 0.25f, 0.05f, 0.35f);

                    foreach (int vi in openBoundarySet)
                    {
                        if (vi < 0 || vi >= origVerts.Length)
                        {
                            continue;
                        }

                        Vector3 p = origVerts[vi];
                        if (filterDist && (p - lc).sqrMagnitude > localReachSqr)
                        {
                            continue;
                        }

                        if (Mathf.Abs(Mathf.Abs(p.x) - halfW) <= edgeTol || Mathf.Abs(Mathf.Abs(p.z) - halfL) <= edgeTol)
                        {
                            _ = boundaryVerts.Add(vi);
                        }
                    }
                }
            }

            return boundaryVerts;
        }

        public static bool ShouldSplitEdgeInTriangle(Vector3 pA, Vector3 pB, Vector3 pOpposite, float sqrMaxLen, float sqrDiagMaxLen)
        {
            float dEdge = (pB - pA).sqrMagnitude;
            if (dEdge <= sqrMaxLen)
            {
                return false;
            }

            if (dEdge > sqrDiagMaxLen)
            {
                return true;
            }
            float dOppA = (pOpposite - pA).sqrMagnitude;
            float dOppB = (pOpposite - pB).sqrMagnitude;
            bool isHypotenuse = dEdge >= dOppA && dEdge >= dOppB;
            bool legsWithinLimit = dOppA <= (sqrMaxLen * 1.08f) && dOppB <= (sqrMaxLen * 1.08f);
            return !isHypotenuse || !legsWithinLimit;
        }

        public static void EnforceLongestEdgeConformity(
            Vector3[] origVerts,
            int[] origTris,
            HashSet<long> edgesToSplit,
            HashSet<long> forbiddenEdges,
            Dictionary<long, int> edgeCounts,
            int[] repIdx,
            Vector3? localCenter = null,
            float localReachSqr = 0f,
            float sqrMaxLen = 0f)
        {
            if (edgesToSplit == null || edgesToSplit.Count == 0 || origTris == null || origVerts == null)
            {
                return;
            }

            bool filterDist = localCenter.HasValue && localReachSqr > 0f;
            Vector3 lc = filterDist ? localCenter.Value : Vector3.zero;
            float reachSqr = localReachSqr * 1.6f;
            float minSqrLen = sqrMaxLen > 0f ? (sqrMaxLen * 0.20f) : 0f;
            bool addedLongest;
            int maxConformityPasses = 3;
            do
            {
                addedLongest = false;
                maxConformityPasses--;
                for (int t = 0; t < origTris.Length; t += 3)
                {
                    int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];

                    if (filterDist)
                    {
                        Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                        if ((p0 - lc).sqrMagnitude > reachSqr &&
                            (p1 - lc).sqrMagnitude > reachSqr &&
                            (p2 - lc).sqrMagnitude > reachSqr)
                        {
                            continue;
                        }
                    }

                    long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                    long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                    long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                    bool s01 = edgesToSplit.Contains(e01);
                    bool s12 = edgesToSplit.Contains(e12);
                    bool s20 = edgesToSplit.Contains(e20);

                    if (s01 || s12 || s20)
                    {
                        Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                        float d01 = (p1 - p0).sqrMagnitude;
                        float d12 = (p2 - p1).sqrMagnitude;
                        float d20 = (p0 - p2).sqrMagnitude;

                        long longest = e01;
                        float maxD = d01;
                        if (d12 > maxD) { maxD = d12; longest = e12; }
                        if (d20 > maxD) { maxD = d20; longest = e20; }

                        if (minSqrLen > 0f && maxD < minSqrLen)
                        {
                            continue;
                        }

                        if (!edgesToSplit.Contains(longest) && !forbiddenEdges.Contains(longest) &&
                            edgeCounts.TryGetValue(longest, out int cL) && cL > 1)
                        {
                            if (edgesToSplit.Add(longest))
                            {
                                addedLongest = true;
                            }
                        }
                    }
                }
            } while (addedLongest && maxConformityPasses > 0);
        }

        public static bool SubdivideBiomeBoundaryEdges(
            Mesh mesh,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            int targetBiomeID,
            Transform meshTransform,
            bool isSmooth = true)
        {
            if (mesh == null || maxEdgeLength < 0.05f)
            {
                return false;
            }

            if (!SubdivideThrottleGateOpen(worldCenter, radius))
            {
                return false;
            }

            Vector3[] origVerts = mesh.vertices;
            int[] origTris = GetCachedTriangles(mesh);
            Color32[] origCols = mesh.colors32;
            if (origVerts == null || origTris == null || origTris.Length < 3 || origCols == null || origCols.Length != origVerts.Length)
            {
                return false;
            }

            Matrix4x4 l2w = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = meshTransform != null ? meshTransform.worldToLocalMatrix : Matrix4x4.identity;
            Vector3 localCenter = w2l.MultiplyPoint3x4(worldCenter);
            float scaleX = meshTransform != null ? Mathf.Max(0.0001f, meshTransform.lossyScale.x) : 1f;
            float localMaxLen = maxEdgeLength / scaleX;
            _ = localMaxLen * localMaxLen;
            float localRad = radius / scaleX;
            float localReach = localRad + localMaxLen;
            float localReachSqr = localReach * localReach;

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            bool hasUV2 = uv2.Count == origVerts.Length;

            int GetDominantBiome(int vIdx)
            {
                Color32 c = origCols[vIdx];
                if (!hasUV2)
                {
                    return c.r;
                }

                Vector4 u = uv2[vIdx];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                return w1 > w0 && w1 >= w2 ? c.g : w2 > w0 && w2 > w1 ? c.b : c.r;
            }

            (_, _, int approxRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            CanonicalEdgeData topo = DPT_CanonicalTileTopology.GetTopology(approxRes);
            HashSet<int> boundaryVerts = GetBoundaryVertexIndices(mesh, topo, meshTransform, origVerts, localCenter, localReachSqr);

            bool IsBoundaryEdge(int a, int b)
            {
                return boundaryVerts != null && (boundaryVerts.Contains(a) || boundaryVerts.Contains(b));
            }

            (int[] repIdx, Dictionary<long, int> edgeCounts) = GetOrBuildConnectivity(mesh, origVerts, origTris, isSmooth);
            HashSet<long> spatialEdgesToSplit = new(DPT_EdgeKeyComparer.Instance);

            HashSet<long> forbiddenEdges = new(DPT_EdgeKeyComparer.Instance);
            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];
                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                if (IsBoundaryEdge(i0, i1))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i0], repIdx[i1]));
                }
                if (IsBoundaryEdge(i1, i2))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i1], repIdx[i2]));
                }
                if (IsBoundaryEdge(i2, i0))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i2], repIdx[i0]));
                }
            }

            float sqrRad = radius * radius;
            float sqrMaxLen = maxEdgeLength * maxEdgeLength;
            float sqrDiagMaxLen = sqrMaxLen * 2.15f;

            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];

                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];

                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                int b0 = GetDominantBiome(i0);
                int b1 = GetDominantBiome(i1);
                int b2 = GetDominantBiome(i2);

                bool isBoundary = (b0 != b1) || (b1 != b2) || (b0 != b2) ||
                                  ((b0 == targetBiomeID || b1 == targetBiomeID || b2 == targetBiomeID) &&
                                   (b0 != targetBiomeID || b1 != targetBiomeID || b2 != targetBiomeID));

                if (!isBoundary)
                {
                    continue;
                }

                Vector3 w0 = l2w.MultiplyPoint3x4(p0);
                Vector3 w1 = l2w.MultiplyPoint3x4(p1);
                Vector3 w2 = l2w.MultiplyPoint3x4(p2);

                long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                if (!forbiddenEdges.Contains(e01) &&
                    (b0 != b1 || b0 == targetBiomeID || b1 == targetBiomeID) &&
                    edgeCounts.TryGetValue(e01, out int c01) && c01 > 1 &&
                    (((w0 + w1) * 0.5f) - worldCenter).sqrMagnitude <= sqrRad * 1.08f &&
                    ShouldSplitEdgeInTriangle(w0, w1, w2, sqrMaxLen, sqrDiagMaxLen))
                {
                    _ = spatialEdgesToSplit.Add(e01);
                }

                if (!forbiddenEdges.Contains(e12) &&
                    (b1 != b2 || b1 == targetBiomeID || b2 == targetBiomeID) &&
                    edgeCounts.TryGetValue(e12, out int c12) && c12 > 1 &&
                    (((w1 + w2) * 0.5f) - worldCenter).sqrMagnitude <= sqrRad * 1.08f &&
                    ShouldSplitEdgeInTriangle(w1, w2, w0, sqrMaxLen, sqrDiagMaxLen))
                {
                    _ = spatialEdgesToSplit.Add(e12);
                }

                if (!forbiddenEdges.Contains(e20) &&
                    (b2 != b0 || b2 == targetBiomeID || b0 == targetBiomeID) &&
                    edgeCounts.TryGetValue(e20, out int c20) && c20 > 1 &&
                    (((w2 + w0) * 0.5f) - worldCenter).sqrMagnitude <= sqrRad * 1.08f &&
                    ShouldSplitEdgeInTriangle(w2, w0, w1, sqrMaxLen, sqrDiagMaxLen))
                {
                    _ = spatialEdgesToSplit.Add(e20);
                }
            }

            EnforceLongestEdgeConformity(origVerts, origTris, spatialEdgesToSplit, forbiddenEdges, edgeCounts, repIdx, localCenter, localReachSqr, sqrMaxLen);
            spatialEdgesToSplit.ExceptWith(forbiddenEdges);
            bool modified = spatialEdgesToSplit.Count > 0 && RebuildSubdividedMesh(mesh, origVerts, origTris, spatialEdgesToSplit, repIdx, out _);
            if (modified && meshTransform != null)
            {
                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(meshTransform.gameObject, mesh);
            }

            return modified;
        }
        public static bool SubdivideStretchedEdges(Mesh mesh, Vector3 worldCenter, float radius, float maxEdgeLength, Transform meshTransform, bool isSmooth = true)
        {
            if (mesh == null || maxEdgeLength < 0.05f)
            {
                return false;
            }

            if (!SubdivideThrottleGateOpen(worldCenter, radius))
            {
                return false;
            }

            bool modified = SubdividePass(mesh, worldCenter, radius, maxEdgeLength, meshTransform, isSmooth, out _);
            if (modified && meshTransform != null)
            {
                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(meshTransform.gameObject, mesh);
            }

            return modified;
        }

        public static bool SubdivideMultiTileStretchedEdges(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            bool isSmooth = true)
        {
            if (tiles == null || tiles.Count == 0 || maxEdgeLength < 0.05f)
            {
                return false;
            }

            if (!SubdivideThrottleGateOpen(worldCenter, radius))
            {
                return false;
            }

            if (tiles.Count == 1)
            {
                return SubdivideStretchedEdgesUnthrottled(tiles[0].mesh, worldCenter, radius, maxEdgeLength, tiles[0].transform, isSmooth);
            }

            bool anyModified = SubdivideMatchedSurfaceSeams(tiles, worldCenter, radius, maxEdgeLength, isSmooth);
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh == null || tiles[t].transform == null)
                {
                    continue;
                }

                Vector3 localCenter = tiles[t].transform.InverseTransformPoint(worldCenter);
                float localReach = radius * 1.5f / Mathf.Max(0.001f, tiles[t].transform.lossyScale.x);
                if (tiles[t].mesh.bounds.SqrDistance(localCenter) <= localReach * localReach)
                {
                    if (SubdivideStretchedEdgesUnthrottled(tiles[t].mesh, worldCenter, radius, maxEdgeLength, tiles[t].transform, isSmooth))
                    {
                        anyModified = true;
                    }
                }
            }
            if (anyModified)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, isSmooth, worldCenter, radius * 1.5f, updateColliders: false, uploadMeshData: false);
            }
            return anyModified;
        }
        public static bool SubdivideMultiTileStretchedEdgesUnthrottled(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            bool isSmooth,
            out int[] outParentTriangles)
        {
            outParentTriangles = null;
            if (tiles == null || tiles.Count == 0 || maxEdgeLength < 0.05f)
            {
                return false;
            }

            if (tiles.Count == 1)
            {
                return SubdivideStretchedEdgesUnthrottled(tiles[0].mesh, worldCenter, radius, maxEdgeLength, tiles[0].transform, isSmooth, out outParentTriangles);
            }

            Dictionary<Mesh, int[]> seamParents = new();
            bool anyModified = SubdivideMatchedSurfaceSeams(tiles, worldCenter, radius, maxEdgeLength, isSmooth, seamParents);
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh == null || tiles[t].transform == null)
                {
                    continue;
                }

                if (seamParents.TryGetValue(tiles[t].mesh, out int[] pairedParents))
                {
                    outParentTriangles = pairedParents;
                }

                Vector3 localCenter = tiles[t].transform.InverseTransformPoint(worldCenter);
                float localReach = radius * 1.5f / Mathf.Max(0.001f, tiles[t].transform.lossyScale.x);
                if (tiles[t].mesh.bounds.SqrDistance(localCenter) <= localReach * localReach)
                {
                    if (SubdivideStretchedEdgesUnthrottled(tiles[t].mesh, worldCenter, radius, maxEdgeLength, tiles[t].transform, isSmooth, out int[] pTris))
                    {
                        anyModified = true;
                        if (seamParents.TryGetValue(tiles[t].mesh, out int[] originalParents))
                        {
                            for (int i = 0; i < pTris.Length; i++)
                            {
                                pTris[i] = originalParents[pTris[i]];
                            }
                        }

                        outParentTriangles = pTris;
                    }
                }
            }
            if (anyModified)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, isSmooth, worldCenter, radius * 1.5f, updateColliders: false, uploadMeshData: false);
            }
            return anyModified;
        }
        public static bool SubdivideCarveStretchedEdges(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 worldCenter, float radius, float maxEdgeLength, bool isSmooth)
        {
            if (tiles == null || maxEdgeLength < 0.05f)
            {
                return false;
            }

            bool modified = tiles.Count > 1 && SubdivideMatchedSurfaceSeams(tiles, worldCenter, radius, maxEdgeLength, isSmooth);
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.mesh == null || tile.transform == null)
                {
                    continue;
                }

                Vector3 localCenter = tile.transform.InverseTransformPoint(worldCenter);
                float localReach = radius * 1.5f / Mathf.Max(0.001f, tile.transform.lossyScale.x);
                if (tile.mesh.bounds.SqrDistance(localCenter) > localReach * localReach)
                {
                    continue;
                }

                if (!SubdividePass(tile.mesh, worldCenter, radius, maxEdgeLength, tile.transform,
                    isSmooth, out _, preferLongestEdge: true))
                {
                    continue;
                }

                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(tile.gameObject, tile.mesh);
                modified = true;
            }
            if (modified && tiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, isSmooth, worldCenter, radius * 1.5f,
                    updateColliders: false, uploadMeshData: false);
            }

            return modified;
        }

        public static bool SubdivideMultiTileStretchedEdgesUnthrottled(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            bool isSmooth = true)
        {
            return SubdivideMultiTileStretchedEdgesUnthrottled(tiles, worldCenter, radius, maxEdgeLength, isSmooth, out _);
        }

        private static bool SubdivideMatchedSurfaceSeams(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, Vector3 center,
            float radius, float maxEdgeLength, bool isSmooth, Dictionary<Mesh, int[]> parentTriangles = null)
        {
            Dictionary<GameObject, DPT_GroundBrushUtility.TerrainTileContext> byObject = new();
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.gameObject != null && tile.mesh != null && tile.transform != null &&
                    DPT_Vertex3DTerrainUI.IsTileSculptable(tile.gameObject))
                {
                    byObject[tile.gameObject] = tile;
                }
            }

            Dictionary<Mesh, (Vector3[] vertices, int[] triangles, int[] representatives, Dictionary<long, int> counts, HashSet<long> protectedEdges)> originals = new();
            Dictionary<Mesh, HashSet<long>> splits = new();
            List<(List<SeamNode> list, int index, SeamNode node)> additions = new();
            float reachSqr = radius * radius * 1.08f;
            float maxSqr = maxEdgeLength * maxEdgeLength;

            (Vector3[] vertices, int[] triangles, int[] representatives, Dictionary<long, int> counts, HashSet<long> protectedEdges)
                GetData(DPT_GroundBrushUtility.TerrainTileContext tile)
            {
                if (!originals.TryGetValue(tile.mesh, out var data))
                {
                    Vector3[] vertices = tile.mesh.vertices;
                    int[] triangles = GetCachedTriangles(tile.mesh);
                    var (representatives, counts) = GetOrBuildConnectivity(tile.mesh, vertices, triangles, isSmooth);
                    HashSet<long> protectedEdges = new(DPT_EdgeKeyComparer.Instance);
                    if (DPT_EditingMaskUtility.Active)
                    {
                        if (tile.mesh.subMeshCount != 1)
                        {
                            protectedEdges.UnionWith(counts.Keys);
                        }
                        else
                        {
                            DPT_EditingMaskUtility.ProtectEdges(tile.mesh, triangles, representatives, protectedEdges);
                        }
                    }
                    data = (vertices, triangles, representatives, counts, protectedEdges);
                    originals.Add(tile.mesh, data);
                }
                return data;
            }

            bool GetEdge(DPT_GroundBrushUtility.TerrainTileContext tile, List<int> from, List<int> to,
                out long key, out Vector3 a, out Vector3 b)
            {
                key = 0; a = b = default;
                if (from == null || to == null || from.Count == 0 || to.Count == 0)
                {
                    return false;
                }

                var (vertices, triangles, representatives, counts, protectedEdges) = GetData(tile);
                int i = from[0], j = to[0];
                if ((uint)i >= (uint)vertices.Length || (uint)j >= (uint)vertices.Length)
                {
                    return false;
                }

                key = MakeEdgeKey(representatives[i], representatives[j]);
                if (!counts.TryGetValue(key, out int count) || count != 1 || protectedEdges.Contains(key))
                {
                    return false;
                }

                a = tile.transform.TransformPoint(vertices[i]); b = tile.transform.TransformPoint(vertices[j]);
                return true;
            }

            foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTiles(tiles))
            {
                if (seam.tileAGo == null || seam.tileBGo == null ||
                    !byObject.TryGetValue(seam.tileAGo, out var tileA) ||
                    !byObject.TryGetValue(seam.tileBGo, out var tileB) || tileA.mesh == tileB.mesh)
                {
                    continue;
                }

                HashSet<long> scheduled = new(DPT_EdgeKeyComparer.Instance);
                void Schedule(SeamNode left, SeamNode right, List<SeamNode> list, int index)
                {
                    Vector3 hint = tileA.transform.TransformPoint((left.localPosA + right.localPosA) * .5f);
                    if ((hint - center).sqrMagnitude > reachSqr ||
                        (tileA.transform.TransformPoint(right.localPosA) - tileA.transform.TransformPoint(left.localPosA)).sqrMagnitude <= maxSqr)
                    {
                        return;
                    }

                    if (!GetEdge(tileA, left.vertIndicesA, right.vertIndicesA, out long edgeA, out Vector3 a0, out Vector3 a1) ||
                        !GetEdge(tileB, left.vertIndicesB, right.vertIndicesB, out long edgeB, out Vector3 b0, out Vector3 b1) ||
                        (a0 - b0).sqrMagnitude > 1e-8f || (a1 - b1).sqrMagnitude > 1e-8f || !scheduled.Add(edgeA))
                    {
                        return;
                    }

                    Vector3 midpoint = (a0 + a1 + b0 + b1) * .25f;
                    if (!splits.TryGetValue(tileA.mesh, out var aSplits))
                    {
                        splits.Add(tileA.mesh, aSplits = new(DPT_EdgeKeyComparer.Instance));
                    }

                    if (!splits.TryGetValue(tileB.mesh, out var bSplits))
                    {
                        splits.Add(tileB.mesh, bSplits = new(DPT_EdgeKeyComparer.Instance));
                    }

                    _ = aSplits.Add(edgeA); _ = bSplits.Add(edgeB);
                    additions.Add((list, index, new SeamNode
                    {
                        localPosA = tileA.transform.InverseTransformPoint(midpoint),
                        localPosB = tileB.transform.InverseTransformPoint(midpoint),
                        arcLength = (left.arcLength + right.arcLength) * .5f
                    }));
                }

                for (int n = 0; n + 1 < seam.nodes.Count; n++)
                {
                    Schedule(seam.nodes[n], seam.nodes[n + 1], seam.nodes, n + 1);
                }

                if (seam.featureNodes == null || seam.featureNodes.Count == 0)
                {
                    continue;
                }

                Bounds featureBounds = new(tileA.transform.TransformPoint(seam.featureNodes[0].localPosA), Vector3.zero);
                foreach (SeamNode node in seam.featureNodes)
                {
                    featureBounds.Encapsulate(tileA.transform.TransformPoint(node.localPosA));
                }

                if (featureBounds.SqrDistance(center) > reachSqr)
                {
                    continue;
                }

                var (vertices, triangles, representatives, counts, protectedEdges) = GetData(tileA);
                Dictionary<int, SeamNode> nodeByVertex = new();
                HashSet<int> featureVertices = new();
                void IndexNodes(List<SeamNode> nodes, bool feature)
                {
                    if (nodes == null)
                    {
                        return;
                    }

                    foreach (SeamNode node in nodes)
                    {
                        if (node == null || node.vertIndicesA == null)
                        {
                            continue;
                        }

                        foreach (int vertex in node.vertIndicesA)
                        {
                            if ((uint)vertex >= (uint)vertices.Length)
                            {
                                continue;
                            }

                            int representative = representatives[vertex];
                            nodeByVertex[representative] = node;
                            if (feature)
                            {
                                _ = featureVertices.Add(representative);
                            }
                        }
                    }
                }
                IndexNodes(seam.nodes, false); IndexNodes(seam.featureNodes, true);
                foreach (var edge in counts)
                {
                    if (edge.Value != 1)
                    {
                        continue;
                    }

                    int a = (int)(edge.Key >> 32), b = (int)(edge.Key & 0xffffffff);
                    if ((featureVertices.Contains(a) || featureVertices.Contains(b)) &&
                        nodeByVertex.TryGetValue(a, out SeamNode left) && nodeByVertex.TryGetValue(b, out SeamNode right))
                    {
                        Schedule(left, right, seam.featureNodes, -1);
                    }
                }
            }
            if (splits.Count == 0)
            {
                return false;
            }

            foreach (var split in splits)
            {
                var (vertices, triangles, representatives, _, _) = originals[split.Key];
                _ = RebuildSubdividedMesh(split.Key, vertices, triangles, split.Value, representatives, out int[] parents);
                if (parentTriangles != null)
                {
                    parentTriangles[split.Key] = parents;
                }
            }
            for (int n = additions.Count - 1; n >= 0; n--)
            {
                var (list, index, node) = additions[n];
                if (index < 0)
                {
                    list.Add(node);
                }
                else
                {
                    list.Insert(index, node);
                }
            }
            foreach (var tile in byObject.Values)
            {
                if (splits.ContainsKey(tile.mesh))
                {
                    DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(tile.gameObject, tile.mesh);
                }
            }

            DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache();
            return true;
        }

        internal static bool MatchTileBorderTopology(Mesh meshA, Mesh meshB, Transform transformA, Transform transformB,
            ref List<int>[] nodesA, ref List<int>[] nodesB, bool reversed)
        {
            if (nodesA == null || nodesB == null || nodesA.Length < 2 || nodesB.Length < 2)
            {
                return false;
            }

            foreach (List<int> node in nodesA)
            {
                if (node == null || node.Count == 0)
                {
                    return false;
                }
            }

            foreach (List<int> node in nodesB)
            {
                if (node == null || node.Count == 0)
                {
                    return false;
                }
            }

            List<List<int>> a = new(nodesA);
            List<List<int>> b = new(nodesB);
            if (reversed)
            {
                b.Reverse();
            }

            bool IsOpenChain(Mesh mesh, List<List<int>> nodes)
            {
                Vector3[] vertices = mesh.vertices; var triangles = GetCachedTriangles(mesh);
                (int[] representatives, Dictionary<long, int> counts) = GetOrBuildConnectivity(mesh, vertices, triangles, true);
                for (int i = 0; i + 1 < nodes.Count; i++)
                {
                    int from = nodes[i][0], to = nodes[i + 1][0];
                    if (from < 0 || to < 0 || from >= vertices.Length || to >= vertices.Length ||
                        !counts.TryGetValue(MakeEdgeKey(representatives[from], representatives[to]), out int count) || count != 1)
                    {
                        return false;
                    }
                }
                return true;
            }
            if (!IsOpenChain(meshA, a) || !IsOpenChain(meshB, b))
            {
                return false;
            }

            List<float> Parameters(Mesh mesh, Transform transform, List<List<int>> nodes, out float length)
            {
                Vector3[] vertices = mesh.vertices; List<float> values = new()
                { 0f }; length = 0f;
                for (int i = 1; i < nodes.Count; i++)
                {
                    length += Vector3.Distance(transform.TransformPoint(vertices[nodes[i - 1][0]]), transform.TransformPoint(vertices[nodes[i][0]]));
                    values.Add(length);
                }
                if (length <= 0.0001f)
                {
                    return null;
                }

                for (int i = 1; i < values.Count; i++)
                {
                    values[i] /= length;
                }

                return values;
            }
            List<float> uA = Parameters(meshA, transformA, a, out float lengthA);
            List<float> uB = Parameters(meshB, transformB, b, out float lengthB);
            if (uA == null || uB == null)
            {
                return false;
            }

            Vector3 scaleA = transformA.lossyScale, scaleB = transformB.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(scaleA.x), Mathf.Abs(scaleA.y), Mathf.Abs(scaleA.z),
                Mathf.Abs(scaleB.x), Mathf.Abs(scaleB.y), Mathf.Abs(scaleB.z));
            float parameterTolerance = Mathf.Max(0.000001f, .002f * maxScale / Mathf.Max(lengthA, lengthB));
            for (int i = 1; i + 1 < uB.Count; i++)
            {
                int insertion = uA.BinarySearch(uB[i]);
                if (insertion >= 0)
                {
                    continue;
                }

                insertion = ~insertion;
                int nearest = Mathf.Clamp(insertion, 0, uA.Count - 1);
                if (insertion > 0 && Mathf.Abs(uA[insertion - 1] - uB[i]) < Mathf.Abs(uA[nearest] - uB[i]))
                {
                    nearest = insertion - 1;
                }

                if (Mathf.Abs(uA[nearest] - uB[i]) <= parameterTolerance && uA[nearest] > uB[i - 1] && uA[nearest] < uB[i + 1])
                {
                    uB[i] = uA[nearest];
                }
            }
            List<float> targets = new(uA); targets.AddRange(uB); targets.Sort();
            for (int i = targets.Count - 1; i > 0; i--)
            {
                if (targets[i] - targets[i - 1] < 0.000001f)
                {
                    targets.RemoveAt(i);
                }
            }

            void Refine(Mesh mesh, List<List<int>> nodes, List<float> values)
            {
                if (nodes.Count >= targets.Count)
                {
                    return;
                }

                Vector3[] vertices = mesh.vertices;
                while (nodes.Count < targets.Count)
                {
                    var triangles = GetCachedTriangles(mesh);
                    (int[] representatives, Dictionary<long, int> counts) = GetOrBuildConnectivity(mesh, vertices, triangles, true);
                    HashSet<long> splits = new(DPT_EdgeKeyComparer.Instance);
                    Dictionary<long, float> fractions = new(DPT_EdgeKeyComparer.Instance);
                    List<(int index, float u, Vector3 position)> inserts = new();
                    for (int i = 0; i + 1 < nodes.Count; i++)
                    {
                        List<float> missing = new();
                        foreach (float u in targets)
                        {
                            if (u > values[i] + 0.000001f && u < values[i + 1] - 0.000001f)
                            {
                                missing.Add(u);
                            }
                        }

                        if (missing.Count == 0)
                        {
                            continue;
                        }

                        int r0 = representatives[nodes[i][0]], r1 = representatives[nodes[i + 1][0]];
                        long key = MakeEdgeKey(r0, r1);
                        if (!counts.TryGetValue(key, out int count) || count != 1)
                        {
                            throw new InvalidOperationException("Tile border is not an open mesh edge.");
                        }

                        float value = missing[missing.Count / 2];
                        float fraction = (value - values[i]) / (values[i + 1] - values[i]);
                        _ = splits.Add(key); fractions[key] = r0 < r1 ? fraction : 1f - fraction;
                        inserts.Add((i + 1, value, Vector3.Lerp(vertices[r0], vertices[r1], fraction)));
                    }
                    if (splits.Count == 0)
                    {
                        break;
                    }

                    List<Vector3> positions = new(); foreach (List<int> node in nodes)
                    {
                        positions.Add(vertices[node[0]]);
                    }

                    _ = RebuildSubdividedMesh(mesh, vertices, triangles, splits, representatives, out _, fractions);
                    for (int i = inserts.Count - 1; i >= 0; i--)
                    {
                        positions.Insert(inserts[i].index, inserts[i].position); values.Insert(inserts[i].index, inserts[i].u);
                    }
                    // The subdivision above replaces the mesh.
#pragma warning disable UNT0042
                    vertices = mesh.vertices;
#pragma warning restore UNT0042
                    Dictionary<Vector3Int, List<int>> groups = BuildPositionVertexGroupMap(vertices, 0.0001f);
                    nodes.Clear();
                    foreach (Vector3 position in positions)
                    {
                        Vector3Int key = new(Mathf.RoundToInt(position.x * 10000f), Mathf.RoundToInt(position.y * 10000f), Mathf.RoundToInt(position.z * 10000f));
                        if (groups.TryGetValue(key, out List<int> group))
                        {
                            nodes.Add(new List<int>(group));
                        }
                        else
                        {
                            List<int> indices = new(); for (int i = 0; i < vertices.Length; i++)
                            {
                                if ((vertices[i] - position).sqrMagnitude < 1e-8f)
                                {
                                    indices.Add(i);
                                }
                            }

                            nodes.Add(indices);
                        }
                    }
                }
            }
            Refine(meshA, a, uA); Refine(meshB, b, uB);
            if (a.Count != b.Count)
            {
                return false;
            }

            nodesA = a.ToArray(); if (reversed)
            {
                b.Reverse();
            }

            nodesB = b.ToArray();
            DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(transformA.gameObject, meshA);
            DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(transformB.gameObject, meshB);
            return true;
        }

        private static HashSet<long> GetUnpairedBorderEdges(Mesh mesh, Transform transform, Vector3[] vertices,
            int[] representatives, Dictionary<long, int> edgeCounts, Vector3 center, float reachSquared)
        {
            HashSet<long> result = new(DPT_EdgeKeyComparer.Instance);
            if (transform == null || DPT_SurfaceTileManager.IsIslandTile(transform.gameObject))
            {
                return result;
            }

            HashSet<long> shared = new(DPT_EdgeKeyComparer.Instance);
            HashSet<int> features = new();
            foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTile(transform.gameObject))
            {
                bool sideA = seam.tileAGo == transform.gameObject;
                if ((sideA ? seam.tileBGo : seam.tileAGo) == null)
                {
                    continue;
                }

                foreach (SeamNode node in seam.featureNodes)
                {
                    foreach (int vertex in sideA ? node.vertIndicesA : node.vertIndicesB)
                    {
                        if (vertex >= 0 && vertex < representatives.Length)
                        {
                            _ = features.Add(representatives[vertex]);
                        }
                    }
                }

                for (int i = 0; i + 1 < seam.nodes.Count; i++)
                {
                    List<int> a = sideA ? seam.nodes[i].vertIndicesA : seam.nodes[i].vertIndicesB;
                    List<int> b = sideA ? seam.nodes[i + 1].vertIndicesA : seam.nodes[i + 1].vertIndicesB;
                    if (a.Count > 0 && b.Count > 0 && a[0] < vertices.Length && b[0] < vertices.Length)
                    {
                        _ = shared.Add(MakeEdgeKey(representatives[a[0]], representatives[b[0]]));
                    }
                }
            }
            bool hasCandidate = false;
            foreach (KeyValuePair<long, int> edge in edgeCounts)
            {
                if (edge.Value == 1 && !shared.Contains(edge.Key))
                {
                    int a = (int)(edge.Key >> 32), b = (int)(edge.Key & 0xffffffff);
                    if ((((vertices[a] + vertices[b]) * .5f) - center).sqrMagnitude <= reachSquared)
                    { hasCandidate = true; break; }
                }
            }

            if (!hasCandidate)
            {
                return result;
            }

            (float width, float length, int resolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            DPT_CanonicalTileTopology.EdgeNodeLookup lookup = new();
            foreach (TileEdge edge in new[] { TileEdge.South_NegZ, TileEdge.North_PosZ, TileEdge.West_NegX, TileEdge.East_PosX })
            {
                List<int>[] nodes = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(mesh, vertices, edge, resolution, width, length, lookup: lookup);
                if (nodes == null)
                {
                    continue;
                }

                for (int i = 0; i + 1 < nodes.Length; i++)
                {
                    if (nodes[i].Count > 0 && nodes[i + 1].Count > 0)
                    {
                        long key = MakeEdgeKey(representatives[nodes[i][0]], representatives[nodes[i + 1][0]]);
                        if (!shared.Contains(key) && !features.Contains(representatives[nodes[i][0]]) &&
                            !features.Contains(representatives[nodes[i + 1][0]]))
                        {
                            _ = result.Add(key);
                        }
                    }
                }
            }
            return result;
        }

        public static bool SubdivideStretchedEdgesUnthrottled(
            Mesh mesh,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            Transform meshTransform,
            bool isSmooth,
            out int[] outParentTriangles)
        {
            outParentTriangles = null;
            if (mesh == null)
            {
                return false;
            }

            bool modified = SubdividePass(mesh, worldCenter, radius, maxEdgeLength, meshTransform, isSmooth, out outParentTriangles);
            if (modified && meshTransform != null)
            {
                DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(meshTransform.gameObject, mesh);
            }

            return modified;
        }

        public static bool SubdivideStretchedEdgesUnthrottled(
            Mesh mesh,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            Transform meshTransform,
            bool isSmooth)
        {
            return SubdivideStretchedEdgesUnthrottled(mesh, worldCenter, radius, maxEdgeLength, meshTransform, isSmooth, out _);
        }


        public static bool SubdivideSplineCorridor(
                    Mesh mesh,
                    List<SplineNode> nodes,
                    bool isClosed,
                    float totalCorridorWidth,
                    float maxEdgeLength,
                    Transform meshTransform,
                    float maxVerticalDistance = 6.0f)
        {
            if (mesh == null || maxEdgeLength < 0.05f || nodes == null || nodes.Count < 2)
            {
                return false;
            }

            List<(float distance, float t, Vector3 pos)> lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, 25);
            return lut != null && lut.Count >= 2 && SubdivideSplineCorridorPass(mesh, nodes, isClosed, lut, totalCorridorWidth, maxEdgeLength, meshTransform, maxVerticalDistance);
        }

        public readonly struct StepBoundaryParams
        {
            public readonly float stepHeight;
            public readonly float stepDepth;
            public readonly float heightOffset;
            public readonly float riserBevel;

            public StepBoundaryParams(
                float stepHeight,
                float stepDepth,
                float heightOffset,
                float riserBevel)
            {
                this.stepHeight = stepHeight;
                this.stepDepth = stepDepth;
                this.heightOffset = heightOffset;
                this.riserBevel = riserBevel;
            }
            public StepBoundaryParams(
                float stepHeight,
                float heightOffset,
                float riserBevel)
                : this(stepHeight, 0f, heightOffset, riserBevel)
            {
            }
        }
        public const float HardRiserBevelThreshold = 0.001f;
        public const int StepBevelSegments = 3;

        public static float ComputeStepUnitsAt(
            Vector3 worldPos,
            Vector3 referenceUp,
            List<SplineNode> nodes,
            bool isClosed,
            List<(float distance, float t, Vector3 pos)> lut,
            float stepHeight,
            float heightOffset)
        {
            return ComputeStepUnitsAt(
                worldPos,
                referenceUp,
                nodes,
                isClosed,
                lut,
                stepHeight,
                0f,
                heightOffset);
        }

        public static float ComputeStepUnitsAt(
            Vector3 worldPos,
            Vector3 referenceUp,
            List<SplineNode> nodes,
            bool isClosed,
            List<(float distance, float t, Vector3 pos)> lut,
            float stepHeight,
            float stepDepth,
            float heightOffset)
        {
            List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                DPT_SurfaceSplineUtility.GetClosestPointsOnSplinePlanar(worldPos, nodes, isClosed, lut);

            return ComputeStepUnitsFromCandidates(
                worldPos, referenceUp, nodes, isClosed, candidates, stepHeight, stepDepth, heightOffset);
        }

        private static float ComputeStepUnitsFromCandidates(
            Vector3 worldPos,
            Vector3 referenceUp,
            List<SplineNode> nodes,
            bool isClosed,
            List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates,
            float stepHeight,
            float stepDepth,
            float heightOffset)
        {
            Vector3 cPos = worldPos;
            float cRun = 0f;
            float bestScore = float.MaxValue;
            bool foundFiltered = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (Vector3.Dot(referenceUp, candidates[i].up) < -0.1f)
                {
                    continue;
                }

                float vertical = Mathf.Abs(
                    Vector3.Dot(worldPos - candidates[i].pos, candidates[i].up));
                float score =
                    (candidates[i].dist * candidates[i].dist) +
                    (vertical * vertical);

                if (score < bestScore)
                {
                    bestScore = score;
                    cPos = candidates[i].pos;
                    cRun = candidates[i].arcLen;
                    foundFiltered = true;
                }
            }

            if (!foundFiltered)
            {
                bestScore = float.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float vertical = Mathf.Abs(
                        Vector3.Dot(worldPos - candidates[i].pos, candidates[i].up));
                    float score =
                        (candidates[i].dist * candidates[i].dist) +
                        (vertical * vertical);

                    if (score < bestScore)
                    {
                        bestScore = score;
                        cPos = candidates[i].pos;
                        cRun = candidates[i].arcLen;
                    }
                }
            }

            float rawUnits;

            if (stepDepth > 0.0001f)
            {
                rawUnits = cRun / Mathf.Max(0.05f, stepDepth);
            }
            else
            {
                Vector3 splineStartPos = DPT_SurfaceSplineUtility.EvaluatePath(0f, nodes, isClosed);
                float safeStepH = Mathf.Max(0.05f, stepHeight);

                float currentSplineRise = DPT_SurfaceSplineUtility.TryGetPlanetoidSphere(nodes, out Vector3 stepPlanetCenter, out _)
                    ? Vector3.Distance(cPos, stepPlanetCenter) - Vector3.Distance(splineStartPos, stepPlanetCenter)
                    : cPos.y - splineStartPos.y;

                rawUnits = (currentSplineRise + heightOffset) / safeStepH;
            }

            float nearestInt = Mathf.Round(rawUnits);
            return Mathf.Abs(rawUnits - nearestInt) < 0.0005f ? nearestInt : rawUnits;
        }

        private static bool TryFindNearestStepBoundary(
            float unitsA,
            float unitsB,
            float treadLimit,
            bool hardRiser,
            out float boundaryValue,
            int boundaryPhase = -1,
            float? exactBoundary = null,
            IReadOnlyList<float> exactBoundaries = null)
        {
            boundaryValue = 0f;
            float boundaryEpsilon = exactBoundary.HasValue || exactBoundaries != null ? 0.00001f : 0.002f;
            float diff = Mathf.Abs(unitsA - unitsB);
            if (diff < boundaryEpsilon)
            {
                return false;
            }

            float lo = Mathf.Min(unitsA, unitsB);
            float hi = Mathf.Max(unitsA, unitsB);

            int kLo = Mathf.FloorToInt(lo) - 1;
            int kHi = Mathf.CeilToInt(hi) + 1;

            float bestDistToMid = float.MaxValue;
            float bestBoundary = 0f;
            bool found = false;

            void TestBoundary(float b)
            {
                if (b > lo + boundaryEpsilon && b < hi - boundaryEpsilon)
                {
                    float distToMid = Mathf.Abs(((lo + hi) * 0.5f) - b);
                    if (distToMid < bestDistToMid)
                    {
                        bestDistToMid = distToMid;
                        bestBoundary = b;
                        found = true;
                    }
                }
            }

            if (exactBoundary.HasValue)
            {
                TestBoundary(exactBoundary.Value);
            }
            else if (exactBoundaries != null)
            {
                float mid = (lo + hi) * 0.5f;
                int first = 0, last = exactBoundaries.Count;
                while (first < last)
                {
                    int index = first + ((last - first) / 2);
                    if (exactBoundaries[index] < mid)
                    {
                        first = index + 1;
                    }
                    else
                    {
                        last = index;
                    }
                }
                if (first < exactBoundaries.Count)
                {
                    TestBoundary(exactBoundaries[first]);
                }

                if (first > 0)
                {
                    TestBoundary(exactBoundaries[first - 1]);
                }
            }
            else
            {
                for (int k = kLo; k <= kHi; k++)
                {
                    if (boundaryPhase <= 0)
                    {
                        TestBoundary(k);
                    }

                    if (!hardRiser && boundaryPhase != 0)
                    {
                        float bevelWidth = Mathf.Max(0f, 1f - treadLimit);
                        float bevelStart = k + treadLimit;

                        if (boundaryPhase < 0)
                        {
                            TestBoundary(bevelStart);

                            for (int segment = 1;
                                 segment < StepBevelSegments;
                                 segment++)
                            {
                                TestBoundary(
                                    bevelStart +
                                    (bevelWidth * segment / StepBevelSegments));
                            }
                        }
                        else if (boundaryPhase is >= 1 and
                                 <= StepBevelSegments)
                        {
                            int segment = boundaryPhase - 1;
                            TestBoundary(
                                bevelStart +
                                (bevelWidth * segment / StepBevelSegments));
                        }
                    }
                }
            }

            if (found)
            {
                boundaryValue = bestBoundary;
            }

            return found;
        }
        private static float BisectStepBoundaryT(
            Vector3 wA, Vector3 wB, float unitsA, float unitsB, float targetBoundary, Vector3 referenceUp,
            List<SplineNode> nodes, bool isClosed, List<(float distance, float t, Vector3 pos)> lut,
            float stepHeight, float stepDepth, float heightOffset, int iterations = 16,
            bool allowEndpointSnap = false,
            bool tryLinearEstimate = false)
        {
            if (tryLinearEstimate && Mathf.Abs(targetBoundary - Mathf.Round(targetBoundary)) > 0.001f &&
                Mathf.Abs(unitsB - unitsA) > 0.00001f)
            {
                float estimate = (targetBoundary - unitsA) / (unitsB - unitsA);
                float estimatedUnits = ComputeStepUnitsAt(
                    Vector3.Lerp(wA, wB, estimate), referenceUp, nodes, isClosed,
                    lut, stepHeight, stepDepth, heightOffset);
                if (estimate > 0.000001f && estimate < 0.999999f &&
                    Mathf.Abs(estimatedUnits - targetBoundary) < 0.00001f)
                {
                    return estimate;
                }
            }
            bool ascending = unitsB >= unitsA;
            float tLo = 0f, tHi = 1f;

            for (int i = 0; i < iterations; i++)
            {
                float tMid = 0.5f * (tLo + tHi);
                Vector3 wMid = Vector3.Lerp(wA, wB, tMid);
                float vMid = ComputeStepUnitsAt(
                    wMid,
                    referenceUp,
                    nodes,
                    isClosed,
                    lut,
                    stepHeight,
                    stepDepth,
                    heightOffset);
                bool midPastTarget = ascending ? vMid > targetBoundary : vMid < targetBoundary;
                if (midPastTarget)
                {
                    tHi = tMid;
                }
                else
                {
                    tLo = tMid;
                }
            }

            float result = 0.5f * (tLo + tHi);
            return allowEndpointSnap
                ? Mathf.Clamp(result, 0.000001f, 0.999999f)
                : Mathf.Clamp(result, 0.0005f, 0.9995f);
        }

        public static bool SubdivideSplineCorridorForSteps(
                    Mesh mesh,
                    List<SplineNode> nodes,
                    bool isClosed,
                    float totalCorridorWidth,
                    float maxEdgeLength,
                    Transform meshTransform,
                    float maxVerticalDistance,
                    StepBoundaryParams stepParams,
                    bool includeLengthSubdivision = true,
                    int boundaryPhase = -1,
                    float? exactBoundary = null)
        {
            if (mesh == null || maxEdgeLength < 0.05f || nodes == null || nodes.Count < 2)
            {
                return false;
            }

            List<(float distance, float t, Vector3 pos)> lut =
                stepParams.stepDepth > 0.0001f
                    ? DPT_SurfaceSplineUtility.BuildStepRunLUT(nodes, isClosed, 25)
                    : DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, isClosed, 25);

            return lut != null && lut.Count >= 2 &&
                   SubdivideSplineCorridorPass(
                       mesh,
                       nodes,
                       isClosed,
                       lut,
                       totalCorridorWidth,
                       maxEdgeLength,
                       meshTransform,
                       maxVerticalDistance,
                       stepParams,
                       includeLengthSubdivision,
                       boundaryPhase,
                       exactBoundary);
        }

        internal static bool SubdivideSplineCorridorAtStepBoundaries(
            Mesh mesh,
            List<SplineNode> nodes,
            bool isClosed,
            List<(float distance, float t, Vector3 pos)> lut,
            float totalCorridorWidth,
            float maxEdgeLength,
            Transform meshTransform,
            float maxVerticalDistance,
            StepBoundaryParams stepParams,
            IReadOnlyList<float> exactBoundaries)
        {
            if (mesh == null || maxEdgeLength < 0.05f || nodes == null || nodes.Count < 2 ||
                lut == null || lut.Count < 2 || exactBoundaries == null ||
                exactBoundaries.Count == 0)
            {
                return false;
            }
            int maxPasses = Mathf.Max(8,
                (2 * Mathf.CeilToInt(Mathf.Log(exactBoundaries.Count + 1, 2f))) + 4);
            StepBoundaryQueryCache queryCache = new(nodes, isClosed, lut);
            bool changed = false;
            for (int pass = 0; pass < maxPasses; pass++)
            {
                if (!SubdivideSplineCorridorPass(
                        mesh, nodes, isClosed, lut, totalCorridorWidth, maxEdgeLength,
                        meshTransform, maxVerticalDistance, stepParams,
                        includeLengthSubdivision: false, exactStepBoundaries: exactBoundaries,
                        stepQueryCache: queryCache))
                {
                    break;
                }
                changed = true;
            }
            return changed;
        }

        private sealed class StepBoundaryQueryCache
        {
            private readonly List<SplineNode> nodes;
            private readonly bool isClosed;
            private readonly List<(float distance, float t, Vector3 pos)> lut;
            private readonly Dictionary<Vector3, List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)>> candidates = new();

            internal StepBoundaryQueryCache(List<SplineNode> nodes, bool isClosed,
                List<(float distance, float t, Vector3 pos)> lut)
            {
                this.nodes = nodes;
                this.isClosed = isClosed;
                this.lut = lut;
            }

            internal List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> GetCandidates(Vector3 world)
            {
                if (!candidates.TryGetValue(world, out List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> result))
                {
                    result = DPT_SurfaceSplineUtility.GetClosestPointsOnSplinePlanar(world, nodes, isClosed, lut);
                    candidates.Add(world, result);
                }
                return result;
            }
        }

        private static bool SubdividePass(
            Mesh mesh,
            Vector3 worldCenter,
            float radius,
            float maxEdgeLength,
            Transform meshTransform,
            bool isSmooth,
            out int[] outParentTriangles,
            bool preferLongestEdge = false)
        {
            outParentTriangles = null;
            if (mesh == null)
            {
                return false;
            }

            int[] origTris = GetCachedTriangles(mesh);
            Vector3[] origVerts = mesh.vertices;
            if (origVerts == null || origTris == null || origTris.Length < 3)
            {
                return false;
            }

            Matrix4x4 l2w = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = meshTransform != null ? meshTransform.worldToLocalMatrix : Matrix4x4.identity;
            Vector3 localCenter = w2l.MultiplyPoint3x4(worldCenter);
            float scaleX = meshTransform != null ? Mathf.Max(0.0001f, meshTransform.lossyScale.x) : 1f;
            float localMaxLen = maxEdgeLength / scaleX;
            float localSqrMaxLen = localMaxLen * localMaxLen;
            float localSqrDiagMaxLen = localSqrMaxLen * 2.15f;
            float localRad = radius / scaleX;
            float localReach = localRad + localMaxLen;
            float localReachSqr = localReach * localReach;
            bool canAnyEdgeSplit = false;
            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];
                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                if ((p1 - p0).sqrMagnitude > localSqrMaxLen ||
                    (p2 - p1).sqrMagnitude > localSqrMaxLen ||
                    (p0 - p2).sqrMagnitude > localSqrMaxLen)
                {
                    canAnyEdgeSplit = true;
                    break;
                }
            }

            if (!canAnyEdgeSplit)
            {
                return false;
            }

            (_, _, int res) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            CanonicalEdgeData topo = DPT_CanonicalTileTopology.GetTopology(res);
            HashSet<int> boundaryVerts = GetBoundaryVertexIndices(mesh, topo, meshTransform, origVerts, localCenter, localReachSqr);
            (int[] repIdx, Dictionary<long, int> edgeCounts) = GetOrBuildConnectivity(mesh, origVerts, origTris, isSmooth);
            HashSet<long> unpairedBorderEdges = GetUnpairedBorderEdges(mesh, meshTransform, origVerts, repIdx, edgeCounts, localCenter, localReachSqr);
            bool IsBoundaryEdge(int a, int b)
            {
                return boundaryVerts != null && (boundaryVerts.Contains(a) || boundaryVerts.Contains(b)) &&
                    edgeCounts.TryGetValue(MakeEdgeKey(repIdx[a], repIdx[b]), out int count) && count == 1 &&
                    !unpairedBorderEdges.Contains(MakeEdgeKey(repIdx[a], repIdx[b]));
            }

            HashSet<long> forbiddenEdges = new(DPT_EdgeKeyComparer.Instance);
            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];
                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                if (IsBoundaryEdge(i0, i1))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i0], repIdx[i1]));
                }
                if (IsBoundaryEdge(i1, i2))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i1], repIdx[i2]));
                }
                if (IsBoundaryEdge(i2, i0))
                {
                    _ = forbiddenEdges.Add(MakeEdgeKey(repIdx[i2], repIdx[i0]));
                }
            }

            bool hasCandidateEdge = false;
            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];

                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];

                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                if ((!forbiddenEdges.Contains(e01) && ShouldSplitEdgeInTriangle(p0, p1, p2, localSqrMaxLen, localSqrDiagMaxLen)) ||
                    (!forbiddenEdges.Contains(e12) && ShouldSplitEdgeInTriangle(p1, p2, p0, localSqrMaxLen, localSqrDiagMaxLen)) ||
                    (!forbiddenEdges.Contains(e20) && ShouldSplitEdgeInTriangle(p2, p0, p1, localSqrMaxLen, localSqrDiagMaxLen)))
                {
                    hasCandidateEdge = true;
                    break;
                }
            }

            if (!hasCandidateEdge)
            {
                return false;
            }

            float sqrMaxLen = maxEdgeLength * maxEdgeLength;
            float sqrDiagMaxLen = sqrMaxLen * 2.15f;
            float sqrRad = radius * radius;
            HashSet<long> spatialEdgesToSplit = new(DPT_EdgeKeyComparer.Instance);

            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];

                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];

                if ((p0 - localCenter).sqrMagnitude > localReachSqr &&
                    (p1 - localCenter).sqrMagnitude > localReachSqr &&
                    (p2 - localCenter).sqrMagnitude > localReachSqr)
                {
                    continue;
                }

                Vector3 w0 = l2w.MultiplyPoint3x4(p0);
                Vector3 w1 = l2w.MultiplyPoint3x4(p1);
                Vector3 w2 = l2w.MultiplyPoint3x4(p2);

                Vector3 mid01 = (w0 + w1) * 0.5f;
                Vector3 mid12 = (w1 + w2) * 0.5f;
                Vector3 mid20 = (w2 + w0) * 0.5f;

                long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                long longestCandidate = 0;
                float longestCandidateLength = -1f;
                void AddCandidate(long edge, float lengthSquared)
                {
                    if (!preferLongestEdge)
                    {
                        _ = spatialEdgesToSplit.Add(edge);
                    }
                    else if (lengthSquared > longestCandidateLength)
                    {
                        longestCandidate = edge;
                        longestCandidateLength = lengthSquared;
                    }
                }
                bool near01 = (mid01 - worldCenter).sqrMagnitude <= sqrRad * 1.08f;
                if (!forbiddenEdges.Contains(e01) && edgeCounts.TryGetValue(e01, out int c01) && (c01 > 1 || unpairedBorderEdges.Contains(e01)) && near01 &&
                    ShouldSplitEdgeInTriangle(w0, w1, w2, sqrMaxLen, sqrDiagMaxLen))
                {
                    AddCandidate(e01, (w1 - w0).sqrMagnitude);
                }

                bool near12 = (mid12 - worldCenter).sqrMagnitude <= sqrRad * 1.08f;
                if (!forbiddenEdges.Contains(e12) && edgeCounts.TryGetValue(e12, out int c12) && (c12 > 1 || unpairedBorderEdges.Contains(e12)) && near12 &&
                    ShouldSplitEdgeInTriangle(w1, w2, w0, sqrMaxLen, sqrDiagMaxLen))
                {
                    AddCandidate(e12, (w2 - w1).sqrMagnitude);
                }

                bool near20 = (mid20 - worldCenter).sqrMagnitude <= sqrRad * 1.08f;
                if (!forbiddenEdges.Contains(e20) && edgeCounts.TryGetValue(e20, out int c20) && (c20 > 1 || unpairedBorderEdges.Contains(e20)) && near20 &&
                    ShouldSplitEdgeInTriangle(w2, w0, w1, sqrMaxLen, sqrDiagMaxLen))
                {
                    AddCandidate(e20, (w0 - w2).sqrMagnitude);
                }
                if (preferLongestEdge && longestCandidateLength >= 0f)
                {
                    _ = spatialEdgesToSplit.Add(longestCandidate);
                }
            }

            EnforceLongestEdgeConformity(origVerts, origTris, spatialEdgesToSplit, forbiddenEdges, edgeCounts, repIdx, localCenter, localReachSqr, sqrMaxLen);
            spatialEdgesToSplit.ExceptWith(forbiddenEdges);
            return spatialEdgesToSplit.Count != 0 && RebuildSubdividedMesh(mesh, origVerts, origTris, spatialEdgesToSplit, repIdx, out outParentTriangles);
        }
        private static bool SubdivideSplineCorridorPass(
                            Mesh mesh, List<SplineNode> nodes, bool isClosed, List<(float distance, float t, Vector3 pos)> lut,
                            float totalCorridorWidth, float maxEdgeLength, Transform meshTransform,
                            float maxVerticalDistance = 6.0f,
                            StepBoundaryParams? stepParams = null,
                            bool includeLengthSubdivision = true,
                            int stepBoundaryPhase = -1,
                            float? exactStepBoundary = null,
                            IReadOnlyList<float> exactStepBoundaries = null,
                            StepBoundaryQueryCache stepQueryCache = null)
        {
            if (mesh == null)
            {
                return false;
            }

            Vector3[] origVerts = mesh.vertices;
            int[] origTris = GetCachedTriangles(mesh);
            if (origVerts == null || origTris == null || origTris.Length < 3)
            {
                return false;
            }

            Dictionary<Vector3Int, List<int>> posGroups = BuildPositionVertexGroupMap(origVerts, 0.001f);
            int[] repIdx = new int[origVerts.Length];
            Dictionary<int, List<int>> repMembers = new(posGroups.Count);
            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                int rep = kvp.Value[0];
                repMembers[rep] = kvp.Value;
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    repIdx[kvp.Value[i]] = rep;
                }
            }

            (_, _, int res) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            CanonicalEdgeData topo = DPT_CanonicalTileTopology.GetTopology(res);
            HashSet<int> boundaryVerts = GetBoundaryVertexIndices(mesh, topo, meshTransform, origVerts);

            bool IsBoundaryEdge(int a, int b)
            {
                return boundaryVerts != null && (boundaryVerts.Contains(a) || boundaryVerts.Contains(b));
            }

            Dictionary<long, int> edgeCounts = new(origTris.Length, DPT_EdgeKeyComparer.Instance);
            HashSet<long> forbiddenEdges = new(DPT_EdgeKeyComparer.Instance);
            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];
                long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                if (IsBoundaryEdge(i0, i1))
                {
                    _ = forbiddenEdges.Add(e01);
                }
                if (IsBoundaryEdge(i1, i2))
                {
                    _ = forbiddenEdges.Add(e12);
                }
                if (IsBoundaryEdge(i2, i0))
                {
                    _ = forbiddenEdges.Add(e20);
                }

                edgeCounts[e01] = edgeCounts.TryGetValue(e01, out int c1) ? c1 + 1 : 1;
                edgeCounts[e12] = edgeCounts.TryGetValue(e12, out int c2) ? c2 + 1 : 1;
                edgeCounts[e20] = edgeCounts.TryGetValue(e20, out int c3) ? c3 + 1 : 1;
            }

            Matrix4x4 l2w = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = meshTransform != null ? meshTransform.worldToLocalMatrix : Matrix4x4.identity;
            float sqrMaxLen = maxEdgeLength * maxEdgeLength;
            float sqrDiagMaxLen = sqrMaxLen * 2.15f;
            HashSet<long> spatialEdgesToSplit = new(DPT_EdgeKeyComparer.Instance);
            Bounds splineBounds = new(nodes[0].position, Vector3.zero);
            for (int n = 1; n < nodes.Count; n++)
            {
                splineBounds.Encapsulate(nodes[n].position);
            }
            float expandDist = (Mathf.Max(totalCorridorWidth, maxVerticalDistance) * 2f) + 4f;
            splineBounds.Expand(new Vector3(expandDist, expandDist, expandDist));

            Dictionary<long, float> stepSplitT = null;
            Dictionary<int, float> vertexStepUnitsCache = null;
            float treadLimit = 1f, stepHeightVal = 0f, stepDepthVal = 0f, heightOffsetVal = 0f;
            bool hardRiser = true;
            bool doStepBoundaries = stepParams.HasValue;
            if (doStepBoundaries)
            {
                stepSplitT = new Dictionary<long, float>(DPT_EdgeKeyComparer.Instance);
                vertexStepUnitsCache = new Dictionary<int, float>();
                stepHeightVal = Mathf.Max(0.05f, stepParams.Value.stepHeight);
                stepDepthVal = stepParams.Value.stepDepth > 0.0001f
                    ? Mathf.Max(0.05f, stepParams.Value.stepDepth)
                    : 0f;
                heightOffsetVal = stepParams.Value.heightOffset;
                float bevelRange = Mathf.Clamp01(stepParams.Value.riserBevel);
                hardRiser = bevelRange <= HardRiserBevelThreshold;
                treadLimit = hardRiser ? 1f : (1f - bevelRange);
            }

            Dictionary<(int along, int lateral), float> stairNearestSourceSeparation = null;
            float stairSurfaceBinSize = 0.5f;
            float stairSourceBandTolerance = 0.35f;

            if (doStepBoundaries)
            {
                stairSurfaceBinSize = Mathf.Clamp(
                    Mathf.Max(
                        0.35f,
                        Mathf.Min(
                            Mathf.Max(0.05f, stepDepthVal) * 0.75f,
                            Mathf.Max(0.5f, totalCorridorWidth) * 0.25f)),
                    0.35f,
                    1.25f);
                stairSourceBandTolerance = Mathf.Clamp(
                    stairSurfaceBinSize * 0.7f,
                    0.25f,
                    0.75f);
                stairNearestSourceSeparation = new();

                Vector3[] origNormals = mesh.normals;
                bool hasNormals =
                    origNormals != null &&
                    origNormals.Length == origVerts.Length;

                for (int i = 0; i < origVerts.Length; i++)
                {
                    Vector3 wPos =
                        l2w.MultiplyPoint3x4(origVerts[i]);
                    if (!splineBounds.Contains(wPos))
                    {
                        continue;
                    }

                    Vector3 wNorm = hasNormals
                        ? l2w.MultiplyVector(origNormals[i]).normalized
                        : Vector3.up;

                    List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                        stepQueryCache != null ? stepQueryCache.GetCandidates(wPos) :
                        DPT_SurfaceSplineUtility.GetClosestPointsOnSplinePlanar(
                            wPos,
                            nodes,
                            isClosed,
                            lut);

                    float bestScore = float.MaxValue;
                    float bestVertical = 0f;
                    float bestArcLen = 0f;
                    float bestLateral = 0f;
                    bool foundSource = false;

                    foreach ((float candT, Vector3 candPos, Vector3 candTangent, Vector3 candRight, Vector3 candUp, float candDist, float candArcLen) in candidates)
                    {
                        if (Vector3.Dot(wNorm, candUp) < -0.1f)
                        {
                            continue;
                        }

                        float vertical = Mathf.Abs(
                            Vector3.Dot(wPos - candPos, candUp));
                        if (candDist > totalCorridorWidth ||
                            vertical > maxVerticalDistance)
                        {
                            continue;
                        }

                        float score =
                            (candDist * candDist) +
                            (vertical * vertical);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestVertical = vertical;
                            bestArcLen = candArcLen;
                            bestLateral =
                                Vector3.Dot(wPos - candPos, candRight);
                            foundSource = true;
                        }
                    }

                    if (!foundSource)
                    {
                        continue;
                    }

                    (int along, int lateral) key = (
                        Mathf.RoundToInt(bestArcLen / stairSurfaceBinSize),
                        Mathf.RoundToInt(bestLateral / stairSurfaceBinSize));

                    if (!stairNearestSourceSeparation.TryGetValue(
                            key,
                            out float existing) ||
                        bestVertical < existing)
                    {
                        stairNearestSourceSeparation[key] = bestVertical;
                    }
                }
            }

            float GetVertexStepUnits(int idx, Vector3 refUp)
            {
                int rep = repIdx[idx];
                if (vertexStepUnitsCache.TryGetValue(rep, out float cached))
                {
                    return cached;
                }
                Vector3 world = l2w.MultiplyPoint3x4(origVerts[rep]);
                float units = stepQueryCache != null
                    ? ComputeStepUnitsFromCandidates(
                        world, refUp, nodes, isClosed, stepQueryCache.GetCandidates(world),
                        stepHeightVal, stepDepthVal, heightOffsetVal)
                    : ComputeStepUnitsAt(
                    world,
                    refUp,
                    nodes,
                    isClosed,
                    lut,
                    stepHeightVal,
                    stepDepthVal,
                    heightOffsetVal);
                vertexStepUnitsCache[rep] = units;
                return units;
            }

            bool snappedExistingStepVertex = false;

            void SnapRepresentativeToStepBoundary(int rep, Vector3 boundaryWorld)
            {
                Vector3 localBoundary = w2l.MultiplyPoint3x4(boundaryWorld);
                List<long> staleSplits = null;
                foreach (long edgeKey in stepSplitT.Keys)
                {
                    if ((int)(edgeKey >> 32) != rep &&
                        (int)(edgeKey & 0xFFFFFFFF) != rep)
                    {
                        continue;
                    }

                    staleSplits ??= new List<long>();
                    staleSplits.Add(edgeKey);
                }

                if (staleSplits != null)
                {
                    foreach (long edgeKey in staleSplits)
                    {
                        _ = stepSplitT.Remove(edgeKey);
                        _ = spatialEdgesToSplit.Remove(edgeKey);
                    }
                }

                if (repMembers.TryGetValue(rep, out List<int> members))
                {
                    for (int i = 0; i < members.Count; i++)
                    {
                        origVerts[members[i]] = localBoundary;
                    }
                }
                else if (rep >= 0 && rep < origVerts.Length)
                {
                    origVerts[rep] = localBoundary;
                }
                _ = vertexStepUnitsCache.Remove(rep);
                snappedExistingStepVertex = true;
            }

            void TryAddStepBoundarySplit(
                long edgeKey,
                Vector3 refUp,
                Func<Vector3, bool> isWithinCorridor)
            {
                if (stepSplitT.ContainsKey(edgeKey))
                {
                    return;
                }
                int rMin = (int)(edgeKey >> 32);
                int rMax = (int)(edgeKey & 0xFFFFFFFF);
                if (rMin == rMax)
                {
                    return;
                }
                float unitsMin = GetVertexStepUnits(rMin, refUp);
                float unitsMax = GetVertexStepUnits(rMax, refUp);
                if (!TryFindNearestStepBoundary(
                        unitsMin,
                        unitsMax,
                        treadLimit,
                        hardRiser,
                        out float targetBoundary,
                        stepBoundaryPhase,
                        exactStepBoundary,
                        exactStepBoundaries))
                {
                    return;
                }
                Vector3 wMin = l2w.MultiplyPoint3x4(origVerts[rMin]);
                Vector3 wMax = l2w.MultiplyPoint3x4(origVerts[rMax]);
                float splitT = BisectStepBoundaryT(
                    wMin,
                    wMax,
                    unitsMin,
                    unitsMax,
                    targetBoundary,
                    refUp,
                    nodes,
                    isClosed,
                    lut,
                    stepHeightVal,
                    stepDepthVal,
                    heightOffsetVal,
                    allowEndpointSnap: exactStepBoundary.HasValue || exactStepBoundaries != null,
                    tryLinearEstimate: exactStepBoundaries != null);
                Vector3 splitWorld = Vector3.Lerp(wMin, wMax, splitT);
                if (!isWithinCorridor(splitWorld))
                {
                    return;
                }
                float edgeLength = Vector3.Distance(wMin, wMax);
                float spacingToMin = Vector3.Distance(splitWorld, wMin);
                float spacingToMax = Vector3.Distance(splitWorld, wMax);
                float endpointSpacing = Mathf.Min(spacingToMin, spacingToMax);
                float minUsefulSpacing = Mathf.Min(0.05f, edgeLength * 0.15f);

                if (!hardRiser && stepDepthVal > 0.0001f)
                {
                    float bevelRun =
                        stepDepthVal * Mathf.Max(0f, 1f - treadLimit);
                    float ringSpacing =
                        bevelRun / Mathf.Max(1, StepBevelSegments);

                    if (ringSpacing > 0.0001f)
                    {
                        minUsefulSpacing = Mathf.Min(
                            minUsefulSpacing,
                            Mathf.Max(0.00025f, ringSpacing * 0.45f));
                    }
                }

                if (endpointSpacing < minUsefulSpacing)
                {
                    int snapRep = spacingToMin <= spacingToMax ? rMin : rMax;
                    SnapRepresentativeToStepBoundary(snapRep, splitWorld);
                    return;
                }

                _ = spatialEdgesToSplit.Add(edgeKey);
                stepSplitT[edgeKey] = splitT;
            }

            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];

                Vector3 w0 = l2w.MultiplyPoint3x4(origVerts[i0]);
                Vector3 w1 = l2w.MultiplyPoint3x4(origVerts[i1]);
                Vector3 w2 = l2w.MultiplyPoint3x4(origVerts[i2]);

                Vector3 triCenter = (w0 + w1 + w2) / 3f;
                if (!splineBounds.Contains(triCenter) &&
                    !splineBounds.Contains(w0) &&
                    !splineBounds.Contains(w1) &&
                    !splineBounds.Contains(w2))
                {
                    continue;
                }

                Vector3 triCross = Vector3.Cross(w1 - w0, w2 - w0);
                Vector3 triNorm = triCross.sqrMagnitude > 1e-6f ? triCross.normalized : Vector3.up;

                Vector3 mid01 = (w0 + w1) * 0.5f;
                Vector3 mid12 = (w1 + w2) * 0.5f;
                Vector3 mid20 = (w2 + w0) * 0.5f;

                long e01 = MakeEdgeKey(repIdx[i0], repIdx[i1]);
                long e12 = MakeEdgeKey(repIdx[i1], repIdx[i2]);
                long e20 = MakeEdgeKey(repIdx[i2], repIdx[i0]);

                bool CheckEdgeInCorridor(Vector3 mid)
                {
                    List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                        stepQueryCache != null ? stepQueryCache.GetCandidates(mid) :
                        DPT_SurfaceSplineUtility.GetClosestPointsOnSplinePlanar(
                            mid, nodes, isClosed, lut);

                    float bestScore = float.MaxValue;
                    float bestVertical = 0f;
                    float bestArcLen = 0f;
                    float bestLateral = 0f;
                    bool found = false;

                    foreach ((float candT, Vector3 candPos, Vector3 candTangent, Vector3 candRight, Vector3 candUp, float candDist, float candArcLen) in candidates)
                    {
                        if (Vector3.Dot(triNorm, candUp) < -0.1f)
                        {
                            continue;
                        }

                        float vertical = Mathf.Abs(
                            Vector3.Dot(mid - candPos, candUp));
                        if (candDist > totalCorridorWidth ||
                            vertical > maxVerticalDistance)
                        {
                            continue;
                        }

                        float score =
                            (candDist * candDist) +
                            (vertical * vertical);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestVertical = vertical;
                            bestArcLen = candArcLen;
                            bestLateral =
                                Vector3.Dot(mid - candPos, candRight);
                            found = true;
                        }
                    }

                    if (!found)
                    {
                        return false;
                    }

                    if (doStepBoundaries &&
                        stairNearestSourceSeparation != null)
                    {
                        (int along, int lateral) key = (
                            Mathf.RoundToInt(bestArcLen / stairSurfaceBinSize),
                            Mathf.RoundToInt(bestLateral / stairSurfaceBinSize));

                        if (stairNearestSourceSeparation.TryGetValue(
                                key,
                                out float nearestSource) &&
                            bestVertical >
                                nearestSource + stairSourceBandTolerance)
                        {
                            return false;
                        }
                    }

                    return true;
                }

                if (includeLengthSubdivision &&
                    !forbiddenEdges.Contains(e01) && edgeCounts.TryGetValue(e01, out int c01) && c01 > 1 &&
                    ShouldSplitEdgeInTriangle(w0, w1, w2, sqrMaxLen, sqrDiagMaxLen))
                {
                    if (CheckEdgeInCorridor(mid01))
                    {
                        _ = spatialEdgesToSplit.Add(e01);
                    }
                }

                if (includeLengthSubdivision &&
                    !forbiddenEdges.Contains(e12) && edgeCounts.TryGetValue(e12, out int c12) && c12 > 1 &&
                    ShouldSplitEdgeInTriangle(w1, w2, w0, sqrMaxLen, sqrDiagMaxLen))
                {
                    if (CheckEdgeInCorridor(mid12))
                    {
                        _ = spatialEdgesToSplit.Add(e12);
                    }
                }

                if (includeLengthSubdivision &&
                    !forbiddenEdges.Contains(e20) && edgeCounts.TryGetValue(e20, out int c20) && c20 > 1 &&
                    ShouldSplitEdgeInTriangle(w2, w0, w1, sqrMaxLen, sqrDiagMaxLen))
                {
                    if (CheckEdgeInCorridor(mid20))
                    {
                        _ = spatialEdgesToSplit.Add(e20);
                    }
                }

                if (doStepBoundaries)
                {
                    if (!forbiddenEdges.Contains(e01) && edgeCounts.TryGetValue(e01, out int sc01) && sc01 > 1)
                    {
                        TryAddStepBoundarySplit(e01, triNorm, CheckEdgeInCorridor);
                    }
                    if (!forbiddenEdges.Contains(e12) && edgeCounts.TryGetValue(e12, out int sc12) && sc12 > 1)
                    {
                        TryAddStepBoundarySplit(e12, triNorm, CheckEdgeInCorridor);
                    }
                    if (!forbiddenEdges.Contains(e20) && edgeCounts.TryGetValue(e20, out int sc20) && sc20 > 1)
                    {
                        TryAddStepBoundarySplit(e20, triNorm, CheckEdgeInCorridor);
                    }
                }
            }

            if (!doStepBoundaries)
            {
                EnforceLongestEdgeConformity(origVerts, origTris, spatialEdgesToSplit, forbiddenEdges, edgeCounts, repIdx, sqrMaxLen: sqrMaxLen);
            }
            else
            {
                foreach (long edgeKey in spatialEdgesToSplit)
                {
                    if (!stepSplitT.ContainsKey(edgeKey))
                    {
                        int rMin = (int)(edgeKey >> 32);
                        int rMax = (int)(edgeKey & 0xFFFFFFFF);
                        if (rMin == rMax)
                        {
                            continue;
                        }
                        float uMin = GetVertexStepUnits(rMin, Vector3.up);
                        float uMax = GetVertexStepUnits(rMax, Vector3.up);
                        if (TryFindNearestStepBoundary(
                                uMin,
                                uMax,
                                treadLimit,
                                hardRiser,
                                out float boundVal,
                                stepBoundaryPhase,
                                exactStepBoundary,
                                exactStepBoundaries))
                        {
                            Vector3 wMin = l2w.MultiplyPoint3x4(origVerts[rMin]);
                            Vector3 wMax = l2w.MultiplyPoint3x4(origVerts[rMax]);
                            stepSplitT[edgeKey] = BisectStepBoundaryT(
                                wMin,
                                wMax,
                                uMin,
                                uMax,
                                boundVal,
                                Vector3.up,
                                nodes,
                                isClosed,
                                lut,
                                stepHeightVal,
                                stepDepthVal,
                                heightOffsetVal,
                                allowEndpointSnap: exactStepBoundary.HasValue || exactStepBoundaries != null,
                                tryLinearEstimate: exactStepBoundaries != null);
                        }
                    }
                }
            }
            spatialEdgesToSplit.ExceptWith(forbiddenEdges);

            bool rebuilt = spatialEdgesToSplit.Count != 0 &&
                RebuildSubdividedMesh(
                    mesh,
                    origVerts,
                    origTris,
                    spatialEdgesToSplit,
                    repIdx,
                    out _,
                    stepSplitT);

            if (!rebuilt && snappedExistingStepVertex)
            {
                mesh.vertices = origVerts;
                InvalidateConnectivityCache(mesh);
            }

            return rebuilt || snappedExistingStepVertex;
        }
        internal static void RefineGeneratedFaces(Mesh mesh, HashSet<int> generated, HashSet<int> selection, float maxEdgeLength)
        {
            float maxSquared = maxEdgeLength * maxEdgeLength * 1.0001f;
            Vector3[] vertices = mesh.vertices;
            for (int pass = 0; pass < 16; pass++)
            {
                int[] triangles = GetCachedTriangles(mesh);
                var (representatives, counts) = GetOrBuildConnectivity(mesh, vertices, triangles, true);
                HashSet<long> edges = new(DPT_EdgeKeyComparer.Instance);
                foreach (int face in generated)
                {
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int a = triangles[(face * 3) + corner], b = triangles[(face * 3) + ((corner + 1) % 3)];
                        long edge = MakeEdgeKey(representatives[a], representatives[b]);
                        if ((vertices[a] - vertices[b]).sqrMagnitude > maxSquared && counts[edge] > 1)
                        {
                            _ = edges.Add(edge);
                        }
                    }
                }
                if (edges.Count == 0 || !RebuildSubdividedMesh(mesh, vertices, triangles, edges, representatives, out int[] parents, out vertices))
                {
                    return;
                }

                HashSet<int> nextGenerated = new(), nextSelection = new();
                for (int face = 0; face < parents.Length; face++)
                {
                    if (generated.Contains(parents[face]))
                    {
                        _ = nextGenerated.Add(face);
                    }

                    if (selection.Contains(parents[face]))
                    {
                        _ = nextSelection.Add(face);
                    }
                }
                generated = nextGenerated;
                selection.Clear(); selection.UnionWith(nextSelection);
            }
        }

        internal static bool SubdivideEditingMaskFaces(Mesh mesh, HashSet<int> faces, bool isSmooth)
        {
            if (mesh == null || mesh.subMeshCount != 1 || faces == null || faces.Count == 0)
            {
                return false;
            }

            var vertices = mesh.vertices;
            var triangles = GetCachedTriangles(mesh);
            var (representatives, _) = GetOrBuildConnectivity(mesh, vertices, triangles, isSmooth);
            HashSet<long> edges = new();
            foreach (int f in faces)
            {
                if (f >= 0 && f < triangles.Length / 3)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int a = representatives[triangles[(f * 3) + c]], b = representatives[triangles[(f * 3) + ((c + 1) % 3)]];
                        _ = edges.Add(((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b));
                    }
                }
            }

            return edges.Count > 0 && RebuildSubdividedMesh(mesh, vertices, triangles, edges, representatives, out _);
        }

        private static bool RebuildSubdividedMesh(
                    Mesh mesh,
                    Vector3[] origVerts,
                    int[] origTris,
                    HashSet<long> spatialEdgesToSplit,
                    int[] repIdx,
                    out int[] outParentTriangles,
                    Dictionary<long, float> customSplitT = null)
        {
            return RebuildSubdividedMesh(mesh, origVerts, origTris, spatialEdgesToSplit, repIdx,
                out outParentTriangles, out _, customSplitT, captureVertices: false);
        }

        private static bool RebuildSubdividedMesh(
                    Mesh mesh,
                    Vector3[] origVerts,
                    int[] origTris,
                    HashSet<long> spatialEdgesToSplit,
                    int[] repIdx,
                    out int[] outParentTriangles,
                    out Vector3[] rebuiltVertices,
                    Dictionary<long, float> customSplitT = null,
                    bool captureVertices = true)
        {
            rebuiltVertices = origVerts;
            outParentTriangles = null;
            if (DPT_EditingMaskUtility.Active)
            {
                if (mesh.subMeshCount != 1)
                {
                    return false;
                }

                HashSet<long> protectedEdges = new();
                DPT_EditingMaskUtility.ProtectEdges(mesh, origTris, repIdx, protectedEdges);
                spatialEdgesToSplit.ExceptWith(protectedEdges);
                if (spatialEdgesToSplit.Count == 0)
                {
                    return false;
                }
            }
            s_RebuildVerts.Clear();
            s_RebuildVerts.AddRange(origVerts);

            s_RebuildNormals.Clear();
            Vector3[] origNorms = mesh.normals;
            if (origNorms != null && origNorms.Length == origVerts.Length)
            {
                s_RebuildNormals.AddRange(origNorms);
            }
            else
            {
                for (int v = 0; v < origVerts.Length; v++)
                {
                    s_RebuildNormals.Add(Vector3.up);
                }
            }

            s_RebuildTangents.Clear();
            mesh.GetTangents(s_RebuildTangents);
            if (s_RebuildTangents.Count != origVerts.Length)
            {
                s_RebuildTangents.Clear();
                for (int v = 0; v < origVerts.Length; v++)
                {
                    s_RebuildTangents.Add(new Vector4(1f, 0f, 0f, -1f));
                }
            }

            s_RebuildUVs.Clear();
            Vector2[] origUV0 = mesh.uv;
            if (origUV0 != null && origUV0.Length == origVerts.Length)
            {
                s_RebuildUVs.AddRange(origUV0);
            }
            else
            {
                for (int v = 0; v < origVerts.Length; v++)
                {
                    s_RebuildUVs.Add(Vector2.zero);
                }
            }

            s_RebuildColors.Clear();
            Color32[] origCols = mesh.colors32;
            if (origCols != null && origCols.Length == origVerts.Length)
            {
                s_RebuildColors.AddRange(origCols);
            }
            else
            {
                for (int v = 0; v < origVerts.Length; v++)
                {
                    s_RebuildColors.Add(new Color32(255, 255, 255, 255));
                }
            }

            s_RebuildUV2.Clear();
            mesh.GetUVs(2, s_RebuildUV2);
            if (s_RebuildUV2.Count != origVerts.Length)
            {
                s_RebuildUV2.Clear();
                for (int v = 0; v < origVerts.Length; v++)
                {
                    s_RebuildUV2.Add(new Vector4(1f, -99f, 0f, 0f));
                }
            }

            s_RebuildUV3.Clear();
            mesh.GetUVs(3, s_RebuildUV3);
            bool hasUV3 = s_RebuildUV3.Count == origVerts.Length && s_RebuildUV3.Count > 0;
            if (!hasUV3)
            {
                s_RebuildUV3.Clear();
            }

            s_IndexEdgeMidpoints.Clear();
            s_SpatialMidpointPositions.Clear();
            s_SplitReps.Clear();
            s_OverflowTris.Clear();
            s_OverflowTriParents.Clear();

            List<Vector3> verts = s_RebuildVerts;
            List<Vector3> normals = s_RebuildNormals;
            List<Vector4> tangents = s_RebuildTangents;
            List<Vector2> uvs = s_RebuildUVs;
            List<Color32> colors = s_RebuildColors;
            List<Vector4> uv2 = s_RebuildUV2;
            List<Vector4> uv3 = s_RebuildUV3;
            Dictionary<long, int> indexEdgeMidpoints = s_IndexEdgeMidpoints;
            Dictionary<long, Vector3> spatialMidpointPositions = s_SpatialMidpointPositions;
            HashSet<int> splitReps = s_SplitReps;
            List<int> overflowTris = s_OverflowTris;
            List<int> overflowTriParents = s_OverflowTriParents;

            int GetOrAddMidpoint(int iA, int iB)
            {
                long idxKey = MakeEdgeKey(iA, iB);
                if (indexEdgeMidpoints.TryGetValue(idxKey, out int mid))
                {
                    return mid;
                }

                int rA = repIdx[iA];
                int rB = repIdx[iB];
                int rMin = Mathf.Min(rA, rB);
                int rMax = Mathf.Max(rA, rB);
                long spatialKey = MakeEdgeKey(rMin, rMax);

                float splitT = 0.5f;
                if (customSplitT != null && customSplitT.TryGetValue(spatialKey, out float overrideT))
                {
                    splitT = overrideT;
                }

                if (!spatialMidpointPositions.TryGetValue(spatialKey, out Vector3 midPos))
                {
                    midPos = Vector3.Lerp(origVerts[rMin], origVerts[rMax], splitT);
                    spatialMidpointPositions[spatialKey] = midPos;
                }

                int midIdx = verts.Count;
                verts.Add(midPos);

                float tFromAtoB = (rA == rMin) ? splitT : (1f - splitT);

                if (normals.Count > Mathf.Max(iA, iB))
                {
                    normals.Add(Vector3.Slerp(normals[iA], normals[iB], tFromAtoB).normalized);
                }

                if (tangents.Count > Mathf.Max(iA, iB))
                {
                    tangents.Add(tangents[iA]);
                }

                if (uvs.Count > Mathf.Max(iA, iB))
                {
                    uvs.Add(Vector2.Lerp(uvs[iA], uvs[iB], tFromAtoB));
                }

                Vector4 uA = (uv2.Count > iA) ? uv2[iA] : new Vector4(1f, -99f, 0f, 0f);
                Vector4 uB = (uv2.Count > iB) ? uv2[iB] : new Vector4(1f, -99f, 0f, 0f);

                Color32 cA = (colors.Count > iA) ? colors[iA] : new Color32(0, 0, 0, 255);
                Color32 cB = (colors.Count > iB) ? colors[iB] : new Color32(0, 0, 0, 255);
                bool sameBiomeTriple = cA.r == cB.r && cA.g == cB.g && cA.b == cB.b;
                Color32 midColor = sameBiomeTriple ? cA : (uA.x >= uB.x ? cA : cB);
                colors.Add(midColor);

                Vector4 midUV2;
                bool isDirectA = uA.y > -90.0f;
                bool isDirectB = uB.y > -90.0f;
                if (isDirectA || isDirectB)
                {
                    float targetBase = isDirectA ? uA.y : uB.y;
                    float dominantX = uA.x >= uB.x ? uA.x : uB.x;
                    midUV2 = new Vector4(dominantX, targetBase, 0f, 0f);
                }
                else
                {
                    midUV2 = sameBiomeTriple ? Vector4.Lerp(uA, uB, tFromAtoB) : (uA.x >= uB.x ? uA : uB);
                }
                uv2.Add(midUV2);

                if (uv3.Count > Mathf.Max(iA, iB))
                {
                    uv3.Add(Vector4.Lerp(uv3[iA], uv3[iB], tFromAtoB));
                }

                indexEdgeMidpoints[idxKey] = midIdx;
                return midIdx;
            }

            foreach (long key in spatialEdgesToSplit)
            {
                _ = splitReps.Add((int)(key >> 32));
                _ = splitReps.Add((int)(key & 0xFFFFFFFF));
            }

            int origTriCount = origTris.Length / 3;
            int[] slotTris = new int[origTris.Length];
            int[] slotTriParents = new int[origTriCount];

            void AddChild(int t, int childIndex, int a, int b, int c)
            {
                if (childIndex == 0)
                {
                    slotTris[t] = a;
                    slotTris[t + 1] = b;
                    slotTris[t + 2] = c;
                    slotTriParents[t / 3] = t;
                }
                else
                {
                    overflowTris.Add(a);
                    overflowTris.Add(b);
                    overflowTris.Add(c);
                    overflowTriParents.Add(t);
                }
            }

            for (int t = 0; t < origTris.Length; t += 3)
            {
                int i0 = origTris[t], i1 = origTris[t + 1], i2 = origTris[t + 2];
                int r0 = repIdx[i0], r1 = repIdx[i1], r2 = repIdx[i2];

                if (!splitReps.Contains(r0) && !splitReps.Contains(r1) && !splitReps.Contains(r2))
                {
                    AddChild(t, 0, i0, i1, i2);
                    continue;
                }

                bool split01 = spatialEdgesToSplit.Contains(MakeEdgeKey(r0, r1));
                bool split12 = spatialEdgesToSplit.Contains(MakeEdgeKey(r1, r2));
                bool split20 = spatialEdgesToSplit.Contains(MakeEdgeKey(r2, r0));

                int splitCount = (split01 ? 1 : 0) + (split12 ? 1 : 0) + (split20 ? 1 : 0);

                if (splitCount == 0)
                {
                    AddChild(t, 0, i0, i1, i2);
                    continue;
                }

                int m01 = split01 ? GetOrAddMidpoint(i0, i1) : -1;
                int m12 = split12 ? GetOrAddMidpoint(i1, i2) : -1;
                int m20 = split20 ? GetOrAddMidpoint(i2, i0) : -1;

                if (splitCount == 1)
                {
                    if (split01)
                    {
                        AddChild(t, 0, i0, m01, i2);
                        AddChild(t, 1, m01, i1, i2);
                    }
                    else if (split12)
                    {
                        AddChild(t, 0, i1, m12, i0);
                        AddChild(t, 1, m12, i2, i0);
                    }
                    else
                    {
                        AddChild(t, 0, i2, m20, i1);
                        AddChild(t, 1, m20, i0, i1);
                    }
                }
                else if (splitCount == 2)
                {
                    if (split01 && split12)
                    {
                        float d_i0_m12 = (verts[i0] - verts[m12]).sqrMagnitude;
                        float d_m01_i2 = (verts[m01] - verts[i2]).sqrMagnitude;
                        if (d_i0_m12 <= d_m01_i2)
                        {
                            AddChild(t, 0, i0, m01, m12);
                            AddChild(t, 1, i0, m12, i2);
                            AddChild(t, 2, m01, i1, m12);
                        }
                        else
                        {
                            AddChild(t, 0, i0, m01, i2);
                            AddChild(t, 1, m01, m12, i2);
                            AddChild(t, 2, m01, i1, m12);
                        }
                    }
                    else if (split12 && split20)
                    {
                        float d_m12_i0 = (verts[m12] - verts[i0]).sqrMagnitude;
                        float d_m20_i1 = (verts[m20] - verts[i1]).sqrMagnitude;
                        if (d_m12_i0 <= d_m20_i1)
                        {
                            AddChild(t, 0, i1, m12, i0);
                            AddChild(t, 1, m12, m20, i0);
                            AddChild(t, 2, m12, i2, m20);
                        }
                        else
                        {
                            AddChild(t, 0, i1, m12, m20);
                            AddChild(t, 1, i1, m20, i0);
                            AddChild(t, 2, m12, i2, m20);
                        }
                    }
                    else
                    {
                        float d_m01_i2 = (verts[m01] - verts[i2]).sqrMagnitude;
                        float d_m20_i1 = (verts[m20] - verts[i1]).sqrMagnitude;
                        if (d_m01_i2 <= d_m20_i1)
                        {
                            AddChild(t, 0, i2, m20, m01);
                            AddChild(t, 1, i2, m01, i1);
                            AddChild(t, 2, m20, i0, m01);
                        }
                        else
                        {
                            AddChild(t, 0, i2, m20, i1);
                            AddChild(t, 1, m20, m01, i1);
                            AddChild(t, 2, m20, i0, m01);
                        }
                    }
                }
                else
                {
                    AddChild(t, 0, i0, m01, m20);
                    AddChild(t, 1, m01, i1, m12);
                    AddChild(t, 2, m20, m12, i2);
                    AddChild(t, 3, m01, m12, m20);
                }
            }

            int finalTriCount = origTriCount + (overflowTris.Count / 3);
            int finalIndexCount = finalTriCount * 3;
            outParentTriangles = new int[finalTriCount];
            Vector3[] flatVerts = new Vector3[finalIndexCount];
            Vector3[] flatNormals = new Vector3[finalIndexCount];
            Vector4[] flatTangents = new Vector4[finalIndexCount];
            Vector2[] flatUVs = new Vector2[finalIndexCount];
            Color32[] flatColors = new Color32[finalIndexCount];
            Vector4[] flatUV2 = new Vector4[finalIndexCount];
            Vector4[] flatUV3 = new Vector4[finalIndexCount];
            int[] flatTris = new int[finalIndexCount];

            for (int i = 0; i < finalIndexCount; i += 3)
            {
                int triIndex = i / 3;
                int i0, i1, i2, parentT;
                if (triIndex < origTriCount)
                {
                    int sourceOffset = triIndex * 3;
                    i0 = slotTris[sourceOffset];
                    i1 = slotTris[sourceOffset + 1];
                    i2 = slotTris[sourceOffset + 2];
                    parentT = slotTriParents[triIndex];
                }
                else
                {
                    int ofs = (triIndex - origTriCount) * 3;
                    i0 = overflowTris[ofs];
                    i1 = overflowTris[ofs + 1];
                    i2 = overflowTris[ofs + 2];
                    parentT = overflowTriParents[triIndex - origTriCount];
                }
                outParentTriangles[i / 3] = parentT / 3;
                int pI0 = origTris[parentT];
                Vector4 parentUV2_0 = (uv2 != null && uv2.Count > pI0) ? uv2[pI0] : new Vector4(1f, -99f, 0f, 0f);
                bool isDirect = parentUV2_0.y > -90.0f;

                flatVerts[i] = verts[i0]; flatVerts[i + 1] = verts[i1]; flatVerts[i + 2] = verts[i2];
                flatNormals[i] = (normals != null && normals.Count > i0) ? normals[i0] : Vector3.up;
                flatNormals[i + 1] = (normals != null && normals.Count > i1) ? normals[i1] : Vector3.up;
                flatNormals[i + 2] = (normals != null && normals.Count > i2) ? normals[i2] : Vector3.up;
                flatTangents[i] = (tangents != null && tangents.Count > i0) ? tangents[i0] : new Vector4(1f, 0f, 0f, -1f);
                flatTangents[i + 1] = (tangents != null && tangents.Count > i1) ? tangents[i1] : new Vector4(1f, 0f, 0f, -1f);
                flatTangents[i + 2] = (tangents != null && tangents.Count > i2) ? tangents[i2] : new Vector4(1f, 0f, 0f, -1f);
                flatUVs[i] = (uvs != null && uvs.Count > i0) ? uvs[i0] : Vector2.zero;
                flatUVs[i + 1] = (uvs != null && uvs.Count > i1) ? uvs[i1] : Vector2.zero;
                flatUVs[i + 2] = (uvs != null && uvs.Count > i2) ? uvs[i2] : Vector2.zero;

                if (isDirect)
                {
                    flatColors[i] = (colors != null && colors.Count > i0) ? colors[i0] : new Color32(255, 255, 255, 255);
                    flatColors[i + 1] = (colors != null && colors.Count > i1) ? colors[i1] : new Color32(255, 255, 255, 255);
                    flatColors[i + 2] = (colors != null && colors.Count > i2) ? colors[i2] : new Color32(255, 255, 255, 255);

                    float baseID = Mathf.Round(parentUV2_0.y);
                    Vector4 u0 = (uv2 != null && uv2.Count > i0) ? uv2[i0] : new Vector4(1f, baseID, 0f, 0f);
                    Vector4 u1 = (uv2 != null && uv2.Count > i1) ? uv2[i1] : new Vector4(0f, baseID, 0f, 1f);
                    Vector4 u2 = (uv2 != null && uv2.Count > i2) ? uv2[i2] : new Vector4(0f, baseID, 0f, 0f);
                    flatUV2[i] = new Vector4(u0.x, baseID, u0.z, u0.w);
                    flatUV2[i + 1] = new Vector4(u1.x, baseID, u1.z, u1.w);
                    flatUV2[i + 2] = new Vector4(u2.x, baseID, u2.z, u2.w);
                }
                else
                {
                    flatColors[i] = (colors != null && colors.Count > i0) ? colors[i0] : new Color32(0, 0, 0, 255);
                    flatColors[i + 1] = (colors != null && colors.Count > i1) ? colors[i1] : new Color32(0, 0, 0, 255);
                    flatColors[i + 2] = (colors != null && colors.Count > i2) ? colors[i2] : new Color32(0, 0, 0, 255);

                    Vector4 u0 = (uv2 != null && uv2.Count > i0) ? uv2[i0] : new Vector4(1f, -99.0f, 0f, 0f);
                    Vector4 u1 = (uv2 != null && uv2.Count > i1) ? uv2[i1] : new Vector4(0f, -99.0f, 0f, 1f);
                    Vector4 u2 = (uv2 != null && uv2.Count > i2) ? uv2[i2] : new Vector4(0f, -99.0f, 0f, 0f);

                    flatUV2[i] = new Vector4(u0.x, u0.y, u0.z, u0.w);
                    flatUV2[i + 1] = new Vector4(u1.x, u1.y, u1.z, u1.w);
                    flatUV2[i + 2] = new Vector4(u2.x, u2.y, u2.z, u2.w);
                }

                flatUV3[i] = (uv3 != null && uv3.Count > i0) ? uv3[i0] : new Vector4(0f, 0.8f, 0f, 0f);
                flatUV3[i + 1] = (uv3 != null && uv3.Count > i1) ? uv3[i1] : new Vector4(0f, 0.8f, 0f, 0f);
                flatUV3[i + 2] = (uv3 != null && uv3.Count > i2) ? uv3[i2] : new Vector4(0f, 0.8f, 0f, 0f);

                flatTris[i] = i; flatTris[i + 1] = i + 1; flatTris[i + 2] = i + 2;
            }
            mesh.Clear();

            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = flatVerts;
            mesh.normals = flatNormals;
            mesh.tangents = flatTangents;
            mesh.triangles = flatTris;
            DPT_EditingMaskUtility.Remap(mesh, outParentTriangles);
            mesh.uv = flatUVs;
            mesh.colors32 = flatColors;
            mesh.SetUVs(2, flatUV2);
            if (hasUV3)
            {
                mesh.SetUVs(3, flatUV3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }
            mesh.RecalculateBounds();
            InvalidateMeshTriangleCache(mesh);
            if (captureVertices)
            {
                _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, out Vector3[] compactedVertices);
                rebuiltVertices = compactedVertices ?? flatVerts;
            }
            else _ = DPT_SurfaceVertexSharing.CompactMesh(mesh);

            s_RebuildVerts.Clear();
            s_RebuildNormals.Clear();
            s_RebuildTangents.Clear();
            s_RebuildUVs.Clear();
            s_RebuildColors.Clear();
            s_RebuildUV2.Clear();
            s_RebuildUV3.Clear();
            s_IndexEdgeMidpoints.Clear();
            s_SpatialMidpointPositions.Clear();
            s_SplitReps.Clear();
            s_OverflowTris.Clear();
            s_OverflowTriParents.Clear();

            return true;
        }

        public static Dictionary<Vector3Int, List<int>> BuildPositionVertexGroupMap(Vector3[] verts, float tolerance = 0.001f)
        {
            Dictionary<Vector3Int, List<int>> map = new();
            if (verts == null)
            {
                return map;
            }

            float invTol = 1.0f / Mathf.Max(tolerance, 1e-5f);
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                Vector3Int k = new(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));
                if (!map.TryGetValue(k, out List<int> list))
                {
                    list = new List<int>();
                    map[k] = list;
                }
                list.Add(i);
            }
            return map;
        }

        public static Vector3[] CalculateTerrainNormals(Vector3[] verts, int[] tris, bool isSmooth = true, float minSmoothDot = -1.0f)
        {
            if (verts == null || verts.Length == 0)
            {
                return Array.Empty<Vector3>();
            }

            if (isSmooth)
            {
                return CalculateSmoothNormals(verts, tris, minSmoothDot);
            }

            Vector3[] flatNormals = new Vector3[verts.Length];
            if (tris == null || tris.Length < 3)
            {
                for (int i = 0; i < flatNormals.Length; i++)
                {
                    flatNormals[i] = Vector3.up;
                }

                return flatNormals;
            }

            int triCount = tris.Length / 3;
            _ = System.Threading.Tasks.Parallel.For(0, triCount, t =>
            {
                int idx = t * 3;
                int i0 = tris[idx], i1 = tris[idx + 1], i2 = tris[idx + 2];
                if (i0 < verts.Length && i1 < verts.Length && i2 < verts.Length)
                {
                    Vector3 p0 = verts[i0], p1 = verts[i1], p2 = verts[i2];
                    Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                    if (fn.sqrMagnitude < 0.0001f)
                    {
                        fn = Vector3.up;
                    }

                    flatNormals[i0] = fn;
                    flatNormals[i1] = fn;
                    flatNormals[i2] = fn;
                }
            });
            return flatNormals;
        }

        public static void ApplyNormalsAndTangents(Mesh mesh, bool isSmooth = true, Vector3? worldCenter = null, float radius = 0f, Transform meshTransform = null, float minSmoothDot = -1.0f)
        {
            if (mesh == null)
            {
                return;
            }

            if (!isSmooth || minSmoothDot > -0.99f)
            {
                _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, meshTransform);
            }

            if (worldCenter.HasValue && radius > 0f && meshTransform != null)
            {
                DPT_BrushMeshCache.Data data = DPT_BrushMeshCache.Get(mesh, meshTransform);
                if (data != null && data.normals.Count == data.vertices.Count && data.tangents.Count == data.vertices.Count)
                {
                    Vector3 center = meshTransform.InverseTransformPoint(worldCenter.Value);
                    float reach = radius * 1.4f / Mathf.Max(0.001f, meshTransform.lossyScale.x);
                    List<int> candidates = data.Query(new Bounds(center, Vector3.one * (reach * 2f)));
                    _ = candidates.RemoveAll(v => (data.vertices[v] - center).sqrMagnitude > reach * reach);
                    candidates.AddRange(data.recentPositions);
                    HashSet<int> changed = new();
                    foreach (int offset in data.IncidentTriangles(candidates))
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            _ = changed.Add(data.triangles[offset + c]);
                        }
                    }

                    UpdateBrushNormals(data, changed, isSmooth, minSmoothDot, meshTransform);
                    DPT_GroundBrushUtility.NotifyBrushPositionsChanged(mesh);
                    s_LocalTris.Clear(); s_LocalFaceNormals.Clear();
                    return;
                }
            }
            DPT_BrushMeshCache.Invalidate(mesh);
            s_NormVerts.Clear();
            mesh.GetVertices(s_NormVerts);
            int vCount = s_NormVerts.Count;
            int[] tris = GetCachedTriangles(mesh);
            if (vCount == 0 || tris == null || tris.Length < 3)
            {
                return;
            }

            s_NormNormals.Clear();
            mesh.GetNormals(s_NormNormals);
            if (s_NormNormals.Count != vCount)
            {
                s_NormNormals.Clear();
                for (int i = 0; i < vCount; i++)
                {
                    s_NormNormals.Add(Vector3.up);
                }
            }

            s_NormTangents.Clear();
            mesh.GetTangents(s_NormTangents);
            if (s_NormTangents.Count != vCount)
            {
                s_NormTangents.Clear();
                for (int i = 0; i < vCount; i++)
                {
                    s_NormTangents.Add(new Vector4(1f, 0f, 0f, -1f));
                }
            }

            bool canLocalize = worldCenter.HasValue && radius > 0f && meshTransform != null;

            if (!canLocalize)
            {
                Vector3[] arrNormals = CalculateTerrainNormals(s_NormVerts.ToArray(), tris, isSmooth, minSmoothDot);
                mesh.normals = arrNormals;
                ApplyTriplanarTangents(mesh);
                mesh.RecalculateBounds();
                s_NormVerts.Clear();
                s_NormNormals.Clear();
                s_NormTangents.Clear();
                s_LocalTris.Clear();
                s_LocalFaceNormals.Clear();
                return;
            }

            Vector3 localCenter = meshTransform.InverseTransformPoint(worldCenter.Value);
            float scaleX = Mathf.Max(0.001f, meshTransform.lossyScale.x);
            float localReach = radius * 1.4f / scaleX;
            float localReachSqr = localReach * localReach;

            CalculateLocalNormalsAndTangents(s_NormVerts, tris, s_NormNormals, s_NormTangents, localCenter, localReachSqr, isSmooth, minSmoothDot);
            mesh.SetNormals(s_NormNormals);
            mesh.SetTangents(s_NormTangents);
            mesh.RecalculateBounds();

            s_NormVerts.Clear();
            s_NormNormals.Clear();
            s_NormTangents.Clear();
            s_LocalTris.Clear();
            s_LocalFaceNormals.Clear();
        }

        internal static void UpdateBrushNormals(DPT_BrushMeshCache.Data data, HashSet<int> changed,
            bool isSmooth, float minSmoothDot = -1f, Transform meshTransform = null)
        {
            HashSet<Vector3Int> keys = new();
            Bounds supportBounds = default; bool hasBounds = false;
            static Vector3Int Key(Vector3 v)
            {
                return new(Mathf.RoundToInt(v.x * 1000f), Mathf.RoundToInt(v.y * 1000f), Mathf.RoundToInt(v.z * 1000f));
            }

            foreach (int v in changed)
            {
                Vector3 point = data.vertices[v]; _ = keys.Add(Key(point));
                if (hasBounds) { supportBounds.Encapsulate(point); } else { supportBounds = new Bounds(point, Vector3.zero); hasBounds = true; }
            }
            supportBounds.Expand(0.004f);
            if (hasBounds)
            {
                foreach (int v in data.Query(supportBounds))
                {
                    if (keys.Contains(Key(data.vertices[v])))
                    {
                        _ = changed.Add(v);
                    }
                }
            }

            List<int> offsets = data.IncidentTriangles(changed);
            Vector3[] localVertices = new Vector3[offsets.Count * 3];
            var localIndices = new int[localVertices.Length];
            for (int t = 0; t < offsets.Count; t++)
            {
                for (int c = 0; c < 3; c++)
                { int i = (t * 3) + c; localVertices[i] = data.vertices[data.triangles[offsets[t] + c]]; localIndices[i] = i; }
            }

            Vector3[] calculated = CalculateTerrainNormals(localVertices, localIndices, isSmooth, minSmoothDot);
            bool isPlanetoid = meshTransform != null && DPT_SurfaceTileManager.IsPlanetoidTile(meshTransform.gameObject);
            Matrix4x4 l2w = isPlanetoid ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = isPlanetoid ? meshTransform.worldToLocalMatrix : Matrix4x4.identity;
            for (int t = 0; t < offsets.Count; t++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int vertex = data.triangles[offsets[t] + c];
                    if (!changed.Contains(vertex))
                    {
                        continue;
                    }

                    Vector3 normal = calculated[(t * 3) + c]; data.normals[vertex] = normal;
                    Vector4 tangent;
                    if (isPlanetoid)
                    {
                        DPT_SurfaceMeshProcessor.ComputePlanetoidTangent(l2w.MultiplyVector(normal).normalized,
                            out Vector3 worldTangent, out float handedness);
                        Vector3 localTangent = w2l.MultiplyVector(worldTangent).normalized;
                        tangent = new Vector4(localTangent.x, localTangent.y, localTangent.z, handedness);
                    }
                    else
                    {
                        ComputeSingleTangent(normal, out tangent);
                    }

                    data.tangents[vertex] = tangent;
                }
            }

            if (!DPT_BrushMeshCache.UploadRanges(data.mesh, data.normals, UnityEngine.Rendering.VertexAttribute.Normal, 3, changed))
            {
                data.mesh.SetNormals(data.normals);
            }

            if (!DPT_BrushMeshCache.UploadRanges(data.mesh, data.tangents, UnityEngine.Rendering.VertexAttribute.Tangent, 4, changed))
            {
                data.mesh.SetTangents(data.tangents);
            }

            data.dirty.UnionWith(changed);
        }

        internal static void RefreshPlanetoidSeamTangents(Mesh mesh, Transform transform, Vector3[] normals, IEnumerable<int> indices)
        {
            if (!DPT_SurfaceTileManager.IsPlanetoidTile(transform.gameObject))
            {
                return;
            }

            bool cached = DPT_BrushMeshCache.TryGetDirty(mesh, out DPT_BrushMeshCache.Data data);
            List<Vector4> tangents = cached ? data.tangents : s_NormTangents;
            if (!cached)
            {
                mesh.GetTangents(tangents);
            }

            if (tangents.Count == normals.Length)
            {
                Matrix4x4 l2w = transform.localToWorldMatrix, w2l = transform.worldToLocalMatrix;
                foreach (int index in indices)
                {
                    if (index < 0 || index >= normals.Length)
                    {
                        continue;
                    }

                    DPT_SurfaceMeshProcessor.ComputePlanetoidTangent(l2w.MultiplyVector(normals[index]).normalized,
                        out Vector3 worldTangent, out float handedness);
                    Vector3 localTangent = w2l.MultiplyVector(worldTangent).normalized;
                    tangents[index] = new Vector4(localTangent.x, localTangent.y, localTangent.z, handedness);
                }
                if (!DPT_BrushMeshCache.UploadRanges(mesh, tangents, UnityEngine.Rendering.VertexAttribute.Tangent, 4, indices))
                {
                    mesh.SetTangents(tangents);
                }
            }
            if (!cached)
            {
                s_NormTangents.Clear();
            }
        }

        private static void CalculateLocalNormalsAndTangents(
            List<Vector3> verts, int[] tris, List<Vector3> normals, List<Vector4> tangents,
            Vector3 localCenter, float localReachSqr, bool isSmooth, float minSmoothDot = -1.0f)
        {
            int triCount = tris.Length / 3;
            s_LocalTris.Clear();
            for (int t = 0; t < triCount; t++)
            {
                int idx = t * 3;
                if ((verts[tris[idx]] - localCenter).sqrMagnitude <= localReachSqr ||
                    (verts[tris[idx + 1]] - localCenter).sqrMagnitude <= localReachSqr ||
                    (verts[tris[idx + 2]] - localCenter).sqrMagnitude <= localReachSqr)
                {
                    s_LocalTris.Add(t);
                }
            }

            if (s_LocalTris.Count == 0)
            {
                return;
            }

            s_LocalFaceNormals.Clear();
            for (int i = 0; i < s_LocalTris.Count; i++)
            {
                int t = s_LocalTris[i];
                int idx = t * 3;
                Vector3 fn = Vector3.Cross(verts[tris[idx + 1]] - verts[tris[idx]], verts[tris[idx + 2]] - verts[tris[idx]]).normalized;
                s_LocalFaceNormals.Add(fn.sqrMagnitude > 0.0001f ? fn : Vector3.up);
            }

            if (!isSmooth)
            {
                for (int i = 0; i < s_LocalTris.Count; i++)
                {
                    int t = s_LocalTris[i];
                    Vector3 fn = s_LocalFaceNormals[i];
                    int i0 = tris[t * 3], i1 = tris[(t * 3) + 1], i2 = tris[(t * 3) + 2];
                    normals[i0] = fn; normals[i1] = fn; normals[i2] = fn;
                    ComputeSingleTangent(fn, out Vector4 tan);
                    tangents[i0] = tan; tangents[i1] = tan; tangents[i2] = tan;
                }
                return;
            }

            float invTol = 1000f;
            s_PosToFaceIdx.Clear();
            s_PosToFacePoolIdx = 0;

            for (int i = 0; i < s_LocalTris.Count; i++)
            {
                int t = s_LocalTris[i];
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = verts[tris[(t * 3) + c]];
                    Vector3Int k = new(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));
                    if (!s_PosToFaceIdx.TryGetValue(k, out List<int> list))
                    {
                        if (s_PosToFacePoolIdx < s_PosToFacePool.Count)
                        {
                            list = s_PosToFacePool[s_PosToFacePoolIdx++];
                            list.Clear();
                        }
                        else
                        {
                            list = new List<int>(4);
                            s_PosToFacePool.Add(list);
                            s_PosToFacePoolIdx++;
                        }
                        s_PosToFaceIdx[k] = list;
                    }
                    if (!list.Contains(i))
                    {
                        list.Add(i);
                    }
                }
            }

            for (int i = 0; i < s_LocalTris.Count; i++)
            {
                int t = s_LocalTris[i];
                Vector3 myNorm = s_LocalFaceNormals[i];

                for (int c = 0; c < 3; c++)
                {
                    int vIdx = tris[(t * 3) + c];
                    Vector3 p = verts[vIdx];
                    Vector3Int k = new(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));

                    Vector3 accumulated = Vector3.zero;
                    if (s_PosToFaceIdx.TryGetValue(k, out List<int> neighborFaces))
                    {
                        for (int n = 0; n < neighborFaces.Count; n++)
                        {
                            Vector3 nNorm = s_LocalFaceNormals[neighborFaces[n]];
                            float facingDot = Vector3.Dot(myNorm, nNorm);
                            if (facingDot > -0.999f && (minSmoothDot <= -0.99f || facingDot >= minSmoothDot))
                            {
                                accumulated += nNorm;
                            }
                        }
                    }

                    Vector3 finalNorm = accumulated.sqrMagnitude > 0.0001f ? accumulated.normalized : myNorm;
                    normals[vIdx] = finalNorm;
                    ComputeSingleTangent(finalNorm, out Vector4 tan);
                    tangents[vIdx] = tan;
                }
            }
        }

        private static void ComputeSingleTangent(Vector3 n, out Vector4 tangent)
        {
            float absX = Mathf.Abs(n.x);
            float absY = Mathf.Abs(n.y);
            float absZ = Mathf.Abs(n.z);

            Vector3 uDir;
            Vector3 bitangent;
            if (absY >= absX && absY >= absZ)
            {
                float signY = Mathf.Sign(n.y);
                uDir = new Vector3(signY, 0, 0);
                bitangent = new Vector3(0, 0, 1);
            }
            else if (absX >= absZ)
            {
                float signX = Mathf.Sign(n.x);
                uDir = new Vector3(0, 0, signX);
                bitangent = new Vector3(0, 1, 0);
            }
            else
            {
                float signZ = Mathf.Sign(n.z);
                uDir = new Vector3(-signZ, 0, 0);
                bitangent = new Vector3(0, 1, 0);
            }

            Vector3 t = (uDir - (Vector3.Dot(uDir, n) * n)).normalized;
            if (t.sqrMagnitude < 0.001f)
            {
                t = Vector3.Cross(n, Vector3.up).normalized;
                if (t.sqrMagnitude < 0.001f)
                {
                    t = Vector3.Cross(n, Vector3.forward).normalized;
                }
            }

            Vector3 crossB = Vector3.Cross(n, t);
            float handedness = (Vector3.Dot(crossB, bitangent) < 0f) ? -1.0f : 1.0f;
            tangent = new Vector4(t.x, t.y, t.z, handedness);
        }

        public static void ApplyTriplanarTangents(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            Vector3[] normals = mesh.normals;
            if (normals == null || normals.Length == 0)
            {
                return;
            }

            Vector4[] tangents = new Vector4[normals.Length];
            _ = System.Threading.Tasks.Parallel.For(0, normals.Length, i =>
            {
                Vector3 n = normals[i];
                float absX = Mathf.Abs(n.x);
                float absY = Mathf.Abs(n.y);
                float absZ = Mathf.Abs(n.z);

                Vector3 uDir;
                Vector3 bitangent;
                if (absY >= absX && absY >= absZ)
                {
                    float signY = Mathf.Sign(n.y);
                    uDir = new Vector3(signY, 0, 0);
                    bitangent = new Vector3(0, 0, 1);
                }
                else if (absX >= absZ)
                {
                    float signX = Mathf.Sign(n.x);
                    uDir = new Vector3(0, 0, signX);
                    bitangent = new Vector3(0, 1, 0);
                }
                else
                {
                    float signZ = Mathf.Sign(n.z);
                    uDir = new Vector3(-signZ, 0, 0);
                    bitangent = new Vector3(0, 1, 0);
                }

                Vector3 t = (uDir - (Vector3.Dot(uDir, n) * n)).normalized;
                if (t.sqrMagnitude < 0.001f)
                {
                    t = Vector3.Cross(n, Vector3.up).normalized;
                    if (t.sqrMagnitude < 0.001f)
                    {
                        t = Vector3.Cross(n, Vector3.forward).normalized;
                    }
                }

                Vector3 crossB = Vector3.Cross(n, t);
                float handedness = (Vector3.Dot(crossB, bitangent) < 0f) ? -1.0f : 1.0f;

                tangents[i] = new Vector4(t.x, t.y, t.z, handedness);
            });
            mesh.tangents = tangents;
        }
        public static void HarmonizeSeamTangentsAndNormals(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            int count = verts.Length;

            if (tangents == null || tangents.Length != count || normals == null || normals.Length != count)
            {
                return;
            }

            Dictionary<Vector3Int, List<int>> posGroups = BuildPositionVertexGroupMap(verts, 0.001f);

            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                List<int> group = kvp.Value;
                if (group.Count < 2)
                {
                    continue;
                }

                Vector3 avgN = Vector3.zero;
                for (int i = 0; i < group.Count; i++)
                {
                    avgN += normals[group[i]];
                }

                avgN = avgN.sqrMagnitude > 0.0001f ? avgN.normalized : normals[group[0]];

                Vector3 avgT = Vector3.zero;
                float handedness = tangents[group[0]].w;

                for (int i = 0; i < group.Count; i++)
                {
                    int vIdx = group[i];
                    normals[vIdx] = avgN;

                    Vector3 t3 = (Vector3)tangents[vIdx];
                    Vector3 projT = t3 - (Vector3.Dot(t3, avgN) * avgN);
                    if (projT.sqrMagnitude > 0.001f)
                    {
                        avgT += projT.normalized;
                    }
                }

                if (avgT.sqrMagnitude > 0.001f)
                {
                    avgT.Normalize();
                    for (int i = 0; i < group.Count; i++)
                    {
                        tangents[group[i]] = new Vector4(avgT.x, avgT.y, avgT.z, handedness);
                    }
                }
            }

            mesh.normals = normals;
            mesh.tangents = tangents;
        }
        public static Vector3[] CalculateSmoothNormals(Vector3[] verts, int[] tris, float minSmoothDot = -1.0f)
        {
            if (verts == null || verts.Length == 0)
            {
                return Array.Empty<Vector3>();
            }

            int vertCount = verts.Length;
            Vector3[] normals = new Vector3[vertCount];
            if (tris == null || tris.Length < 3)
            {
                for (int i = 0; i < vertCount; i++)
                {
                    normals[i] = Vector3.up;
                }
                return normals;
            }

            int triCount = tris.Length / 3;
            Vector3[] faceNormals = new Vector3[triCount];
            float[] cornerAngles = new float[triCount * 3];
            _ = System.Threading.Tasks.Parallel.For(0, triCount, t =>
            {
                int i0 = tris[t * 3], i1 = tris[(t * 3) + 1], i2 = tris[(t * 3) + 2];
                if (i0 < vertCount && i1 < vertCount && i2 < vertCount)
                {
                    Vector3 fn = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]).normalized;
                    faceNormals[t] = fn.sqrMagnitude > 0.0001f ? fn : Vector3.up;
                    for (int c = 0; c < 3; c++)
                    {
                        Vector3 p = verts[tris[(t * 3) + c]];
                        Vector3 a = verts[tris[(t * 3) + ((c + 1) % 3)]] - p;
                        Vector3 b = verts[tris[(t * 3) + ((c + 2) % 3)]] - p;
                        cornerAngles[(t * 3) + c] = Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b));
                    }
                }
            });

            float invTol = 1000f;
            int totalCorners = triCount * 3;
            int bucketCount = Mathf.ClosestPowerOfTwo(Mathf.Max(512, triCount * 2));
            int mask = bucketCount - 1;

            int[] head = new int[bucketCount];
            System.Array.Fill(head, -1);
            int[] next = new int[totalCorners];
            int[] cornerTris = new int[totalCorners];
            Vector3Int[] cornerKeys = new Vector3Int[totalCorners];

            for (int i = 0; i < totalCorners; i++)
            {
                int vIdx = tris[i];
                if (vIdx >= vertCount)
                {
                    next[i] = -1;
                    continue;
                }

                Vector3 p = verts[vIdx];
                Vector3Int k = new(Mathf.RoundToInt(p.x * invTol), Mathf.RoundToInt(p.y * invTol), Mathf.RoundToInt(p.z * invTol));
                cornerKeys[i] = k;
                cornerTris[i] = i / 3;

                int hash = ((k.x * 73856093) ^ (k.y * 19349663) ^ (k.z * 83492791)) & mask;
                next[i] = head[hash];
                head[hash] = i;
            }

            _ = System.Threading.Tasks.Parallel.For(0, triCount, t =>
            {
                Vector3 myNorm = faceNormals[t];
                int baseIdx = t * 3;

                for (int c = 0; c < 3; c++)
                {
                    int cornerIdx = baseIdx + c;
                    int vIdx = tris[cornerIdx];
                    if (vIdx >= vertCount)
                    {
                        continue;
                    }

                    Vector3Int k = cornerKeys[cornerIdx];
                    int hash = ((k.x * 73856093) ^ (k.y * 19349663) ^ (k.z * 83492791)) & mask;
                    Vector3 accumulated = Vector3.zero;

                    int curr = head[hash];
                    int lastTri = -1;
                    while (curr != -1)
                    {
                        if (cornerKeys[curr] == k)
                        {
                            int nTri = cornerTris[curr];
                            if (nTri != lastTri)
                            {
                                lastTri = nTri;
                                Vector3 nNorm = faceNormals[nTri];
                                float facingDot = Vector3.Dot(myNorm, nNorm);
                                if (facingDot > -0.999f && (minSmoothDot <= -0.99f || facingDot >= minSmoothDot))
                                {
                                    accumulated += nNorm * cornerAngles[curr];
                                }
                            }
                        }
                        curr = next[curr];
                    }

                    normals[vIdx] = accumulated.sqrMagnitude > 0.0001f ? accumulated.normalized : myNorm;
                }
            });

            return normals;
        }
        private static long MakeEdgeKey(int iA, int iB)
        {
            int min = Mathf.Min(iA, iB);
            int max = Mathf.Max(iA, iB);
            return ((long)min << 32) | (uint)max;
        }

#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.EditorApplication.hierarchyChanged -= HandleMathHierarchyChanged;
            UnityEditor.Undo.undoRedoPerformed -= ClearAllMathCaches;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleMathSceneClosing;
            UnityEditor.EditorApplication.playModeStateChanged -= HandleMathPlayModeChanged;
        }
#endif
    }
}

