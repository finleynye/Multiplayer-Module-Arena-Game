using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceDecimationUtility
    {
        private struct EdgeCandidate
        {
            public int u;
            public int v;
            public float cost;
        }

        private struct EdgeTris
        {
            public int t0;
            public int t1;
            public int count;

            public void Add(int tri)
            {
                if (count == 0)
                {
                    t0 = tri;
                }
                else if (count == 1)
                {
                    t1 = tri;
                }

                count++;
            }
        }

        private struct TriCluster
        {
            public int c0;
            public int c1;
            public int c2;
        }

        public struct CleanupResult
        {
            public int originalTriangles;
            public int cleanedTriangles;
            public float reductionPercentage;
            public bool success;

            public static implicit operator bool(CleanupResult res)
            {
                return res.success && res.cleanedTriangles < res.originalTriangles;
            }
        }

        public static CleanupResult CleanupMeshGeometry(
             Mesh mesh,
             Transform meshTransform,
             float planarAngleTolerance = 4.0f,
             float maxEdgeLength = 12.0f,
             bool protectBiomeBorders = true,
             Vector3? brushWorldCenter = null,
             float? brushRadius = null,
             float strength = 1f)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            strength = Mathf.Clamp01(strength);
            if (DPT_EditingMaskUtility.Active)
            {
                if (mesh == null || mesh.subMeshCount != 1 || !DPT_SurfaceVertexSharing.Supports(mesh))
                {
                    return new CleanupResult
                    {
                        originalTriangles = mesh != null ? mesh.triangles.Length / 3 : 0,
                        cleanedTriangles = mesh != null ? mesh.triangles.Length / 3 : 0
                    };
                }

                Vector3 center = brushWorldCenter ?? (meshTransform != null ? meshTransform.TransformPoint(mesh.bounds.center) : mesh.bounds.center);
                float radius = brushRadius ?? ((mesh.bounds.extents.magnitude * (meshTransform != null ? meshTransform.lossyScale.magnitude : 1f)) + 1f);
                return CleanupLocalGeometry(mesh, meshTransform, planarAngleTolerance, maxEdgeLength, protectBiomeBorders, center, radius, strength);
            }
            DPT_FaceMaskTool maskTool = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.faceMaskTool : null;
            if (mesh != null && strength > 0 && maskTool != null)
            {
                foreach (KeyValuePair<GameObject, HashSet<int>> entry in maskTool.editingFacesByTile)
                {
                    if (entry.Key != null && entry.Key.TryGetComponent(out MeshFilter filter) && filter.sharedMesh == mesh)
                    { maskTool.ClearPausedEditingMaskForTopology(DPT_Vertex3DTerrainUI.Instance); break; }
                }
            }

            return mesh != null && brushWorldCenter.HasValue && brushRadius.HasValue &&
                brushRadius.Value > 0f && strength > 0f && mesh.subMeshCount == 1 &&
                DPT_SurfaceVertexSharing.Supports(mesh)
                ? CleanupLocalGeometry(mesh, meshTransform, planarAngleTolerance,
                    maxEdgeLength, protectBiomeBorders, brushWorldCenter.Value, brushRadius.Value, strength)
                : CleanupMeshGeometryCore(mesh, meshTransform, planarAngleTolerance,
                maxEdgeLength, protectBiomeBorders, brushWorldCenter, brushRadius, strength, true);
        }

        private static CleanupResult CleanupLocalGeometry(
            Mesh mesh, Transform transform, float planarTolerance, float maxEdgeLength,
            bool protectBiomeBorders, Vector3 center, float radius, float strength)
        {
            var source = new DPT_SurfaceVertexSharing.Buffers(mesh);
            List<int> indices = source.triangles[0];
            int originalTriangles = indices.Count / 3;
            var result = new CleanupResult
            {
                originalTriangles = originalTriangles,
                cleanedTriangles = originalTriangles,
                success = true
            };
            Matrix4x4 l2w = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity;
            float supportRadiusSquared = radius * 1.15f * (radius * 1.15f);
            var inBrush = new bool[source.vertices.Count];
            for (int i = 0; i < inBrush.Length; i++)
            {
                inBrush[i] = (l2w.MultiplyPoint3x4(source.vertices[i]) - center).sqrMagnitude <= supportRadiusSquared;
            }

            var selected = new bool[originalTriangles];
            HashSet<int> editableFaces = DPT_EditingMaskUtility.Faces(mesh);
            int selectedCount = 0;
            for (int t = 0; t < indices.Count; t += 3)
            {
                if ((editableFaces == null || editableFaces.Contains(t / 3)) && (inBrush[indices[t]] || inBrush[indices[t + 1]] || inBrush[indices[t + 2]]))
                { selected[t / 3] = true; selectedCount++; }
            }

            if (selectedCount < 4)
            {
                return result;
            }

            Mesh patch = new() { name = "Cleanup brush working patch" };
            try
            {
                var data = new DPT_SurfaceVertexSharing.Buffers(patch);
                CopyLayout(source, data);
                var map = new Dictionary<int, int>();
                for (int t = 0; t < indices.Count; t += 3)
                {
                    if (!selected[t / 3])
                    {
                        continue;
                    }

                    for (int corner = 0; corner < 3; corner++)
                    {
                        int vertex = indices[t + corner];
                        if (!map.TryGetValue(vertex, out int next))
                        { next = AppendVertex(data, source, vertex); map.Add(vertex, next); }
                        data.triangles[0].Add(next);
                    }
                }
                data.Commit(patch);
                CleanupResult local = CleanupMeshGeometryCore(patch, transform, planarTolerance,
                    maxEdgeLength, protectBiomeBorders, center, radius, strength, false);
                if (!local)
                {
                    return result;
                }

                var reduced = new DPT_SurfaceVertexSharing.Buffers(patch);
                if (!source.hasColors && reduced.hasColors)
                {
                    source.hasColors = true;
                    for (int v = 0; v < source.vertices.Count; v++)
                    {
                        source.colors.Add(new Color32(255, 255, 255, 255));
                    }
                }
                if (source.uvDimensions[2] == 0 && reduced.uvDimensions[2] > 0)
                {
                    source.uvDimensions[2] = 4;
                    for (int v = 0; v < source.vertices.Count; v++)
                    {
                        source.uv[2].Add(new Vector4(1, -99, 0, 0));
                    }
                }
                var originalAtPosition = new Dictionary<Vector3, int>();
                for (int v = 0; v < source.vertices.Count; v++)
                {
                    if (!originalAtPosition.ContainsKey(source.vertices[v]))
                    {
                        originalAtPosition.Add(source.vertices[v], v);
                    }
                }

                int offset = source.vertices.Count;
                for (int v = 0; v < reduced.vertices.Count; v++)
                {
                    _ = originalAtPosition.TryGetValue(reduced.vertices[v], out int fallback);
                    _ = AppendVertex(source, reduced, v, source, fallback);
                }
                int write = 0;
                var parents = new List<int>();
                int editableParent = System.Array.FindIndex(selected, x => x);
                for (int t = 0; t < indices.Count; t += 3)
                {
                    if (!selected[t / 3])
                    {
                        parents.Add(t / 3);
                        for (int corner = 0; corner < 3; corner++)
                        {
                            indices[write++] = indices[t + corner];
                        }
                    }
                }

                indices.RemoveRange(write, indices.Count - write);
                foreach (int index in reduced.triangles[0])
                {
                    indices.Add(offset + index);
                }

                for (int t = 0; t < reduced.triangles[0].Count; t += 3)
                {
                    parents.Add(editableParent);
                }

                DPT_UndoUtility.RecordTileUndo(mesh, "Clean Up Local Geometry", transform != null ? transform.gameObject : null);
                _ = source.Compact();
                source.Commit(mesh);
                DPT_EditingMaskUtility.Remap(mesh, parents.ToArray());
                FinalizeCleanup(mesh, transform);
                result.cleanedTriangles = originalTriangles - local.originalTriangles + local.cleanedTriangles;
                result.reductionPercentage = 100f * (originalTriangles - result.cleanedTriangles) / originalTriangles;
                return result;
            }
            finally
            {
                DPT_GroundBrushUtility.ClearMeshTopologyCache(patch);
                DPT_SurfaceMathUtility.InvalidateMeshTriangleCache(patch);
                UnityEngine.Object.DestroyImmediate(patch);
            }
        }

        private static void CopyLayout(DPT_SurfaceVertexSharing.Buffers source, DPT_SurfaceVertexSharing.Buffers target)
        {
            target.hasNormals = source.hasNormals; target.hasTangents = source.hasTangents;
            target.hasColors = source.hasColors; target.colorsAreFloat = source.colorsAreFloat;
            for (int c = 0; c < 8; c++)
            {
                target.uvDimensions[c] = source.uvDimensions[c];
            }
        }

        private static int AppendVertex(DPT_SurfaceVertexSharing.Buffers target,
            DPT_SurfaceVertexSharing.Buffers source, int vertex,
            DPT_SurfaceVertexSharing.Buffers fallback = null, int fallbackVertex = 0)
        {
            int next = target.vertices.Count;
            target.vertices.Add(source.vertices[vertex]);
            if (target.hasNormals)
            {
                target.normals.Add(source.hasNormals ? source.normals[vertex] :
                fallback != null && fallback.hasNormals ? fallback.normals[fallbackVertex] : Vector3.up);
            }

            if (target.hasTangents)
            {
                target.tangents.Add(source.hasTangents ? source.tangents[vertex] :
                fallback != null && fallback.hasTangents ? fallback.tangents[fallbackVertex] : new Vector4(1, 0, 0, -1));
            }

            if (target.hasColors)
            {
                Color color = source.hasColors ? (source.colorsAreFloat ? source.floatColors[vertex] : (Color)source.colors[vertex]) : Color.white;
                if (target.colorsAreFloat)
                {
                    target.floatColors.Add(color);
                }
                else
                {
                    target.colors.Add((Color32)color);
                }
            }
            for (int c = 0; c < 8; c++)
            {
                if (target.uvDimensions[c] > 0)
                {
                    target.uv[c].Add(source.uvDimensions[c] > 0 ? source.uv[c][vertex] :
                        fallback != null && fallback.uvDimensions[c] > 0 ? fallback.uv[c][fallbackVertex] : Vector4.zero);
                }
            }

            return next;
        }

        private static CleanupResult CleanupMeshGeometryCore(
             Mesh mesh, Transform meshTransform, float planarAngleTolerance, float maxEdgeLength,
             bool protectBiomeBorders, Vector3? brushWorldCenter, float? brushRadius,
             float strength, bool finalize)
        {
            CleanupResult result = new() { originalTriangles = 0, cleanedTriangles = 0, success = false };
            if (mesh == null)
            {
                return result;
            }

            Vector3[] origVerts = mesh.vertices;
            int[] origTris = mesh.triangles;
            Vector2[] origUVs = mesh.uv;
            Color32[] origColors = mesh.colors32;
            List<Vector4> origUV2 = new(); mesh.GetUVs(2, origUV2);
            List<Vector4> origUV3 = new(); mesh.GetUVs(3, origUV3);

            int triCount = origTris.Length / 3;
            if (triCount < 4 || origVerts.Length == 0)
            {
                return result;
            }

            result.originalTriangles = triCount;
            if (strength <= 0f)
            {
                result.cleanedTriangles = triCount;
                result.success = true;
                return result;
            }
            Dictionary<Vector3Int, List<int>> posGroups = DPT_SurfaceMathUtility.BuildPositionVertexGroupMap(origVerts, 0.001f);
            List<Vector3> clusterPositions = new();
            List<Vector2> clusterUVs = new();
            List<Color32> clusterColors = new();
            List<Vector4> clusterUV2 = new();
            List<Vector4> clusterUV3 = new();
            int[] vertToCluster = new int[origVerts.Length];
            bool[] isPaintBoundaryCluster = FindPaintBoundaries(posGroups, origColors, origUV2, origUV3);


            int clusterIdx = 0;
            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                int repIdx = kvp.Value[0];
                clusterPositions.Add(origVerts[repIdx]);
                clusterUVs.Add((origUVs != null && origUVs.Length > repIdx) ? origUVs[repIdx] : new Vector2(origVerts[repIdx].x, origVerts[repIdx].z));

                Color32 c = (origColors != null && origColors.Length > repIdx) ? origColors[repIdx] : new Color32(255, 255, 255, 255);
                Vector4 u2 = (origUV2 != null && origUV2.Count > repIdx) ? origUV2[repIdx] : new Vector4(1f, -99f, 0f, 0f);
                float w0 = Mathf.Clamp01(u2.x);
                float w1 = Mathf.Clamp01(u2.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                int pureBiome = w0 >= 0.95f ? c.r : (w1 >= 0.95f ? c.g : (w2 >= 0.95f ? c.b : -1));
                if (pureBiome >= 0)
                {
                    byte b = (byte)pureBiome;
                    c = new Color32(b, b, b, c.a);
                    u2 = new Vector4(1f, u2.y, u2.z, 0f);
                }

                clusterColors.Add(c);
                clusterUV2.Add(u2);
                clusterUV3.Add((origUV3 != null && origUV3.Count > repIdx) ? origUV3[repIdx] : Vector4.zero);

                for (int j = 0; j < kvp.Value.Count; j++)
                {
                    vertToCluster[kvp.Value[j]] = clusterIdx;
                }
                clusterIdx++;
            }

            int numClusters = clusterPositions.Count;
            bool[] isCreaseCluster = new bool[numClusters];
            List<Vector3>[] clusterFaceNormals = new List<Vector3>[numClusters];
            List<int>[] clusterIncidentTris = new List<int>[numClusters];
            for (int i = 0; i < numClusters; i++)
            {
                clusterFaceNormals[i] = new List<Vector3>(6);
                clusterIncidentTris[i] = new List<int>(6);
            }

            for (int t = 0; t < triCount; t++)
            {
                int i0 = origTris[t * 3], i1 = origTris[(t * 3) + 1], i2 = origTris[(t * 3) + 2];
                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                if (fn.sqrMagnitude > 1e-12f)
                {
                    Vector3 nNorm = fn.normalized;
                    int c0 = vertToCluster[i0], c1 = vertToCluster[i1], c2 = vertToCluster[i2];
                    clusterFaceNormals[c0].Add(nNorm);
                    clusterFaceNormals[c1].Add(nNorm);
                    clusterFaceNormals[c2].Add(nNorm);
                }
            }

            const float creaseCosLimit = 0.978f;
            bool isUnweldedMesh = origTris != null && origTris.Length == origVerts.Length;
            bool hasCreases = isUnweldedMesh;
            for (int c = 0; c < numClusters; c++)
            {
                List<Vector3> fnList = clusterFaceNormals[c];
                for (int a = 0; a < fnList.Count && !isCreaseCluster[c]; a++)
                {
                    for (int b = a + 1; b < fnList.Count; b++)
                    {
                        if (Vector3.Dot(fnList[a], fnList[b]) < creaseCosLimit)
                        {
                            isCreaseCluster[c] = true;
                            hasCreases = true;
                            break;
                        }
                    }
                }
            }
            for (int c = 0; c < numClusters; c++)
            {
                if (isCreaseCluster[c])
                {
                    continue;
                }

                List<Vector3> fnList = clusterFaceNormals[c];
                bool hasHorizontal = false;
                bool hasSteepOrVertical = false;
                for (int a = 0; a < fnList.Count; a++)
                {
                    if (fnList[a].y > 0.70f)
                    {
                        hasHorizontal = true;
                    }

                    if (Mathf.Abs(fnList[a].y) < 0.35f)
                    {
                        hasSteepOrVertical = true;
                    }
                }
                if (hasHorizontal && hasSteepOrVertical)
                {
                    isCreaseCluster[c] = true;
                    hasCreases = true;
                }
            }

            bool[] isBoundaryCluster = new bool[numClusters];
            Dictionary<long, int> perimeterMap = new();

            for (int t = 0; t < triCount; t++)
            {
                int c0 = vertToCluster[origTris[t * 3]], c1 = vertToCluster[origTris[(t * 3) + 1]], c2 = vertToCluster[origTris[(t * 3) + 2]];
                if (c0 != c1) { long k = MakeEdgeKey(c0, c1); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
                if (c1 != c2) { long k = MakeEdgeKey(c1, c2); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
                if (c2 != c0) { long k = MakeEdgeKey(c2, c0); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
            }

            foreach (KeyValuePair<long, int> kvp in perimeterMap)
            {
                if (kvp.Value == 1)
                {
                    isBoundaryCluster[(int)(kvp.Key >> 32)] = true;
                    isBoundaryCluster[(int)(kvp.Key & 0xFFFFFFFF)] = true;
                }
            }

            TriCluster[] currentTris = new TriCluster[triCount];
            for (int t = 0; t < triCount; t++)
            {
                int c0 = vertToCluster[origTris[t * 3]];
                int c1 = vertToCluster[origTris[(t * 3) + 1]];
                int c2 = vertToCluster[origTris[(t * 3) + 2]];
                currentTris[t] = new TriCluster { c0 = c0, c1 = c1, c2 = c2 };
                clusterIncidentTris[c0].Add(t);
                clusterIncidentTris[c1].Add(t);
                clusterIncidentTris[c2].Add(t);
            }

            int[] clusterRedirect = new int[numClusters];
            for (int i = 0; i < numClusters; i++)
            {
                clusterRedirect[i] = i;
            }

            int ResolveCluster(int c)
            {
                while (clusterRedirect[c] != c) { clusterRedirect[c] = clusterRedirect[clusterRedirect[c]]; c = clusterRedirect[c]; }
                return c;
            }

            Matrix4x4 localToWorld = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            var worldPositions = new Vector3[numClusters];
            for (int c = 0; c < numClusters; c++)
            {
                worldPositions[c] = localToWorld.MultiplyPoint3x4(clusterPositions[c]);
            }

            float localBrushSqrRad = brushRadius.HasValue ? brushRadius.Value * 1.15f * (brushRadius.Value * 1.15f) : float.MaxValue;

            bool[] isClusterInBrush = null;
            if (brushRadius.HasValue)
            {
                isClusterInBrush = new bool[numClusters];
                for (int c = 0; c < numClusters; c++)
                {
                    isClusterInBrush[c] = (worldPositions[c] - (brushWorldCenter ?? Vector3.zero)).sqrMagnitude <= localBrushSqrRad;
                }
            }

            float cosPlanarTol = Mathf.Cos(planarAngleTolerance * Mathf.Deg2Rad);
            float maxAllowedEdgeLen = brushRadius.HasValue ? Mathf.Min(maxEdgeLength, brushRadius.Value * 0.75f) : maxEdgeLength;
            maxAllowedEdgeLen = Mathf.Clamp(maxAllowedEdgeLen, 0.4f, 16.0f);
            float maxSqrEdge = maxAllowedEdgeLen * maxAllowedEdgeLen;

            bool modified = true;
            int pass = 0;
            int totalCollapses = 0;
            int eligibleClusters = 0;
            for (int c = 0; c < numClusters; c++)
            {
                if (!isBoundaryCluster[c] && !isPaintBoundaryCluster[c] && !isCreaseCluster[c] &&
                    (isClusterInBrush == null || isClusterInBrush[c]))
                {
                    eligibleClusters++;
                }
            }

            int collapseBudget = strength >= 1f ? numClusters : Mathf.Max(1, Mathf.FloorToInt(eligibleClusters * strength));
            Vector3[] triNormals = new Vector3[currentTris.Length];

            while (modified && pass < 3 && totalCollapses < collapseBudget)
            {
                modified = false;
                pass++;

                if (brushRadius.HasValue)
                {
                    for (int c = 0; c < numClusters; c++)
                    {
                        clusterIncidentTris[c].Clear();
                    }
                }

                for (int t = 0; t < currentTris.Length; t++)
                {
                    TriCluster tri = currentTris[t];
                    int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                    if (c0 == c1 || c1 == c2 || c2 == c0)
                    {
                        triNormals[t] = Vector3.zero;
                        continue;
                    }
                    if (brushRadius.HasValue)
                    { clusterIncidentTris[c0].Add(t); clusterIncidentTris[c1].Add(t); clusterIncidentTris[c2].Add(t); }

                    Vector3 p0 = clusterPositions[c0], p1 = clusterPositions[c1], p2 = clusterPositions[c2];
                    Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                    triNormals[t] = Vector3.zero;
                    if (n.sqrMagnitude > 1e-12f)
                    {
                        triNormals[t] = n.normalized;
                    }
                }

                List<EdgeCandidate> candidates = new();
                HashSet<long> testedEdges = new();

                void TestEdge(int a, int b)
                {
                    if (a == b)
                    {
                        return;
                    }

                    long key = MakeEdgeKey(a, b);
                    if (!testedEdges.Add(key))
                    {
                        return;
                    }

                    if (isBoundaryCluster[a] && isBoundaryCluster[b])
                    {
                        return;
                    }

                    if (isPaintBoundaryCluster[a] || isPaintBoundaryCluster[b])
                    {
                        return;
                    }

                    if (isCreaseCluster[a] || isCreaseCluster[b])
                    {
                        return;
                    }

                    if (isClusterInBrush != null && (!isClusterInBrush[a] || !isClusterInBrush[b]))
                    {
                        return;
                    }

                    if (protectBiomeBorders)
                    {
                        Color32 colA = clusterColors[a];
                        Color32 colB = clusterColors[b];
                        if (colA.r != colB.r || colA.g != colB.g || colA.b != colB.b)
                        {
                            return;
                        }

                        Vector4 uA = clusterUV2[a];
                        Vector4 uB = clusterUV2[b];
                        if (Mathf.Abs(uA.x - uB.x) > 0.08f || Mathf.Abs(uA.w - uB.w) > 0.08f)
                        {
                            return;
                        }
                    }

                    Vector3 pA = clusterPositions[a];
                    Vector3 pB = clusterPositions[b];
                    float sqrDist = (worldPositions[b] - worldPositions[a]).sqrMagnitude;
                    if (sqrDist > maxSqrEdge)
                    {
                        return;
                    }

                    float dist = Mathf.Sqrt(sqrDist);
                    float deltaY = Mathf.Abs(pA.y - pB.y);

                    List<int> trisA = clusterIncidentTris[a];
                    List<int> trisB = clusterIncidentTris[b];
                    float minIncidentDot = 1.0f;

                    for (int i = 0; i < trisA.Count; i++)
                    {
                        int tA = trisA[i];
                        Vector3 nA = triNormals[tA];
                        if (nA.sqrMagnitude < 0.1f)
                        {
                            continue;
                        }

                        TriCluster triA = currentTris[tA];
                        int ac0 = ResolveCluster(triA.c0), ac1 = ResolveCluster(triA.c1), ac2 = ResolveCluster(triA.c2);
                        if (ac0 != a && ac1 != a && ac2 != a)
                        {
                            continue;
                        }

                        for (int i2 = i + 1; i2 < trisA.Count; i2++)
                        {
                            int tA2 = trisA[i2];
                            Vector3 nA2 = triNormals[tA2];
                            if (nA2.sqrMagnitude < 0.1f)
                            {
                                continue;
                            }

                            TriCluster triA2 = currentTris[tA2];
                            int a2c0 = ResolveCluster(triA2.c0), a2c1 = ResolveCluster(triA2.c1), a2c2 = ResolveCluster(triA2.c2);
                            if (a2c0 != a && a2c1 != a && a2c2 != a)
                            {
                                continue;
                            }

                            float dot = Vector3.Dot(nA, nA2);
                            if (dot < minIncidentDot)
                            {
                                minIncidentDot = dot;
                            }
                        }

                        for (int j = 0; j < trisB.Count; j++)
                        {
                            int tB = trisB[j];
                            Vector3 nB = triNormals[tB];
                            if (nB.sqrMagnitude < 0.1f)
                            {
                                continue;
                            }

                            TriCluster triB = currentTris[tB];
                            int bc0 = ResolveCluster(triB.c0), bc1 = ResolveCluster(triB.c1), bc2 = ResolveCluster(triB.c2);
                            if (bc0 != b && bc1 != b && bc2 != b)
                            {
                                continue;
                            }

                            float dot = Vector3.Dot(nA, nB);
                            if (dot < minIncidentDot)
                            {
                                minIncidentDot = dot;
                            }
                        }
                    }

                    for (int j = 0; j < trisB.Count; j++)
                    {
                        int tB = trisB[j];
                        Vector3 nB = triNormals[tB];
                        if (nB.sqrMagnitude < 0.1f)
                        {
                            continue;
                        }

                        TriCluster triB = currentTris[tB];
                        int bc0 = ResolveCluster(triB.c0), bc1 = ResolveCluster(triB.c1), bc2 = ResolveCluster(triB.c2);
                        if (bc0 != b && bc1 != b && bc2 != b)
                        {
                            continue;
                        }

                        for (int j2 = j + 1; j2 < trisB.Count; j2++)
                        {
                            int tB2 = trisB[j2];
                            Vector3 nB2 = triNormals[tB2];
                            if (nB2.sqrMagnitude < 0.1f)
                            {
                                continue;
                            }

                            TriCluster triB2 = currentTris[tB2];
                            int b2c0 = ResolveCluster(triB2.c0), b2c1 = ResolveCluster(triB2.c1), b2c2 = ResolveCluster(triB2.c2);
                            if (b2c0 != b && b2c1 != b && b2c2 != b)
                            {
                                continue;
                            }

                            float dot = Vector3.Dot(nB, nB2);
                            if (dot < minIncidentDot)
                            {
                                minIncidentDot = dot;
                            }
                        }
                    }

                    if (minIncidentDot < cosPlanarTol)
                    {
                        return;
                    }

                    float curvature = Mathf.Clamp01(1.0f - minIncidentDot);
                    float cost = (dist * 0.05f) + (curvature * 200.0f) + (deltaY * deltaY * 2.0f);
                    candidates.Add(new EdgeCandidate { u = a, v = b, cost = cost });
                }

                for (int t = 0; t < currentTris.Length; t++)
                {
                    TriCluster tri = currentTris[t];
                    int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                    if (c0 == c1 || c1 == c2 || c2 == c0)
                    {
                        continue;
                    }

                    TestEdge(c0, c1);
                    TestEdge(c1, c2);
                    TestEdge(c2, c0);
                }

                candidates.Sort((e1, e2) => e1.cost.CompareTo(e2.cost));

                for (int i = 0; i < candidates.Count && totalCollapses < collapseBudget; i++)
                {
                    EdgeCandidate cand = candidates[i];
                    int rU = ResolveCluster(cand.u), rV = ResolveCluster(cand.v);
                    if (rU == rV)
                    {
                        continue;
                    }

                    if (isPaintBoundaryCluster[rU] || isPaintBoundaryCluster[rV])
                    {
                        continue;
                    }

                    bool isUBoundary = isBoundaryCluster[rU];
                    bool isVBoundary = isBoundaryCluster[rV];
                    if (isUBoundary && isVBoundary)
                    {
                        continue;
                    }

                    int keep = rU, remove = rV;
                    if (isVBoundary)
                    {
                        keep = rV;
                        remove = rU;
                    }

                    Vector3 posKeep = clusterPositions[keep], posRemove = clusterPositions[remove];
                    if ((worldPositions[keep] - worldPositions[remove]).sqrMagnitude > maxSqrEdge)
                    {
                        continue;
                    }

                    bool invalidCollapse = false;
                    List<int> incident = clusterIncidentTris[remove];
                    for (int k = 0; k < incident.Count; k++)
                    {
                        int t = incident[k];
                        TriCluster chkTri = currentTris[t];
                        int tc0 = ResolveCluster(chkTri.c0), tc1 = ResolveCluster(chkTri.c1), tc2 = ResolveCluster(chkTri.c2);
                        if (tc0 == tc1 || tc1 == tc2 || tc2 == tc0)
                        {
                            continue;
                        }

                        if (tc0 != remove && tc1 != remove && tc2 != remove)
                        {
                            continue;
                        }

                        if (tc0 == keep || tc1 == keep || tc2 == keep)
                        {
                            continue;
                        }

                        Vector3 oldN = Vector3.Cross(clusterPositions[tc1] - clusterPositions[tc0], clusterPositions[tc2] - clusterPositions[tc0]);
                        if (oldN.sqrMagnitude < 1e-12f)
                        {
                            continue;
                        }

                        Vector3 p0 = (tc0 == remove) ? posKeep : clusterPositions[tc0];
                        Vector3 p1 = (tc1 == remove) ? posKeep : clusterPositions[tc1];
                        Vector3 p2 = (tc2 == remove) ? posKeep : clusterPositions[tc2];
                        Vector3 newN = Vector3.Cross(p1 - p0, p2 - p0);
                        Vector3 w0 = worldPositions[tc0 == remove ? keep : tc0];
                        Vector3 w1 = worldPositions[tc1 == remove ? keep : tc1];
                        Vector3 w2 = worldPositions[tc2 == remove ? keep : tc2];

                        if (newN.sqrMagnitude < 1e-12f ||
                            Vector3.Dot(oldN.normalized, newN.normalized) < cosPlanarTol ||
                            Vector3.Dot(oldN.normalized, newN.normalized) < 0.70f ||
                            (w1 - w0).sqrMagnitude > maxSqrEdge || (w2 - w1).sqrMagnitude > maxSqrEdge || (w0 - w2).sqrMagnitude > maxSqrEdge)
                        {
                            invalidCollapse = true;
                            break;
                        }
                    }

                    if (invalidCollapse)
                    {
                        continue;
                    }

                    clusterRedirect[remove] = keep;
                    List<int> keepTris = clusterIncidentTris[keep];
                    List<int> removeTris = clusterIncidentTris[remove];
                    for (int r = 0; r < removeTris.Count; r++)
                    {
                        int rTri = removeTris[r];
                        if (!keepTris.Contains(rTri))
                        {
                            keepTris.Add(rTri);
                        }
                    }
                    if (brushRadius.HasValue)
                    {
                        removeTris.Clear();
                        for (int r = keepTris.Count - 1; r >= 0; r--)
                        {
                            TriCluster incidentTri = currentTris[keepTris[r]];
                            int a = ResolveCluster(incidentTri.c0), b = ResolveCluster(incidentTri.c1), c = ResolveCluster(incidentTri.c2);
                            if (a == b || b == c || c == a)
                            {
                                keepTris.RemoveAt(r);
                            }
                        }
                    }

                    modified = true;
                    totalCollapses++;
                }
            }

            if (totalCollapses == 0)
            {
                result.cleanedTriangles = triCount;
                result.reductionPercentage = 0f;
                result.success = true;
                return result;
            }

            int outTriCount = 0;
            for (int t = 0; t < currentTris.Length; t++)
            {
                TriCluster tri = currentTris[t];
                int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                if (c0 != c1 && c1 != c2 && c2 != c0)
                {
                    outTriCount++;
                }
            }

            if (outTriCount == 0)
            {
                return result;
            }

            int totalVerts = outTriCount * 3;
            Vector3[] flatVerts = new Vector3[totalVerts];
            Vector2[] flatUVs = new Vector2[totalVerts];
            Color32[] flatColors = new Color32[totalVerts];
            Vector4[] flatUV2 = new Vector4[totalVerts];
            Vector4[] flatUV3 = new Vector4[totalVerts];
            int[] flatTris = new int[totalVerts];

            int vIdx = 0;
            for (int t = 0; t < currentTris.Length; t++)
            {
                TriCluster tri = currentTris[t];
                int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                if (c0 == c1 || c1 == c2 || c2 == c0)
                {
                    continue;
                }

                flatVerts[vIdx] = clusterPositions[c0];
                flatVerts[vIdx + 1] = clusterPositions[c1];
                flatVerts[vIdx + 2] = clusterPositions[c2];
                flatUVs[vIdx] = clusterUVs[c0];
                flatUVs[vIdx + 1] = clusterUVs[c1];
                flatUVs[vIdx + 2] = clusterUVs[c2];

                flatColors[vIdx] = clusterColors[c0];
                flatColors[vIdx + 1] = clusterColors[c1];
                flatColors[vIdx + 2] = clusterColors[c2];

                flatUV2[vIdx] = clusterUV2[c0];
                flatUV2[vIdx + 1] = clusterUV2[c1];
                flatUV2[vIdx + 2] = clusterUV2[c2];

                flatUV3[vIdx] = clusterUV3[c0];
                flatUV3[vIdx + 1] = clusterUV3[c1];
                flatUV3[vIdx + 2] = clusterUV3[c2];

                for (int corner = 0; corner < 3; corner++)
                {
                    int cluster = corner == 0 ? c0 : corner == 1 ? c1 : c2;
                    if (!isPaintBoundaryCluster[cluster])
                    {
                        continue;
                    }

                    int source = origTris[(t * 3) + corner], output = vIdx + corner;
                    if (source < origColors.Length)
                    {
                        flatColors[output] = origColors[source];
                    }

                    if (source < origUV2.Count)
                    {
                        flatUV2[output] = origUV2[source];
                    }

                    if (source < origUV3.Count)
                    {
                        flatUV3[output] = origUV3[source];
                    }

                    if (source < origUVs.Length)
                    {
                        flatUVs[output] = origUVs[source];
                    }
                }

                flatTris[vIdx] = vIdx;
                flatTris[vIdx + 1] = vIdx + 1;
                flatTris[vIdx + 2] = vIdx + 2;

                vIdx += 3;
            }
            DPT_BiomeLibrary library = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.groundLibrary : null;
            for (int i = 0; i < flatTris.Length; i += 3)
            {
                int i0 = flatTris[i], i1 = flatTris[i + 1], i2 = flatTris[i + 2];
                Color32 c0 = flatColors[i0], c1 = flatColors[i1], c2 = flatColors[i2];
                if (c0.r == c1.r && c0.r == c2.r && flatUV2[i0].x >= 0.95f && flatUV2[i1].x >= 0.95f && flatUV2[i2].x >= 0.95f)
                {
                    byte bId = c0.r;
                    flatColors[i0] = new Color32(bId, bId, bId, c0.a);
                    flatColors[i1] = new Color32(bId, bId, bId, c1.a);
                    flatColors[i2] = new Color32(bId, bId, bId, c2.a);
                    flatUV2[i0] = new Vector4(1f, flatUV2[i0].y, flatUV2[i0].z, 0f);
                    flatUV2[i1] = new Vector4(1f, flatUV2[i1].y, flatUV2[i1].z, 0f);
                    flatUV2[i2] = new Vector4(1f, flatUV2[i2].y, flatUV2[i2].z, 0f);
                }
                else
                {
                    bool sameIDs = c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                                   c0.r == c2.r && c0.g == c2.g && c0.b == c2.b;
                    if (!sameIDs)
                    {
                        DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, flatColors, flatUV2, library);
                    }
                }
            }

            if (finalize)
            {
                DPT_UndoUtility.RecordTileUndo(mesh, "Clean Up Mesh Geometry", meshTransform != null ? meshTransform.gameObject : null);
            }

            mesh.Clear();
            mesh.indexFormat = flatVerts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = flatVerts;
            mesh.uv = flatUVs;
            mesh.colors32 = flatColors;
            mesh.SetUVs(2, flatUV2);
            if (origUV3 != null && origUV3.Count > 0)
            {
                mesh.SetUVs(3, flatUV3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }
            mesh.triangles = flatTris;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);

            if (finalize)
            {
                FinalizeCleanup(mesh, meshTransform);
            }

            result.cleanedTriangles = outTriCount;
            result.reductionPercentage = (float)(result.originalTriangles - result.cleanedTriangles) / result.originalTriangles * 100f;
            result.success = true;

            return result;
        }

        private static void FinalizeCleanup(Mesh mesh, Transform meshTransform)
        {
            DPT_SurfaceVertexSharing.LayoutChanged(mesh, meshTransform);
            if (meshTransform != null)
            {
                DPT_SurfaceMeshProcessor.RebakeWorldUVs(meshTransform.gameObject,
                    DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded,
                    library: null, recordUndo: false, minSmoothDot: -1f);
                if (meshTransform.TryGetComponent(out MeshCollider mc))
                { mc.sharedMesh = null; mc.sharedMesh = mesh; }
            }
            EditorUtility.SetDirty(mesh);
        }

        public static Mesh GenerateLODMesh(
                 Mesh sourceMesh,
                 float targetRatio,
                 bool lockChunkBorders,
                 Bounds? chunkLocalBounds = null,
                 float borderEpsilon = 0.1f,
                 float maxEdgeLength = 35.0f)
        {
            return GenerateLODMeshCore(sourceMesh, targetRatio, lockChunkBorders,
                chunkLocalBounds, borderEpsilon, maxEdgeLength, .35f, prepareRenderData: true);
        }
        public static Mesh GenerateLODMeshWithAggression(Mesh sourceMesh, float targetRatio,
            bool lockChunkBorders, Bounds? chunkLocalBounds, float borderEpsilon,
            float maxEdgeLength, float aggression)
        {
            return GenerateLODMeshCore(sourceMesh, targetRatio, lockChunkBorders,
                chunkLocalBounds, borderEpsilon, maxEdgeLength, aggression, prepareRenderData: true);
        }
        internal static Mesh GenerateLODMeshForExport(Mesh sourceMesh, float targetRatio,
            bool lockChunkBorders, Bounds? chunkLocalBounds, float borderEpsilon, float aggression = .35f)
        {
            return GenerateLODMeshCore(sourceMesh, targetRatio, lockChunkBorders,
                chunkLocalBounds, borderEpsilon, 35f, aggression, prepareRenderData: false);
        }
        private struct LodQuadric
        {
            private double xx, xy, xz, xw, yy, yz, yw, zz, zw, ww;
            internal static LodQuadric Plane(Vector3 normal, Vector3 point, float area)
            {
                double x = normal.x, y = normal.y, z = normal.z;
                double d = -((x * point.x) + (y * point.y) + (z * point.z)), w = area;
                return new LodQuadric
                {
                    xx = x * x * w,
                    xy = x * y * w,
                    xz = x * z * w,
                    xw = x * d * w,
                    yy = y * y * w,
                    yz = y * z * w,
                    yw = y * d * w,
                    zz = z * z * w,
                    zw = z * d * w,
                    ww = d * d * w
                };
            }
            internal void Add(LodQuadric other)
            {
                xx += other.xx; xy += other.xy; xz += other.xz; xw += other.xw;
                yy += other.yy; yz += other.yz; yw += other.yw;
                zz += other.zz; zw += other.zw; ww += other.ww;
            }
            internal readonly double Error(Vector3 point)
            {
                double x = point.x, y = point.y, z = point.z;
                return System.Math.Max(0, (xx * x * x) + (yy * y * y) + (zz * z * z) + (2 * ((xy * x * y) + (xz * x * z) + (yz * y * z) + (xw * x) + (yw * y) + (zw * z))) + ww);
            }
        }

        private struct LodEdgeCandidate
        {
            internal int u, v, keep, remove, versionU, versionV;
            internal double cost;
        }

        private readonly struct LodTriangle
        {
            internal readonly int c0, c1, c2, source;
            internal LodTriangle(int c0, int c1, int c2, int source)
            { this.c0 = c0; this.c1 = c1; this.c2 = c2; this.source = source; }
        }

        private static Mesh GenerateLODMeshCore(Mesh sourceMesh, float targetRatio,
            bool lockChunkBorders, Bounds? chunkLocalBounds, float borderEpsilon,
            float maxEdgeLength, float aggression, bool prepareRenderData)
        {
            if (sourceMesh == null)
            {
                return null;
            }

            Vector3[] origVerts = sourceMesh.vertices;
            int[] origTris = sourceMesh.triangles;
            Vector3[] origNorms = sourceMesh.normals;
            Vector2[] origUVs = sourceMesh.uv;
            Color32[] origColors = sourceMesh.colors32;
            List<Vector4> origUV2 = new(); sourceMesh.GetUVs(2, origUV2);
            List<Vector4> origUV3 = new(); sourceMesh.GetUVs(3, origUV3);

            int triCount = origTris.Length / 3;
            int targetTriCount = Mathf.Max(4, Mathf.RoundToInt(triCount * Mathf.Clamp01(targetRatio)));

            if (triCount <= targetTriCount || origVerts.Length == 0)
            {
                Mesh clone = new()
                {
                    name = sourceMesh.name + "_LOD",
                    indexFormat = sourceMesh.indexFormat,
                    vertices = origVerts,
                    normals = origNorms,
                    uv = origUVs,
                    colors32 = origColors,
                    triangles = origTris
                };
                if (origUV2.Count > 0)
                {
                    clone.SetUVs(2, origUV2);
                }

                if (origUV3.Count > 0)
                {
                    clone.SetUVs(3, origUV3);
                }

                if (prepareRenderData)
                {
                    clone.RecalculateTangents();
                }

                clone.RecalculateBounds();
                return clone;
            }

            Dictionary<Vector3Int, List<int>> posGroups = DPT_SurfaceMathUtility.BuildPositionVertexGroupMap(origVerts, 0.001f);
            List<Vector3> clusterPositions = new(posGroups.Count);
            List<Vector3> clusterNormals = new(posGroups.Count);
            List<Vector2> clusterUVs = new(posGroups.Count);
            List<Color32> clusterColors = new(posGroups.Count);
            List<Vector4> clusterUV2 = new(posGroups.Count);
            List<Vector4> clusterUV3 = new(posGroups.Count);
            int[] vertToCluster = new int[origVerts.Length];
            bool[] isPaintBoundaryCluster = FindPaintBoundaries(posGroups, origColors, origUV2, origUV3);


            int clusterIdx = 0;
            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                int repIdx = kvp.Value[0];
                clusterPositions.Add(origVerts[repIdx]);
                clusterNormals.Add((origNorms != null && origNorms.Length > repIdx) ? origNorms[repIdx] : Vector3.up);
                clusterUVs.Add((origUVs != null && origUVs.Length > repIdx) ? origUVs[repIdx] : new Vector2(origVerts[repIdx].x, origVerts[repIdx].z));

                Color32 c = (origColors != null && origColors.Length > repIdx) ? origColors[repIdx] : new Color32(255, 255, 255, 255);
                Vector4 u2 = (origUV2 != null && origUV2.Count > repIdx) ? origUV2[repIdx] : new Vector4(1f, -99f, 0f, 0f);
                float w0 = Mathf.Clamp01(u2.x);
                float w1 = Mathf.Clamp01(u2.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                int pureBiome = w0 >= 1f ? c.r : (w1 >= 1f ? c.g : (w2 >= 1f ? c.b : -1));
                if (pureBiome >= 0)
                {
                    byte b = (byte)pureBiome;
                    c = new Color32(b, b, b, c.a);
                    u2 = new Vector4(1f, u2.y, u2.z, 0f);
                }

                clusterColors.Add(c);
                clusterUV2.Add(u2);
                clusterUV3.Add((origUV3 != null && origUV3.Count > repIdx) ? origUV3[repIdx] : Vector4.zero);

                for (int j = 0; j < kvp.Value.Count; j++)
                {
                    vertToCluster[kvp.Value[j]] = clusterIdx;
                }
                clusterIdx++;
            }

            aggression = Mathf.Clamp01(aggression);
            DPT_LodBiomeConstraint biomeConstraint = new(origVerts, origTris, origColors,
                origUV2, origUV3, vertToCluster, clusterPositions, clusterColors,
                clusterUV2, clusterUV3, isPaintBoundaryCluster, aggression, targetRatio);

            int numClusters = clusterPositions.Count;
            bool[] isCreaseCluster = new bool[numClusters];
            LodQuadric[] clusterQuadrics = new LodQuadric[numClusters];
            Vector3 quadricOrigin = sourceMesh.bounds.center;
            List<int>[] clusterSourceVertices = new List<int>[numClusters];
            int sourceCluster = 0;
            foreach (List<int> group in posGroups.Values)
            {
                clusterSourceVertices[sourceCluster++] = group;
            }

            List<Vector3>[] clusterFaceNormals = new List<Vector3>[numClusters];
            List<int>[] clusterIncidentTris = new List<int>[numClusters];

            for (int i = 0; i < numClusters; i++)
            {
                clusterFaceNormals[i] = new List<Vector3>(6);
                clusterIncidentTris[i] = new List<int>(6);
            }

            for (int t = 0; t < triCount; t++)
            {
                int i0 = origTris[t * 3], i1 = origTris[(t * 3) + 1], i2 = origTris[(t * 3) + 2];
                Vector3 p0 = origVerts[i0], p1 = origVerts[i1], p2 = origVerts[i2];
                Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                if (fn.sqrMagnitude > 1e-6f)
                {
                    Vector3 nNorm = fn.normalized;
                    int c0 = vertToCluster[i0], c1 = vertToCluster[i1], c2 = vertToCluster[i2];
                    LodQuadric quadric = LodQuadric.Plane(nNorm, p0 - quadricOrigin, fn.magnitude);
                    clusterQuadrics[c0].Add(quadric);
                    clusterQuadrics[c1].Add(quadric);
                    clusterQuadrics[c2].Add(quadric);
                    clusterFaceNormals[c0].Add(nNorm);
                    clusterFaceNormals[c1].Add(nNorm);
                    clusterFaceNormals[c2].Add(nNorm);
                }
            }

            const float creaseCosLimit = 0.906f;
            for (int c = 0; c < numClusters; c++)
            {
                List<Vector3> fnList = clusterFaceNormals[c];
                for (int a = 0; a < fnList.Count && !isCreaseCluster[c]; a++)
                {
                    for (int b = a + 1; b < fnList.Count; b++)
                    {
                        if (Vector3.Dot(fnList[a], fnList[b]) < creaseCosLimit)
                        {
                            isCreaseCluster[c] = true;
                            break;
                        }
                    }
                }
            }

            bool[] isLockedCluster = new bool[numClusters];
            if (lockChunkBorders && chunkLocalBounds.HasValue)
            {
                Bounds b = chunkLocalBounds.Value;
                for (int c = 0; c < numClusters; c++)
                {
                    Vector3 p = clusterPositions[c];
                    if (Mathf.Abs(p.x - b.min.x) <= borderEpsilon || Mathf.Abs(p.x - b.max.x) <= borderEpsilon ||
                        Mathf.Abs(p.z - b.min.z) <= borderEpsilon || Mathf.Abs(p.z - b.max.z) <= borderEpsilon)
                    {
                        isLockedCluster[c] = true;
                    }
                }
            }

            bool[] isBoundaryCluster = new bool[numClusters];
            Dictionary<long, int> perimeterMap = new();

            for (int t = 0; t < triCount; t++)
            {
                int c0 = vertToCluster[origTris[t * 3]], c1 = vertToCluster[origTris[(t * 3) + 1]], c2 = vertToCluster[origTris[(t * 3) + 2]];
                if (c0 != c1) { long k = MakeEdgeKey(c0, c1); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
                if (c1 != c2) { long k = MakeEdgeKey(c1, c2); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
                if (c2 != c0) { long k = MakeEdgeKey(c2, c0); perimeterMap[k] = perimeterMap.GetValueOrDefault(k, 0) + 1; }
            }

            foreach (KeyValuePair<long, int> kvp in perimeterMap)
            {
                if (kvp.Value == 1)
                {
                    isBoundaryCluster[(int)(kvp.Key >> 32)] = true;
                    isBoundaryCluster[(int)(kvp.Key & 0xFFFFFFFF)] = true;
                }
            }

            List<LodTriangle> activeTriangles = new(triCount);
            for (int t = 0; t < triCount; t++)
            {
                int c0 = vertToCluster[origTris[t * 3]];
                int c1 = vertToCluster[origTris[(t * 3) + 1]];
                int c2 = vertToCluster[origTris[(t * 3) + 2]];
                activeTriangles.Add(new LodTriangle(c0, c1, c2, t));

            }

            int[] clusterRedirect = new int[numClusters];
            for (int i = 0; i < numClusters; i++)
            {
                clusterRedirect[i] = i;
            }

            int ResolveCluster(int c)
            {
                while (clusterRedirect[c] != c) { clusterRedirect[c] = clusterRedirect[clusterRedirect[c]]; c = clusterRedirect[c]; }
                return c;
            }

            float maxAllowedEdgeLen = Mathf.Max(maxEdgeLength, 0.0001f);
            float maxSqrEdge = maxAllowedEdgeLen * maxAllowedEdgeLen;

            int currentTriangles = triCount;
            int decimationPasses = 0;
            int topologyRejected = 0, biomeRejected = 0, collapsedEdges = 0;
            System.Diagnostics.Stopwatch reductionTimer = System.Diagnostics.Stopwatch.StartNew();
            int[] clusterVersions = new int[numClusters];
            List<LodEdgeCandidate> candidates = new(perimeterMap.Count);
            HashSet<long> testedEdges = new(perimeterMap.Count);
            int[] incidentStamps = new int[activeTriangles.Count];
            int incidentStamp = 0;
            HashSet<int> keepNeighbours = new();
            HashSet<int> removeNeighbours = new();
            HashSet<int> edgeLink = new();
            List<int> affectedClusters = new(32);
            List<int> proposedFaces = new(128);
            int[] affectedStamps = new int[numClusters];
            int[] proposedStamps = new int[activeTriangles.Count];
            int patchStamp = 0;

            bool PreservesBiome(int keep, int remove)
            {
                affectedClusters.Clear();
                proposedFaces.Clear();
                patchStamp++;
                void AddCluster(int cluster)
                {
                    if (affectedStamps[cluster] == patchStamp)
                    {
                        return;
                    }

                    affectedStamps[cluster] = patchStamp;
                    affectedClusters.Add(cluster);
                }
                AddCluster(keep);
                AddCluster(remove);
                for (int endpoint = 0; endpoint < 2; endpoint++)
                {
                    List<int> fan = clusterIncidentTris[endpoint == 0 ? keep : remove];
                    for (int k = 0; k < fan.Count; k++)
                    {
                        LodTriangle tri = activeTriangles[fan[k]];
                        int a = ResolveCluster(tri.c0), b = ResolveCluster(tri.c1), c = ResolveCluster(tri.c2);
                        if (a == b || b == c || c == a)
                        {
                            continue;
                        }

                        AddCluster(a); AddCluster(b); AddCluster(c);
                    }
                }
                for (int k = 0; k < affectedClusters.Count; k++)
                {
                    List<int> fan = clusterIncidentTris[affectedClusters[k]];
                    for (int j = 0; j < fan.Count; j++)
                    {
                        int face = fan[j];
                        if (proposedStamps[face] == patchStamp)
                        {
                            continue;
                        }

                        proposedStamps[face] = patchStamp;
                        LodTriangle tri = activeTriangles[face];
                        int a = ResolveCluster(tri.c0), b = ResolveCluster(tri.c1), c = ResolveCluster(tri.c2);
                        if (a == remove)
                        {
                            a = keep;
                        }

                        if (b == remove)
                        {
                            b = keep;
                        }

                        if (c == remove)
                        {
                            c = keep;
                        }

                        if (a == b || b == c || c == a)
                        {
                            continue;
                        }

                        proposedFaces.Add(a); proposedFaces.Add(b); proposedFaces.Add(c); proposedFaces.Add(tri.source);
                    }
                }
                return biomeConstraint.CanCollapse(keep, remove, proposedFaces);
            }

            while (currentTriangles > targetTriCount && decimationPasses < 32)
            {
                decimationPasses++;

                candidates.Clear();
                testedEdges.Clear();
                for (int c = 0; c < numClusters; c++)
                {
                    clusterIncidentTris[c].Clear();
                }

                currentTriangles = 0;
                for (int t = 0; t < activeTriangles.Count; t++)
                {
                    LodTriangle tri = activeTriangles[t];
                    int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                    if (c0 == c1 || c1 == c2 || c2 == c0)
                    {
                        continue;
                    }

                    currentTriangles++;
                    clusterIncidentTris[c0].Add(t);
                    clusterIncidentTris[c1].Add(t);
                    clusterIncidentTris[c2].Add(t);
                }

                if (currentTriangles <= targetTriCount)
                {
                    break;
                }

                for (int t = 0; t < activeTriangles.Count; t++)
                {
                    LodTriangle tri = activeTriangles[t];
                    int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                    if (c0 == c1 || c1 == c2 || c2 == c0)
                    {
                        continue;
                    }

                    void TestEdge(int a, int b)
                    {
                        if (a == b)
                        {
                            return;
                        }

                        long key = MakeEdgeKey(a, b);
                        if (!testedEdges.Add(key))
                        {
                            return;
                        }
                        if ((isBoundaryCluster[a] && isBoundaryCluster[b]) || (isLockedCluster[a] && isLockedCluster[b]))
                        {
                            return;
                        }

                        if (isPaintBoundaryCluster[a] || isPaintBoundaryCluster[b])
                        {
                            return;
                        }

                        bool fixedA = isBoundaryCluster[a] || isLockedCluster[a];
                        bool fixedB = isBoundaryCluster[b] || isLockedCluster[b];
                        if (fixedA && fixedB)
                        {
                            return;
                        }

                        Vector3 pA = clusterPositions[a], pB = clusterPositions[b];
                        float distanceSquared = (pA - pB).sqrMagnitude;
                        if (distanceSquared > maxSqrEdge)
                        {
                            return;
                        }

                        LodQuadric quadric = clusterQuadrics[a];
                        quadric.Add(clusterQuadrics[b]);
                        double errorA = quadric.Error(pA - quadricOrigin), errorB = quadric.Error(pB - quadricOrigin);
                        int keep = fixedA ? a : fixedB ? b :
                            isCreaseCluster[a] != isCreaseCluster[b]
                                ? (isCreaseCluster[a] ? a : b)
                                : (errorA <= errorB ? a : b);
                        int remove = keep == a ? b : a;
                        double cost = (keep == a ? errorA : errorB) + (distanceSquared * 0.0000001);
                        candidates.Add(new LodEdgeCandidate
                        {
                            u = a,
                            v = b,
                            keep = keep,
                            remove = remove,
                            versionU = clusterVersions[a],
                            versionV = clusterVersions[b],
                            cost = cost
                        });
                    }

                    TestEdge(c0, c1);
                    TestEdge(c1, c2);
                    TestEdge(c2, c0);
                }

                candidates.Sort((e1, e2) =>
                {
                    int order = e1.cost.CompareTo(e2.cost);
                    if (order != 0)
                    {
                        return order;
                    }

                    order = e1.u.CompareTo(e2.u);
                    return order != 0 ? order : e1.v.CompareTo(e2.v);
                });
                bool anyCollapsed = false;

                for (int i = 0; i < candidates.Count && currentTriangles > targetTriCount; i++)
                {
                    LodEdgeCandidate cand = candidates[i];
                    int rU = ResolveCluster(cand.u), rV = ResolveCluster(cand.v);
                    if (rU != cand.u || rV != cand.v ||
                        clusterVersions[rU] != cand.versionU || clusterVersions[rV] != cand.versionV)
                    {
                        continue;
                    }

                    if (isPaintBoundaryCluster[rU] || isPaintBoundaryCluster[rV])
                    {
                        continue;
                    }

                    bool isUBoundary = isBoundaryCluster[rU] || isLockedCluster[rU];
                    bool isVBoundary = isBoundaryCluster[rV] || isLockedCluster[rV];
                    if (isUBoundary && isVBoundary)
                    {
                        continue;
                    }
                    int keep = cand.keep, remove = cand.remove;

                    Vector3 posKeep = clusterPositions[keep], posRemove = clusterPositions[remove];
                    if ((posKeep - posRemove).sqrMagnitude > maxSqrEdge)
                    {
                        continue;
                    }
                    bool invalidCollapse = false;
                    int removedTriangles = 0;
                    keepNeighbours.Clear();
                    removeNeighbours.Clear();
                    edgeLink.Clear();
                    List<int> incident = clusterIncidentTris[remove];
                    for (int k = 0; k < incident.Count; k++)
                    {
                        int t = incident[k];
                        LodTriangle chkTri = activeTriangles[t];
                        int tc0 = ResolveCluster(chkTri.c0), tc1 = ResolveCluster(chkTri.c1), tc2 = ResolveCluster(chkTri.c2);
                        if (tc0 == tc1 || tc1 == tc2 || tc2 == tc0)
                        {
                            continue;
                        }

                        if (tc0 != remove && tc1 != remove && tc2 != remove)
                        {
                            continue;
                        }

                        if (tc0 != remove)
                        {
                            _ = removeNeighbours.Add(tc0);
                        }

                        if (tc1 != remove)
                        {
                            _ = removeNeighbours.Add(tc1);
                        }

                        if (tc2 != remove)
                        {
                            _ = removeNeighbours.Add(tc2);
                        }

                        if (tc0 == keep || tc1 == keep || tc2 == keep)
                        {
                            removedTriangles++;
                            if (tc0 != remove && tc0 != keep)
                            {
                                _ = edgeLink.Add(tc0);
                            }

                            if (tc1 != remove && tc1 != keep)
                            {
                                _ = edgeLink.Add(tc1);
                            }

                            if (tc2 != remove && tc2 != keep)
                            {
                                _ = edgeLink.Add(tc2);
                            }

                            continue;
                        }

                        Vector3 oldN = Vector3.Cross(clusterPositions[tc1] - clusterPositions[tc0], clusterPositions[tc2] - clusterPositions[tc0]);
                        if (oldN.sqrMagnitude < 1e-6f)
                        {
                            continue;
                        }

                        Vector3 p0 = (tc0 == remove) ? posKeep : clusterPositions[tc0];
                        Vector3 p1 = (tc1 == remove) ? posKeep : clusterPositions[tc1];
                        Vector3 p2 = (tc2 == remove) ? posKeep : clusterPositions[tc2];
                        Vector3 newN = Vector3.Cross(p1 - p0, p2 - p0);
                        float minNormalDot = isCreaseCluster[remove] || isCreaseCluster[keep] ? 0.97f : 0.60f;
                        if (newN.sqrMagnitude < 1e-6f || Vector3.Dot(oldN.normalized, newN.normalized) < minNormalDot ||
                            (p1 - p0).sqrMagnitude > maxSqrEdge || (p2 - p1).sqrMagnitude > maxSqrEdge ||
                            (p0 - p2).sqrMagnitude > maxSqrEdge)
                        {
                            invalidCollapse = true;
                            break;
                        }
                    }
                    if (!invalidCollapse && removedTriangles == 2 && edgeLink.Count == 2)
                    {
                        List<int> keptFaces = clusterIncidentTris[keep];
                        for (int k = 0; k < keptFaces.Count; k++)
                        {
                            LodTriangle tri = activeTriangles[keptFaces[k]];
                            int a = ResolveCluster(tri.c0), b = ResolveCluster(tri.c1), c = ResolveCluster(tri.c2);
                            if (a == b || b == c || c == a)
                            {
                                continue;
                            }

                            if (a != keep && b != keep && c != keep)
                            {
                                continue;
                            }

                            if (a != keep)
                            {
                                _ = keepNeighbours.Add(a);
                            }

                            if (b != keep)
                            {
                                _ = keepNeighbours.Add(b);
                            }

                            if (c != keep)
                            {
                                _ = keepNeighbours.Add(c);
                            }
                        }
                        removeNeighbours.IntersectWith(keepNeighbours);
                        invalidCollapse = !removeNeighbours.SetEquals(edgeLink);
                    }
                    else
                    {
                        invalidCollapse = true;
                    }

                    if (invalidCollapse || currentTriangles - removedTriangles < targetTriCount)
                    {
                        if (invalidCollapse)
                        {
                            topologyRejected++;
                        }

                        continue;
                    }

                    if (!PreservesBiome(keep, remove)) { biomeRejected++; continue; }
                    biomeConstraint.CommitCollapse(keep, remove);
                    collapsedEdges++;
                    clusterRedirect[remove] = keep;
                    clusterQuadrics[keep].Add(clusterQuadrics[remove]);
                    clusterVersions[keep]++;
                    clusterVersions[remove]++;
                    incidentStamp++;
                    List<int> keptIncident = clusterIncidentTris[keep];
                    for (int k = 0; k < keptIncident.Count; k++)
                    {
                        incidentStamps[keptIncident[k]] = incidentStamp;
                    }

                    for (int k = 0; k < incident.Count; k++)
                    {
                        if (incidentStamps[incident[k]] != incidentStamp)
                        {
                            incidentStamps[incident[k]] = incidentStamp;
                            keptIncident.Add(incident[k]);
                        }
                    }

                    incident.Clear();
                    anyCollapsed = true;
                    currentTriangles -= removedTriangles;
                }

                if (!anyCollapsed)
                {
                    break;
                }
            }

            int outTriCount = 0;
            for (int t = 0; t < activeTriangles.Count; t++)
            {
                LodTriangle tri = activeTriangles[t];
                int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                if (c0 != c1 && c1 != c2 && c2 != c0)
                {
                    outTriCount++;
                }
            }

            reductionTimer.Stop();
            if (triCount >= 100 && outTriCount > targetTriCount * 1.35f &&
                outTriCount > targetTriCount + 32)
            {
                int paintPinned = 0, borderPinned = 0;
                for (int i = 0; i < numClusters; i++)
                {
                    if (isPaintBoundaryCluster[i])
                    {
                        paintPinned++;
                    }

                    if (isBoundaryCluster[i] || isLockedCluster[i])
                    {
                        borderPinned++;
                    }
                }
                Debug.LogWarning($"DPT LOD '{sourceMesh.name}': requested {targetTriCount} triangles " +
                    $"from {triCount}, achieved {outTriCount} in {reductionTimer.ElapsedMilliseconds} ms " +
                    $"({decimationPasses} passes, {collapsedEdges} collapses). " +
                    $"Rejected: {biomeRejected} paint/shape checks " +
                    $"({biomeConstraint.BiomeLayerLimitRejections} >3 atlas layers, " +
                    $"{biomeConstraint.SurfaceDistanceRejections} geometric distance, " +
                    $"{biomeConstraint.AtlasPaintRejections} atlas paint " +
                    $"({biomeConstraint.AtlasMetadataRejections} metadata " +
                    $"[{biomeConstraint.AtlasAlphaRejections} alpha, " +
                    $"{biomeConstraint.AtlasScalarRejections} UV2.z, " +
                    $"{biomeConstraint.AtlasModeRejections} atlas mode transitions, " +
                    $"{biomeConstraint.AtlasFlagValueRejections} mixed-mode flag values], " +
                    $"{biomeConstraint.AtlasWeightRejections} weights, " +
                    $"{biomeConstraint.AtlasDominanceRejections} dominant ID, " +
                    $"{biomeConstraint.AtlasSharpBlendRejections} sharp blend), " +
                    $"{biomeConstraint.VertexPbrPaintRejections} vertex-PBR data), " +
                    $"{topologyRejected} topology/normal. " +
                    $"Pinned clusters: {paintPinned} paint seams, {borderPinned} border/perimeter. " +
                    "Targets are best-effort when geometry or authored paint must be protected.", sourceMesh);
            }

            if (outTriCount == 0)
            {
                return null;
            }

            int totalVerts = outTriCount * 3;
            Vector3[] flatVerts = new Vector3[totalVerts];
            Vector2[] flatUVs = new Vector2[totalVerts];
            Color32[] flatColors = new Color32[totalVerts];
            Vector4[] flatUV2 = new Vector4[totalVerts];
            Vector4[] flatUV3 = new Vector4[totalVerts];
            int[] flatTris = new int[totalVerts];

            int vIdx = 0;
            for (int t = 0; t < activeTriangles.Count; t++)
            {
                LodTriangle tri = activeTriangles[t];
                int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                if (c0 == c1 || c1 == c2 || c2 == c0)
                {
                    continue;
                }

                flatVerts[vIdx] = clusterPositions[c0];
                flatVerts[vIdx + 1] = clusterPositions[c1];
                flatVerts[vIdx + 2] = clusterPositions[c2];

                flatUVs[vIdx] = clusterUVs[c0];
                flatUVs[vIdx + 1] = clusterUVs[c1];
                flatUVs[vIdx + 2] = clusterUVs[c2];

                flatColors[vIdx] = clusterColors[c0];
                flatColors[vIdx + 1] = clusterColors[c1];
                flatColors[vIdx + 2] = clusterColors[c2];

                flatUV2[vIdx] = clusterUV2[c0];
                flatUV2[vIdx + 1] = clusterUV2[c1];
                flatUV2[vIdx + 2] = clusterUV2[c2];

                flatUV3[vIdx] = clusterUV3[c0];
                flatUV3[vIdx + 1] = clusterUV3[c1];
                flatUV3[vIdx + 2] = clusterUV3[c2];

                for (int corner = 0; corner < 3; corner++)
                {
                    int cluster = corner == 0 ? c0 : corner == 1 ? c1 : c2;
                    if (!isPaintBoundaryCluster[cluster])
                    {
                        continue;
                    }

                    int source = origTris[(tri.source * 3) + corner], output = vIdx + corner;
                    if (source < origColors.Length)
                    {
                        flatColors[output] = origColors[source];
                    }

                    if (source < origUV2.Count)
                    {
                        flatUV2[output] = origUV2[source];
                    }

                    if (source < origUV3.Count)
                    {
                        flatUV3[output] = origUV3[source];
                    }

                    if (source < origUVs.Length)
                    {
                        flatUVs[output] = origUVs[source];
                    }
                }

                flatTris[vIdx] = vIdx;
                flatTris[vIdx + 1] = vIdx + 1;
                flatTris[vIdx + 2] = vIdx + 2;

                vIdx += 3;
            }

            bool ValidSourceNormal(Vector3 normal)
            {
                return normal.sqrMagnitude > 0.0001f &&
                    !float.IsNaN(normal.x) && !float.IsNaN(normal.y) && !float.IsNaN(normal.z) &&
                    !float.IsInfinity(normal.x) && !float.IsInfinity(normal.y) && !float.IsInfinity(normal.z);
            }

            Vector3 PreservedNormal(int cluster, int source, Vector3 fallback)
            {
                bool hasIncoming = source < origNorms.Length && ValidSourceNormal(origNorms[source]);
                if (hasIncoming && vertToCluster[source] == cluster)
                {
                    return origNorms[source];
                }

                Vector3 desired = hasIncoming ? origNorms[source].normalized : fallback;
                Vector3 closest = fallback;
                float best = float.NegativeInfinity;
                foreach (int original in clusterSourceVertices[cluster])
                {
                    if (original >= origNorms.Length)
                    {
                        continue;
                    }

                    Vector3 candidate = origNorms[original];
                    if (!ValidSourceNormal(candidate))
                    {
                        continue;
                    }

                    float dot = Vector3.Dot(desired, candidate.normalized);
                    if (dot > best) { best = dot; closest = candidate; }
                }
                return closest;
            }

            Vector3[] smoothNormals = DPT_SurfaceMathUtility.CalculateSmoothNormals(flatVerts, flatTris);
            int vi = 0;
            for (int t = 0; t < activeTriangles.Count; t++)
            {
                LodTriangle tri = activeTriangles[t];
                int c0 = ResolveCluster(tri.c0), c1 = ResolveCluster(tri.c1), c2 = ResolveCluster(tri.c2);
                if (c0 == c1 || c1 == c2 || c2 == c0)
                {
                    continue;
                }

                smoothNormals[vi] = PreservedNormal(c0, origTris[tri.source * 3], smoothNormals[vi]);
                smoothNormals[vi + 1] = PreservedNormal(c1, origTris[(tri.source * 3) + 1], smoothNormals[vi + 1]);
                smoothNormals[vi + 2] = PreservedNormal(c2, origTris[(tri.source * 3) + 2], smoothNormals[vi + 2]);
                vi += 3;
            }

            DPT_BiomeLibrary library = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.groundLibrary : null;
            for (int i = 0; i < flatTris.Length; i += 3)
            {
                int i0 = flatTris[i], i1 = flatTris[i + 1], i2 = flatTris[i + 2];
                Color32 c0 = flatColors[i0], c1 = flatColors[i1], c2 = flatColors[i2];

                if (c0.r == c1.r && c0.r == c2.r && flatUV2[i0].x >= 1f && flatUV2[i1].x >= 1f && flatUV2[i2].x >= 1f)
                {
                    byte bId = c0.r;
                    flatColors[i0] = new Color32(bId, bId, bId, c0.a);
                    flatColors[i1] = new Color32(bId, bId, bId, c1.a);
                    flatColors[i2] = new Color32(bId, bId, bId, c2.a);
                    flatUV2[i0] = new Vector4(1f, flatUV2[i0].y, flatUV2[i0].z, 0f);
                    flatUV2[i1] = new Vector4(1f, flatUV2[i1].y, flatUV2[i1].z, 0f);
                    flatUV2[i2] = new Vector4(1f, flatUV2[i2].y, flatUV2[i2].z, 0f);
                }
                else
                {
                    bool sameIDs = c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                                   c0.r == c2.r && c0.g == c2.g && c0.b == c2.b;
                    if (!sameIDs)
                    {
                        DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, flatColors, flatUV2, library);
                    }
                }
            }

            Mesh lodMesh = new()
            {
                name = sourceMesh.name + "_LOD",
                indexFormat = flatVerts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16,
                vertices = flatVerts,
                normals = smoothNormals,
                uv = flatUVs,
                colors32 = flatColors,
                triangles = flatTris
            };
            lodMesh.SetUVs(2, flatUV2);
            if (origUV3 != null && origUV3.Count > 0)
            {
                lodMesh.SetUVs(3, flatUV3);
            }
            if (prepareRenderData)
            {
                lodMesh.RecalculateTangents();
            }

            lodMesh.RecalculateBounds();
            if (prepareRenderData)
            {
                lodMesh.UploadMeshData(false);
            }

            return lodMesh;
        }

        private static float BiomeWeight(Color32 color, Vector4 uv, byte id)
        {
            float w0 = Mathf.Clamp01(uv.x), w1 = Mathf.Clamp01(uv.w);
            float w2 = Mathf.Max(0f, 1f - w0 - w1);
            float total = Mathf.Max(0.00001f, w0 + w1 + w2);
            return ((color.r == id ? w0 : 0) + (color.g == id ? w1 : 0) + (color.b == id ? w2 : 0)) / total;
        }

        private static bool PaintDiffers(int a, int b, Color32[] colors, List<Vector4> uv2, List<Vector4> uv3)
        {
            if (a >= colors.Length || b >= colors.Length)
            {
                return false;
            }

            Color32 ca = colors[a], cb = colors[b];
            if (ca.a != cb.a)
            {
                return true;
            }

            Vector4 ua = a < uv2.Count ? uv2[a] : new Vector4(1, -99, 0, 0);
            Vector4 ub = b < uv2.Count ? uv2[b] : new Vector4(1, -99, 0, 0);
            bool atlasA = ua.y is >= -99.5f and <= -98.5f;
            bool atlasB = ub.y is >= -99.5f and <= -98.5f;
            if (atlasA != atlasB)
            {
                return true;
            }

            if (ca.r == cb.r && ca.g == cb.g && ca.b == cb.b &&
                ua.x == ub.x && ua.y == ub.y && ua.z == ub.z && ua.w == ub.w)
            {
                return !atlasA && a < uv3.Count && b < uv3.Count && (uv3[a] - uv3[b]).sqrMagnitude > 0.00000001f;
            }

            if (atlasA)
            {
                const float tolerance = 0.0001f;
                return Mathf.Abs(BiomeWeight(ca, ua, ca.r) - BiomeWeight(cb, ub, ca.r)) > tolerance ||
                    Mathf.Abs(BiomeWeight(ca, ua, ca.g) - BiomeWeight(cb, ub, ca.g)) > tolerance ||
                    Mathf.Abs(BiomeWeight(ca, ua, ca.b) - BiomeWeight(cb, ub, ca.b)) > tolerance ||
                    Mathf.Abs(BiomeWeight(ca, ua, cb.r) - BiomeWeight(cb, ub, cb.r)) > tolerance ||
                    Mathf.Abs(BiomeWeight(ca, ua, cb.g) - BiomeWeight(cb, ub, cb.g)) > tolerance ||
                    Mathf.Abs(BiomeWeight(ca, ua, cb.b) - BiomeWeight(cb, ub, cb.b)) > tolerance ||
                    Mathf.Abs(ua.z - ub.z) > tolerance;
            }
            return ca.r != cb.r || ca.g != cb.g || ca.b != cb.b || (ua - ub).sqrMagnitude > 0.00000001f || a < uv3.Count && b < uv3.Count && (uv3[a] - uv3[b]).sqrMagnitude > 0.00000001f;
        }

        private static bool[] FindPaintBoundaries(Dictionary<Vector3Int, List<int>> groups,
            Color32[] colors, List<Vector4> uv2, List<Vector4> uv3)
        {
            bool[] result = new bool[groups.Count];
            int cluster = 0;
            foreach (List<int> group in groups.Values)
            {
                for (int i = 1; i < group.Count; i++)
                {
                    if (PaintDiffers(group[0], group[i], colors, uv2, uv3)) { result[cluster] = true; break; }
                }

                cluster++;
            }
            return result;
        }


        private static long MakeEdgeKey(int iA, int iB)
        {
            return iA == iB ? 0 : ((long)Mathf.Min(iA, iB) << 32) | (uint)Mathf.Max(iA, iB);
        }
    }
}
