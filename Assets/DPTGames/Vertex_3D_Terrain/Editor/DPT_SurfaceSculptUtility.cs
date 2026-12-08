using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public enum SculptAction
    {
        Raise,
        Lower,
        Inflate,
        Deflate,
        Smooth,
        Flatten,
        Carve,
        Grab
    }

    public static partial class DPT_SurfaceSculptUtility
    {

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _breakthroughThisStroke = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _lastBreakthroughTime = -999.0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _lastBreakthroughPoint = Vector3.positiveInfinity;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _lastBreakthroughStart = Vector3.positiveInfinity;

        public static void ResetCarveCooldowns()
        {
            _breakthroughThisStroke = false;
            _lastBreakthroughTime = -999.0;
            _lastBreakthroughPoint = Vector3.positiveInfinity;
            _lastBreakthroughStart = Vector3.positiveInfinity;
        }

        public static bool IsCarveBreakthroughOnCooldown(Vector3 pos, float radius)
        {
            if (_breakthroughThisStroke)
            {
                return true;
            }
            double now = EditorApplication.timeSinceStartup;
            return (now - _lastBreakthroughTime < 2.0) &&
                (Vector3.Distance(pos, _lastBreakthroughPoint) < radius * 3.5f ||
                 Vector3.Distance(pos, _lastBreakthroughStart) < radius * 3.5f);
        }
        private static void RetainConnectedBrushSurface(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            DPT_BrushMeshCache.Data[] data, HashSet<int>[] candidates, Vector3 center, Vector3 hitNormal)
        {
            Dictionary<Vector3Int, int> groups = new();
            List<int> parents = new();
            Dictionary<int, int>[] vertexGroups = new Dictionary<int, int>[tiles.Count];
            Dictionary<GameObject, int> tileIndices = new();
            int Find(int i)
            {
                while (parents[i] != i) { parents[i] = parents[parents[i]]; i = parents[i]; }
                return i;
            }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) { parents[b] = a; } }
            for (int t = 0; t < tiles.Count; t++)
            {
                vertexGroups[t] = new();
                if (tiles[t].gameObject != null)
                {
                    tileIndices[tiles[t].gameObject] = t;
                }

                if (candidates[t] == null || data[t] == null)
                {
                    continue;
                }

                foreach (int v in candidates[t])
                {
                    Vector3 p = tiles[t].transform.TransformPoint(data[t].vertices[v]);
                    Vector3Int key = new(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                    if (!groups.TryGetValue(key, out int group))
                    { group = parents.Count; parents.Add(group); groups.Add(key, group); }
                    vertexGroups[t].Add(v, group);
                }
            }
            foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTiles(tiles))
            {
                if (!tileIndices.TryGetValue(seam.tileAGo, out int a) || !tileIndices.TryGetValue(seam.tileBGo, out int b))
                {
                    continue;
                }

                void JoinNodes(List<SeamNode> nodes)
                {
                    foreach (SeamNode node in nodes)
                    {
                        int first = -1;
                        void Add(List<int> indices, int tile)
                        {
                            foreach (int index in indices)
                            {
                                if (vertexGroups[tile].TryGetValue(index, out int group))
                                {
                                    if (first < 0)
                                    {
                                        first = group;
                                    }
                                    else
                                    {
                                        Join(first, group);
                                    }
                                }
                            }
                        }
                        Add(node.vertIndicesA, a); Add(node.vertIndicesB, b);
                    }
                }
                JoinNodes(seam.nodes); JoinNodes(seam.featureNodes);
            }
            int seed = -1; float nearest = float.PositiveInfinity;
            DPT_BrushMeshCache.Data seedData = null; int seedVertex = -1;
            bool anchored = false;
            for (int t = 0; t < tiles.Count; t++)
            {
                if (data[t] != null && DPT_BrushMeshCache.StrokeActive &&
                    (data[t].surfaceCenter - center).sqrMagnitude < 1e-10f &&
                    vertexGroups[t].TryGetValue(data[t].surfaceVertex, out int group))
                { seed = group; seedData = data[t]; seedVertex = data[t].surfaceVertex; anchored = true; break; }
            }

            for (int t = 0; t < tiles.Count; t++)
            {
                if (data[t] == null || candidates[t] == null || candidates[t].Count == 0)
                {
                    continue;
                }

                Dictionary<int, int> indices = vertexGroups[t]; List<Vector3> vertices = data[t].vertices; List<int> triangles = data[t].triangles;
                Matrix4x4 l2w = tiles[t].transform.localToWorldMatrix;
                foreach (int face in data[t].IncidentTriangles(candidates[t]))
                {
                    int a = triangles[face], b = triangles[face + 1], c = triangles[face + 2];
                    Vector3 wa = l2w.MultiplyPoint3x4(vertices[a]), wb = l2w.MultiplyPoint3x4(vertices[b]), wc = l2w.MultiplyPoint3x4(vertices[c]);
                    if (hitNormal.sqrMagnitude > 1e-10f && Vector3.Dot(Vector3.Cross(wb - wa, wc - wa), hitNormal) <= 1e-10f)
                    {
                        continue;
                    }

                    bool hasA = indices.TryGetValue(a, out int ga), hasB = indices.TryGetValue(b, out int gb), hasC = indices.TryGetValue(c, out int gc);
                    if (hasA && hasB)
                    {
                        Join(ga, gb);
                    }

                    if (hasB && hasC)
                    {
                        Join(gb, gc);
                    }

                    if (hasC && hasA)
                    {
                        Join(gc, ga);
                    }

                    float distance = BrushTriangleDistanceSquared(center, wa, wb, wc);
                    if (!anchored && distance < nearest)
                    {
                        nearest = distance; seed = hasA ? ga : hasB ? gb : gc;
                        seedData = data[t]; seedVertex = hasA ? a : hasB ? b : c;
                    }
                }
            }
            if (seed < 0)
            {
                return;
            }

            if (DPT_BrushMeshCache.StrokeActive)
            {
                foreach (DPT_BrushMeshCache.Data entry in data)
                {
                    if (entry != null)
                    {
                        entry.surfaceVertex = -1;
                    }
                }

                seedData.surfaceVertex = seedVertex; seedData.surfaceCenter = center;
            }
            int root = Find(seed);
            for (int t = 0; t < tiles.Count; t++)
            {
                if (candidates[t] != null && data[t] != null)
                {
                    _ = candidates[t].RemoveWhere(v => Find(vertexGroups[t][v]) != root);
                }
            }
        }

        private static float SampleMaskedGroundY(Vector3 probe, float fallback,
            List<Vector3> vertices, IReadOnlyList<int> triangles, Matrix4x4 localToWorld, HashSet<int> selection)
        {
            float bestError = float.PositiveInfinity, height = fallback;
            void Sample(int face)
            {
                int offset = face * 3;
                Vector3 a = localToWorld.MultiplyPoint3x4(vertices[triangles[offset]]);
                Vector3 b = localToWorld.MultiplyPoint3x4(vertices[triangles[offset + 1]]);
                Vector3 c = localToWorld.MultiplyPoint3x4(vertices[triangles[offset + 2]]);
                float Area(Vector3 x, Vector3 y, Vector3 z)
                {
                    return ((y.z - x.z) * (z.x - x.x)) - ((y.x - x.x) * (z.z - x.z));
                }

                float area = Area(a, b, c);
                if (area <= 1e-10f)
                {
                    return;
                }

                float u = Area(probe, b, c) / area, v = Area(a, probe, c) / area, w = 1f - u - v;
                if (u < -1e-5f || v < -1e-5f || w < -1e-5f)
                {
                    return;
                }

                float y = (a.y * u) + (b.y * v) + (c.y * w);
                float error = Mathf.Abs(y - fallback);
                if (error < bestError) { bestError = error; height = y; }
            }
            foreach (int face in selection)
            {
                Sample(face);
            }

            if (!float.IsPositiveInfinity(bestError))
            {
                return height;
            }

            float nearest = float.PositiveInfinity;
            foreach (int face in selection)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    Vector3 p = localToWorld.MultiplyPoint3x4(vertices[triangles[(face * 3) + corner]]);
                    float distance = new Vector2(p.x - probe.x, p.z - probe.z).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; fallback = p.y; }
                }
            }

            height = fallback;
            for (int face = 0; face < triangles.Count / 3; face++)
            {
                Sample(face);
            }

            return height;
        }

        private static float BrushTriangleDistanceSquared(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float aa = Vector3.Dot(ab, ab), bb = Vector3.Dot(ac, ac), cross = Vector3.Dot(ab, ac);
            float determinant = (aa * bb) - (cross * cross);
            if (determinant > 1e-16f)
            {
                float u = ((Vector3.Dot(ap, ab) * bb) - (Vector3.Dot(ap, ac) * cross)) / determinant;
                float v = ((Vector3.Dot(ap, ac) * aa) - (Vector3.Dot(ap, ab) * cross)) / determinant;
                if (u >= 0f && v >= 0f && u + v <= 1f)
                {
                    return (ap - (ab * u) - (ac * v)).sqrMagnitude;
                }
            }
            float EdgeDistance(Vector3 from, Vector3 to)
            {
                Vector3 edge = to - from;
                float t = edge.sqrMagnitude > 1e-16f ? Mathf.Clamp01(Vector3.Dot(p - from, edge) / edge.sqrMagnitude) : 0f;
                return (p - from - (edge * t)).sqrMagnitude;
            }
            return Mathf.Min(EdgeDistance(a, b), Mathf.Min(EdgeDistance(b, c), EdgeDistance(c, a)));
        }

        public static void ApplySculptStroke(
          Vector3 worldCenter,
          Vector3 hitNormal,
          Transform meshTransform,
          Mesh mesh,
          GroundBrushSettings settings,
          SculptAction action,
          float targetFlattenHeight = 0f)
        {
            if (mesh == null)
            {
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> singleTileList = new()
            {
                new DPT_GroundBrushUtility.TerrainTileContext
                {
                    gameObject = meshTransform != null ? meshTransform.gameObject : null,
                    transform = meshTransform,
                    mesh = mesh,
                    meshFilter = meshTransform != null ? meshTransform.GetComponent<MeshFilter>() : null,
                    collider = meshTransform != null ? meshTransform.GetComponent<MeshCollider>() : null
                }
            };

            if (action == SculptAction.Smooth)
            {
                ApplySmoothStrokeMultiTile(worldCenter, hitNormal, singleTileList, settings);
            }
            else
            {
                ApplySculptStrokeMultiTile(worldCenter, hitNormal, singleTileList, settings, action, targetFlattenHeight);
            }
        }
        private static bool IsBoundaryGroup(
            List<(int tileIdx, int vertIdx)> vertList,
            Vector3 wPos,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (vertList == null || vertList.Count == 0 || tiles == null)
            {
                return false;
            }

            int firstTile = vertList[0].tileIdx;
            for (int v = 1; v < vertList.Count; v++)
            {
                if (vertList[v].tileIdx != firstTile)
                {
                    return true;
                }
            }

            Vector3 myPos = tiles[firstTile].transform.position;
            for (int ot = 0; ot < tiles.Count; ot++)
            {
                if (ot == firstTile)
                {
                    continue;
                }

                Vector3 otherPos = tiles[ot].transform.position;
                Vector3 diff = otherPos - myPos;
                if (Mathf.Abs(diff.x) > Mathf.Abs(diff.z) && Mathf.Abs(diff.x) > 1.0f)
                {
                    float seamX = (myPos.x + otherPos.x) * 0.5f;
                    if (Mathf.Abs(wPos.x - seamX) <= 0.08f)
                    {
                        return true;
                    }
                }
                else if (Mathf.Abs(diff.z) > Mathf.Abs(diff.x) && Mathf.Abs(diff.z) > 1.0f)
                {
                    float seamZ = (myPos.z + otherPos.z) * 0.5f;
                    if (Mathf.Abs(wPos.z - seamZ) <= 0.08f)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static HashSet<int>[] BuildLockedInactiveSeamVertexSets(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            int count = tiles != null ? tiles.Count : 0;
            HashSet<int>[] locked = new HashSet<int>[count];

            for (int t = 0; t < count; t++)
            {
                locked[t] = new HashSet<int>();
            }

            if (tiles == null || tiles.Count == 0)
            {
                return locked;
            }

            HashSet<GameObject> editableTiles = new();
            for (int t = 0; t < tiles.Count; t++)
            {
                GameObject go = tiles[t].gameObject;
                if (go != null && DPT_Vertex3DTerrainUI.IsTileSculptable(go))
                {
                    _ = editableTiles.Add(go);
                }
            }

            for (int t = 0; t < tiles.Count; t++)
            {
                GameObject go = tiles[t].gameObject;
                if (go == null)
                {
                    continue;
                }

                List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(go);
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    if (seam == null)
                    {
                        continue;
                    }

                    seam.EnsureGameObjectsLinked(tiles);

                    bool isA = seam.tileAGo == go || seam.tileAName == go.name;
                    bool isB = seam.tileBGo == go || seam.tileBName == go.name;
                    if (!isA && !isB)
                    {
                        continue;
                    }

                    GameObject otherGo = isA ? seam.tileBGo : seam.tileAGo;
                    bool otherIsEditable =
                        otherGo != null &&
                        editableTiles.Contains(otherGo) &&
                        DPT_Vertex3DTerrainUI.IsTileSculptable(otherGo);

                    if (otherIsEditable)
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
                            SeamNode node = nodes[n];
                            List<int> indices = isA ? node.vertIndicesA : node.vertIndicesB;
                            if (indices == null)
                            {
                                continue;
                            }

                            for (int i = 0; i < indices.Count; i++)
                            {
                                if (indices[i] >= 0)
                                {
                                    _ = locked[t].Add(indices[i]);
                                }
                            }
                        }
                    }

                    AddNodeIndices(seam.nodes);
                    AddNodeIndices(seam.featureNodes);
                }
            }

            return locked;
        }

        public static void ApplySculptStrokeMultiTile(
            Vector3 worldCenter,
            Vector3 hitNormal,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            GroundBrushSettings settings,
            SculptAction action,
            float targetFlattenHeight = 0f,
            bool allowBreakthrough = true,
            bool allowSubdivision = true)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTileSculptable(t.gameObject));
            if (tiles.Count == 0)
            {
                return;
            }

            DPT_BrushMeshCache.Data[] brushData = new DPT_BrushMeshCache.Data[tiles.Count];
            HashSet<int>[] changedVertices = new HashSet<int>[tiles.Count];
            HashSet<int>[] lockedInactiveSeamVerts = BuildLockedInactiveSeamVertexSets(tiles);
            HashSet<int>[] editingLocks = DPT_EditingMaskUtility.GeometryLocks(tiles);
            if (editingLocks != null)
                for (int t = 0; t < tiles.Count; t++) { lockedInactiveSeamVerts[t] ??= new(); lockedInactiveSeamVerts[t].UnionWith(editingLocks[t]); }

            string strokeUndoName = action == SculptAction.Smooth
                ? "Smooth Surface Geometry"
                : action == SculptAction.Carve
                    ? "Carve Subterranean Cave"
                    : action is SculptAction.Inflate or SculptAction.Deflate
                        ? "Inflate Surface Geometry"
                        : "Sculpt Surface Height";
            DPT_UndoUtility.RecordTilesUndo(tiles, strokeUndoName);

            if (action == SculptAction.Smooth)
            {
                ApplySmoothStrokeMultiTile(worldCenter, hitNormal, tiles, settings, allowSubdivision);
                return;
            }
            bool isCurvedPlanetoid = tiles.Count > 0 && tiles[0].gameObject != null && DPT_SurfaceTileManager.IsPlanetoidTile(tiles[0].gameObject);

            float radius = settings.radius;
            float str = settings.strength * 0.7f;
            Vector3 defaultDir = Vector3.up;
            if (settings.sculptDirection == SculptDirection.ViewDirection && SceneView.lastActiveSceneView != null)
            {
                defaultDir = -SceneView.lastActiveSceneView.camera.transform.forward;
            }

            Vector3 digDir = -hitNormal.normalized;
            if (digDir.sqrMagnitude < 0.001f)
            {
                digDir = Vector3.forward;
            }
            if (action == SculptAction.Carve && allowBreakthrough && !DPT_EditingMaskUtility.Active)
            {
                if (IsCarveBreakthroughOnCooldown(worldCenter, radius))
                {
                    return;
                }

                List<DPT_GroundBrushUtility.TerrainTileContext> nearTiles = DPT_GroundBrushUtility.GetIntersectingTerrainTiles(worldCenter, radius * 2.5f);
                List<DPT_GroundBrushUtility.TerrainTileContext> searchTiles = (nearTiles != null && nearTiles.Count > 0) ? nearTiles : tiles;

                if (CheckCarveBreakthrough(worldCenter, digDir, radius, searchTiles, out Vector3 exitPoint, out int exitTileIdx))
                {
                    DPT_GroundBrushUtility.TerrainTileContext headTile = default;
                    bool foundHeadTile = false;
                    float closestHeadDist = float.MaxValue;
                    for (int t = 0; t < tiles.Count; t++)
                    {
                        if (tiles[t].mesh == null || tiles[t].transform == null)
                        {
                            continue;
                        }

                        Vector3 loc = tiles[t].transform.InverseTransformPoint(worldCenter);
                        float d = tiles[t].mesh.bounds.SqrDistance(loc);
                        if (d < closestHeadDist) { closestHeadDist = d; headTile = tiles[t]; foundHeadTile = true; }
                    }
                    if (!foundHeadTile && searchTiles.Count > 0)
                    {
                        for (int t = 0; t < searchTiles.Count; t++)
                        {
                            if (searchTiles[t].mesh == null || searchTiles[t].transform == null)
                            {
                                continue;
                            }

                            Vector3 loc = searchTiles[t].transform.InverseTransformPoint(worldCenter);
                            float d = searchTiles[t].mesh.bounds.SqrDistance(loc);
                            if (d < closestHeadDist) { closestHeadDist = d; headTile = searchTiles[t]; foundHeadTile = true; }
                        }
                    }

                    if (foundHeadTile && Vector3.Distance(worldCenter, exitPoint) >= radius * 0.60f)
                    {
                        const float breakthroughMouthMultiplier = 1.20f;
                        float holeRadius = Mathf.Max(radius * breakthroughMouthMultiplier, 0.45f);

                        DPT_GroundBrushUtility.TerrainTileContext primaryExitTile = searchTiles[exitTileIdx];
                        List<DPT_GroundBrushUtility.TerrainTileContext> exitTiles = new();
                        for (int t = 0; t < searchTiles.Count; t++)
                        {
                            DPT_GroundBrushUtility.TerrainTileContext cand = searchTiles[t];
                            if (cand.mesh == null || cand.transform == null)
                            {
                                continue;
                            }

                            Vector3 localExit = cand.transform.InverseTransformPoint(exitPoint);
                            float localRad = holeRadius * 1.25f / Mathf.Max(0.001f, cand.transform.lossyScale.x);
                            if (cand.mesh.bounds.SqrDistance(localExit) <= localRad * localRad)
                            {
                                exitTiles.Add(cand);
                            }
                        }
                        _ = exitTiles.Remove(primaryExitTile);
                        exitTiles.Insert(0, primaryExitTile);
                        const string breakthroughUndoLabel = "Carve Subterranean Cave Breakthrough";
                        DPT_UndoUtility.RecordTileUndo(headTile, breakthroughUndoLabel);
                        DPT_UndoUtility.RecordTilesUndo(exitTiles, breakthroughUndoLabel);
                        float targetEdgeLen = (settings != null && settings.maxEdgeLength > 0.05f) ? settings.maxEdgeLength : Mathf.Max(0.2f, holeRadius * 0.6f);
                        _ = DPT_SurfaceMathUtility.SubdivideMultiTileStretchedEdges(exitTiles, exitPoint, holeRadius * 1.5f, targetEdgeLen, settings == null || settings.isSmoothShaded);

                        bool isSameTileOnly = exitTiles.Count == 1 && exitTiles[0].gameObject == headTile.gameObject;

                        if (isSameTileOnly)
                        {
                            Mesh tileMesh = headTile.mesh;
                            Transform tileTrans = headTile.transform;
                            int[] savedTris = (int[])tileMesh.triangles.Clone();

                            List<int> headLoop = PunchHoleInMesh(tileMesh, worldCenter, holeRadius, tileTrans, protectPermanentBorders: true);
                            if (headLoop == null || headLoop.Count < 3)
                            {
                                headLoop = ExtractBoundaryLoop(tileMesh, worldCenter, radius * 1.1f, tileTrans);
                            }
                            List<int> exitLoop = PunchHoleInMesh(tileMesh, exitPoint, holeRadius, tileTrans, protectPermanentBorders: true);
                            if (headLoop != null && exitLoop != null && headLoop.Count >= 3 && exitLoop.Count >= 3)
                            {
                                BridgeBoundaryLoops(tileMesh, headLoop, exitLoop, tileTrans, maxEdgeLength: settings != null ? settings.maxEdgeLength : 0f, preserveWallBiomes: true);
                                List<DPT_GroundBrushUtility.TerrainTileContext> relaxTiles = new() { headTile };
                                RelaxTunnelMouthAfterWeld(exitPoint, digDir, holeRadius, relaxTiles, settings);

                                FinalizeMeshTopology(tileMesh, tileTrans, settings == null || settings.isSmoothShaded);
                                DPT_SurfaceMathUtility.ApplyTriplanarTangents(tileMesh);

                                _breakthroughThisStroke = true;
                                _lastBreakthroughTime = EditorApplication.timeSinceStartup;
                                _lastBreakthroughPoint = exitPoint;
                                _lastBreakthroughStart = worldCenter;
                                string seamFolder = DPT_TileSeamLedger.GetTerrainFolderForTile(headTile.gameObject);
                                if (!string.IsNullOrEmpty(seamFolder))
                                {
                                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(seamFolder);
                                }
                                //Debug.Log($"[Vertex3DTerrain] Breakthrough tunnel punched on {tileMesh.name} from {worldCenter} to {exitPoint}");
                                return;
                            }
                            else
                            {
                                tileMesh.triangles = savedTris;
                            }
                        }
                        else
                        {
                            bool success = TryExecuteCrossTileBreakthrough(headTile, exitTiles, worldCenter, exitPoint, holeRadius, settings);
                            if (!success && exitTiles.Count > 1)
                            {
                                success = TryExecuteCrossTileBreakthrough(headTile, new List<DPT_GroundBrushUtility.TerrainTileContext> { primaryExitTile }, worldCenter, exitPoint, holeRadius, settings);
                            }
                            if (success)
                            {
                                _breakthroughThisStroke = true;
                                _lastBreakthroughTime = EditorApplication.timeSinceStartup;
                                _lastBreakthroughPoint = exitPoint;
                                _lastBreakthroughStart = worldCenter;
                                return;
                            }
                        }
                    }
                }
            }

            float[] tileHalfW = new float[tiles.Count];
            float[] tileHalfL = new float[tiles.Count];
            HashSet<int>[] tileBoundarySets = new HashSet<int>[tiles.Count];
            HashSet<int>[] tileTunnelMouthSets = new HashSet<int>[tiles.Count];
            Matrix4x4[] tileL2W = new Matrix4x4[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                tileL2W[t] = tiles[t].transform != null ? tiles[t].transform.localToWorldMatrix : Matrix4x4.identity;
                (float w, float l, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tiles[t].mesh);
                tileHalfW[t] = w * 0.5f;
                tileHalfL[t] = l * 0.5f;
                tileBoundarySets[t] = new HashSet<int>();
                tileTunnelMouthSets[t] = new HashSet<int>();
            }
            List<List<(int tileIdx, int vertIdx)>> worldGroups = new();
            Dictionary<Vector3Int, int> spatialGrid = new(512);
            List<List<Vector3>> tileVerts = new(tiles.Count);
            List<List<Vector3>> tileNormals = new(tiles.Count);
            for (int t = 0; t < tiles.Count; t++)
            {
                Mesh m = tiles[t].mesh;
                if (m == null)
                {
                    tileVerts.Add(null);
                    tileNormals.Add(null);
                    continue;
                }

                Transform tr = tiles[t].transform;
                Vector3 localCenter = tr != null ? tr.InverseTransformPoint(worldCenter) : worldCenter;
                float scaleX = tr != null ? Mathf.Max(0.0001f, tr.lossyScale.x) : 1f;
                float localRad = radius / scaleX;
                float localMaxDist = localRad * 3.0f;
                bool isInflateAction = action is SculptAction.Inflate or SculptAction.Deflate;
                bool isHeightfield = !isCurvedPlanetoid &&
                                     action != SculptAction.Carve &&
                                     !isInflateAction &&
                                     (settings == null || settings.sculptDirection == SculptDirection.Up);

                Vector3 checkCenter = isHeightfield
                    ? new Vector3(localCenter.x, Mathf.Clamp(localCenter.y, m.bounds.min.y, m.bounds.max.y), localCenter.z)
                    : localCenter;

                if (m.bounds.SqrDistance(checkCenter) > localMaxDist * localMaxDist)
                {
                    tileVerts.Add(null);
                    tileNormals.Add(null);
                    continue;
                }

                DPT_BrushMeshCache.Data cached = DPT_BrushMeshCache.Get(m, tr);
                brushData[t] = cached;
                changedVertices[t] = new HashSet<int>();
                List<Vector3> verts = cached != null ? cached.vertices : new(m.vertexCount);
                bool needsNormals = action == SculptAction.Carve || isInflateAction;
                List<Vector3> normals = needsNormals ? new(m.vertexCount) : null;

                if (cached == null)
                {
                    m.GetVertices(verts);
                }

                if (needsNormals)
                {
                    if (cached != null && cached.normals.Count == verts.Count)
                    {
                        normals = cached.normals;
                    }
                    else
                    {
                        m.GetNormals(normals);
                    }

                    if (normals == null || normals.Count != verts.Count)
                    {
                        m.RecalculateNormals();
                        normals = new List<Vector3>(m.vertexCount);
                        m.GetNormals(normals);
                    }
                }

                tileVerts.Add(verts);
                tileNormals.Add(normals);

                Matrix4x4 l2w = tr != null ? tr.localToWorldMatrix : Matrix4x4.identity;
                int vertCount = verts.Count;

                Vector3 queryCenter = localCenter;
                Vector3 queryExtent = Vector3.one * localMaxDist;
                if (isHeightfield) { queryCenter.y = m.bounds.center.y; queryExtent.y = m.bounds.extents.y + 0.002f; }
                List<int> candidates = cached?.Query(new Bounds(queryCenter, queryExtent * 2f), ignoreY: isHeightfield);
                int candidateCount = candidates != null ? candidates.Count : vertCount;
                for (int candidate = 0; candidate < candidateCount; candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate;
                    Vector3 p = verts[i];
                    if (Mathf.Abs(p.x - localCenter.x) > localMaxDist ||
                        (!isHeightfield && Mathf.Abs(p.y - localCenter.y) > localMaxDist) ||
                        Mathf.Abs(p.z - localCenter.z) > localMaxDist)
                    {
                        continue;
                    }

                    Vector3 wPos = l2w.MultiplyPoint3x4(p);
                    Vector3 diff = wPos - worldCenter;
                    Vector3 proj = isHeightfield ? new Vector3(diff.x, 0f, diff.z) : diff - (Vector3.Dot(diff, hitNormal) * hitNormal);
                    float axialDist = Mathf.Abs(Vector3.Dot(diff, hitNormal));

                    bool inBrushShape = false;
                    Vector3 shapeTangent = Mathf.Abs(hitNormal.y) < 0.9f
                        ? Vector3.Cross(hitNormal, Vector3.up).normalized
                        : Vector3.Cross(hitNormal, Vector3.right).normalized;
                    Vector3 shapeBitangent = Vector3.Cross(hitNormal, shapeTangent).normalized;
                    float sDx = Vector3.Dot(proj, shapeTangent);
                    float sDy = Vector3.Dot(proj, shapeBitangent);

                    inBrushShape = settings != null && settings.shape == BrushShape.Square
                         ? Mathf.Abs(sDx) <= radius && Mathf.Abs(sDy) <= radius
                         : settings != null && settings.shape == BrushShape.Diamond
                             ? (Mathf.Abs(sDx) + Mathf.Abs(sDy)) <= radius * 1.3f
                             : proj.sqrMagnitude <= radius * radius;

                    if (inBrushShape && (isHeightfield || axialDist <= radius * 3.0f))
                    {
                        Vector3Int qKey = new(
                            Mathf.RoundToInt(wPos.x * 1000f),
                            Mathf.RoundToInt(wPos.y * 1000f),
                            Mathf.RoundToInt(wPos.z * 1000f));

                        if (spatialGrid.TryGetValue(qKey, out int grp))
                        {
                            worldGroups[grp].Add((t, i));
                        }
                        else
                        {
                            int newGrp = worldGroups.Count;
                            spatialGrid[qKey] = newGrp;
                            worldGroups.Add(new List<(int tileIdx, int vertIdx)>(6) { (t, i) });
                        }
                    }
                }
            }
            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(tiles);
            }

            List<TileSeam> sculptSeams = DPT_TileSeamLedger.GetSeamsForTiles(tiles);
            bool[,] tileHasNeighbor = DetectTileNeighbors(tiles, tileHalfW, sculptSeams);

            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh != null)
                {
                    (tileBoundarySets[t], tileTunnelMouthSets[t]) = CategorizeBoundaryVertices(
                        tiles[t].mesh, sculptSeams, tiles[t].gameObject);
                }
            }

            worldGroups = MergeSeamVerticesIntoGroups(worldGroups, sculptSeams, tiles, tileVerts, worldCenter, radius, action != SculptAction.Carve);
            if (action != SculptAction.Carve && worldGroups.Count > 0)
            {
                HashSet<int>[] surfaceVertices = new HashSet<int>[tiles.Count];
                for (int t = 0; t < tiles.Count; t++)
                {
                    surfaceVertices[t] = new();
                }

                foreach (List<(int tileIdx, int vertIdx)> group in worldGroups)
                {
                    foreach ((int tileIdx, int vertIdx) in group)
                    {
                        _ = surfaceVertices[tileIdx].Add(vertIdx);
                    }
                }

                RetainConnectedBrushSurface(tiles, brushData, surfaceVertices, worldCenter, hitNormal);
                _ = worldGroups.RemoveAll(group => !surfaceVertices[group[0].tileIdx].Contains(group[0].vertIdx));
            }
            int primaryTileIdx = 0;
            float closestTileDist = float.MaxValue;
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh == null)
                {
                    continue;
                }

                float d = (worldCenter - tiles[t].transform.position).sqrMagnitude;
                if (d < closestTileDist) { closestTileDist = d; primaryTileIdx = t; }
            }

            Dictionary<(int tileIdx, int vertIdx), (TileSeam seam, SeamNode node)> vertToSeamNode =
                BuildVertToSeamNodeMap(sculptSeams, tiles, tileVerts);

            bool modified = false;

            for (int g = 0; g < worldGroups.Count; g++)
            {
                List<(int tileIdx, int vertIdx)> vertList = worldGroups[g];

                bool lockedByInactiveSeam = false;
                for (int v = 0; v < vertList.Count; v++)
                {
                    (int lockTile, int lockVert) = vertList[v];
                    if (lockTile >= 0 && lockTile < lockedInactiveSeamVerts.Length &&
                        lockedInactiveSeamVerts[lockTile] != null &&
                        lockedInactiveSeamVerts[lockTile].Contains(lockVert))
                    {
                        lockedByInactiveSeam = true;
                        break;
                    }
                }
                if (lockedByInactiveSeam)
                {
                    continue;
                }

                (int tileIdx, int vertIdx) = vertList[0];
                Vector3 samplePos = tileVerts[tileIdx][vertIdx];
                Transform firstTrans = tiles[tileIdx].transform;
                Vector3 wPos = firstTrans.localToWorldMatrix.MultiplyPoint3x4(samplePos);

                Vector3 targetPos = wPos;

                if (action == SculptAction.Carve)
                {
                    bool touchesPrimary = false;
                    for (int v = 0; v < vertList.Count; v++)
                    {
                        if (vertList[v].tileIdx == primaryTileIdx) { touchesPrimary = true; break; }
                    }

                    if (!touchesPrimary)
                    {
                        bool isSubterranean = false;
                        for (int v = 0; v < vertList.Count; v++)
                        {
                            (int tileIdx, int vertIdx) e = vertList[v];
                            if (vertToSeamNode.TryGetValue(e, out (TileSeam seam, SeamNode node) sn) && sn.seam != null && sn.seam.featureNodes != null && sn.seam.featureNodes.Contains(sn.node))
                            {
                                isSubterranean = true;
                                break;
                            }
                            List<Vector3> norms = tileNormals[e.tileIdx];
                            if (norms != null && e.vertIdx < norms.Count && norms[e.vertIdx].y < -0.2f)
                            {
                                isSubterranean = true;
                                break;
                            }
                        }

                        if (!isSubterranean)
                        {
                            continue;
                        }
                    }

                    float maxDepth = radius * 1.15f;
                    if (!TryCalculateCarveTarget(wPos, worldCenter, digDir, radius, maxDepth, settings, out targetPos))
                    {
                        continue;
                    }
                    if ((targetPos - wPos).sqrMagnitude <= 1e-12f)
                    {
                        continue;
                    }
                }
                else
                {
                    Vector3 localCenter = firstTrans.InverseTransformPoint(worldCenter);
                    Vector3 localNormal = firstTrans.InverseTransformDirection(hitNormal).normalized;
                    float scaleX = Mathf.Max(0.0001f, firstTrans.lossyScale.x);
                    float localRad = radius / scaleX;

                    bool isInflateAction = action is SculptAction.Inflate or SculptAction.Deflate;
                    bool isHeightfield = !isCurvedPlanetoid &&
                                         !isInflateAction &&
                                         (settings == null || settings.sculptDirection == SculptDirection.Up);
                    float delta = DPT_GroundBrushUtility.CalculateCornerDelta(samplePos, localCenter, localNormal, localRad, str, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfield);
                    if (delta <= 0f)
                    {
                        continue;
                    }

                    Vector3 dir = Vector3.up;
                    if (isInflateAction)
                    {
                        Vector3 brushNormal = hitNormal.sqrMagnitude > 0.001f
                            ? hitNormal.normalized
                            : Vector3.up;
                        Vector3 summedWorldNormal = Vector3.zero;
                        int normalCount = 0;
                        for (int v = 0; v < vertList.Count; v++)
                        {
                            (int nTile, int nVert) = vertList[v];
                            if (nTile < 0 || nTile >= tileNormals.Count)
                            {
                                continue;
                            }

                            List<Vector3> normals = tileNormals[nTile];
                            if (normals == null || nVert < 0 || nVert >= normals.Count || normals[nVert].sqrMagnitude <= 0.001f)
                            {
                                continue;
                            }

                            Transform nTransform = tiles[nTile].transform;
                            Vector3 worldNormal = nTransform != null
                                ? nTransform.TransformDirection(normals[nVert]).normalized
                                : normals[nVert].normalized;
                            summedWorldNormal += worldNormal;
                            normalCount++;
                        }

                        if (normalCount > 0 && summedWorldNormal.sqrMagnitude > 0.001f)
                        {
                            Vector3 groupNormal = summedWorldNormal.normalized;
                            float facing = Vector3.Dot(groupNormal, brushNormal);
                            float facingWeight = Mathf.SmoothStep(
                                0f,
                                1f,
                                Mathf.InverseLerp(-0.20f, 0.55f, facing));

                            delta *= facingWeight;
                            if (delta <= 0.000001f)
                            {
                                continue;
                            }
                        }
                        float pivotDepth = Mathf.Max(radius * 1.5f, 0.05f);
                        Vector3 inflatePivot = worldCenter - (brushNormal * pivotDepth);
                        Vector3 radial = wPos - inflatePivot;
                        float radialDistance = radial.magnitude;
                        dir = radialDistance > 0.0001f
                            ? radial / radialDistance
                            : brushNormal;
                        if (action == SculptAction.Deflate)
                        {
                            delta = Mathf.Min(delta, radialDistance * 0.20f);
                        }
                    }
                    else if (settings != null && settings.sculptDirection == SculptDirection.SurfaceNormal)
                    {
                        List<Vector3> normals = tileNormals[tileIdx];
                        int repIdx = vertIdx;
                        dir = (normals != null && repIdx < normals.Count && normals[repIdx].sqrMagnitude > 0.001f)
                            ? firstTrans.localToWorldMatrix.MultiplyVector(normals[repIdx]).normalized
                            : hitNormal;
                    }
                    else if (settings != null && settings.sculptDirection == SculptDirection.ViewDirection)
                    {
                        dir = defaultDir;
                    }
                    else if (settings != null && settings.sculptDirection == SculptDirection.Up)
                    {
                        dir = Vector3.up;
                    }
                    else if (isCurvedPlanetoid)
                    {
                        dir = hitNormal;
                    }

                    switch (action)
                    {
                        case SculptAction.Raise:
                            targetPos += dir * delta;
                            break;
                        case SculptAction.Lower:
                            targetPos -= dir * delta;
                            break;
                        case SculptAction.Inflate:
                            targetPos += dir * delta;
                            break;
                        case SculptAction.Deflate:
                            targetPos -= dir * delta;
                            break;
                        case SculptAction.Flatten:
                            if (!isCurvedPlanetoid && settings != null && settings.sculptDirection == SculptDirection.Up)
                            {
                                targetPos.y = Mathf.Lerp(targetPos.y, targetFlattenHeight, delta);
                            }
                            else if (isCurvedPlanetoid || (settings != null && settings.sculptDirection == SculptDirection.SurfaceNormal))
                            {
                                float planeDist = Vector3.Dot(targetPos - worldCenter, hitNormal);
                                targetPos -= hitNormal * (planeDist * delta);
                            }
                            else
                            {
                                targetPos.y = Mathf.Lerp(targetPos.y, targetFlattenHeight, delta);
                            }
                            break;
                    }
                }
                int myTile = vertList[0].tileIdx;
                Vector3 myPos = tiles[myTile].transform.position;

                (TileSeam seam, SeamNode node)? seamEntry = null;
                for (int v = 0; v < vertList.Count; v++)
                {
                    if (vertToSeamNode.TryGetValue(vertList[v], out (TileSeam seam, SeamNode node) sn))
                    {
                        seamEntry = sn;
                        break;
                    }
                }

                HashSet<int> myBoundarySet = (tileBoundarySets != null && myTile < tileBoundarySets.Length) ? tileBoundarySets[myTile] : null;
                HashSet<int> myTunnelMouthSet = (tileTunnelMouthSets != null && myTile < tileTunnelMouthSets.Length) ? tileTunnelMouthSets[myTile] : null;
                DPT_TileSeamLedger.VertexBoundaryInfo classification =
                    DPT_TileSeamLedger.ClassifyVertex(vertList[0].vertIdx, myBoundarySet, seamEntry);

                bool isRegisteredSeam = classification.Seam != null;
                bool isTunnelMouth = classification.IsFeatureSeam || (myTunnelMouthSet != null && myTunnelMouthSet.Contains(vertList[0].vertIdx));
                bool isBoundary = !isTunnelMouth && (classification.IsBoundary || IsBoundaryGroup(vertList, wPos, tiles));

                if (action == SculptAction.Carve && (isRegisteredSeam || isBoundary))
                {
                    continue;
                }

                TileSeam touchedSeam = null;
                if (action == SculptAction.Carve)
                {
                    isBoundary = false;
                    touchedSeam = null;
                }
                else if (isRegisteredSeam)
                {
                    if (!isTunnelMouth)
                    {
                        touchedSeam = classification.Seam;
                    }
                    else
                    {
                        isBoundary = false;
                    }
                }

                if (!isCurvedPlanetoid && !DPT_SurfaceTileManager.IsIslandTile(tiles[myTile].gameObject) && isBoundary && !isTunnelMouth && myTile >= 0 && myTile < tiles.Count && tiles[myTile].transform != null)
                {
                    float hw = tileHalfW[myTile];
                    float hl = tileHalfL[myTile];
                    Vector3 initLoc = tileVerts[myTile][vertList[0].vertIdx];
                    bool onEast = initLoc.x >= hw - 0.25f;
                    bool onWest = initLoc.x <= -hw + 0.25f;
                    bool onNorth = initLoc.z >= hl - 0.25f;
                    bool onSouth = initLoc.z <= -hl + 0.25f;

                    bool clampEast = onEast && !tileHasNeighbor[myTile, (int)TileEdge.East_PosX];
                    bool clampWest = onWest && !tileHasNeighbor[myTile, (int)TileEdge.West_NegX];
                    bool clampNorth = onNorth && !tileHasNeighbor[myTile, (int)TileEdge.North_PosZ];
                    bool clampSouth = onSouth && !tileHasNeighbor[myTile, (int)TileEdge.South_NegZ];

                    if (clampEast || clampWest || clampNorth || clampSouth)
                    {
                        Vector3 localPos = tiles[myTile].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);
                        if (clampEast)
                        {
                            localPos.x = hw;
                        }

                        if (clampWest)
                        {
                            localPos.x = -hw;
                        }

                        if (clampNorth)
                        {
                            localPos.z = hl;
                        }

                        if (clampSouth)
                        {
                            localPos.z = -hl;
                        }

                        targetPos = tiles[myTile].transform.localToWorldMatrix.MultiplyPoint3x4(localPos);
                    }
                }

                for (int v = 0; v < vertList.Count; v++)
                {
                    (int tileIdx, int vertIdx) entry = vertList[v];
                    if (entry.tileIdx >= 0 && entry.tileIdx < tileVerts.Count && entry.vertIdx >= 0 && entry.vertIdx < tileVerts[entry.tileIdx].Count)
                    {
                        Vector3 localPos = tiles[entry.tileIdx].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);
                        tileVerts[entry.tileIdx][entry.vertIdx] = localPos;
                        _ = (changedVertices[entry.tileIdx]?.Add(entry.vertIdx));
                    }

                    if (vertToSeamNode.TryGetValue(entry, out (TileSeam seam, SeamNode node) sn))
                    {
                        int tA = tiles.FindIndex(t => t.gameObject == sn.seam.tileAGo);
                        int tB = tiles.FindIndex(t => t.gameObject == sn.seam.tileBGo);
                        if (tA >= 0)
                        {
                            sn.node.localPosA = tiles[tA].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);
                        }

                        if (tB >= 0)
                        {
                            sn.node.localPosB = tiles[tB].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);
                        }
                    }
                }
                modified = true;
            }
            if (modified)
            {
                bool isSmooth = settings == null || settings.isSmoothShaded;
                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tileVerts[t] == null)
                    {
                        continue;
                    }

                    DPT_GroundBrushUtility.TerrainTileContext tile = tiles[t];
                    Mesh tileMesh = tile.mesh;
                    List<Vector3> currentVerts = tileVerts[t];

                    if (changedVertices[t] == null || changedVertices[t].Count == 0)
                    {
                        continue;
                    }

                    if (brushData[t] != null)
                    {
                        if (!DPT_BrushMeshCache.UploadRanges(tileMesh, currentVerts, UnityEngine.Rendering.VertexAttribute.Position, 3, changedVertices[t]))
                        {
                            tileMesh.SetVertices(currentVerts, 0, currentVerts.Count, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices);
                        }

                        brushData[t].PositionsChanged(changedVertices[t]);
                        DPT_GroundBrushUtility.NotifyBrushPositionsChanged(tileMesh);
                    }
                    else { tileMesh.SetVertices(currentVerts); DPT_GroundBrushUtility.ClearMeshGeometryCache(tileMesh); }
                }
                bool dynTopoRan = false;
                bool shouldDynTopo = allowSubdivision && settings != null && (settings.enableDynamicTopology || action == SculptAction.Carve);
                if (shouldDynTopo)
                {
                    float edgeLen = (settings != null && settings.maxEdgeLength > 0.05f) ? settings.maxEdgeLength : Mathf.Clamp(radius * 0.5f, 0.4f, 2.0f);
                    dynTopoRan = action == SculptAction.Carve
                        ? DPT_SurfaceMathUtility.SubdivideCarveStretchedEdges(tiles, worldCenter, radius * 1.15f, edgeLen, isSmooth)
                        : DPT_SurfaceMathUtility.SubdivideMultiTileStretchedEdges(tiles, worldCenter, radius * 1.05f, edgeLen, isSmooth);
                }

                if (dynTopoRan)
                {
                    for (int t = 0; t < tiles.Count; t++)
                    {
                        if (tiles[t].mesh != null)
                        {
                            FinalizeMeshTopology(tiles[t].mesh, tiles[t].transform, isSmooth, deferColliderAndUVs: true, worldCenter, radius * 1.5f);
                        }
                    }
                }
                else
                {
                    for (int t = 0; t < tiles.Count; t++)
                    {
                        if (tileVerts[t] == null)
                        {
                            continue;
                        }

                        DPT_SurfaceMathUtility.ApplyNormalsAndTangents(tiles[t].mesh, isSmooth, worldCenter, radius, tiles[t].transform);
                    }
                }
                if (tiles.Count > 1 && !dynTopoRan)
                {
                    DPT_TileSeamLedger.SynchronizeSeams(tiles, settings != null && settings.isSmoothShaded, worldCenter, radius, updateColliders: false, uploadMeshData: false);
                }

                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tileVerts[t] == null)
                    {
                        continue;
                    }

                    Mesh tileMesh = tiles[t].mesh;
                    if (brushData[t] == null)
                    {
                        tileMesh.RecalculateBounds();
                    }

                    EditorUtility.SetDirty(tileMesh);
                }
            }
        }
        public static List<int> ExtractBoundaryLoop(
            Mesh mesh,
            Vector3 center,
            float radius,
            Transform trans)
        {
            if (mesh == null)
            {
                return new List<int>();
            }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 3)
            {
                return new List<int>();
            }

            Matrix4x4 l2w = trans != null ? trans.localToWorldMatrix : Matrix4x4.identity;

            const float positionTolerance = 0.0001f;
            const float inverseTolerance = 1f / positionTolerance;

            Vector3Int PositionKey(Vector3 p)
            {
                return new(
                Mathf.RoundToInt(p.x * inverseTolerance),
                Mathf.RoundToInt(p.y * inverseTolerance),
                Mathf.RoundToInt(p.z * inverseTolerance));
            }

            (Vector3Int, Vector3Int) MakeEdgeKey(Vector3Int a, Vector3Int b)
            {
                return a.x < b.x || (a.x == b.x && (a.y < b.y || (a.y == b.y && a.z <= b.z))) ? (a, b) : (b, a);
            }

            Dictionary<Vector3Int, int> representativeVertex = new();
            Dictionary<(Vector3Int, Vector3Int), int> edgeCounts = new();

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector3Int k0 = PositionKey(l2w.MultiplyPoint3x4(verts[i0]));
                Vector3Int k1 = PositionKey(l2w.MultiplyPoint3x4(verts[i1]));
                Vector3Int k2 = PositionKey(l2w.MultiplyPoint3x4(verts[i2]));

                if (!representativeVertex.ContainsKey(k0))
                {
                    representativeVertex[k0] = i0;
                }

                if (!representativeVertex.ContainsKey(k1))
                {
                    representativeVertex[k1] = i1;
                }

                if (!representativeVertex.ContainsKey(k2))
                {
                    representativeVertex[k2] = i2;
                }

                void CountEdge(Vector3Int a, Vector3Int b)
                {
                    if (a == b)
                    {
                        return;
                    }

                    (Vector3Int, Vector3Int) ek = MakeEdgeKey(a, b);
                    edgeCounts[ek] = edgeCounts.TryGetValue(ek, out int count) ? count + 1 : 1;
                }

                CountEdge(k0, k1);
                CountEdge(k1, k2);
                CountEdge(k2, k0);
            }

            Dictionary<Vector3Int, List<Vector3Int>> adjacency = new();
            float maxDist = radius * 1.5f;
            float maxDistSqr = maxDist * maxDist;

            foreach (KeyValuePair<(Vector3Int, Vector3Int), int> pair in edgeCounts)
            {
                if (pair.Value != 1)
                {
                    continue;
                }

                Vector3Int a = pair.Key.Item1;
                Vector3Int b = pair.Key.Item2;

                Vector3 wa = representativeVertex.TryGetValue(a, out int vA) ? l2w.MultiplyPoint3x4(verts[vA]) : Vector3.zero;
                Vector3 wb = representativeVertex.TryGetValue(b, out int vB) ? l2w.MultiplyPoint3x4(verts[vB]) : Vector3.zero;

                if ((wa - center).sqrMagnitude <= maxDistSqr || (wb - center).sqrMagnitude <= maxDistSqr)
                {
                    if (!adjacency.TryGetValue(a, out List<Vector3Int> aList)) { aList = new List<Vector3Int>(2); adjacency[a] = aList; }
                    if (!adjacency.TryGetValue(b, out List<Vector3Int> bList)) { bList = new List<Vector3Int>(2); adjacency[b] = bList; }
                    if (!aList.Contains(b))
                    {
                        aList.Add(b);
                    }

                    if (!bList.Contains(a))
                    {
                        bList.Add(a);
                    }
                }
            }

            if (adjacency.Count < 3)
            {
                return new List<int>();
            }

            HashSet<Vector3Int> unvisited = new(adjacency.Keys);
            List<List<Vector3Int>> components = new();

            while (unvisited.Count > 0)
            {
                Vector3Int start = default;
                foreach (Vector3Int v in unvisited) { start = v; break; }

                List<Vector3Int> comp = new();
                Queue<Vector3Int> queue = new();
                queue.Enqueue(start);
                _ = unvisited.Remove(start);

                while (queue.Count > 0)
                {
                    Vector3Int node = queue.Dequeue();
                    comp.Add(node);

                    if (adjacency.TryGetValue(node, out List<Vector3Int> nbrs))
                    {
                        for (int n = 0; n < nbrs.Count; n++)
                        {
                            Vector3Int nb = nbrs[n];
                            if (unvisited.Remove(nb))
                            {
                                queue.Enqueue(nb);
                            }
                        }
                    }
                }
                components.Add(comp);
            }

            List<Vector3Int> bestComponent = null;
            float bestDistance = float.MaxValue;
            for (int c = 0; c < components.Count; c++)
            {
                List<Vector3Int> comp = components[c];
                if (comp.Count < 3)
                {
                    continue;
                }

                Vector3 centroid = Vector3.zero;
                for (int i = 0; i < comp.Count; i++)
                {
                    if (representativeVertex.TryGetValue(comp[i], out int vi))
                    {
                        centroid += l2w.MultiplyPoint3x4(verts[vi]);
                    }
                }
                centroid /= comp.Count;
                float dist = (centroid - center).sqrMagnitude;
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    bestComponent = comp;
                }
            }

            if (bestComponent == null || bestComponent.Count < 3)
            {
                return new List<int>();
            }

            HashSet<Vector3Int> inBest = new(bestComponent);
            Vector3Int startKey = bestComponent[0];
            float closestD = float.MaxValue;
            for (int i = 0; i < bestComponent.Count; i++)
            {
                if (representativeVertex.TryGetValue(bestComponent[i], out int vi))
                {
                    float d = (l2w.MultiplyPoint3x4(verts[vi]) - center).sqrMagnitude;
                    if (d < closestD) { closestD = d; startKey = bestComponent[i]; }
                }
            }

            List<int> loop = new(bestComponent.Count);
            Vector3Int prev = default;
            Vector3Int curr = startKey;
            while (loop.Count < bestComponent.Count + 1)
            {
                if (representativeVertex.TryGetValue(curr, out int vIdx))
                {
                    loop.Add(vIdx);
                }

                if (!adjacency.TryGetValue(curr, out List<Vector3Int> nbrs))
                {
                    break;
                }

                Vector3Int next = default;
                bool foundNext = false;
                for (int i = 0; i < nbrs.Count; i++)
                {
                    Vector3Int cand = nbrs[i];
                    if (inBest.Contains(cand) && (loop.Count == 1 || cand != prev))
                    {
                        next = cand;
                        foundNext = true;
                        break;
                    }
                }

                if (!foundNext || next == startKey)
                {
                    break;
                }

                prev = curr;
                curr = next;
            }

            return loop;
        }
        public static bool TryCalculateCarveTarget(
            Vector3 wPos,
            Vector3 worldCenter,
            Vector3 digDir,
            float radius,
            float maxDepth,
            GroundBrushSettings settings,
            out Vector3 targetPos)
        {
            targetPos = wPos;
            Vector3 diff = wPos - worldCenter;

            float depth = Vector3.Dot(diff, digDir);
            Vector3 radialOffset = diff - (digDir * depth);

            Vector3 tangent = Mathf.Abs(digDir.y) < 0.9f
                ? Vector3.Cross(digDir, Vector3.up).normalized
                : Vector3.Cross(digDir, Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(digDir, tangent).normalized;

            float dx = Vector3.Dot(radialOffset, tangent);
            float dy = Vector3.Dot(radialOffset, bitangent);

            float normDist;
            BrushShape shape = settings != null ? settings.shape : BrushShape.Circle;
            switch (shape)
            {
                case BrushShape.Square:
                    normDist = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) / radius;
                    break;
                case BrushShape.Diamond:
                    normDist = (Mathf.Abs(dx) + Mathf.Abs(dy)) / radius;
                    break;
                case BrushShape.NoiseJitter:
                    float p = Mathf.PerlinNoise((wPos.x * (settings != null ? settings.noiseScale : 3f)) + 123.4f, (wPos.z * (settings != null ? settings.noiseScale : 3f)) + 567.8f);
                    float jitter = 1.0f + (((p * 2.0f) - 1.0f) * (settings != null ? settings.noiseAmount : 0.45f));
                    normDist = radialOffset.magnitude / (radius * Mathf.Max(0.1f, jitter));
                    break;
                case BrushShape.Circle:
                default:
                    normDist = radialOffset.magnitude / radius;
                    break;
            }

            if (normDist > 1.0f || depth < -radius * 1.5f || depth > maxDepth)
            {
                return false;
            }

            BrushFalloffMode falloffMode = settings != null ? settings.falloffMode : BrushFalloffMode.Smooth;
            float radialFalloff = falloffMode switch
            {
                BrushFalloffMode.Hard => 1.0f,
                BrushFalloffMode.Linear => Mathf.Clamp01(1.0f - normDist),
                _ => Mathf.SmoothStep(1.0f, 0.0f, normDist)
            };

            float rawStrength = settings != null ? Mathf.Clamp01(settings.strength) : 0.5f;
            float strokeStrength = Mathf.Pow(rawStrength, 1.05f) * 0.75f;
            float maxStep = Mathf.Min(maxDepth * 0.85f, radius * 0.85f);

            if (depth >= 0f)
            {
                Vector3 carveOrigin = worldCenter - (digDir * (radius * 0.25f));
                Vector3 toVert = wPos - carveOrigin;
                float distFromOrigin = toVert.magnitude;
                Vector3 outwardDir = distFromOrigin > 0.0001f ? toVert / distFromOrigin : digDir;
                Vector3 carveDir = Vector3.Slerp(digDir, outwardDir, 0.50f).normalized;

                float forwardFalloff = Mathf.SmoothStep(1.0f, 0.0f, Mathf.Clamp01((depth - (maxDepth * 0.5f)) / (maxDepth * 0.5f)));
                float displacement = radialFalloff * forwardFalloff * strokeStrength * maxStep;
                targetPos = wPos + (carveDir * displacement);
            }
            else
            {
                float radialMag = radialOffset.magnitude;
                Vector3 radialDir = radialMag > 0.0001f ? radialOffset / radialMag : tangent;
                float rearFalloff = Mathf.SmoothStep(1.0f, 0.0f, -depth / (radius * 1.5f));
                float capForwardWeight = Mathf.SmoothStep(1.0f, 0.0f, normDist / 0.75f);
                float forwardDisplacement = capForwardWeight * rearFalloff * strokeStrength * maxStep;
                float wallPush = (1.0f - normDist) * (1.0f - (capForwardWeight * 0.6f)) * rearFalloff * strokeStrength * maxStep;

                targetPos = wPos + (digDir * forwardDisplacement) + (radialDir * wallPush);
            }

            return true;
        }
        public static bool CheckCarveBreakthrough(
                 Vector3 worldCenter,
                 Vector3 digDir,
                 float radius,
                 List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                 out Vector3 breakthroughPoint,
                 out int breakthroughTileIdx)
        {
            Vector3 bestBreakthroughPoint = Vector3.zero;
            int bestBreakthroughTileIdx = -1;
            float closestSqrDist = float.MaxValue;
            bool found = false;
            float searchDepth = radius * 1.35f;
            float cylinderRadiusSqr = radius * 0.85f * (radius * 0.85f);
            float maxSearchDist = radius * 1.6f;
            float maxSearchDistSqr = maxSearchDist * maxSearchDist;
            static (Vector3[] verts, Vector3[] norms) GetTileMeshGeometry(Mesh mesh)
            {
                return (mesh.vertices, mesh.normals);
            }

            List<TileSeam> seams = (tiles != null && tiles.Count > 1) ? DPT_TileSeamLedger.GetSeamsForTiles(tiles) : null;
            object searchLock = new();

            for (int t = 0; t < tiles.Count; t++)
            {
                Mesh m = tiles[t].mesh;
                if (m == null || m.vertexCount == 0)
                {
                    continue;
                }

                Transform tr = tiles[t].transform;
                Vector3 localCenter = tr.InverseTransformPoint(worldCenter);
                float localSearchDist = maxSearchDist / Mathf.Max(0.001f, tr.lossyScale.x);
                float localSearchDistSqr = localSearchDist * localSearchDist;

                if (m.bounds.SqrDistance(localCenter) > localSearchDistSqr)
                {
                    continue;
                }

                (Vector3[] verts, Vector3[] norms) = GetTileMeshGeometry(m);
                if (verts == null || verts.Length == 0)
                {
                    continue;
                }
                HashSet<int> existingMouthVerts = null;
                if (seams != null && seams.Count > 0)
                {
                    for (int s = 0; s < seams.Count; s++)
                    {
                        if (seams[s].featureNodes == null || seams[s].featureNodes.Count == 0)
                        {
                            continue;
                        }

                        bool isTileA = tiles[t].gameObject == seams[s].tileAGo;
                        bool isTileB = tiles[t].gameObject == seams[s].tileBGo;
                        if (!isTileA && !isTileB)
                        {
                            continue;
                        }

                        existingMouthVerts ??= new HashSet<int>();
                        for (int n = 0; n < seams[s].featureNodes.Count; n++)
                        {
                            SeamNode node = seams[s].featureNodes[n];
                            if (isTileA && node.vertIndicesA != null)
                            {
                                for (int k = 0; k < node.vertIndicesA.Count; k++)
                                {
                                    _ = existingMouthVerts.Add(node.vertIndicesA[k]);
                                }
                            }
                            if (isTileB && node.vertIndicesB != null)
                            {
                                for (int k = 0; k < node.vertIndicesB.Count; k++)
                                {
                                    _ = existingMouthVerts.Add(node.vertIndicesB[k]);
                                }
                            }
                        }
                    }
                }

                Matrix4x4 l2w = tr.localToWorldMatrix;
                int vertCount = verts.Length;
                int tileIndex = t;

                _ = System.Threading.Tasks.Parallel.For(
                    0,
                    vertCount,
                    () => (bestDist: float.MaxValue, bestPt: Vector3.zero, foundLocal: false),
                    (i, loopState, localState) =>
                    {
                        Vector3 p = verts[i];
                        if (Mathf.Abs(p.x - localCenter.x) > localSearchDist ||
                            Mathf.Abs(p.y - localCenter.y) > localSearchDist ||
                            Mathf.Abs(p.z - localCenter.z) > localSearchDist)
                        {
                            return localState;
                        }

                        if (existingMouthVerts != null && existingMouthVerts.Contains(i))
                        {
                            return localState;
                        }

                        Vector3 wPos = l2w.MultiplyPoint3x4(p);
                        Vector3 diff = wPos - worldCenter;
                        if (diff.sqrMagnitude > maxSearchDistSqr)
                        {
                            return localState;
                        }

                        Vector3 wNorm = (norms != null && norms.Length > i) ? l2w.MultiplyVector(norms[i]).normalized : Vector3.up;

                        if (Vector3.Dot(wNorm, digDir) > 0.55f)
                        {
                            float forwardDist = Vector3.Dot(diff, digDir);

                            if (forwardDist >= radius * 0.60f && forwardDist <= searchDepth)
                            {
                                float radialSqrDist = (diff - (digDir * forwardDist)).sqrMagnitude;
                                if (radialSqrDist < cylinderRadiusSqr)
                                {
                                    float totalSqr = diff.sqrMagnitude;
                                    if (totalSqr < localState.bestDist)
                                    {
                                        return (totalSqr, wPos, true);
                                    }
                                }
                            }
                        }

                        return localState;
                    },
                    localResult =>
                    {
                        if (localResult.foundLocal)
                        {
                            lock (searchLock)
                            {
                                if (localResult.bestDist < closestSqrDist)
                                {
                                    closestSqrDist = localResult.bestDist;
                                    bestBreakthroughPoint = localResult.bestPt;
                                    bestBreakthroughTileIdx = tileIndex;
                                    found = true;
                                }
                            }
                        }
                    });
            }

            breakthroughPoint = bestBreakthroughPoint;
            breakthroughTileIdx = bestBreakthroughTileIdx;
            return found;
        }
        public static List<int> PunchHoleInMesh(
            Mesh mesh,
            Vector3 worldCenter,
            float radius,
            Transform trans,
            bool protectPermanentBorders = false)
        {
            if (mesh == null)
            {
                return new List<int>();
            }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 3)
            {
                return new List<int>();
            }

            Matrix4x4 l2w = trans != null ? trans.localToWorldMatrix : Matrix4x4.identity;

            HashSet<int> protectedVertices = protectPermanentBorders && trans != null
                ? DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(trans.gameObject, mesh)
                : new();
            HashSet<Vector3Int> protectedPositions = new();
            foreach (int vi in protectedVertices)
            {
                Vector3 p = verts[vi];
                _ = protectedPositions.Add(new Vector3Int(Mathf.RoundToInt(p.x * 10000f),
                    Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f)));
            }
            bool[] protectedTriangles = new bool[tris.Length / 3];
            for (int t = 0; t < protectedTriangles.Length; t++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = verts[tris[(t * 3) + c]];
                    if (protectedPositions.Contains(new Vector3Int(Mathf.RoundToInt(p.x * 10000f),
                        Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f))))
                    {
                        protectedTriangles[t] = true;
                        break;
                    }
                }
            }

            float sqrRadius = radius * radius;
            int triangleCount = tris.Length / 3;
            List<int> candidates = new();
            int bestSeed = -1;
            float bestDistSqr = float.MaxValue;

            for (int t = 0; t < triangleCount; t++)
            {
                if (protectedTriangles[t])
                {
                    continue;
                }

                int i = t * 3;
                Vector3 w0 = l2w.MultiplyPoint3x4(verts[tris[i]]);
                Vector3 w1 = l2w.MultiplyPoint3x4(verts[tris[i + 1]]);
                Vector3 w2 = l2w.MultiplyPoint3x4(verts[tris[i + 2]]);

                Vector3 centre = (w0 + w1 + w2) / 3f;
                float dSqr = (centre - worldCenter).sqrMagnitude;
                if (dSqr <= sqrRadius)
                {
                    candidates.Add(t);
                    if (dSqr < bestDistSqr)
                    {
                        bestDistSqr = dSqr;
                        bestSeed = t;
                    }
                }
            }

            if (bestSeed == -1)
            {
                return new List<int>();
            }

            const float positionTolerance = 0.0001f;
            const float inverseTolerance = 1f / positionTolerance;

            Vector3Int PositionKey(Vector3 p)
            {
                return new(
                    Mathf.RoundToInt(p.x * inverseTolerance),
                    Mathf.RoundToInt(p.y * inverseTolerance),
                    Mathf.RoundToInt(p.z * inverseTolerance));
            }

            (Vector3Int, Vector3Int) MakeEdgeKey(Vector3Int a, Vector3Int b)
            {
                return a.x < b.x || (a.x == b.x && (a.y < b.y || (a.y == b.y && a.z <= b.z))) ? (a, b) : (b, a);
            }
            Dictionary<(Vector3Int, Vector3Int), List<int>> edgeToTriangles = new();
            (Vector3Int, Vector3Int)[] triEdges = new (Vector3Int, Vector3Int)[triangleCount * 3];

            for (int t = 0; t < triangleCount; t++)
            {
                int baseIdx = t * 3;
                Vector3Int k0 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx]]));
                Vector3Int k1 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx + 1]]));
                Vector3Int k2 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx + 2]]));

                (Vector3Int, Vector3Int) e0 = MakeEdgeKey(k0, k1);
                (Vector3Int, Vector3Int) e1 = MakeEdgeKey(k1, k2);
                (Vector3Int, Vector3Int) e2 = MakeEdgeKey(k2, k0);

                triEdges[baseIdx] = e0;
                triEdges[baseIdx + 1] = e1;
                triEdges[baseIdx + 2] = e2;

                void RegisterEdge((Vector3Int, Vector3Int) ek)
                {
                    if (!edgeToTriangles.TryGetValue(ek, out List<int> list))
                    {
                        list = new List<int>(2);
                        edgeToTriangles[ek] = list;
                    }
                    list.Add(t);
                }

                RegisterEdge(e0);
                RegisterEdge(e1);
                RegisterEdge(e2);
            }
            HashSet<int> candidateSet = new(candidates);
            HashSet<int> connectedRemoved = new() { bestSeed };
            Queue<int> floodQueue = new();
            floodQueue.Enqueue(bestSeed);

            while (floodQueue.Count > 0)
            {
                int currT = floodQueue.Dequeue();
                int baseIdx = currT * 3;
                for (int e = 0; e < 3; e++)
                {
                    (Vector3Int, Vector3Int) ek = triEdges[baseIdx + e];
                    if (edgeToTriangles.TryGetValue(ek, out List<int> nbrs))
                    {
                        for (int n = 0; n < nbrs.Count; n++)
                        {
                            int nbrT = nbrs[n];
                            if (candidateSet.Contains(nbrT) && connectedRemoved.Add(nbrT))
                            {
                                floodQueue.Enqueue(nbrT);
                            }
                        }
                    }
                }
            }

            bool prunedAny = true;
            while (prunedAny)
            {
                prunedAny = false;
                for (int t = 0; t < triangleCount; t++)
                {
                    if (protectedTriangles[t] || connectedRemoved.Contains(t))
                    {
                        continue;
                    }

                    int sharedEdges = 0;
                    int baseIdx = t * 3;
                    for (int e = 0; e < 3; e++)
                    {
                        (Vector3Int, Vector3Int) ek = triEdges[baseIdx + e];
                        if (edgeToTriangles.TryGetValue(ek, out List<int> nbrs))
                        {
                            for (int n = 0; n < nbrs.Count; n++)
                            {
                                if (nbrs[n] != t && connectedRemoved.Contains(nbrs[n]))
                                {
                                    sharedEdges++;
                                    break;
                                }
                            }
                        }
                    }

                    if (sharedEdges >= 2)
                    {
                        _ = connectedRemoved.Add(t);
                        prunedAny = true;
                    }
                }
            }

            if (protectPermanentBorders)
            {
                List<(List<int> faces, bool enclosed)> remainingComponents = new();
                HashSet<int> visitedRemaining = new();
                int largestRemaining = 0;
                for (int seed = 0; seed < triangleCount; seed++)
                {
                    if (connectedRemoved.Contains(seed) || !visitedRemaining.Add(seed))
                    {
                        continue;
                    }

                    List<int> component = new();
                    Queue<int> pending = new(); pending.Enqueue(seed);
                    bool touchesCut = false, touchesBorder = false;
                    while (pending.Count > 0)
                    {
                        int face = pending.Dequeue(); component.Add(face);
                        touchesBorder |= protectedTriangles[face];
                        for (int e = 0; e < 3; e++)
                        {
                            List<int> neighbours = edgeToTriangles[triEdges[(face * 3) + e]];
                            touchesBorder |= neighbours.Count < 2;
                            foreach (int neighbour in neighbours)
                            {
                                if (connectedRemoved.Contains(neighbour))
                                {
                                    touchesCut = true;
                                }
                                else if (visitedRemaining.Add(neighbour))
                                {
                                    pending.Enqueue(neighbour);
                                }
                            }
                        }
                    }
                    largestRemaining = Mathf.Max(largestRemaining, component.Count);
                    remainingComponents.Add((component, touchesCut && !touchesBorder));
                }
                foreach ((List<int> faces, bool enclosed) in remainingComponents)
                {
                    if (enclosed && faces.Count < largestRemaining)
                    {
                        connectedRemoved.UnionWith(faces);
                    }
                }
            }

            bool[] removed = new bool[triangleCount];
            foreach (int t in connectedRemoved)
            {
                removed[t] = true;
            }
            Dictionary<Vector3Int, int> representativeVertex = new();
            for (int t = 0; t < triangleCount; t++)
            {
                if (removed[t])
                {
                    continue;
                }

                int baseI = t * 3;
                for (int c = 0; c < 3; c++)
                {
                    int vi = tris[baseI + c];
                    Vector3Int key = PositionKey(l2w.MultiplyPoint3x4(verts[vi]));
                    if (!representativeVertex.ContainsKey(key))
                    {
                        representativeVertex[key] = vi;
                    }
                }
            }
            for (int t = 0; t < triangleCount; t++)
            {
                if (!removed[t])
                {
                    continue;
                }

                int baseI = t * 3;
                for (int c = 0; c < 3; c++)
                {
                    int vi = tris[baseI + c];
                    Vector3Int key = PositionKey(l2w.MultiplyPoint3x4(verts[vi]));
                    if (!representativeVertex.ContainsKey(key))
                    {
                        representativeVertex[key] = vi;
                    }
                }
            }
            HashSet<(Vector3Int, Vector3Int)> removedDirectedEdges = new();
            foreach (int t in connectedRemoved)
            {
                int baseIdx = t * 3;
                Vector3Int k0 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx]]));
                Vector3Int k1 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx + 1]]));
                Vector3Int k2 = PositionKey(l2w.MultiplyPoint3x4(verts[tris[baseIdx + 2]]));
                if (k0 != k1)
                {
                    _ = removedDirectedEdges.Add((k0, k1));
                }

                if (k1 != k2)
                {
                    _ = removedDirectedEdges.Add((k1, k2));
                }

                if (k2 != k0)
                {
                    _ = removedDirectedEdges.Add((k2, k0));
                }
            }

            Dictionary<Vector3Int, List<Vector3Int>> outgoing = new();
            int boundaryEdgeCount = 0;
            foreach ((Vector3Int a, Vector3Int b) in removedDirectedEdges)
            {
                if (!removedDirectedEdges.Contains((b, a)))
                {
                    if (!outgoing.TryGetValue(a, out List<Vector3Int> list))
                    {
                        list = new List<Vector3Int>(2);
                        outgoing[a] = list;
                    }
                    list.Add(b);
                    boundaryEdgeCount++;
                }
            }

            if (boundaryEdgeCount < 3 || outgoing.Count < 3)
            {
                return new List<int>();
            }
            HashSet<(Vector3Int, Vector3Int)> usedEdges = new();
            List<List<Vector3Int>> allCycles = new();

            foreach ((Vector3Int startNode, List<Vector3Int> nbrs) in outgoing)
            {
                for (int n = 0; n < nbrs.Count; n++)
                {
                    Vector3Int firstNext = nbrs[n];
                    if (usedEdges.Contains((startNode, firstNext)))
                    {
                        continue;
                    }

                    List<Vector3Int> cycle = new()
                    {
                        startNode
                    };
                    _ = usedEdges.Add((startNode, firstNext));

                    Vector3Int curr = firstNext;
                    bool closed = false;
                    int maxSteps = boundaryEdgeCount + 8;
                    int step = 0;

                    while (step++ < maxSteps)
                    {
                        if (curr == startNode)
                        {
                            closed = true;
                            break;
                        }

                        int existingIdx = cycle.IndexOf(curr);
                        if (existingIdx >= 0)
                        {
                            List<Vector3Int> subCycle = cycle.GetRange(existingIdx, cycle.Count - existingIdx);
                            if (subCycle.Count >= 3)
                            {
                                allCycles.Add(subCycle);
                            }
                            cycle.RemoveRange(existingIdx, cycle.Count - existingIdx);
                        }

                        cycle.Add(curr);

                        if (!outgoing.TryGetValue(curr, out List<Vector3Int> nextCandidates) || nextCandidates.Count == 0)
                        {
                            break;
                        }

                        Vector3Int bestNext = default;
                        bool foundNext = false;
                        for (int c = 0; c < nextCandidates.Count; c++)
                        {
                            if (!usedEdges.Contains((curr, nextCandidates[c])))
                            {
                                bestNext = nextCandidates[c];
                                foundNext = true;
                                break;
                            }
                        }

                        if (!foundNext)
                        {
                            break;
                        }

                        _ = usedEdges.Add((curr, bestNext));
                        curr = bestNext;
                    }

                    if (closed && cycle.Count >= 3)
                    {
                        allCycles.Add(cycle);
                    }
                }
            }
            List<Vector3Int> bestCycle = null;
            float bestCycleDist = float.MaxValue;
            for (int c = 0; c < allCycles.Count; c++)
            {
                Vector3 cycleCentroid = Vector3.zero;
                int validCount = 0;
                for (int i = 0; i < allCycles[c].Count; i++)
                {
                    if (representativeVertex.TryGetValue(allCycles[c][i], out int vi))
                    {
                        cycleCentroid += l2w.MultiplyPoint3x4(verts[vi]);
                        validCount++;
                    }
                }
                if (validCount >= 3)
                {
                    cycleCentroid /= validCount;
                    float d = (cycleCentroid - worldCenter).sqrMagnitude;
                    if (d < bestCycleDist)
                    {
                        bestCycleDist = d;
                        bestCycle = allCycles[c];
                    }
                }
            }

            if (bestCycle == null || bestCycle.Count < 3)
            {
                List<Vector3Int> longestChain = new();
                foreach (Vector3Int startNode in outgoing.Keys)
                {
                    List<Vector3Int> chain = new();
                    HashSet<Vector3Int> visited = new();
                    Vector3Int curr = startNode;
                    while (visited.Add(curr))
                    {
                        chain.Add(curr);
                        if (!outgoing.TryGetValue(curr, out List<Vector3Int> nbrs) || nbrs.Count == 0)
                        {
                            break;
                        }

                        Vector3Int next = nbrs[0];
                        for (int i = 0; i < nbrs.Count; i++)
                        {
                            if (!visited.Contains(nbrs[i])) { next = nbrs[i]; break; }
                        }
                        curr = next;
                    }
                    if (chain.Count > longestChain.Count)
                    {
                        longestChain = chain;
                    }
                }
                if (longestChain.Count >= 3)
                {
                    bestCycle = longestChain;
                }
            }

            if (bestCycle == null || bestCycle.Count < 3)
            {
                return new List<int>();
            }

            List<int> loop = new(bestCycle.Count);
            for (int i = 0; i < bestCycle.Count; i++)
            {
                if (representativeVertex.TryGetValue(bestCycle[i], out int vi))
                {
                    loop.Add(vi);
                }
            }

            if (loop.Count < 3)
            {
                return new List<int>();
            }

            List<int> newTriangles = new(tris.Length);
            for (int t = 0; t < triangleCount; t++)
            {
                if (removed[t])
                {
                    continue;
                }

                int i = t * 3;
                newTriangles.Add(tris[i]);
                newTriangles.Add(tris[i + 1]);
                newTriangles.Add(tris[i + 2]);
            }
            mesh.triangles = newTriangles.ToArray();

            return loop;
        }
        public static void BridgeBoundaryLoops(
            Mesh mesh,
            List<int> loopA,
            List<int> loopB,
            Transform trans,
            int intermediateLoops = 5,
            bool duplicateCapB = true, bool outwardFacing = false, float maxEdgeLength = 0f, bool preserveWallBiomes = false)
        {
            if (mesh == null || loopA == null || loopB == null || loopA.Count < 3 || loopB.Count < 3)
            {
                return;
            }

            List<Vector3> allVerts = new(mesh.vertices);
            Color32[] rawColors = mesh.colors32;
            List<Color32> allColors = (rawColors != null && rawColors.Length == allVerts.Count)
                ? new List<Color32>(rawColors)
                : new List<Color32>();
            while (allColors.Count < allVerts.Count)
            {
                allColors.Add(new Color32(255, 255, 255, 255));
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> allUV0 = (rawUV0 != null && rawUV0.Length == allVerts.Count)
                ? new List<Vector2>(rawUV0)
                : new List<Vector2>();
            while (allUV0.Count < allVerts.Count)
            {
                allUV0.Add(Vector2.zero);
            }

            List<Vector4> allUV2 = new();
            mesh.GetUVs(2, allUV2);
            while (allUV2.Count < allVerts.Count)
            {
                allUV2.Add(new Vector4(1f, -99f, 0f, 0f));
            }

            Vector4[] originalUV2 = outwardFacing ? allUV2.ToArray() : null;

            List<Vector4> allUV3 = new();
            mesh.GetUVs(3, allUV3);
            while (allUV3.Count < allVerts.Count)
            {
                allUV3.Add(Vector4.zero);
            }

            Matrix4x4 l2w = trans != null ? trans.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = trans != null ? trans.worldToLocalMatrix : Matrix4x4.identity;

            int countA = loopA.Count;
            int countB = loopB.Count;
            Vector3 centroidA = Vector3.zero;
            for (int a = 0; a < countA; a++)
            {
                centroidA += l2w.MultiplyPoint3x4(allVerts[loopA[a]]);
            }
            centroidA /= countA;

            Vector3 centroidB = Vector3.zero;
            for (int b = 0; b < countB; b++)
            {
                centroidB += l2w.MultiplyPoint3x4(allVerts[loopB[b]]);
            }
            centroidB /= countB;

            Vector3 tunnelDir = centroidB - centroidA;
            float bridgeLen = tunnelDir.magnitude;
            Vector3 tunnelAxis = bridgeLen > 0.0001f ? (tunnelDir / bridgeLen) : Vector3.forward;

            Vector3 refDir = Mathf.Abs(Vector3.Dot(tunnelAxis, Vector3.up)) < 0.99f
                ? Vector3.Cross(tunnelAxis, Vector3.up).normalized
                : Vector3.Cross(tunnelAxis, Vector3.right).normalized;
            Vector3 crossDir = Vector3.Cross(tunnelAxis, refDir).normalized;

            Vector2[] projA = new Vector2[countA];
            for (int i = 0; i < countA; i++)
            {
                Vector3 p = l2w.MultiplyPoint3x4(allVerts[loopA[i]]);
                Vector3 off = p - centroidA;
                projA[i] = new Vector2(Vector3.Dot(off, refDir), Vector3.Dot(off, crossDir));
            }

            Vector2[] projB = new Vector2[countB];
            for (int i = 0; i < countB; i++)
            {
                Vector3 p = l2w.MultiplyPoint3x4(allVerts[loopB[i]]);
                Vector3 off = p - centroidB;
                projB[i] = new Vector2(Vector3.Dot(off, refDir), Vector3.Dot(off, crossDir));
            }
            float signedAreaA = 0f;
            for (int i = 0; i < countA; i++)
            {
                int next = (i + 1) % countA;
                signedAreaA += (projA[i].x * projA[next].y) - (projA[next].x * projA[i].y);
            }

            float signedAreaB = 0f;
            for (int i = 0; i < countB; i++)
            {
                int next = (i + 1) % countB;
                signedAreaB += (projB[i].x * projB[next].y) - (projB[next].x * projB[i].y);
            }

            bool loopsOpposite = (signedAreaA >= 0f) != (signedAreaB >= 0f);

            List<int> orientedB = new(countB);
            Vector2[] orientedProjB = new Vector2[countB];
            if (loopsOpposite)
            {
                for (int i = 0; i < countB; i++)
                {
                    int srcIdx = (countB - i) % countB;
                    orientedB.Add(loopB[srcIdx]);
                    orientedProjB[i] = projB[srcIdx];
                }
            }
            else
            {
                for (int i = 0; i < countB; i++)
                {
                    orientedB.Add(loopB[i]);
                    orientedProjB[i] = projB[i];
                }
            }
            float angleA0 = Mathf.Atan2(projA[0].y, projA[0].x);
            int bestOffset = 0;
            float minAngleDiff = float.MaxValue;
            for (int i = 0; i < countB; i++)
            {
                float angleB = Mathf.Atan2(orientedProjB[i].y, orientedProjB[i].x);
                float diff = Mathf.Abs(Mathf.DeltaAngle(angleA0 * Mathf.Rad2Deg, angleB * Mathf.Rad2Deg));
                if (diff < minAngleDiff)
                {
                    minAngleDiff = diff;
                    bestOffset = i;
                }
            }

            List<int> alignedB = new(countB);
            for (int i = 0; i < countB; i++)
            {
                alignedB.Add(orientedB[(bestOffset + i) % countB]);
            }

            float[] BuildArcLengthParams(List<int> loop)
            {
                int c = loop.Count;
                float[] cum = new float[c];
                float total = 0f;
                for (int i = 0; i < c; i++)
                {
                    Vector3 p0 = l2w.MultiplyPoint3x4(allVerts[loop[i]]);
                    Vector3 p1 = l2w.MultiplyPoint3x4(allVerts[loop[(i + 1) % c]]);
                    cum[i] = total;
                    total += (p1 - p0).magnitude;
                }
                if (total > 0.0001f)
                {
                    for (int i = 0; i < c; i++)
                    {
                        cum[i] /= total;
                    }
                }
                return cum;
            }

            List<int> alignedA = new(loopA);
            float[] paramA = BuildArcLengthParams(alignedA);
            float[] alignedBParams = BuildArcLengthParams(alignedB);

            Dictionary<int, float> biomeWeightsB = new();
            for (int i = 0; i < alignedB.Count; i++)
            {
                int v = alignedB[i];
                Color32 c = allColors[v];
                Vector4 u = allUV2[v];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                biomeWeightsB[c.r] = biomeWeightsB.GetValueOrDefault(c.r, 0f) + w0;
                biomeWeightsB[c.g] = biomeWeightsB.GetValueOrDefault(c.g, 0f) + w1;
                biomeWeightsB[c.b] = biomeWeightsB.GetValueOrDefault(c.b, 0f) + w2;
            }
            int dominantSurfaceID1 = 0;
            int dominantSurfaceID2 = 0;
            float maxWB1 = -1f;
            float maxWB2 = -1f;
            foreach (KeyValuePair<int, float> kvp in biomeWeightsB)
            {
                if (kvp.Value > maxWB1)
                {
                    maxWB2 = maxWB1;
                    dominantSurfaceID2 = dominantSurfaceID1;
                    maxWB1 = kvp.Value;
                    dominantSurfaceID1 = kvp.Key;
                }
                else if (kvp.Value > maxWB2 && kvp.Key != dominantSurfaceID1)
                {
                    maxWB2 = kvp.Value;
                    dominantSurfaceID2 = kvp.Key;
                }
            }
            if (maxWB2 <= 0.05f || dominantSurfaceID2 == dominantSurfaceID1)
            {
                dominantSurfaceID2 = dominantSurfaceID1;
            }

            Dictionary<int, float> biomeWeightsA = new();
            for (int i = 0; i < loopA.Count; i++)
            {
                int v = loopA[i];
                Color32 c = allColors[v];
                Vector4 u = allUV2[v];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                biomeWeightsA[c.r] = biomeWeightsA.GetValueOrDefault(c.r, 0f) + w0;
                biomeWeightsA[c.g] = biomeWeightsA.GetValueOrDefault(c.g, 0f) + w1;
                biomeWeightsA[c.b] = biomeWeightsA.GetValueOrDefault(c.b, 0f) + w2;
            }
            int dominantCaveID = dominantSurfaceID1;
            float maxWA = -1f;
            foreach (KeyValuePair<int, float> kvp in biomeWeightsA)
            {
                if (kvp.Value > maxWA) { maxWA = kvp.Value; dominantCaveID = kvp.Key; }
            }

            bool sameBiome = dominantCaveID == dominantSurfaceID1 && dominantSurfaceID1 == dominantSurfaceID2;
            int caveID = dominantCaveID;

            void GetSurfaceBiomeWeights(int vIdx, out float wS1, out float wS2)
            {
                if (dominantSurfaceID1 == dominantSurfaceID2 || vIdx < 0 || vIdx >= allColors.Count || vIdx >= allUV2.Count)
                {
                    wS1 = 1f;
                    wS2 = 0f;
                    return;
                }

                Color32 c = allColors[vIdx];
                Vector4 u = allUV2[vIdx];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);

                float raw1 = 0f;
                float raw2 = 0f;

                if (c.r == dominantSurfaceID1)
                {
                    raw1 += w0;
                }
                else if (c.r == dominantSurfaceID2)
                {
                    raw2 += w0;
                }

                if (c.g == dominantSurfaceID1)
                {
                    raw1 += w1;
                }
                else if (c.g == dominantSurfaceID2)
                {
                    raw2 += w1;
                }

                if (c.b == dominantSurfaceID1)
                {
                    raw1 += w2;
                }
                else if (c.b == dominantSurfaceID2)
                {
                    raw2 += w2;
                }

                float total = raw1 + raw2;
                if (total > 0.001f)
                {
                    wS1 = raw1 / total;
                    wS2 = raw2 / total;
                }
                else
                {
                    wS1 = 1f;
                    wS2 = 0f;
                }
            }

            void BuildBridgeBiomeBlend(float surfaceWeight, float surfWeight1,
                out Color32 colour, out float weight0, out float weight1)
            {
                if (sameBiome)
                {
                    colour = new Color32((byte)dominantCaveID, 0, 0, 255);
                    weight0 = 1f;
                    weight1 = 0f;
                    return;
                }
                colour = new Color32((byte)dominantCaveID, (byte)dominantSurfaceID1, (byte)dominantSurfaceID2, 255);
                weight0 = Mathf.Clamp01(1f - surfaceWeight);
                weight1 = Mathf.Clamp01(surfaceWeight * surfWeight1);
            }

            if (preserveWallBiomes)
            {
                for (int i = 0; i < alignedA.Count; i++)
                {
                    int source = alignedA[i], copy = allVerts.Count;
                    allVerts.Add(allVerts[source]);
                    BuildBridgeBiomeBlend(0f, 1f, out Color32 color, out float w0, out float w1);
                    color.a = allColors[source].a;
                    allColors.Add(color);
                    Vector4 value = allUV2[source]; value.x = w0; value.w = w1;
                    allUV2.Add(value);
                    allUV0.Add(allUV0[source]); allUV3.Add(allUV3[source]);
                    alignedA[i] = copy;
                }

            }
            else
            {
                HashSet<int> loopAVertSet = new(alignedA);
                HashSet<int> tunnelVertsToSanitize = new(alignedA);

                int[] currentTris = mesh.triangles;
                if (currentTris != null)
                {
                    for (int t = 0; t < currentTris.Length; t += 3)
                    {
                        int i0 = currentTris[t];
                        int i1 = currentTris[t + 1];
                        int i2 = currentTris[t + 2];

                        if (loopAVertSet.Contains(i0) || loopAVertSet.Contains(i1) || loopAVertSet.Contains(i2))
                        {
                            _ = tunnelVertsToSanitize.Add(i0);
                            _ = tunnelVertsToSanitize.Add(i1);
                            _ = tunnelVertsToSanitize.Add(i2);
                        }
                    }

                    HashSet<int> ring1Set = new(tunnelVertsToSanitize);
                    for (int t = 0; t < currentTris.Length; t += 3)
                    {
                        int i0 = currentTris[t];
                        int i1 = currentTris[t + 1];
                        int i2 = currentTris[t + 2];

                        if (ring1Set.Contains(i0) || ring1Set.Contains(i1) || ring1Set.Contains(i2))
                        {
                            if (allColors[i0].r == (byte)caveID || allColors[i1].r == (byte)caveID || allColors[i2].r == (byte)caveID ||
                                allColors[i0].g == (byte)caveID || allColors[i1].g == (byte)caveID || allColors[i2].g == (byte)caveID)
                            {
                                _ = tunnelVertsToSanitize.Add(i0);
                                _ = tunnelVertsToSanitize.Add(i1);
                                _ = tunnelVertsToSanitize.Add(i2);
                            }
                        }
                    }
                }

                foreach (int vi in tunnelVertsToSanitize)
                {
                    if (vi >= 0 && vi < allColors.Count)
                    {
                        allColors[vi] = new Color32((byte)caveID, sameBiome ? (byte)0 : (byte)dominantSurfaceID1, sameBiome ? (byte)0 : (byte)dominantSurfaceID2, allColors[vi].a);
                        float curY = allUV2[vi].y;
                        allUV2[vi] = new Vector4(1f, curY < -50f ? -99f : curY, allUV2[vi].z, 0f);
                    }
                }

            }

            float bridgeLenCheck = Vector3.Distance(centroidA, centroidB);
            int numLoops = maxEdgeLength > 0.05f
                ? Mathf.Max(0, Mathf.CeilToInt(bridgeLenCheck / maxEdgeLength) - 1)
                : (bridgeLenCheck >= 0.4f ? intermediateLoops : 0);

            List<List<int>> ringLoops = new()
            {
                alignedA
            };

            for (int l = 1; l <= numLoops; l++)
            {
                float t = (float)l / (numLoops + 1);
                float blendT = Mathf.SmoothStep(0f, 1f, t);
                int countInter = Mathf.Max(3, Mathf.RoundToInt(Mathf.Lerp(countA, countB, t)));
                List<int> interLoop = new(countInter);

                for (int k = 0; k < countInter; k++)
                {
                    float u = (float)k / countInter;
                    int a0Idx = 0;
                    for (int ai = 0; ai < countA; ai++)
                    {
                        int aiNext = (ai + 1) % countA;
                        float p0 = paramA[ai];
                        float p1 = (aiNext == 0) ? 1f : paramA[aiNext];
                        if (u >= p0 - 0.0001f && u <= p1 + 0.0001f)
                        {
                            a0Idx = ai;
                            break;
                        }
                    }
                    int a1Idx = (a0Idx + 1) % countA;
                    float pA0Val = paramA[a0Idx];
                    float pA1Val = (a1Idx == 0) ? 1f : paramA[a1Idx];
                    float spanA = pA1Val - pA0Val;
                    float ta = spanA > 0.0001f ? Mathf.Clamp01((u - pA0Val) / spanA) : 0f;

                    int a0Vert = alignedA[a0Idx];
                    int a1Vert = alignedA[a1Idx];
                    Vector3 posA0 = l2w.MultiplyPoint3x4(allVerts[a0Vert]);
                    Vector3 posA1 = l2w.MultiplyPoint3x4(allVerts[a1Vert]);
                    Vector3 posA = Vector3.Lerp(posA0, posA1, ta);
                    int b0Idx = 0;
                    for (int bi = 0; bi < countB; bi++)
                    {
                        int biNext = (bi + 1) % countB;
                        float p0 = alignedBParams[bi];
                        float p1 = (biNext == 0) ? 1f : alignedBParams[biNext];
                        if (u >= p0 - 0.0001f && u <= p1 + 0.0001f)
                        {
                            b0Idx = bi;
                            break;
                        }
                    }
                    int b1Idx = (b0Idx + 1) % countB;
                    float pB0Val = alignedBParams[b0Idx];
                    float pB1Val = (b1Idx == 0) ? 1f : alignedBParams[b1Idx];
                    float spanB = pB1Val - pB0Val;
                    float tb = spanB > 0.0001f ? Mathf.Clamp01((u - pB0Val) / spanB) : 0f;

                    int b0Vert = alignedB[b0Idx];
                    int b1Vert = alignedB[b1Idx];
                    Vector3 posB0 = l2w.MultiplyPoint3x4(allVerts[b0Vert]);
                    Vector3 posB1 = l2w.MultiplyPoint3x4(allVerts[b1Vert]);
                    Vector3 posB = Vector3.Lerp(posB0, posB1, tb);

                    Vector3 pInterp = Vector3.Lerp(posA, posB, t);

                    Vector3 localPos = w2l.MultiplyPoint3x4(pInterp);
                    int newVertIdx = allVerts.Count;
                    allVerts.Add(localPos);
                    interLoop.Add(newVertIdx);

                    float alphaA = Mathf.Lerp(allColors[a0Vert].a, allColors[a1Vert].a, ta);
                    float alphaB = Mathf.Lerp(allColors[b0Vert].a, allColors[b1Vert].a, tb);
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Lerp(alphaA, alphaB, t));

                    GetSurfaceBiomeWeights(b0Vert, out float s1_0, out _);
                    GetSurfaceBiomeWeights(b1Vert, out float s1_1, out _);
                    float curSurfW1 = Mathf.Lerp(s1_0, s1_1, tb);

                    BuildBridgeBiomeBlend(blendT, curSurfW1, out Color32 bridgeColour, out float bridgeWeight0, out float bridgeWeight1);
                    bridgeColour.a = alpha;
                    allColors.Add(bridgeColour);

                    Vector2 uv0A = Vector2.Lerp(allUV0[a0Vert], allUV0[a1Vert], ta);
                    Vector2 uv0B = Vector2.Lerp(allUV0[b0Vert], allUV0[b1Vert], tb);
                    allUV0.Add(Vector2.Lerp(uv0A, uv0B, t));

                    float uv2YA = Mathf.Lerp(allUV2[a0Vert].y, allUV2[a1Vert].y, ta);
                    float uv2YB = Mathf.Lerp(allUV2[b0Vert].y, allUV2[b1Vert].y, tb);
                    float uv2Y = uv2YA < -50f && uv2YB < -50f ? -99f : uv2YA < -50f ? uv2YB : uv2YB < -50f ? uv2YA : Mathf.Lerp(uv2YA, uv2YB, t);
                    float uv2ZA = Mathf.Lerp(allUV2[a0Vert].z, allUV2[a1Vert].z, ta);
                    float uv2ZB = Mathf.Lerp(allUV2[b0Vert].z, allUV2[b1Vert].z, tb);
                    float uv2Z = Mathf.Lerp(uv2ZA, uv2ZB, t);

                    allUV2.Add(new Vector4(bridgeWeight0, uv2Y, uv2Z, bridgeWeight1));

                    Vector4 uv3A = Vector4.Lerp(allUV3[a0Vert], allUV3[a1Vert], ta);
                    Vector4 uv3B = Vector4.Lerp(allUV3[b0Vert], allUV3[b1Vert], tb);
                    allUV3.Add(Vector4.Lerp(uv3A, uv3B, t));
                }

                ringLoops.Add(interLoop);
            }

            List<int> newTris = new(mesh.triangles);

            List<int> finalMouthLoop;
            if (duplicateCapB)
            {
                finalMouthLoop = new(countB);
                for (int k = 0; k < countB; k++)
                {
                    int origB = alignedB[k];
                    int dupB = allVerts.Count;
                    allVerts.Add(allVerts[origB]);

                    GetSurfaceBiomeWeights(origB, out float curSurfW1, out _);
                    BuildBridgeBiomeBlend(1f, curSurfW1, out Color32 mouthColour, out float mouthWeight0, out float mouthWeight1);
                    mouthColour.a = allColors[origB].a;
                    allColors.Add(mouthColour);

                    allUV0.Add(allUV0[origB]);
                    float uv2Y = allUV2[origB].y < -50f ? -99f : allUV2[origB].y;
                    allUV2.Add(new Vector4(mouthWeight0, uv2Y, allUV2[origB].z, mouthWeight1));
                    allUV3.Add(allUV3[origB]);
                    finalMouthLoop.Add(dupB);
                }
            }
            else
            {
                finalMouthLoop = alignedB;
                for (int k = 0; k < countB; k++)
                {
                    int origB = alignedB[k];
                    GetSurfaceBiomeWeights(origB, out float curSurfW1, out _);
                    BuildBridgeBiomeBlend(1f, curSurfW1, out Color32 mouthColour, out float mouthWeight0, out float mouthWeight1);
                    mouthColour.a = allColors[origB].a;
                    allColors[origB] = mouthColour;
                    float uv2Y = allUV2[origB].y < -50f ? -99f : allUV2[origB].y;
                    allUV2[origB] = new Vector4(mouthWeight0, uv2Y, allUV2[origB].z, mouthWeight1);
                }
            }

            ringLoops.Add(finalMouthLoop);

            int bridgeStartIdx = newTris.Count;
            for (int r = 0; r < ringLoops.Count - 1; r++)
            {
                List<int> rA = ringLoops[r];
                List<int> rB = ringLoops[r + 1];
                int cA = rA.Count;
                int cB = rB.Count;

                if (cA == cB)
                {
                    for (int i = 0; i < cA; i++)
                    {
                        int next = (i + 1) % cA;
                        int i0 = rA[i];
                        int i1 = rA[next];
                        int j0 = rB[i];
                        int j1 = rB[next];

                        newTris.Add(i0); newTris.Add(j0); newTris.Add(i1);
                        newTris.Add(i1); newTris.Add(j0); newTris.Add(j1);
                    }
                }
                else
                {
                    int ia = 0;
                    int ib = 0;
                    int safety = 0;
                    int maxSteps = ((cA + cB) * 2) + 16;
                    while (safety++ < maxSteps)
                    {
                        int nextA = (ia + 1) % cA;
                        int nextB = (ib + 1) % cB;

                        int idxA0 = rA[ia];
                        int idxA1 = rA[nextA];
                        int idxB0 = rB[ib];
                        int idxB1 = rB[nextB];

                        if (ia == cA - 1 && ib == cB - 1)
                        {
                            int idxStartA = rA[0];
                            int idxStartB = rB[0];

                            newTris.Add(idxA0); newTris.Add(idxB0); newTris.Add(idxStartA);
                            newTris.Add(idxStartA); newTris.Add(idxB0); newTris.Add(idxStartB);
                            break;
                        }
                        bool advanceA;
                        if (ia == cA - 1)
                        {
                            advanceA = false;
                        }
                        else if (ib == cB - 1)
                        {
                            advanceA = true;
                        }
                        else
                        {
                            Vector3 pA0 = l2w.MultiplyPoint3x4(allVerts[idxA0]);
                            Vector3 pA1 = l2w.MultiplyPoint3x4(allVerts[idxA1]);
                            Vector3 pB0 = l2w.MultiplyPoint3x4(allVerts[idxB0]);
                            Vector3 pB1 = l2w.MultiplyPoint3x4(allVerts[idxB1]);
                            float diagA = (pA1 - pB0).sqrMagnitude;
                            float diagB = (pA0 - pB1).sqrMagnitude;
                            advanceA = diagA <= diagB;
                        }

                        if (advanceA)
                        {
                            newTris.Add(idxA0); newTris.Add(idxB0); newTris.Add(idxA1);
                            ia = nextA;
                        }
                        else
                        {
                            newTris.Add(idxA0); newTris.Add(idxB0); newTris.Add(idxB1);
                            ib = nextB;
                        }
                    }
                }
            }

            Vector3 segDir = centroidB - centroidA;
            float segLenSqr = segDir.sqrMagnitude;
            float totalRadialDot = 0f;

            for (int i = bridgeStartIdx; i < newTris.Count; i += 3)
            {
                int a = newTris[i], b = newTris[i + 1], c = newTris[i + 2];
                Vector3 pA = l2w.MultiplyPoint3x4(allVerts[a]);
                Vector3 pB = l2w.MultiplyPoint3x4(allVerts[b]);
                Vector3 pC = l2w.MultiplyPoint3x4(allVerts[c]);

                Vector3 triCenter = (pA + pB + pC) / 3f;
                float t = segLenSqr > 0.0001f ? Mathf.Clamp01(Vector3.Dot(triCenter - centroidA, segDir) / segLenSqr) : 0f;
                Vector3 axisPoint = Vector3.Lerp(centroidA, centroidB, t);
                Vector3 radial = (triCenter - axisPoint).normalized;

                Vector3 norm = Vector3.Cross(pB - pA, pC - pA).normalized;
                totalRadialDot += Vector3.Dot(norm, radial);
            }
            if (outwardFacing ? totalRadialDot < 0f : totalRadialDot > 0f)
            {
                for (int i = bridgeStartIdx; i < newTris.Count; i += 3)
                {
                    (newTris[i + 2], newTris[i + 1]) = (newTris[i + 1], newTris[i + 2]);
                }
            }
            if (outwardFacing)
            {
                for (int i = 0; i < rawColors.Length && i < originalUV2.Length; i++)
                {
                    allColors[i] = rawColors[i];
                    allUV2[i] = originalUV2[i];
                }
            }
            mesh.SetVertices(allVerts);
            mesh.colors32 = allColors.ToArray();
            mesh.SetUVs(0, allUV0);
            mesh.SetUVs(2, allUV2);
            mesh.SetUVs(3, allUV3);
            mesh.triangles = newTris.ToArray();
        }

        private struct BreakthroughRimEntry
        {
            public Vector3 worldPos;
            public Vector3 worldNorm;
            public DPT_GroundBrushUtility.TerrainTileContext srcTile;
            public int vertIdx;

            public BreakthroughRimEntry(Vector3 pos, Vector3 norm, DPT_GroundBrushUtility.TerrainTileContext tile, int idx)
            {
                worldPos = pos;
                worldNorm = norm;
                srcTile = tile;
                vertIdx = idx;
            }
        }

        private static List<BreakthroughRimEntry> AssembleCompositeRimLoop(
            List<List<BreakthroughRimEntry>> tileRimLoops)
        {
            if (tileRimLoops == null || tileRimLoops.Count == 0)
            {
                return new List<BreakthroughRimEntry>();
            }

            if (tileRimLoops.Count == 1)
            {
                List<BreakthroughRimEntry> single = new(tileRimLoops[0]);
                if (single.Count > 1 && (single[0].worldPos - single[^1].worldPos).sqrMagnitude < 0.0001f)
                {
                    single.RemoveAt(single.Count - 1);
                }
                return single;
            }
            List<List<BreakthroughRimEntry>> chains = new();
            for (int i = 0; i < tileRimLoops.Count; i++)
            {
                List<BreakthroughRimEntry> chain = new(tileRimLoops[i]);
                if (chain.Count > 1 && (chain[0].worldPos - chain[^1].worldPos).sqrMagnitude < 0.0001f)
                {
                    chain.RemoveAt(chain.Count - 1);
                }
                if (chain.Count > 0)
                {
                    chains.Add(chain);
                }
            }

            if (chains.Count == 0)
            {
                return new List<BreakthroughRimEntry>();
            }

            List<BreakthroughRimEntry> composite = new(chains[0]);
            chains.RemoveAt(0);

            const float seamWeldTolSqr = 0.09f;

            while (chains.Count > 0)
            {
                Vector3 currentTail = composite[^1].worldPos;
                int bestIdx = -1;
                bool reverseBest = false;
                float bestDistSqr = float.MaxValue;

                for (int c = 0; c < chains.Count; c++)
                {
                    List<BreakthroughRimEntry> ch = chains[c];
                    float dStart = (ch[0].worldPos - currentTail).sqrMagnitude;
                    if (dStart < bestDistSqr)
                    {
                        bestDistSqr = dStart;
                        bestIdx = c;
                        reverseBest = false;
                    }

                    float dEnd = (ch[^1].worldPos - currentTail).sqrMagnitude;
                    if (dEnd < bestDistSqr)
                    {
                        bestDistSqr = dEnd;
                        bestIdx = c;
                        reverseBest = true;
                    }
                }

                if (bestIdx < 0)
                {
                    break;
                }

                List<BreakthroughRimEntry> nextChain = chains[bestIdx];
                chains.RemoveAt(bestIdx);

                if (reverseBest)
                {
                    nextChain.Reverse();
                }
                int startK = (nextChain[0].worldPos - currentTail).sqrMagnitude < seamWeldTolSqr ? 1 : 0;
                for (int k = startK; k < nextChain.Count; k++)
                {
                    composite.Add(nextChain[k]);
                }
            }
            if (composite.Count > 1 && (composite[^1].worldPos - composite[0].worldPos).sqrMagnitude < seamWeldTolSqr)
            {
                composite.RemoveAt(composite.Count - 1);
            }

            return composite;
        }

        private static bool TryExecuteCrossTileBreakthrough(
            DPT_GroundBrushUtility.TerrainTileContext headTile,
            List<DPT_GroundBrushUtility.TerrainTileContext> exitTiles,
            Vector3 worldCenter,
            Vector3 exitPoint,
            float holeRadius,
            GroundBrushSettings settings)
        {
            if (headTile.mesh == null || exitTiles == null || exitTiles.Count == 0)
            {
                return false;
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> validExitTiles = new(exitTiles.Count);
            for (int i = 0; i < exitTiles.Count; i++)
            {
                if (exitTiles[i].mesh != null && exitTiles[i].gameObject != headTile.gameObject && !validExitTiles.Contains(exitTiles[i]))
                {
                    validExitTiles.Add(exitTiles[i]);
                }
            }

            if (validExitTiles.Count == 0)
            {
                return false;
            }

            const string breakthroughUndoLabel = "Carve Subterranean Cave Breakthrough";
            DPT_UndoUtility.RecordTileUndo(headTile, breakthroughUndoLabel);
            DPT_UndoUtility.RecordTilesUndo(validExitTiles, breakthroughUndoLabel);
            string seamLedgerFolder = DPT_TileSeamLedger.GetTerrainFolderForTile(headTile.gameObject);

            static (int[] tris, Vector3[] verts) GetMeshState(Mesh m)
            {
                return (m.triangles, m.vertices);
            }

            static (Vector3[] verts, Vector3[] norms) GetExitGeometry(Mesh m)
            {
                return (m.vertices, m.normals);
            }

            List<(DPT_GroundBrushUtility.TerrainTileContext ctx, int[] tris, Vector3[] verts)> savedStates = new();
            for (int i = 0; i < validExitTiles.Count; i++)
            {
                Mesh m = validExitTiles[i].mesh;
                (int[] tris, Vector3[] verts) = GetMeshState(m);
                savedStates.Add((validExitTiles[i], tris, verts));
            }

            Mesh headMesh = headTile.mesh;
            Transform headTrans = headTile.transform;
            int[] savedHeadTris = headMesh.triangles;
            Vector3[] savedHeadVerts = headMesh.vertices;

            void RollbackAll()
            {
                headMesh.SetVertices(savedHeadVerts);
                headMesh.SetTriangles(savedHeadTris, 0);
                for (int i = 0; i < savedStates.Count; i++)
                {
                    savedStates[i].ctx.mesh.SetVertices(savedStates[i].verts);
                    savedStates[i].ctx.mesh.SetTriangles(savedStates[i].tris, 0);
                }
            }

            List<List<BreakthroughRimEntry>> tileRimLoops = new();
            bool anyHolePunched = false;

            for (int i = 0; i < validExitTiles.Count; i++)
            {
                DPT_GroundBrushUtility.TerrainTileContext exitCtx = validExitTiles[i];
                Mesh exitMesh = exitCtx.mesh;
                Transform exitTrans = exitCtx.transform;
                if (exitMesh == null || exitTrans == null)
                {
                    continue;
                }

                List<int> loop = PunchHoleInMesh(exitMesh, exitPoint, holeRadius, exitTrans, protectPermanentBorders: true);
                if (loop != null && loop.Count >= 3)
                {
                    anyHolePunched = true;
                    Matrix4x4 l2w = exitTrans.localToWorldMatrix;
                    (Vector3[] verts, Vector3[] norms) = GetExitGeometry(exitMesh);
                    List<BreakthroughRimEntry> tileLoop = new(loop.Count);
                    for (int k = 0; k < loop.Count; k++)
                    {
                        int vi = loop[k];
                        Vector3 wp = l2w.MultiplyPoint3x4(verts[vi]);
                        Vector3 wn = (norms != null && vi < norms.Length) ? l2w.MultiplyVector(norms[vi]).normalized : Vector3.up;
                        tileLoop.Add(new BreakthroughRimEntry(wp, wn, exitCtx, vi));
                    }
                    tileRimLoops.Add(tileLoop);
                    validExitTiles = new() { exitCtx };
                    break;
                }
            }
            if (!anyHolePunched || tileRimLoops.Count == 0)
            {
                RollbackAll();
                return false;
            }

            List<int> headLoop = PunchHoleInMesh(headMesh, worldCenter, holeRadius, headTrans, protectPermanentBorders: true);
            if (headLoop == null || headLoop.Count < 3)
            {
                headLoop = ExtractBoundaryLoop(headMesh, worldCenter, holeRadius * 1.25f, headTrans);
            }
            if (headLoop == null || headLoop.Count < 3)
            {
                headLoop = PunchHoleInMesh(headMesh, worldCenter, holeRadius * 1.35f, headTrans, protectPermanentBorders: true);
            }
            if (headLoop == null || headLoop.Count < 3)
            {
                headLoop = ExtractBoundaryLoop(headMesh, worldCenter, holeRadius * 1.6f, headTrans);
            }
            if (headLoop == null || headLoop.Count < 3)
            {
                RollbackAll();
                return false;
            }
            HashSet<int> permanentHeadBorder = DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(headTile.gameObject, headMesh);
            if (headLoop.Exists(permanentHeadBorder.Contains))
            {
                RollbackAll();
                return false;
            }
            List<BreakthroughRimEntry> uniqueRim = AssembleCompositeRimLoop(tileRimLoops);

            if (uniqueRim.Count < 3)
            {
                RollbackAll();
                return false;
            }
            Matrix4x4 headW2L = headTrans.worldToLocalMatrix;
            List<Vector3> newHeadVerts = new(headMesh.vertices);
            Color32[] headColors = headMesh.colors32;
            List<Color32> newHeadColors = (headColors != null && headColors.Length == newHeadVerts.Count)
                ? new List<Color32>(headColors)
                : new List<Color32>();
            List<Vector4> newHeadUV2 = new(); headMesh.GetUVs(2, newHeadUV2);
            List<Vector4> newHeadUV3 = new(); headMesh.GetUVs(3, newHeadUV3);
            Vector2[] headUV0 = headMesh.uv;
            List<Vector2> newHeadUV0 = (headUV0 != null && headUV0.Length == newHeadVerts.Count)
                ? new List<Vector2>(headUV0)
                : new List<Vector2>();
            if (newHeadColors.Count != newHeadVerts.Count)
            {
                newHeadColors = new List<Color32>(newHeadVerts.Count);
                for (int k = 0; k < newHeadVerts.Count; k++)
                {
                    newHeadColors.Add(new Color32(255, 255, 255, 255));
                }
            }
            if (newHeadUV2.Count != newHeadVerts.Count)
            {
                newHeadUV2 = new List<Vector4>(newHeadVerts.Count);
                for (int k = 0; k < newHeadVerts.Count; k++)
                {
                    newHeadUV2.Add(new Vector4(1f, -99f, 0f, 0f));
                }
            }
            if (newHeadUV3.Count != newHeadVerts.Count)
            {
                newHeadUV3 = new List<Vector4>(newHeadVerts.Count);
                for (int k = 0; k < newHeadVerts.Count; k++)
                {
                    newHeadUV3.Add(Vector4.zero);
                }
            }
            if (newHeadUV0.Count != newHeadVerts.Count)
            {
                newHeadUV0 = new List<Vector2>(newHeadVerts.Count);
                for (int k = 0; k < newHeadVerts.Count; k++)
                {
                    newHeadUV0.Add(Vector2.zero);
                }
            }

            int refIdx = headLoop[0];
            Color32 refColor = (newHeadColors.Count > refIdx) ? newHeadColors[refIdx] : new Color32(255, 255, 255, 255);
            Vector4 refUV2 = (newHeadUV2.Count > refIdx) ? newHeadUV2[refIdx] : new Vector4(1f, -99f, 0f, 0f);
            Vector4 refUV3 = (newHeadUV3.Count > refIdx) ? newHeadUV3[refIdx] : Vector4.zero;
            Vector2 refUV0 = (newHeadUV0.Count > refIdx) ? newHeadUV0[refIdx] : Vector2.zero;
            _ = newHeadVerts.Count;
            static (Color32[] colors, Vector2[] uvs) GetExitColorsAndUV0(Mesh m)
            {
                return (m.colors32, m.uv);
            }

            Dictionary<Mesh, (Color32[] colors, List<Vector4> uv2, List<Vector4> uv3, Vector2[] uv0)> exitTileCache = new();

            List<int> headMouthLoop = new(uniqueRim.Count);
            for (int i = 0; i < uniqueRim.Count; i++)
            {
                BreakthroughRimEntry entry = uniqueRim[i];
                if (entry.srcTile.gameObject == headTile.gameObject)
                {
                    headMouthLoop.Add(entry.vertIdx);
                }
                else
                {
                    Vector3 localP = headW2L.MultiplyPoint3x4(entry.worldPos);
                    int newIdx = newHeadVerts.Count;
                    newHeadVerts.Add(localP);
                    headMouthLoop.Add(newIdx);

                    Mesh exM = entry.srcTile.mesh;
                    Color32[] exColors = null;
                    List<Vector4> exUV2 = null;
                    List<Vector4> exUV3 = null;
                    Vector2[] exUV0 = null;

                    if (exM != null)
                    {
                        if (!exitTileCache.TryGetValue(exM, out (Color32[] colors, List<Vector4> uv2, List<Vector4> uv3, Vector2[] uv0) cachedData))
                        {
                            List<Vector4> u2 = new();
                            List<Vector4> u3 = new();
                            exM.GetUVs(2, u2);
                            exM.GetUVs(3, u3);

                            (Color32[] cols, Vector2[] u0) = GetExitColorsAndUV0(exM);
                            cachedData = (cols, u2, u3, u0);
                            exitTileCache[exM] = cachedData;
                        }

                        exColors = cachedData.colors;
                        exUV2 = cachedData.uv2;
                        exUV3 = cachedData.uv3;
                        exUV0 = cachedData.uv0;
                    }

                    Color32 mouthCol = (exColors != null && entry.vertIdx < exColors.Length) ? exColors[entry.vertIdx] : refColor;
                    Vector4 mouthUV2 = (exUV2 != null && exUV2.Count > entry.vertIdx) ? exUV2[entry.vertIdx] : refUV2;
                    Vector4 mouthUV3 = (exUV3 != null && exUV3.Count > entry.vertIdx) ? exUV3[entry.vertIdx] : refUV3;
                    Vector2 mouthUV0 = (exUV0 != null && entry.vertIdx < exUV0.Length) ? exUV0[entry.vertIdx] : refUV0;

                    newHeadColors.Add(mouthCol);
                    newHeadUV2.Add(mouthUV2);
                    newHeadUV3.Add(mouthUV3);
                    newHeadUV0.Add(mouthUV0);
                }
            }

            headMesh.SetVertices(newHeadVerts);
            headMesh.colors32 = newHeadColors.ToArray();
            headMesh.SetUVs(2, newHeadUV2);
            headMesh.SetUVs(3, newHeadUV3);
            headMesh.uv = newHeadUV0.ToArray();
            BridgeBoundaryLoops(headMesh, headLoop, headMouthLoop, headTrans, duplicateCapB: false, maxEdgeLength: settings != null ? settings.maxEdgeLength : 0f, preserveWallBiomes: true);
            foreach (DPT_GroundBrushUtility.TerrainTileContext exit in validExitTiles)
            {
                DPT_TileSeamLedger.RegisterFeatureConnection(
                    headTile.gameObject, exit.gameObject, uniqueRim.ConvertAll(e => e.worldPos));
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> relaxTiles = new(validExitTiles)
            {
                headTile
            };
            Vector3 tunnelAxis = exitPoint - worldCenter;
            tunnelAxis = tunnelAxis.sqrMagnitude > 0.0001f ? tunnelAxis.normalized : Vector3.forward;
            RelaxTunnelMouthAfterWeld(exitPoint, tunnelAxis, holeRadius, relaxTiles, settings);

            headMesh.RecalculateBounds();
            FinalizeMeshTopology(headMesh, headTrans, settings == null || settings.isSmoothShaded);
            DPT_SurfaceMathUtility.ApplyTriplanarTangents(headMesh);
            EditorUtility.SetDirty(headMesh);
            headMesh.UploadMeshData(false);
            if (headTile.collider != null)
            {
                headTile.collider.sharedMesh = headMesh;
            }

            for (int i = 0; i < validExitTiles.Count; i++)
            {
                Mesh em = validExitTiles[i].mesh;
                Transform et = validExitTiles[i].transform;
                if (em == null || et == null)
                {
                    continue;
                }

                em.RecalculateBounds();
                FinalizeMeshTopology(em, et, settings == null || settings.isSmoothShaded);
                DPT_SurfaceMathUtility.ApplyTriplanarTangents(em);
                EditorUtility.SetDirty(em);
                em.UploadMeshData(false);
                if (validExitTiles[i].collider != null)
                {
                    validExitTiles[i].collider.sharedMesh = em;
                }
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> allSyncTiles = new(validExitTiles)
            {
                headTile
            };

            DPT_TileSeamLedger.SynchronizeSeams(
                allSyncTiles,
                settings == null || settings.isSmoothShaded,
                exitPoint,
                holeRadius * 3.5f,
                updateColliders: true,
                uploadMeshData: true);

            if (!string.IsNullOrEmpty(seamLedgerFolder))
            {
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(seamLedgerFolder);
            }

            //Debug.Log($"[Vertex3DTerrain] Tunnel breakthrough from {headTile.gameObject.name} punched surface at {exitPoint} across {validExitTiles.Count} tile(s) with {uniqueRim.Count} mouth seam vertices");
            return true;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, (int vertCount, int triCount, HashSet<int> perimeter, HashSet<int> tunnelMouths)> _categorizedBoundaryCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> s_BoundaryCheckVerts = new();

        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterBoundaryCacheCleanup()
        {
            EditorApplication.hierarchyChanged -= HandleBoundaryHierarchyChanged;
            EditorApplication.hierarchyChanged += HandleBoundaryHierarchyChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleBoundarySceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += HandleBoundarySceneClosing;
            EditorApplication.playModeStateChanged -= HandleBoundaryPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleBoundaryPlayModeChanged;
        }

        private static void HandleBoundaryPlayModeChanged(PlayModeStateChange change)
        {
            ResetCarveCooldowns();
            ClearBoundaryCategoryCache(null);
            s_BoundaryCheckVerts.Clear();
        }

        private static void HandleBoundaryHierarchyChanged()
        {
            PruneDeadBoundaryCache();
        }

        private static void HandleBoundarySceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            ClearBoundaryCategoryCache(null);
        }

        public static void PruneDeadBoundaryCache()
        {
            if (_categorizedBoundaryCache.Count == 0)
            {
                return;
            }

            List<Mesh> dead = null;
            foreach (Mesh m in _categorizedBoundaryCache.Keys)
            {
                if (m == null)
                {
                    dead ??= new List<Mesh>();
                    dead.Add(m);
                }
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    _ = _categorizedBoundaryCache.Remove(dead[i]);
                }
            }
        }

        public static void ClearBoundaryCategoryCache(Mesh mesh = null)
        {
            if (mesh == null)
            {
                _categorizedBoundaryCache.Clear();
            }
            else
            {
                _ = _categorizedBoundaryCache.Remove(mesh);
            }
            DPT_GroundBrushUtility.ClearMeshTopologyCache(mesh);
        }

        public static (HashSet<int> perimeterVerts, HashSet<int> tunnelMouthVerts) CategorizeBoundaryVertices(
              Mesh mesh, List<TileSeam> seams, GameObject tileGo)
        {
            if (mesh == null)
            {
                return (new HashSet<int>(), new HashSet<int>());
            }
            if (tileGo != null && DPT_SurfaceTileManager.IsIslandTile(tileGo))
            {
                return (new HashSet<int>(), new HashSet<int>());
            }

            int vCount = mesh.vertexCount;
            int tCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) : 0;
            if (_categorizedBoundaryCache.TryGetValue(mesh, out (int vertCount, int triCount, HashSet<int> perimeter, HashSet<int> tunnelMouths) cached) &&
                cached.vertCount == vCount && cached.triCount == tCount)
            {
                return (cached.perimeter, cached.tunnelMouths);
            }

            HashSet<int> perimeter = new();
            HashSet<int> tunnelMouths = new();

            HashSet<int> knownTunnelVerts = new();
            if (seams != null && tileGo != null)
            {
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam sm = seams[s];
                    if (sm == null || sm.featureNodes == null || sm.featureNodes.Count == 0)
                    {
                        continue;
                    }
                    bool isA = sm.tileAGo == tileGo;
                    bool isB = sm.tileBGo == tileGo;
                    if (!isA && !isB)
                    {
                        continue;
                    }
                    for (int n = 0; n < sm.featureNodes.Count; n++)
                    {
                        List<int> idxs = isA ? sm.featureNodes[n].vertIndicesA : sm.featureNodes[n].vertIndicesB;
                        if (idxs != null)
                        {
                            for (int i = 0; i < idxs.Count; i++)
                            {
                                _ = knownTunnelVerts.Add(idxs[i]);
                            }
                        }
                    }
                }
            }

            foreach (int tv in knownTunnelVerts)
            {
                _ = tunnelMouths.Add(tv);
            }
            if (seams != null && tileGo != null)
            {
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam sm = seams[s];
                    if (sm == null || sm.nodes == null)
                    {
                        continue;
                    }

                    bool isA = sm.tileAGo == tileGo || (sm.tileAGo == null && sm.tileAName == tileGo.name);
                    bool isB = sm.tileBGo == tileGo || (sm.tileBGo == null && sm.tileBName == tileGo.name);
                    if (isA == isB)
                    {
                        continue;
                    }

                    for (int n = 0; n < sm.nodes.Count; n++)
                    {
                        List<int> idxs = isA ? sm.nodes[n].vertIndicesA : sm.nodes[n].vertIndicesB;
                        if (idxs == null)
                        {
                            continue;
                        }

                        for (int i = 0; i < idxs.Count; i++)
                        {
                            int vi = idxs[i];
                            if (vi >= 0 && vi < mesh.vertexCount && !knownTunnelVerts.Contains(vi))
                            {
                                _ = perimeter.Add(vi);
                            }
                        }
                    }
                }
            }

            if (tileGo != null && DPT_SurfaceTileManager.IsPlanetoidTile(tileGo))
            {
                _categorizedBoundaryCache[mesh] = (vCount, tCount, perimeter, tunnelMouths);
                return (perimeter, tunnelMouths);
            }

            (float nomW, float nomL, int res) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            int edgeResolution = DPT_SurfaceTileManager.GetBoundaryResolution(mesh, res);
            Vector3[] verts = mesh.vertices;
            TileEdge[] edges = { TileEdge.North_PosZ, TileEdge.South_NegZ, TileEdge.East_PosX, TileEdge.West_NegX };

            List<int>[][] allEdgeNodes = DPT_CanonicalTileTopology.GetAllEdgeNodeVertexIndices(mesh, verts, edgeResolution, nomW, nomL);

            for (int e = 0; e < edges.Length; e++)
            {
                List<int>[] edgeNodes = allEdgeNodes[(int)edges[e]];
                if (edgeNodes == null)
                {
                    continue;
                }

                for (int k = 0; k < edgeNodes.Length; k++)
                {
                    List<int> list = edgeNodes[k];
                    if (list == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < list.Count; i++)
                    {
                        int vi = list[i];
                        if (!knownTunnelVerts.Contains(vi))
                        {
                            _ = perimeter.Add(vi);
                        }
                    }
                }
            }

            _categorizedBoundaryCache[mesh] = (vCount, tCount, perimeter, tunnelMouths);
            return (perimeter, tunnelMouths);
        }

        public static void RelaxTunnelMouthAfterWeld(
            Vector3 worldCenter,
            Vector3 surfaceNormal,
            float tunnelRadius,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            GroundBrushSettings settings)
        {
            if (tiles == null || tiles.Count == 0 || settings == null || tunnelRadius <= 0.001f)
            {
                return;
            }
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].mesh == null)
                {
                    continue;
                }

                ClearBoundaryCategoryCache(tiles[i].mesh);
                DPT_GroundBrushUtility.ClearMeshTopologyCache(tiles[i].mesh);
            }

            float savedRadius = settings.radius;
            float savedStrength = settings.strength;
            BrushFalloffMode savedFalloff = settings.falloffMode;

            try
            {
                settings.radius = Mathf.Max(0.1f, tunnelRadius * 1.35f);
                settings.strength = 0.22f;
                settings.falloffMode = BrushFalloffMode.Smooth;

                Vector3 relaxNormal = surfaceNormal.sqrMagnitude > 0.0001f
                    ? surfaceNormal.normalized
                    : Vector3.up;

                ApplySmoothStrokeMultiTileInternal(
                    worldCenter,
                    relaxNormal,
                    tiles,
                    settings,
                    allowSubdivision: false,
                    recordUndo: false,
                    protectPermanentBorders: true);
            }
            finally
            {
                settings.radius = savedRadius;
                settings.strength = savedStrength;
                settings.falloffMode = savedFalloff;
            }
        }

        public static void ApplySmoothStrokeMultiTile(
            Vector3 worldCenter,
            Vector3 hitNormal,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            GroundBrushSettings settings,
            bool allowSubdivision = true)
        {
            ApplySmoothStrokeMultiTileInternal(
                worldCenter,
                hitNormal,
                tiles,
                settings,
                allowSubdivision,
                recordUndo: true);
        }

        private static void IncludeEditableSeamPartnersForSmooth(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 worldCenter,
            float radius)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allActiveTiles =
                DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (allActiveTiles == null || allActiveTiles.Count == 0)
            {
                return;
            }

            HashSet<GameObject> present = new();
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].gameObject != null)
                {
                    _ = present.Add(tiles[i].gameObject);
                }
            }

            float reachSqr = (radius + 0.002f) * (radius + 0.002f);
            for (int t = 0; t < tiles.Count; t++)
            {
                GameObject tileGo = tiles[t].gameObject;
                if (tileGo == null)
                {
                    continue;
                }

                List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(tileGo);
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    if (seam == null)
                    {
                        continue;
                    }

                    bool touchesBrush = false;
                    void CheckNodes(List<SeamNode> nodes)
                    {
                        if (nodes == null || touchesBrush)
                        {
                            return;
                        }

                        bool isA = seam.tileAGo == tileGo;
                        foreach (SeamNode node in nodes)
                        {
                            if ((tiles[t].transform.TransformPoint(isA ? node.localPosA : node.localPosB) - worldCenter).sqrMagnitude <= reachSqr)
                            { touchesBrush = true; break; }
                        }
                    }
                    CheckNodes(seam.nodes);
                    CheckNodes(seam.featureNodes);
                    if (!touchesBrush)
                    {
                        continue;
                    }

                    seam.EnsureGameObjectsLinked(allActiveTiles);
                    GameObject otherGo = seam.tileAGo == tileGo ? seam.tileBGo : seam.tileAGo;
                    if (otherGo == null || present.Contains(otherGo) ||
                        !DPT_Vertex3DTerrainUI.IsTileActive(otherGo) ||
                        !DPT_Vertex3DTerrainUI.IsTileSculptable(otherGo))
                    {
                        continue;
                    }

                    int partnerIndex = allActiveTiles.FindIndex(ctx => ctx.gameObject == otherGo);
                    if (partnerIndex >= 0)
                    {
                        tiles.Add(allActiveTiles[partnerIndex]);
                        _ = present.Add(otherGo);
                    }
                    else if (otherGo.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                    {
                        _ = otherGo.TryGetComponent(out MeshCollider mc);
                        tiles.Add(new DPT_GroundBrushUtility.TerrainTileContext
                        {
                            gameObject = otherGo,
                            transform = otherGo.transform,
                            meshFilter = mf,
                            mesh = mf.sharedMesh,
                            collider = mc
                        });
                        _ = present.Add(otherGo);
                    }
                }
            }
        }

        private static void ApplySmoothStrokeMultiTileInternal(
            Vector3 worldCenter,
            Vector3 hitNormal,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            GroundBrushSettings settings,
            bool allowSubdivision,
            bool recordUndo,
            bool protectPermanentBorders = false)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTileSculptable(t.gameObject));
            if (tiles.Count == 0)
            {
                return;
            }
            IncludeEditableSeamPartnersForSmooth(tiles, worldCenter, settings.radius);

            HashSet<int>[] lockedInactiveSeamVerts = BuildLockedInactiveSeamVertexSets(tiles);
            HashSet<int>[] editingLocks = DPT_EditingMaskUtility.GeometryLocks(tiles);
            if (editingLocks != null)
                for (int t = 0; t < tiles.Count; t++) { lockedInactiveSeamVerts[t] ??= new(); lockedInactiveSeamVerts[t].UnionWith(editingLocks[t]); }
            if (protectPermanentBorders)
            {
                for (int t = 0; t < tiles.Count; t++)
                {
                    lockedInactiveSeamVerts[t] ??= new();
                    lockedInactiveSeamVerts[t].UnionWith(
                        DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(tiles[t].gameObject, tiles[t].mesh));
                }
            }

            if (recordUndo)
            {
                DPT_UndoUtility.RecordTilesUndo(tiles, "Smooth Surface Geometry");
            }

            Vector3 worldNormal = hitNormal;
            float radius = settings.radius;
            float sqrRad = radius * radius;
            float normalizedSmoothStrength = Mathf.Min(settings.strength, 1.0f);
            float extraSmoothStrength = Mathf.Max(0f, settings.strength - 1.0f);
            float smoothStrength = Mathf.Clamp01((normalizedSmoothStrength * 0.8f) + 0.15f);
            float[] tileHalfW = new float[tiles.Count];
            float[] tileHalfL = new float[tiles.Count];
            HashSet<int>[] tileBoundarySets = new HashSet<int>[tiles.Count];
            Matrix4x4[] tileL2W = new Matrix4x4[tiles.Count];
            Matrix4x4[] tileW2L = new Matrix4x4[tiles.Count];
            bool[] tileIsPlanar = new bool[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                tileIsPlanar[t] = !DPT_SurfaceTileManager.IsPlanetoidTile(tiles[t].gameObject) && !DPT_SurfaceTileManager.IsIslandTile(tiles[t].gameObject);
                tileL2W[t] = tiles[t].transform != null ? tiles[t].transform.localToWorldMatrix : Matrix4x4.identity;
                tileW2L[t] = tiles[t].transform != null ? tiles[t].transform.worldToLocalMatrix : Matrix4x4.identity;
                (float w, float l, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tiles[t].mesh);
                tileHalfW[t] = w * 0.5f;
                tileHalfL[t] = l * 0.5f;
                tileBoundarySets[t] = new HashSet<int>();
            }

            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(tiles);
            }
            List<TileSeam> sculptSeams = DPT_TileSeamLedger.GetSeamsForTiles(tiles);
            bool[,] tileHasNeighbor = DetectTileNeighbors(tiles, tileHalfW, sculptSeams);
            HashSet<int>[] tileTunnelMouthSets = new HashSet<int>[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh != null)
                {
                    (tileBoundarySets[t], tileTunnelMouthSets[t]) = CategorizeBoundaryVertices(
                        tiles[t].mesh, sculptSeams, tiles[t].gameObject);
                }
                else
                {
                    tileBoundarySets[t] = new HashSet<int>();
                    tileTunnelMouthSets[t] = new HashSet<int>();
                }
            }
            HashSet<int>[] lockedOpenBoundaryVerts = new HashSet<int>[tiles.Count];
            TileEdge[] smoothBoundaryEdges =
            {
                TileEdge.South_NegZ,
                TileEdge.North_PosZ,
                TileEdge.West_NegX,
                TileEdge.East_PosX
            };

            for (int t = 0; t < tiles.Count; t++)
            {
                lockedOpenBoundaryVerts[t] = new HashSet<int>();

                Mesh mesh = tiles[t].mesh;
                GameObject tileGo = tiles[t].gameObject;
                if (mesh == null || tileGo == null ||
                    !tileIsPlanar[t])
                {
                    continue;
                }
                float boundaryReach = (radius * 1.5f) + 4f;
                float boundaryReachSqr = boundaryReach * boundaryReach;
                DPT_BrushMeshCache.Data boundaryData = DPT_BrushMeshCache.Get(mesh, tiles[t].transform);
                // UNT0042: Use the existing brush cache, or read this tile once before checking its boundary vertices.
#pragma warning disable UNT0042
                IList<Vector3> boundaryVertices = boundaryData != null ? boundaryData.vertices : mesh.vertices;
#pragma warning restore UNT0042
                bool boundaryInReach = false;
                foreach (int vi in tileBoundarySets[t])
                {
                    if (vi >= 0 && vi < boundaryVertices.Count &&
                        (tileL2W[t].MultiplyPoint3x4(boundaryVertices[vi]) - worldCenter).sqrMagnitude <= boundaryReachSqr)
                    {
                        boundaryInReach = true;
                        break;
                    }
                }
                if (!boundaryInReach)
                {
                    foreach (TileSeam seam in sculptSeams)
                    {
                        bool isA = seam.tileAGo == tileGo;
                        bool isB = seam.tileBGo == tileGo;
                        if (!isA && !isB)
                        {
                            continue;
                        }

                        foreach (SeamNode node in seam.nodes)
                        {
                            Vector3 local = isA ? node.localPosA : node.localPosB;
                            if ((tileL2W[t].MultiplyPoint3x4(local) - worldCenter).sqrMagnitude <= boundaryReachSqr)
                            {
                                boundaryInReach = true;
                                break;
                            }
                        }
                        if (boundaryInReach)
                        {
                            break;
                        }
                    }
                }
                if (!boundaryInReach)
                {
                    continue;
                }

                Vector3[] meshVerts = boundaryData != null ? boundaryData.vertices.ToArray() : mesh.vertices;

                (float width, float length, int baseResolution) =
                    DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                int boundaryResolution =
                    DPT_SurfaceTileManager.GetBoundaryResolution(mesh, baseResolution);
                List<int>[][] allEdgeNodes = DPT_CanonicalTileTopology.GetAllEdgeNodeVertexIndices(
                    mesh, meshVerts, boundaryResolution, width, length);

                for (int e = 0; e < smoothBoundaryEdges.Length; e++)
                {
                    TileEdge edge = smoothBoundaryEdges[e];
                    if (tileHasNeighbor[t, (int)edge])
                    {
                        continue;
                    }

                    List<int>[] edgeNodes = allEdgeNodes[(int)edge];

                    if (edgeNodes == null)
                    {
                        continue;
                    }

                    for (int n = 0; n < edgeNodes.Length; n++)
                    {
                        List<int> indices = edgeNodes[n];
                        if (indices == null)
                        {
                            continue;
                        }

                        for (int i = 0; i < indices.Count; i++)
                        {
                            int vi = indices[i];
                            if (vi < 0 || vi >= mesh.vertexCount)
                            {
                                continue;
                            }

                            if (tileTunnelMouthSets[t] != null && tileTunnelMouthSets[t].Contains(vi))
                            {
                                continue;
                            }

                            _ = lockedOpenBoundaryVerts[t].Add(vi);
                        }
                    }
                }
            }

            List<List<Vector3>> tileVerts = new(tiles.Count);
            List<List<int>> tileTris = new(tiles.Count);
            DPT_BrushMeshCache.Data[] brushData = new DPT_BrushMeshCache.Data[tiles.Count];
            List<int>[] tileCandidates = new List<int>[tiles.Count];
            HashSet<int>[] changedVertices = new HashSet<int>[tiles.Count];
            List<List<(int tileIdx, int vertIdx)>> worldGroups = new();
            Dictionary<Vector3Int, int> spatialGrid = new(512);
            HashSet<int>[] tileInBrush = new HashSet<int>[tiles.Count];
            HashSet<int>[] tileNeeded = new HashSet<int>[tiles.Count];
            Vector3[] tileBrushCenter = new Vector3[tiles.Count];
            Vector3[] tileBrushReach = new Vector3[tiles.Count];
            HashSet<Vector3Int> brushKeys = new();
            HashSet<Vector3Int> neededKeys = new();

            Vector3Int SmoothPositionKey(Vector3 p)
            {
                return new(
                Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            }

            for (int t = 0; t < tiles.Count; t++)
            {
                Mesh m = tiles[t].mesh;
                if (m == null)
                {
                    tileVerts.Add(null);
                    tileTris.Add(null);
                    continue;
                }
                Matrix4x4 w2l = tileW2L[t];
                Vector3 localCenter = w2l.MultiplyPoint3x4(worldCenter);
                float paddedRadius = radius + 0.002f;
                Vector3 localReach = new(
                    new Vector3(w2l.m00, w2l.m01, w2l.m02).magnitude * paddedRadius,
                    new Vector3(w2l.m10, w2l.m11, w2l.m12).magnitude * paddedRadius,
                    new Vector3(w2l.m20, w2l.m21, w2l.m22).magnitude * paddedRadius);
                tileBrushCenter[t] = localCenter;
                tileBrushReach[t] = localReach;
                if (!m.bounds.Intersects(new Bounds(localCenter, localReach * 2f)))
                {
                    tileVerts.Add(null);
                    tileTris.Add(null);
                    continue;
                }

                DPT_BrushMeshCache.Data cached = DPT_BrushMeshCache.Get(m, tiles[t].transform);
                brushData[t] = cached;
                changedVertices[t] = new HashSet<int>();
                List<Vector3> verts = cached != null ? cached.vertices : new(m.vertexCount);
                List<int> tris = cached != null ? cached.triangles : new();
                if (cached == null) { m.GetVertices(verts); m.GetTriangles(tris, 0); }
                tileVerts.Add(verts);
                tileTris.Add(tris);
                HashSet<int> inBrush = new();
                tileInBrush[t] = inBrush;
                tileNeeded[t] = new HashSet<int>();
                List<int> candidates = cached != null ? cached.Query(new Bounds(localCenter, localReach * 2f)) : new List<int>();
                if (cached == null)
                {
                    for (int i = 0; i < verts.Count; i++)
                    {
                        candidates.Add(i);
                    }
                }

                tileCandidates[t] = candidates;
                foreach (int i in candidates)
                {
                    Vector3 p = verts[i];
                    if (Mathf.Abs(p.x - localCenter.x) > localReach.x ||
                        Mathf.Abs(p.y - localCenter.y) > localReach.y ||
                        Mathf.Abs(p.z - localCenter.z) > localReach.z)
                    {
                        continue;
                    }

                    Vector3 wp = tileL2W[t].MultiplyPoint3x4(p);
                    if ((wp - worldCenter).sqrMagnitude <= sqrRad)
                    {
                        _ = inBrush.Add(i);
                        _ = brushKeys.Add(SmoothPositionKey(wp));
                    }
                }
            }

            RetainConnectedBrushSurface(tiles, brushData, tileInBrush, worldCenter, hitNormal);
            brushKeys.Clear();
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tileInBrush[t] != null)
                {
                    foreach (int i in tileInBrush[t])
                    {
                        _ = brushKeys.Add(SmoothPositionKey(tileL2W[t].MultiplyPoint3x4(tileVerts[t][i])));
                    }
                }
            }

            Bounds neededWorldBounds = default;
            bool hasNeededBounds = false;
            for (int t = 0; t < tiles.Count; t++)
            {
                List<Vector3> verts = tileVerts[t];
                if (verts == null)
                {
                    continue;
                }

                HashSet<int> inBrush = tileInBrush[t];
                Vector3 localCenter = tileBrushCenter[t];
                Vector3 localReach = tileBrushReach[t];
                foreach (int i in tileCandidates[t])
                {
                    if (inBrush.Contains(i))
                    {
                        continue;
                    }

                    Vector3 p = verts[i];
                    if (Mathf.Abs(p.x - localCenter.x) > localReach.x ||
                        Mathf.Abs(p.y - localCenter.y) > localReach.y ||
                        Mathf.Abs(p.z - localCenter.z) > localReach.z)
                    {
                        continue;
                    }

                    if (brushKeys.Contains(SmoothPositionKey(tileL2W[t].MultiplyPoint3x4(p))))
                    {
                        _ = inBrush.Add(i);
                    }
                }

                HashSet<int> needed = tileNeeded[t];
                List<int> tris = tileTris[t];
                List<int> offsets = brushData[t]?.IncidentTriangles(inBrush);
                if (offsets == null)
                {
                    offsets = new List<int>(); for (int i = 0; i < tris.Count; i += 3)
                    {
                        offsets.Add(i);
                    }
                }
                foreach (int i in offsets)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    if (inBrush.Contains(i0) || inBrush.Contains(i1) || inBrush.Contains(i2))
                    { _ = needed.Add(i0); _ = needed.Add(i1); _ = needed.Add(i2); }
                }
                List<int> sortedNeeded = new(needed); sortedNeeded.Sort();
                foreach (int i in sortedNeeded)
                {
                    Vector3 wp = tileL2W[t].MultiplyPoint3x4(verts[i]);
                    _ = neededKeys.Add(SmoothPositionKey(wp));
                    if (hasNeededBounds)
                    {
                        neededWorldBounds.Encapsulate(wp);
                    }
                    else { neededWorldBounds = new Bounds(wp, Vector3.zero); hasNeededBounds = true; }
                }
            }
            neededWorldBounds.Expand(0.004f);
            for (int t = 0; t < tiles.Count; t++)
            {
                List<Vector3> verts = tileVerts[t];
                if (verts == null || !hasNeededBounds)
                {
                    continue;
                }

                Matrix4x4 w2l = tileW2L[t];
                Vector3 extent = neededWorldBounds.extents;
                Vector3 localExtent = new(
                    (Mathf.Abs(w2l.m00) * extent.x) + (Mathf.Abs(w2l.m01) * extent.y) + (Mathf.Abs(w2l.m02) * extent.z),
                    (Mathf.Abs(w2l.m10) * extent.x) + (Mathf.Abs(w2l.m11) * extent.y) + (Mathf.Abs(w2l.m12) * extent.z),
                    (Mathf.Abs(w2l.m20) * extent.x) + (Mathf.Abs(w2l.m21) * extent.y) + (Mathf.Abs(w2l.m22) * extent.z));
                Bounds localBounds = new(w2l.MultiplyPoint3x4(neededWorldBounds.center), localExtent * 2f);
                List<int> candidates = brushData[t]?.Query(localBounds);
                if (candidates == null)
                {
                    candidates = new List<int>(); for (int i = 0; i < verts.Count; i++)
                    {
                        candidates.Add(i);
                    }
                }
                foreach (int i in candidates)
                {
                    Vector3 p = verts[i];
                    if (!tileNeeded[t].Contains(i) && !localBounds.Contains(p))
                    {
                        continue;
                    }

                    Vector3Int key = SmoothPositionKey(tileL2W[t].MultiplyPoint3x4(p));
                    if (!neededKeys.Contains(key))
                    {
                        continue;
                    }

                    if (spatialGrid.TryGetValue(key, out int group))
                    {
                        worldGroups[group].Add((t, i));
                    }
                    else
                    {
                        spatialGrid[key] = worldGroups.Count;
                        worldGroups.Add(new List<(int tileIdx, int vertIdx)>(6) { (t, i) });
                    }
                }
            }

            worldGroups = MergeSeamVerticesIntoGroups(worldGroups, sculptSeams, tiles, tileVerts, worldCenter, radius, true);
            Dictionary<(int tileIdx, int vertIdx), (TileSeam seam, SeamNode node)> vertToSeamNode = BuildVertToSeamNodeMap(sculptSeams, tiles, tileVerts);

            bool[] lockedInactiveSeamGroup = new bool[worldGroups.Count];
            for (int g = 0; g < worldGroups.Count; g++)
            {
                List<(int tileIdx, int vertIdx)> entries = worldGroups[g];
                for (int e = 0; e < entries.Count; e++)
                {
                    (int ti, int vi) = entries[e];
                    bool lockedByInactiveNeighbor =
                        ti >= 0 &&
                        ti < lockedInactiveSeamVerts.Length &&
                        lockedInactiveSeamVerts[ti] != null &&
                        lockedInactiveSeamVerts[ti].Contains(vi);

                    bool lockedByOpenBoundary =
                        ti >= 0 &&
                        ti < lockedOpenBoundaryVerts.Length &&
                        lockedOpenBoundaryVerts[ti] != null &&
                        lockedOpenBoundaryVerts[ti].Contains(vi);

                    if (lockedByInactiveNeighbor || lockedByOpenBoundary)
                    {
                        lockedInactiveSeamGroup[g] = true;
                        break;
                    }
                }
            }

            bool[] isBoundaryOrSeamGroup = new bool[worldGroups.Count];
            bool[] relaxSharedSeamGroup = new bool[worldGroups.Count];
            for (int g = 0; g < worldGroups.Count; g++)
            {
                List<(int tileIdx, int vertIdx)> entries = worldGroups[g];
                if (entries == null || entries.Count == 0)
                {
                    continue;
                }

                bool isTunnelGroup = false;
                for (int v = 0; v < entries.Count; v++)
                {
                    (int ti, int vi) = entries[v];
                    if (vertToSeamNode.TryGetValue(entries[v], out (TileSeam seam, SeamNode node) sn) && sn.seam != null)
                    {
                        if (sn.seam.featureNodes != null && sn.seam.featureNodes.Contains(sn.node))
                        {
                            isTunnelGroup = true;
                            break;
                        }
                    }
                    if (tileTunnelMouthSets != null && ti >= 0 && ti < tileTunnelMouthSets.Length &&
                        tileTunnelMouthSets[ti] != null && tileTunnelMouthSets[ti].Contains(vi))
                    {
                        isTunnelGroup = true;
                        break;
                    }
                }
                if (isTunnelGroup)
                {
                    isBoundaryOrSeamGroup[g] = false;
                    continue;
                }

                int firstTile = entries[0].tileIdx;
                for (int v = 1; v < entries.Count; v++)
                {
                    if (entries[v].tileIdx != firstTile)
                    {
                        isBoundaryOrSeamGroup[g] = true;
                        relaxSharedSeamGroup[g] = settings.enableDynamicTopology && !protectPermanentBorders;
                        break;
                    }
                }
                if (isBoundaryOrSeamGroup[g])
                {
                    continue;
                }

                for (int v = 0; v < entries.Count; v++)
                {
                    if (vertToSeamNode.TryGetValue(entries[v], out (TileSeam seam, SeamNode node) sn) && sn.seam != null)
                    {
                        isBoundaryOrSeamGroup[g] = true;
                        break;
                    }
                }
                if (isBoundaryOrSeamGroup[g])
                {
                    continue;
                }

                for (int v = 0; v < entries.Count; v++)
                {
                    (int ti, int vi) = entries[v];
                    if (ti >= 0 && ti < tileBoundarySets.Length && tileBoundarySets[ti] != null && tileBoundarySets[ti].Contains(vi))
                    {
                        isBoundaryOrSeamGroup[g] = true;
                        break;
                    }
                }
                if (isBoundaryOrSeamGroup[g])
                {
                    continue;
                }
            }

            Dictionary<int, int>[] tileVertToGroup = new Dictionary<int, int>[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tileVerts.Count > t && tileVerts[t] != null)
                {
                    tileVertToGroup[t] = new Dictionary<int, int>();
                }
            }
            for (int g = 0; g < worldGroups.Count; g++)
            {
                for (int j = 0; j < worldGroups[g].Count; j++)
                {
                    (int ti, int vi) = worldGroups[g][j];
                    if (ti < tileVertToGroup.Length && tileVertToGroup[ti] != null && vi >= 0)
                    {
                        tileVertToGroup[ti][vi] = g;
                    }
                }
            }

            List<int>[] worldAdj = new List<int>[worldGroups.Count];
            for (int g = 0; g < worldGroups.Count; g++)
            {
                worldAdj[g] = new List<int>(8);
            }

            void AddAdjGroup(int a, int b)
            {
                if (a == b || a < 0 || b < 0 || a >= worldAdj.Length || b >= worldAdj.Length)
                {
                    return;
                }

                List<int> s = worldAdj[a];
                for (int k = 0; k < s.Count; k++)
                {
                    if (s[k] == b)
                    {
                        return;
                    }
                }
                s.Add(b);
            }

            for (int t = 0; t < tiles.Count; t++)
            {
                if (t >= tileTris.Count || t >= tileVertToGroup.Length)
                {
                    continue;
                }

                Dictionary<int, int> v2g = tileVertToGroup[t];
                if (v2g == null)
                {
                    continue;
                }

                List<int> tris = tileTris[t];
                int triCount = tris.Count;
                List<int> offsets = brushData[t]?.IncidentTriangles(v2g.Keys);
                if (offsets == null)
                {
                    offsets = new List<int>(); for (int i = 0; i < triCount; i += 3)
                    {
                        offsets.Add(i);
                    }
                }
                foreach (int i in offsets)
                {
                    int g0 = v2g.TryGetValue(tris[i], out int a) ? a : -1;
                    int g1 = v2g.TryGetValue(tris[i + 1], out int b) ? b : -1;
                    int g2 = v2g.TryGetValue(tris[i + 2], out int c) ? c : -1;
                    if (g0 < 0 && g1 < 0 && g2 < 0)
                    {
                        continue;
                    }

                    if (g0 >= 0 && g1 >= 0) { AddAdjGroup(g0, g1); AddAdjGroup(g1, g0); }
                    if (g1 >= 0 && g2 >= 0) { AddAdjGroup(g1, g2); AddAdjGroup(g2, g1); }
                    if (g2 >= 0 && g0 >= 0) { AddAdjGroup(g2, g0); AddAdjGroup(g0, g2); }
                }
            }

            Vector3[] groupWorldPositions = new Vector3[worldGroups.Count];
            Vector3[] groupInitialLocal = new Vector3[worldGroups.Count];
            int[] groupTile = new int[worldGroups.Count];
            int[] groupVert = new int[worldGroups.Count];
            for (int g = 0; g < worldGroups.Count; g++)
            {
                int myTile = -1;
                int myVert = -1;
                for (int e = 0; e < worldGroups[g].Count; e++)
                {
                    int ti = worldGroups[g][e].tileIdx;
                    int vi = worldGroups[g][e].vertIdx;
                    if (ti >= 0 && ti < tileVerts.Count && tileVerts[ti] != null && vi >= 0 && vi < tileVerts[ti].Count)
                    {
                        Vector3 lp = tileVerts[ti][vi];
                        if (Mathf.Abs(lp.x) <= tileHalfW[ti] + 0.05f && Mathf.Abs(lp.z) <= tileHalfL[ti] + 0.05f)
                        {
                            myTile = ti;
                            myVert = vi;
                            break;
                        }
                    }
                }
                if (myTile < 0)
                {
                    myTile = worldGroups[g][0].tileIdx;
                    myVert = worldGroups[g][0].vertIdx;
                }
                groupTile[g] = myTile;
                groupVert[g] = myVert;
                if (myTile >= 0 && myTile < tileVerts.Count && tileVerts[myTile] != null && myVert >= 0 && myVert < tileVerts[myTile].Count)
                {
                    groupInitialLocal[g] = tileVerts[myTile][myVert];
                    groupWorldPositions[g] = tileL2W[myTile].MultiplyPoint3x4(groupInitialLocal[g]);
                }
            }

            Vector3[] groupWorldNormals = new Vector3[worldGroups.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                if (t >= tileTris.Count || t >= tileVertToGroup.Length)
                {
                    continue;
                }

                Dictionary<int, int> v2g = tileVertToGroup[t];
                if (v2g == null)
                {
                    continue;
                }

                List<int> tris = tileTris[t];
                if (tris == null)
                {
                    continue;
                }

                int triCount = tris.Count;
                List<int> offsets = brushData[t]?.IncidentTriangles(v2g.Keys);
                if (offsets == null)
                {
                    offsets = new List<int>(); for (int i = 0; i < triCount; i += 3)
                    {
                        offsets.Add(i);
                    }
                }
                foreach (int i in offsets)
                {
                    int g0 = v2g.TryGetValue(tris[i], out int a) ? a : -1;
                    int g1 = v2g.TryGetValue(tris[i + 1], out int b) ? b : -1;
                    int g2 = v2g.TryGetValue(tris[i + 2], out int c) ? c : -1;
                    if (g0 < 0 || g1 < 0 || g2 < 0 || g0 >= worldGroups.Count || g1 >= worldGroups.Count || g2 >= worldGroups.Count)
                    {
                        continue;
                    }

                    Vector3 p0 = groupWorldPositions[g0];
                    Vector3 p1 = groupWorldPositions[g1];
                    Vector3 p2 = groupWorldPositions[g2];
                    Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                    groupWorldNormals[g0] += fn;
                    groupWorldNormals[g1] += fn;
                    groupWorldNormals[g2] += fn;
                }
            }
            Vector3 defaultProjNormal = worldNormal.sqrMagnitude > 0.001f ? worldNormal.normalized : Vector3.up;
            for (int g = 0; g < worldGroups.Count; g++)
            {
                groupWorldNormals[g] = groupWorldNormals[g].sqrMagnitude > 0.0001f ? groupWorldNormals[g].normalized : defaultProjNormal;
            }

            int seedGroup = -1;
            float minDist = float.MaxValue;
            var isBrushSurfaceGroup = new bool[worldGroups.Count];
            for (int g = 0; g < worldGroups.Count; g++)
            {
                foreach ((int tileIdx, int vertIdx) in worldGroups[g])
                {
                    if (tileInBrush[tileIdx]?.Contains(vertIdx) == true)
                    { isBrushSurfaceGroup[g] = true; break; }
                }
            }

            for (int g = 0; g < worldGroups.Count; g++)
            {
                if (!isBrushSurfaceGroup[g] || lockedInactiveSeamGroup[g] || worldAdj[g].Count == 0)
                {
                    continue;
                }

                float dist = (groupWorldPositions[g] - worldCenter).sqrMagnitude;
                if (dist < minDist) { minDist = dist; seedGroup = g; }
            }

            if (seedGroup < 0 || minDist > sqrRad)
            {
                return;
            }

            List<int> movableGroups = new();
            List<int> anchorGroups = new();
            bool[] isMovable = new bool[worldGroups.Count];
            bool[] isAnchor = new bool[worldGroups.Count];

            Queue<int> q = new();
            isMovable[seedGroup] = true;
            movableGroups.Add(seedGroup);
            q.Enqueue(seedGroup);

            while (q.Count > 0)
            {
                int curr = q.Dequeue();
                List<int> neighbors = worldAdj[curr];
                if (neighbors == null)
                {
                    continue;
                }

                for (int ni = 0; ni < neighbors.Count; ni++)
                {
                    int n = neighbors[ni];
                    if (isMovable[n])
                    {
                        continue;
                    }

                    if (!isBrushSurfaceGroup[n] || lockedInactiveSeamGroup[n])
                    {
                        if (!isAnchor[n])
                        {
                            isAnchor[n] = true;
                            anchorGroups.Add(n);
                        }
                        continue;
                    }

                    float dSqr = (groupWorldPositions[n] - worldCenter).sqrMagnitude;
                    if (dSqr <= sqrRad)
                    {
                        isMovable[n] = true;
                        isAnchor[n] = false;
                        movableGroups.Add(n);
                        q.Enqueue(n);
                    }
                    else
                    {
                        if (!isAnchor[n])
                        {
                            isAnchor[n] = true;
                            anchorGroups.Add(n);
                        }
                    }
                }
            }

            _ = anchorGroups.RemoveAll(g => isMovable[g]);

            Vector3[] targetPositions = new Vector3[worldGroups.Count];
            bool[] groupModified = new bool[worldGroups.Count];
            bool[] groupChanged = new bool[worldGroups.Count];
            bool[] tileModified = new bool[tiles.Count];
            byte[] groupBoundaryClamps = new byte[worldGroups.Count];
            for (int idx = 0; idx < movableGroups.Count; idx++)
            {
                int g = movableGroups[idx];
                int t = groupTile[g];
                if (t < 0 || t >= tiles.Count || tiles[t].transform == null || !tileIsPlanar[t])
                {
                    continue;
                }

                bool tunnelMouth = false;
                bool perimeter = false;
                foreach ((int ti, int vi) in worldGroups[g])
                {
                    tunnelMouth |= tileTunnelMouthSets[ti] != null && tileTunnelMouthSets[ti].Contains(vi);
                    perimeter |= tileBoundarySets[ti] != null && tileBoundarySets[ti].Contains(vi);
                }
                if (tunnelMouth || !perimeter)
                {
                    continue;
                }

                Vector3 initial = groupInitialLocal[g];
                byte axes = 0;
                if (initial.x >= tileHalfW[t] - 0.25f && !tileHasNeighbor[t, (int)TileEdge.East_PosX])
                {
                    axes |= 1;
                }

                if (initial.x <= -tileHalfW[t] + 0.25f && !tileHasNeighbor[t, (int)TileEdge.West_NegX])
                {
                    axes |= 2;
                }

                if (initial.z >= tileHalfL[t] - 0.25f && !tileHasNeighbor[t, (int)TileEdge.North_PosZ])
                {
                    axes |= 4;
                }

                if (initial.z <= -tileHalfL[t] + 0.25f && !tileHasNeighbor[t, (int)TileEdge.South_NegZ])
                {
                    axes |= 8;
                }

                groupBoundaryClamps[g] = axes;
            }
            void CommitWorkingPositions()
            {
                for (int idx = 0; idx < movableGroups.Count; idx++)
                {
                    int g = movableGroups[idx];
                    if (!groupModified[g])
                    {
                        continue;
                    }

                    int myTile = groupTile[g];
                    int myVert = groupVert[g];
                    if (myTile < 0 || myTile >= tileVerts.Count || tileVerts[myTile] == null || myVert < 0 || myVert >= tileVerts[myTile].Count)
                    {
                        continue;
                    }

                    byte axes = groupBoundaryClamps[g];
                    if (axes != 0)
                    {
                        Vector3 local = tileW2L[myTile].MultiplyPoint3x4(targetPositions[g]);
                        if ((axes & 1) != 0)
                        {
                            local.x = tileHalfW[myTile];
                        }

                        if ((axes & 2) != 0)
                        {
                            local.x = -tileHalfW[myTile];
                        }

                        if ((axes & 4) != 0)
                        {
                            local.z = tileHalfL[myTile];
                        }

                        if ((axes & 8) != 0)
                        {
                            local.z = -tileHalfL[myTile];
                        }

                        targetPositions[g] = tileL2W[myTile].MultiplyPoint3x4(local);
                    }

                    groupWorldPositions[g] = targetPositions[g];
                    groupChanged[g] = true;
                    groupModified[g] = false;
                }
            }

            void WritePositionsToMeshesAndSeams()
            {
                Dictionary<GameObject, int> tileIndexLookup = new(tiles.Count);
                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tiles[t].gameObject != null)
                    {
                        _ = tileIndexLookup.TryAdd(tiles[t].gameObject, t);
                    }
                }

                for (int idx = 0; idx < movableGroups.Count; idx++)
                {
                    int g = movableGroups[idx];
                    if (!groupChanged[g])
                    {
                        continue;
                    }

                    Vector3 finalWPos = groupWorldPositions[g];
                    for (int e = 0; e < worldGroups[g].Count; e++)
                    {
                        (int ti, int vi) = worldGroups[g][e];
                        if (ti >= 0 && ti < tileVerts.Count && tileVerts[ti] != null &&
                            vi >= 0 && vi < tileVerts[ti].Count)
                        {
                            tileVerts[ti][vi] = tileW2L[ti].MultiplyPoint3x4(finalWPos);
                            tileModified[ti] = true;
                            _ = (changedVertices[ti]?.Add(vi));
                        }
                    }
                }
                foreach (TileSeam seam in sculptSeams)
                {
                    if (seam.tileAGo == null || seam.tileBGo == null ||
                        !tileIndexLookup.TryGetValue(seam.tileAGo, out int tA) ||
                        !tileIndexLookup.TryGetValue(seam.tileBGo, out int tB))
                    {
                        continue;
                    }

                    void UpdateNodes(List<SeamNode> nodes)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        foreach (SeamNode node in nodes)
                        {
                            int sourceTile = -1, sourceVertex = -1;
                            void FindChanged(int ti, List<int> indices)
                            {
                                if (sourceTile >= 0 || indices == null || changedVertices[ti] == null)
                                {
                                    return;
                                }

                                foreach (int vi in indices)
                                {
                                    if (changedVertices[ti].Contains(vi))
                                    { sourceTile = ti; sourceVertex = vi; break; }
                                }
                            }
                            FindChanged(tA, node.vertIndicesA);
                            FindChanged(tB, node.vertIndicesB);
                            if (sourceTile < 0)
                            {
                                continue;
                            }

                            Vector3 world = tileL2W[sourceTile].MultiplyPoint3x4(tileVerts[sourceTile][sourceVertex]);
                            node.localPosA = tileW2L[tA].MultiplyPoint3x4(world);
                            node.localPosB = tileW2L[tB].MultiplyPoint3x4(world);
                        }
                    }
                    UpdateNodes(seam.nodes);
                    UpdateNodes(seam.featureNodes);
                }
            }

            int baseSmoothPasses = Mathf.Clamp(Mathf.RoundToInt(normalizedSmoothStrength * 2f) + 1, 1, 3);
            int smoothPasses = Mathf.Clamp(baseSmoothPasses + Mathf.RoundToInt(extraSmoothStrength), 1, 7);
            for (int pass = 0; pass < smoothPasses; pass++)
            {
                _ = System.Threading.Tasks.Parallel.ForEach(movableGroups, g =>
                {
                    Vector3 wPos = groupWorldPositions[g];
                    targetPositions[g] = wPos;

                    float dist = Vector3.Distance(wPos, worldCenter);
                    if (dist > radius)
                    {
                        return;
                    }

                    float normDist = dist / radius;
                    float falloff = settings.falloffMode switch
                    {
                        BrushFalloffMode.Hard => 1.0f,
                        BrushFalloffMode.Linear => 1.0f - normDist,
                        _ => Mathf.SmoothStep(1.0f, 0.0f, normDist)
                    };

                    float delta = falloff * smoothStrength;
                    if (delta <= 0f)
                    {
                        return;
                    }

                    List<int> neighbors = worldAdj[g];
                    if (neighbors == null || neighbors.Count < 2)
                    {
                        return;
                    }

                    Vector3 centroid = Vector3.zero;
                    int validCount = 0;
                    for (int ni = 0; ni < neighbors.Count; ni++)
                    {
                        int ng = neighbors[ni];
                        if (isMovable[ng] || isAnchor[ng])
                        {
                            centroid += groupWorldPositions[ng];
                            validCount++;
                        }
                    }

                    if (validCount >= 2)
                    {
                        centroid /= validCount;
                        Vector3 wDisp = centroid - wPos;
                        targetPositions[g] = wPos + (wDisp * delta);
                        groupModified[g] = true;
                    }
                });

                CommitWorkingPositions();
            }

            int baseRelaxIterations = Mathf.Clamp(Mathf.RoundToInt(normalizedSmoothStrength * 4f) + 2, 2, 5);
            int relaxIterations = Mathf.Clamp(baseRelaxIterations + Mathf.RoundToInt(extraSmoothStrength), 2, 9);
            float relaxStrength = Mathf.Clamp01(smoothStrength * 0.75f);

            for (int rPass = 0; rPass < relaxIterations; rPass++)
            {
                _ = System.Threading.Tasks.Parallel.ForEach(movableGroups, g =>
                {
                    if (isBoundaryOrSeamGroup[g] && !relaxSharedSeamGroup[g])
                    {
                        return;
                    }

                    Vector3 wPos = groupWorldPositions[g];
                    targetPositions[g] = wPos;

                    List<int> rNeighbors = worldAdj[g];
                    if (rNeighbors == null || rNeighbors.Count < 2)
                    {
                        return;
                    }

                    float dist = Vector3.Distance(wPos, worldCenter);
                    if (dist > radius)
                    {
                        return;
                    }

                    float normDist = dist / radius;
                    float falloff = settings.falloffMode switch
                    {
                        BrushFalloffMode.Hard => 1.0f,
                        BrushFalloffMode.Linear => 1.0f - normDist,
                        _ => Mathf.SmoothStep(1.0f, 0.0f, normDist)
                    };

                    float delta = falloff * relaxStrength;
                    if (delta <= 0f)
                    {
                        return;
                    }
                    float totalWeight = 0f;
                    Vector3 weightedCentroid = Vector3.zero;
                    float minDist = float.MaxValue;

                    for (int ni = 0; ni < rNeighbors.Count; ni++)
                    {
                        int ng = rNeighbors[ni];
                        if (isMovable[ng] || isAnchor[ng])
                        {
                            Vector3 nwPos = groupWorldPositions[ng];
                            float d = Vector3.Distance(wPos, nwPos);
                            if (d < 0.0001f)
                            {
                                continue;
                            }

                            if (d < minDist)
                            {
                                minDist = d;
                            }

                            float w = d;
                            weightedCentroid += nwPos * w;
                            totalWeight += w;
                        }
                    }

                    if (totalWeight < 0.0001f || minDist == float.MaxValue)
                    {
                        return;
                    }

                    weightedCentroid /= totalWeight;
                    Vector3 relaxOffset = weightedCentroid - wPos;
                    Vector3 n = groupWorldNormals[g];
                    Vector3 tangentRelax = relaxOffset - (Vector3.Dot(relaxOffset, n) * n);
                    float maxStep = minDist * 0.20f;
                    if (tangentRelax.magnitude > maxStep)
                    {
                        tangentRelax = tangentRelax.normalized * maxStep;
                    }

                    Vector3 candPos = wPos + (tangentRelax * delta);
                    targetPositions[g] = candPos;
                    groupModified[g] = true;
                });
                for (int idx = 0; idx < movableGroups.Count; idx++)
                {
                    int g = movableGroups[idx];
                    if (groupModified[g])
                    {
                        groupWorldPositions[g] = targetPositions[g];
                    }
                }
            }

            CommitWorkingPositions();
            WritePositionsToMeshesAndSeams();

            for (int t = 0; t < tiles.Count; t++)
            {
                if (tileVerts[t] != null && tileModified[t])
                {
                    if (brushData[t] != null)
                    {
                        if (!DPT_BrushMeshCache.UploadRanges(tiles[t].mesh, tileVerts[t], UnityEngine.Rendering.VertexAttribute.Position, 3, changedVertices[t]))
                        {
                            tiles[t].mesh.SetVertices(tileVerts[t], 0, tileVerts[t].Count, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices);
                        }

                        brushData[t].PositionsChanged(changedVertices[t]);
                        DPT_GroundBrushUtility.NotifyBrushPositionsChanged(tiles[t].mesh);
                    }
                    else { tiles[t].mesh.SetVertices(tileVerts[t]); DPT_GroundBrushUtility.ClearMeshGeometryCache(tiles[t].mesh); }
                }
            }

            bool dynTopoModified = false;
            if (allowSubdivision && settings != null && settings.enableDynamicTopology)
            {
                dynTopoModified = DPT_SurfaceMathUtility.SubdivideMultiTileStretchedEdges(tiles, worldCenter, radius, settings.maxEdgeLength, settings.isSmoothShaded);
            }

            bool isSmooth = settings == null || settings.isSmoothShaded;
            if (dynTopoModified)
            {
                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tiles[t].mesh != null)
                    {
                        FinalizeMeshTopology(tiles[t].mesh, tiles[t].transform, isSmooth, deferColliderAndUVs: true, worldCenter, radius * 1.5f);
                    }
                }
            }
            else
            {
                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tileVerts[t] == null || (!tileModified[t] && !dynTopoModified))
                    {
                        continue;
                    }
                    DPT_SurfaceMathUtility.ApplyNormalsAndTangents(tiles[t].mesh, isSmooth, worldCenter, radius, tiles[t].transform);
                }
            }

            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, settings != null && settings.isSmoothShaded, worldCenter,
                    dynTopoModified ? radius * 1.5f : radius, updateColliders: false, uploadMeshData: false,
                    joinSurfaceJunctionNormals: settings != null && settings.enableDynamicTopology);
            }

            for (int t = 0; t < tiles.Count; t++)
            {
                if (tileVerts[t] == null || (!tileModified[t] && !dynTopoModified))
                {
                    continue;
                }

                EditorUtility.SetDirty(tiles[t].mesh);
            }
        }
        public static void FinalizeMeshTopology(Mesh mesh, Transform meshTransform, bool isSmooth, bool deferColliderAndUVs = false, Vector3? worldCenter = null, float radius = 0f, bool includeSeamPartners = true)
        {
            ClearBoundaryCategoryCache(mesh);

            if (mesh == null)
            {
                return;
            }
            DPT_GroundBrushUtility.ClearMeshTopologyCache(mesh);


            DPT_SurfaceMathUtility.ApplyNormalsAndTangents(mesh, isSmooth, worldCenter, radius, meshTransform);
            if (deferColliderAndUVs)
            {
                _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, meshTransform);
            }

            if (!deferColliderAndUVs)
            {
                mesh.UploadMeshData(false);
                if (meshTransform != null && meshTransform.TryGetComponent(out MeshCollider mc))
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mesh;
                }

                if (meshTransform != null)
                {
                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(meshTransform.gameObject, isSmooth, includeSeamPartners: includeSeamPartners, recalculateNormals: false);
                }
            }

            EditorUtility.SetDirty(mesh);
        }
        private static List<List<(int tileIdx, int vertIdx)>> MergeSeamVerticesIntoGroups(
            List<List<(int tileIdx, int vertIdx)>> worldGroups,
            List<TileSeam> sculptSeams,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<List<Vector3>> tileVerts,
            Vector3 worldCenter,
            float radius,
            bool includeSurfaceNodes = true)
        {
            if (sculptSeams == null || sculptSeams.Count == 0 || worldGroups.Count == 0)
            {
                return worldGroups;
            }

            Dictionary<(int, int), int> vertToGroup = new();
            for (int g = 0; g < worldGroups.Count; g++)
            {
                for (int v = 0; v < worldGroups[g].Count; v++)
                {
                    vertToGroup[worldGroups[g][v]] = g;
                }
            }

            int[] parent = new int[worldGroups.Count];
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }

            int Find(int i) { while (i != parent[i]) { i = parent[i] = parent[parent[i]]; } return i; }
            void Union(int i, int j) { int rI = Find(i); int rJ = Find(j); if (rI != rJ) { parent[rI] = rJ; } }

            float filterDist = (radius * 1.5f) + 4.0f;
            float filterDistSqr = filterDist * filterDist;

            for (int s = 0; s < sculptSeams.Count; s++)
            {
                TileSeam seam = sculptSeams[s];
                int tA = tiles.FindIndex(t => t.gameObject == seam.tileAGo);
                int tB = tiles.FindIndex(t => t.gameObject == seam.tileBGo);
                if (tA < 0 || tB < 0 || tileVerts[tA] == null || tileVerts[tB] == null)
                {
                    continue;
                }

                Matrix4x4 l2wA = tiles[tA].transform.localToWorldMatrix;

                void UnionSeamNodes(List<SeamNode> nodeList)
                {
                    if (nodeList == null)
                    {
                        return;
                    }

                    for (int n = 0; n < nodeList.Count; n++)
                    {
                        SeamNode node = nodeList[n];
                        Vector3 wPosA = l2wA.MultiplyPoint3x4(node.localPosA);
                        if ((wPosA - worldCenter).sqrMagnitude > filterDistSqr)
                        {
                            continue;
                        }

                        int gRoot = -1;
                        for (int i = 0; i < node.vertIndicesA.Count; i++)
                        {
                            int vi = node.vertIndicesA[i];
                            if (vi >= 0 && vi < tileVerts[tA].Count && (tileVerts[tA][vi] - node.localPosA).sqrMagnitude <= 4.0f && vertToGroup.TryGetValue((tA, vi), out int grp))
                            {
                                if (gRoot == -1)
                                {
                                    gRoot = grp;
                                }
                                else
                                {
                                    Union(gRoot, grp);
                                }
                            }
                        }
                        for (int i = 0; i < node.vertIndicesB.Count; i++)
                        {
                            int vi = node.vertIndicesB[i];
                            if (vi >= 0 && vi < tileVerts[tB].Count && (tileVerts[tB][vi] - node.localPosB).sqrMagnitude <= 4.0f && vertToGroup.TryGetValue((tB, vi), out int grp))
                            {
                                if (gRoot == -1)
                                {
                                    gRoot = grp;
                                }
                                else
                                {
                                    Union(gRoot, grp);
                                }
                            }
                        }

                        if (gRoot != -1)
                        {
                            for (int i = 0; i < node.vertIndicesA.Count; i++)
                            {
                                int vi = node.vertIndicesA[i];
                                if (vi >= 0 && vi < tileVerts[tA].Count && (tileVerts[tA][vi] - node.localPosA).sqrMagnitude <= 4.0f)
                                {
                                    (int, int) key = (tA, vi);
                                    if (!vertToGroup.ContainsKey(key))
                                    {
                                        worldGroups[gRoot].Add(key);
                                        vertToGroup[key] = gRoot;
                                    }
                                }
                            }
                            for (int i = 0; i < node.vertIndicesB.Count; i++)
                            {
                                int vi = node.vertIndicesB[i];
                                if (vi >= 0 && vi < tileVerts[tB].Count && (tileVerts[tB][vi] - node.localPosB).sqrMagnitude <= 4.0f)
                                {
                                    (int, int) key = (tB, vi);
                                    if (!vertToGroup.ContainsKey(key))
                                    {
                                        worldGroups[gRoot].Add(key);
                                        vertToGroup[key] = gRoot;
                                    }
                                }
                            }
                        }
                    }
                }

                UnionSeamNodes(seam.featureNodes);
                if (includeSurfaceNodes)
                {
                    UnionSeamNodes(seam.nodes);
                }
            }

            Dictionary<int, List<(int tileIdx, int vertIdx)>> consolidated = new();
            for (int g = 0; g < worldGroups.Count; g++)
            {
                int root = Find(g);
                if (!consolidated.TryGetValue(root, out List<(int tileIdx, int vertIdx)> list))
                {
                    list = new List<(int, int)>();
                    consolidated[root] = list;
                }
                list.AddRange(worldGroups[g]);
            }

            return new List<List<(int tileIdx, int vertIdx)>>(consolidated.Values);
        }

        private static Dictionary<(int tileIdx, int vertIdx), (TileSeam seam, SeamNode node)> BuildVertToSeamNodeMap(
            List<TileSeam> sculptSeams,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<List<Vector3>> tileVerts)
        {
            Dictionary<(int tileIdx, int vertIdx), (TileSeam seam, SeamNode node)> map = new();
            if (sculptSeams == null)
            {
                return map;
            }

            void RegisterNodes(List<SeamNode> nodeList, TileSeam seam, int tA, int tB)
            {
                if (nodeList == null)
                {
                    return;
                }

                for (int n = 0; n < nodeList.Count; n++)
                {
                    SeamNode node = nodeList[n];
                    if (tA >= 0 && node.vertIndicesA != null && tA < tileVerts.Count && tileVerts[tA] != null)
                    {
                        for (int i = 0; i < node.vertIndicesA.Count; i++)
                        {
                            int vi = node.vertIndicesA[i];
                            if (vi >= 0 && vi < tileVerts[tA].Count)
                            {
                                map[(tA, vi)] = (seam, node);
                            }
                        }
                    }
                    if (tB >= 0 && node.vertIndicesB != null && tB < tileVerts.Count && tileVerts[tB] != null)
                    {
                        for (int i = 0; i < node.vertIndicesB.Count; i++)
                        {
                            int vi = node.vertIndicesB[i];
                            if (vi >= 0 && vi < tileVerts[tB].Count)
                            {
                                map[(tB, vi)] = (seam, node);
                            }
                        }
                    }
                }
            }

            for (int s = 0; s < sculptSeams.Count; s++)
            {
                TileSeam seam = sculptSeams[s];
                int tA = tiles.FindIndex(t => t.gameObject == seam.tileAGo);
                int tB = tiles.FindIndex(t => t.gameObject == seam.tileBGo);
                RegisterNodes(seam.nodes, seam, tA, tB);
                RegisterNodes(seam.featureNodes, seam, tA, tB);
            }

            return map;
        }

        private static bool[,] DetectTileNeighbors(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            float[] tileHalfW,
            List<TileSeam> seams)
        {
            bool[,] tileHasNeighbor = new bool[tiles.Count, 4];
            List<DPT_GroundBrushUtility.TerrainTileContext> allSceneTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].transform == null)
                {
                    continue;
                }

                float tileSize = tileHalfW[t] * 2f;
                Vector3 posA = tiles[t].transform.position;

                if (allSceneTiles != null)
                {
                    for (int ot = 0; ot < allSceneTiles.Count; ot++)
                    {
                        if (allSceneTiles[ot].gameObject == tiles[t].gameObject || allSceneTiles[ot].transform == null)
                        {
                            continue;
                        }

                        Vector3 posB = allSceneTiles[ot].transform.position;
                        if (DPT_CanonicalTileTopology.TryGetAdjacentEdges(posA, posB, tileSize, tiles[t].transform.rotation, out TileEdge edgeA, out _))
                        {
                            tileHasNeighbor[t, (int)edgeA] = true;
                        }
                    }
                }
            }

            if (seams != null)
            {
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    if (seam == null || seam.tileAGo == null || seam.tileBGo == null)
                    {
                        continue;
                    }

                    int tA = tiles.FindIndex(t => t.gameObject == seam.tileAGo);
                    int tB = tiles.FindIndex(t => t.gameObject == seam.tileBGo);
                    if (tA >= 0 && tB >= 0 && tiles[tA].transform != null && tiles[tB].transform != null)
                    {
                        if (DPT_CanonicalTileTopology.TryGetAdjacentEdges(tiles[tA].transform.position, tiles[tB].transform.position, tileHalfW[tA] * 2f, tiles[tA].transform.rotation, out TileEdge eA, out TileEdge eB))
                        {
                            tileHasNeighbor[tA, (int)eA] = true;
                            tileHasNeighbor[tB, (int)eB] = true;
                        }
                    }
                }
            }

            return tileHasNeighbor;
        }
        public static HashSet<int> ExtrudeMaskedFaces(
            GameObject targetObj,
            Mesh mesh,
            HashSet<int> triangleIndices,
            float height,
            float taper,
            bool lockUpY,
            GroundBrushSettings settings = null,
            Vector3? overrideWorldCentroid = null,
            Vector3? overrideWorldExtrudeDir = null,
            HashSet<(Vector3Int, Vector3Int)> suppressedWorldEdges = null,
            Dictionary<int, int> outElevatedVertRemap = null,
            bool bevelEdges = false,
            float bevelWidth = 0.15f,
            int bevelSegments = 1)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return new HashSet<int>();
            }

            int[] tris = mesh.triangles;
            int triCount = tris.Length / 3;
            _ = triangleIndices.RemoveWhere(t => t < 0 || t >= triCount);
            if (triangleIndices.Count == 0)
            {
                return new HashSet<int>();
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Extrude Mask Selection", targetObj);
            Vector3[] inputPositions = outElevatedVertRemap != null ? mesh.vertices : null;
            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, targetObj != null ? targetObj.transform : null, triangleIndices);
            tris = mesh.triangles;

            Vector3[] sourcePositions = mesh.vertices;
            List<Vector3> verts = new(sourcePositions);
            Color32[] rawColors = mesh.colors32;
            List<Color32> colors = (rawColors != null && rawColors.Length == verts.Count)
                ? new List<Color32>(rawColors)
                : new List<Color32>();
            while (colors.Count < verts.Count)
            {
                colors.Add(new Color32(255, 255, 255, 255));
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> uv0 = (rawUV0 != null && rawUV0.Length == verts.Count)
                ? new List<Vector2>(rawUV0)
                : new List<Vector2>();
            while (uv0.Count < verts.Count)
            {
                uv0.Add(Vector2.zero);
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            while (uv2.Count < verts.Count)
            {
                uv2.Add(new Vector4(1f, -99f, 0f, 0f));
            }

            List<Vector4> uv3 = new();
            mesh.GetUVs(3, uv3);
            bool hasUV3 = uv3.Count > 0;
            while (uv3.Count < verts.Count)
            {
                uv3.Add(Vector4.zero);
            }
            int generatedBiomeID = -1;
            if (settings != null && settings.activeGroundID >= 0)
            {
                generatedBiomeID = Mathf.Clamp(settings.activeGroundID, 0, 255);
            }
            else
            {
                Dictionary<int, float> maskedBiomeWeights = new();

                void AccumulateMaskedBiome(int vertexIndex)
                {
                    if (vertexIndex < 0 ||
                        vertexIndex >= colors.Count ||
                        vertexIndex >= uv2.Count)
                    {
                        return;
                    }

                    Vector4 u = uv2[vertexIndex];
                    if (u.y > -50f)
                    {
                        return;
                    }

                    Color32 c = colors[vertexIndex];
                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    maskedBiomeWeights[c.r] =
                        maskedBiomeWeights.GetValueOrDefault(c.r, 0f) + w0;
                    maskedBiomeWeights[c.g] =
                        maskedBiomeWeights.GetValueOrDefault(c.g, 0f) + w1;
                    maskedBiomeWeights[c.b] =
                        maskedBiomeWeights.GetValueOrDefault(c.b, 0f) + w2;
                }

                foreach (int tri in triangleIndices)
                {
                    int baseIndex = tri * 3;
                    AccumulateMaskedBiome(tris[baseIndex]);
                    AccumulateMaskedBiome(tris[baseIndex + 1]);
                    AccumulateMaskedBiome(tris[baseIndex + 2]);
                }

                float strongestBiomeWeight = -1f;
                foreach (KeyValuePair<int, float> pair in maskedBiomeWeights)
                {
                    if (pair.Value > strongestBiomeWeight)
                    {
                        strongestBiomeWeight = pair.Value;
                        generatedBiomeID = pair.Key;
                    }
                }
            }

            void GetGeneratedAttributes(
                int srcVertIdx,
                out Color32 generatedColor,
                out Vector4 generatedUV2)
            {
                Color32 srcColor = colors[srcVertIdx];
                Vector4 srcUV2 = uv2[srcVertIdx];

                if (generatedBiomeID >= 0 && srcUV2.y < -50f)
                {
                    byte biome = (byte)generatedBiomeID;

                    generatedColor = new Color32(
                        biome,
                        biome,
                        biome,
                        srcColor.a);

                    generatedUV2 = new Vector4(
                        1f,
                        -99f,
                        srcUV2.z,
                        0f);

                    return;
                }

                generatedColor = srcColor;
                generatedUV2 = srcUV2;
            }

            void ApplyGeneratedAttributes(int vertexIndex, int srcVertIdx)
            {
                GetGeneratedAttributes(
                    srcVertIdx,
                    out Color32 generatedColor,
                    out Vector4 generatedUV2);

                colors[vertexIndex] = generatedColor;
                uv2[vertexIndex] = generatedUV2;
            }

            const float tol = 0.001f;
            const float invTol = 1f / tol;
            static Vector3Int PosKey(Vector3 p)
            {
                return new(
                    Mathf.RoundToInt(p.x * invTol),
                    Mathf.RoundToInt(p.y * invTol),
                    Mathf.RoundToInt(p.z * invTol));
            }

            Vector3 localCentroid = Vector3.zero;
            Vector3 avgNormal = Vector3.zero;
            int sampleCount = 0;

            foreach (int tri in triangleIndices)
            {
                int i0 = tris[tri * 3];
                int i1 = tris[(tri * 3) + 1];
                int i2 = tris[(tri * 3) + 2];

                Vector3 p0 = verts[i0];
                Vector3 p1 = verts[i1];
                Vector3 p2 = verts[i2];

                localCentroid += p0 + p1 + p2;
                sampleCount += 3;

                Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                if (fn.sqrMagnitude > 1e-6f)
                {
                    avgNormal += fn.normalized;
                }
            }

            if (sampleCount > 0)
            {
                localCentroid /= sampleCount;
            }

            avgNormal = avgNormal.sqrMagnitude > 0.001f ? avgNormal.normalized : Vector3.up;
            Vector3 centroid = overrideWorldCentroid.HasValue
                ? (targetObj != null ? targetObj.transform.InverseTransformPoint(overrideWorldCentroid.Value) : overrideWorldCentroid.Value)
                : localCentroid;
            Vector3 extrudeDir = overrideWorldExtrudeDir.HasValue
                ? (targetObj != null ? targetObj.transform.InverseTransformDirection(overrideWorldExtrudeDir.Value).normalized : overrideWorldExtrudeDir.Value)
                : (lockUpY ? Vector3.up : avgNormal);

            Dictionary<(Vector3Int, Vector3Int), (int vA, int vB)> directedEdges = new();
            Dictionary<(Vector3Int, Vector3Int), int> boundaryInteriorVertex = new();
            HashSet<(Vector3Int, Vector3Int)> internalEdges = new();

            foreach (int tri in triangleIndices)
            {
                int i0 = tris[tri * 3];
                int i1 = tris[(tri * 3) + 1];
                int i2 = tris[(tri * 3) + 2];

                Vector3Int k0 = PosKey(verts[i0]);
                Vector3Int k1 = PosKey(verts[i1]);
                Vector3Int k2 = PosKey(verts[i2]);

                void ProcessEdge(Vector3Int a, Vector3Int b, int vA, int vB, int interior)
                {
                    if (a == b)
                    {
                        return;
                    }

                    if (directedEdges.ContainsKey((b, a)))
                    {
                        _ = directedEdges.Remove((b, a));
                        _ = boundaryInteriorVertex.Remove((b, a));
                        _ = internalEdges.Add((a, b));
                        _ = internalEdges.Add((b, a));
                    }
                    else if (!internalEdges.Contains((a, b)))
                    {
                        directedEdges[(a, b)] = (vA, vB);
                        boundaryInteriorVertex[(a, b)] = interior;
                    }
                }

                ProcessEdge(k0, k1, i0, i1, i2);
                ProcessEdge(k1, k2, i1, i2, i0);
                ProcessEdge(k2, k0, i2, i0, i1);
            }

            const float worldTol = 0.005f;
            const float invWorldTol = 1f / worldTol;
            static Vector3Int WorldKey(Vector3 wp)
            {
                return new(
                Mathf.RoundToInt(wp.x * invWorldTol),
                Mathf.RoundToInt(wp.y * invWorldTol),
                Mathf.RoundToInt(wp.z * invWorldTol));
            }

            if (suppressedWorldEdges != null && suppressedWorldEdges.Count > 0 && targetObj != null)
            {
                Transform trans = targetObj.transform;
                List<(Vector3Int, Vector3Int)> keysToRemove = new();
                foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> kvp in directedEdges)
                {
                    Vector3 wA = trans.TransformPoint(verts[kvp.Value.vA]);
                    Vector3 wB = trans.TransformPoint(verts[kvp.Value.vB]);
                    Vector3Int wkA = WorldKey(wA);
                    Vector3Int wkB = WorldKey(wB);

                    if (suppressedWorldEdges.Contains((wkA, wkB)) || suppressedWorldEdges.Contains((wkB, wkA)))
                    {
                        keysToRemove.Add(kvp.Key);
                    }
                }

                foreach ((Vector3Int, Vector3Int) k in keysToRemove)
                {
                    _ = directedEdges.Remove(k);
                    _ = internalEdges.Add(k);
                }
            }

            HashSet<int> unmaskedVerts = new();
            for (int t = 0; t < triCount; t++)
            {
                if (!triangleIndices.Contains(t))
                {
                    _ = unmaskedVerts.Add(tris[t * 3]);
                    _ = unmaskedVerts.Add(tris[(t * 3) + 1]);
                    _ = unmaskedVerts.Add(tris[(t * 3) + 2]);
                }
            }

            HashSet<int> skirtBaseVerts = new();
            HashSet<Vector3Int> skirtBaseKeys = new();
            foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> edge in directedEdges)
            {
                _ = skirtBaseVerts.Add(edge.Value.vA);
                _ = skirtBaseVerts.Add(edge.Value.vB);
                _ = skirtBaseKeys.Add(PosKey(verts[edge.Value.vA]));
                _ = skirtBaseKeys.Add(PosKey(verts[edge.Value.vB]));
            }

            Dictionary<Vector3Int, int> posKeyToElevatedVert = new();
            bool useBevel =
                bevelEdges &&
                bevelWidth > 0.0001f &&
                Mathf.Abs(height) > 0.0001f &&
                skirtBaseKeys.Count > 0;

            int bevelSegCount = Mathf.Clamp(bevelSegments, 1, 4);
            Vector3 signedExtrudeDir = height >= 0f ? extrudeDir : -extrudeDir;
            Vector3 topCentroid = centroid + (extrudeDir * height);

            Vector3 GetOuterElevatedPosition(int srcVertIdx)
            {
                Vector3 origP = sourcePositions[srcVertIdx];
                Vector3 elevP = origP + (extrudeDir * height);
                return Vector3.Lerp(topCentroid, elevP, taper);
            }
            Dictionary<Vector3Int, List<Vector3Int>> bevelBoundaryAdjacency = new();
            Dictionary<Vector3Int, int> bevelBoundaryRepresentative = new();

            void AddBoundaryNeighbor(Vector3Int from, Vector3Int to)
            {
                if (!bevelBoundaryAdjacency.TryGetValue(from, out List<Vector3Int> list))
                {
                    list = new List<Vector3Int>();
                    bevelBoundaryAdjacency[from] = list;
                }

                if (!list.Contains(to))
                {
                    list.Add(to);
                }
            }

            foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> edge in directedEdges)
            {
                Vector3Int kA = PosKey(verts[edge.Value.vA]);
                Vector3Int kB = PosKey(verts[edge.Value.vB]);

                AddBoundaryNeighbor(kA, kB);
                AddBoundaryNeighbor(kB, kA);

                _ = bevelBoundaryRepresentative.TryAdd(kA, edge.Value.vA);
                _ = bevelBoundaryRepresentative.TryAdd(kB, edge.Value.vB);
            }

            Dictionary<Vector3Int, int> bevelComponentByKey = new();
            Dictionary<int, Vector3> bevelComponentCentres = new();
            int bevelComponentCount = 0;

            foreach (Vector3Int startKey in bevelBoundaryAdjacency.Keys)
            {
                if (bevelComponentByKey.ContainsKey(startKey))
                {
                    continue;
                }

                int component = bevelComponentCount++;
                Queue<Vector3Int> queue = new();
                queue.Enqueue(startKey);
                bevelComponentByKey[startKey] = component;

                Vector3 sum = Vector3.zero;
                int count = 0;

                while (queue.Count > 0)
                {
                    Vector3Int key = queue.Dequeue();

                    if (bevelBoundaryRepresentative.TryGetValue(key, out int representative))
                    {
                        sum += GetOuterElevatedPosition(representative);
                        count++;
                    }

                    if (!bevelBoundaryAdjacency.TryGetValue(key, out List<Vector3Int> neighbors))
                    {
                        continue;
                    }

                    for (int n = 0; n < neighbors.Count; n++)
                    {
                        Vector3Int next = neighbors[n];
                        if (!bevelComponentByKey.ContainsKey(next))
                        {
                            bevelComponentByKey[next] = component;
                            queue.Enqueue(next);
                        }
                    }
                }

                bevelComponentCentres[component] =
                    count > 0 ? sum / count : topCentroid;
            }

            Vector3 GetBevelInsetVector(int srcVertIdx, Vector3 outerTopP, float width)
            {
                if (width <= 0.0001f)
                {
                    return Vector3.zero;
                }

                Vector3Int key = PosKey(sourcePositions[srcVertIdx]);
                Vector3 centre = topCentroid;

                if (bevelComponentByKey.TryGetValue(key, out int component) &&
                    bevelComponentCentres.TryGetValue(component, out Vector3 componentCentre))
                {
                    centre = componentCentre;
                }

                Vector3 centreDir = Vector3.ProjectOnPlane(
                    centre - outerTopP,
                    signedExtrudeDir);

                if (!bevelBoundaryAdjacency.TryGetValue(key, out List<Vector3Int> neighbors) ||
                    neighbors == null ||
                    neighbors.Count == 0)
                {
                    return centreDir.sqrMagnitude > 1e-8f
                        ? centreDir.normalized * width
                        : Vector3.zero;
                }

                List<Vector3> inwardNormals = new(2);

                for (int n = 0; n < neighbors.Count; n++)
                {
                    Vector3Int neighborKey = neighbors[n];

                    if (!bevelBoundaryRepresentative.TryGetValue(
                        neighborKey,
                        out int neighborRepresentative))
                    {
                        continue;
                    }

                    Vector3 neighborTopP =
                        GetOuterElevatedPosition(neighborRepresentative);

                    Vector3 edgeDir = Vector3.ProjectOnPlane(
                        neighborTopP - outerTopP,
                        signedExtrudeDir);

                    if (edgeDir.sqrMagnitude < 1e-8f)
                    {
                        continue;
                    }

                    edgeDir.Normalize();
                    bool forward = boundaryInteriorVertex.TryGetValue((key, neighborKey), out int interiorVertex);
                    if (!forward && !boundaryInteriorVertex.TryGetValue((neighborKey, key), out interiorVertex))
                    {
                        continue;
                    }

                    Vector3 inwardNormal = Vector3.Cross(extrudeDir, forward ? edgeDir : -edgeDir).normalized;
                    Vector3 edgeMid = (outerTopP + neighborTopP) * 0.5f;
                    Vector3 towardInterior = Vector3.ProjectOnPlane(
                        GetOuterElevatedPosition(interiorVertex) - edgeMid, extrudeDir);

                    if (Vector3.Dot(inwardNormal, towardInterior) < 0f)
                    {
                        inwardNormal = -inwardNormal;
                    }

                    bool duplicate = false;
                    for (int existing = 0; existing < inwardNormals.Count; existing++)
                    {
                        if (Vector3.Dot(inwardNormals[existing], inwardNormal) > 0.9999f)
                        {
                            duplicate = true;
                            break;
                        }
                    }

                    if (!duplicate)
                    {
                        inwardNormals.Add(inwardNormal);
                    }
                }

                if (inwardNormals.Count == 0)
                {
                    return centreDir.sqrMagnitude > 1e-8f
                        ? centreDir.normalized * width
                        : Vector3.zero;
                }

                if (inwardNormals.Count == 1)
                {
                    return inwardNormals[0] * width;
                }

                Vector3 miterDir =
                    inwardNormals[0] + inwardNormals[1];

                if (miterDir.sqrMagnitude < 1e-8f)
                {
                    return inwardNormals[0] * width;
                }

                miterDir.Normalize();
                float minDot = 1f;

                for (int n = 0; n < inwardNormals.Count; n++)
                {
                    float d = Vector3.Dot(miterDir, inwardNormals[n]);
                    if (d > 0.0001f)
                    {
                        minDot = Mathf.Min(minDot, d);
                    }
                }

                float miterLength =
                    width / Mathf.Max(0.0001f, minDot);
                miterLength = Mathf.Min(
                    miterLength,
                    width * 2.5f);

                return miterDir * miterLength;
            }

            float heightLimitedBevelWidth = Mathf.Min(
                Mathf.Max(0f, bevelWidth),
                Mathf.Abs(height) * 0.49f);

            Dictionary<int, float> bevelWidthByComponent = new();

            if (useBevel)
            {
                for (int component = 0; component < bevelComponentCount; component++)
                {
                    if (!bevelComponentCentres.TryGetValue(component, out Vector3 componentCentre))
                    {
                        continue;
                    }

                    float minPlanarRadius = float.MaxValue;

                    foreach (KeyValuePair<Vector3Int, int> pair in bevelComponentByKey)
                    {
                        if (pair.Value != component ||
                            !bevelBoundaryRepresentative.TryGetValue(pair.Key, out int representative))
                        {
                            continue;
                        }

                        Vector3 outerTopP = GetOuterElevatedPosition(representative);
                        float radius = Vector3.ProjectOnPlane(
                            componentCentre - outerTopP,
                            signedExtrudeDir).magnitude;

                        if (radius > 0.0001f)
                        {
                            minPlanarRadius = Mathf.Min(minPlanarRadius, radius);
                        }
                    }

                    float componentWidth = heightLimitedBevelWidth;
                    if (minPlanarRadius < float.MaxValue)
                    {
                        componentWidth = Mathf.Min(
                            componentWidth,
                            minPlanarRadius * 0.45f);
                    }

                    bevelWidthByComponent[component] = componentWidth;
                }

                bool anyUsableBevel = false;
                foreach (float componentWidth in bevelWidthByComponent.Values)
                {
                    if (componentWidth > 0.0001f)
                    {
                        anyUsableBevel = true;
                        break;
                    }
                }

                if (!anyUsableBevel)
                {
                    useBevel = false;
                }
            }

            float GetBevelWidthForVertex(int srcVertIdx)
            {
                Vector3Int key = PosKey(sourcePositions[srcVertIdx]);
                return bevelComponentByKey.TryGetValue(key, out int component) &&
                    bevelWidthByComponent.TryGetValue(component, out float componentWidth)
                    ? componentWidth
                    : heightLimitedBevelWidth;
            }

            if (useBevel)
            {
                Dictionary<Vector3Int, Vector3> unitInsets = new();
                foreach (KeyValuePair<Vector3Int, int> pair in bevelBoundaryRepresentative)
                {
                    unitInsets[pair.Key] = GetBevelInsetVector(pair.Value, GetOuterElevatedPosition(pair.Value), 1f);
                }

                Vector3 CandidateCap(int source)
                {
                    Vector3 position = GetOuterElevatedPosition(source);
                    Vector3Int key = PosKey(sourcePositions[source]);
                    return unitInsets.TryGetValue(key, out Vector3 inset) ? position + (inset * GetBevelWidthForVertex(source)) : position;
                }
                for (int attempt = 0; attempt < 16; attempt++)
                {
                    HashSet<int> reduce = new();
                    foreach (int tri in triangleIndices)
                    {
                        int a = tris[tri * 3], c = tris[(tri * 3) + 2], d = tris[(tri * 3) + 1];
                        Vector3 reference = Vector3.Cross(GetOuterElevatedPosition(d) - GetOuterElevatedPosition(a), GetOuterElevatedPosition(c) - GetOuterElevatedPosition(a));
                        Vector3 normal = Vector3.Cross(CandidateCap(d) - CandidateCap(a), CandidateCap(c) - CandidateCap(a));
                        if (reference.sqrMagnitude <= 1e-16f || Vector3.Dot(reference, normal) > reference.sqrMagnitude * .0001f)
                        {
                            continue;
                        }

                        foreach (int vertex in new[] { a, d, c })
                        {
                            if (bevelComponentByKey.TryGetValue(PosKey(sourcePositions[vertex]), out int component) && bevelWidthByComponent[component] > 0f)
                            {
                                _ = reduce.Add(component);
                            }
                        }
                    }
                    if (reduce.Count == 0)
                    {
                        break;
                    }

                    foreach (int component in reduce)
                    {
                        float width = bevelWidthByComponent[component] * .5f;
                        bevelWidthByComponent[component] = attempt == 15 || width <= .0001f ? 0f : width;
                    }
                }
                bool anyWidth = false;
                foreach (float width in bevelWidthByComponent.Values)
                {
                    anyWidth |= width > .0001f;
                }

                if (!anyWidth)
                {
                    useBevel = false;
                }
            }

            int AddExtrudedVertexCopy(int srcVertIdx, Vector3 position)
            {
                int newIdx = verts.Count;
                verts.Add(position);

                GetGeneratedAttributes(
                    srcVertIdx,
                    out Color32 generatedColor,
                    out Vector4 generatedUV2);

                colors.Add(generatedColor);
                uv0.Add(uv0[srcVertIdx]);
                uv2.Add(generatedUV2);
                uv3.Add(uv3[srcVertIdx]);

                return newIdx;
            }

            bool roundedFootprintAttached = false;

            int GetElevatedVertex(int srcVertIdx)
            {
                Vector3 origP = sourcePositions[srcVertIdx];
                Vector3Int k = PosKey(origP);
                if (posKeyToElevatedVert.TryGetValue(k, out int elevIdx))
                {
                    return elevIdx;
                }

                Vector3 topP = GetOuterElevatedPosition(srcVertIdx);
                bool isBoundaryPosition = skirtBaseKeys.Contains(k);

                if (useBevel && isBoundaryPosition)
                {
                    float localBevelWidth = GetBevelWidthForVertex(srcVertIdx);
                    topP += GetBevelInsetVector(
                        srcVertIdx,
                        topP,
                        localBevelWidth);
                }
                bool needsBase =
                    unmaskedVerts.Contains(srcVertIdx) ||
                    isBoundaryPosition ||
                    roundedFootprintAttached;

                if (!needsBase)
                {
                    verts[srcVertIdx] = topP;
                    ApplyGeneratedAttributes(srcVertIdx, srcVertIdx);

                    posKeyToElevatedVert[k] = srcVertIdx;
                    return srcVertIdx;
                }

                int newIdx = AddExtrudedVertexCopy(srcVertIdx, topP);

                posKeyToElevatedVert[k] = newIdx;
                return newIdx;
            }
            Dictionary<(Vector3Int key, int ring), int> bevelRingVerts = new();

            int GetBevelRingVertex(int srcVertIdx, int ring)
            {
                ring = Mathf.Clamp(ring, 0, bevelSegCount);

                if (ring == bevelSegCount)
                {
                    return GetElevatedVertex(srcVertIdx);
                }

                Vector3 origP = sourcePositions[srcVertIdx];
                Vector3Int posKey = PosKey(origP);
                (Vector3Int key, int ring) cacheKey = (posKey, ring);

                if (bevelRingVerts.TryGetValue(cacheKey, out int cached))
                {
                    return cached;
                }

                Vector3 outerTopP = GetOuterElevatedPosition(srcVertIdx);
                float localBevelWidth = GetBevelWidthForVertex(srcVertIdx);

                float t = ring / (float)bevelSegCount;
                float angle = t * Mathf.PI * 0.5f;

                float inset = Mathf.Sin(angle) * localBevelWidth;
                float down = Mathf.Cos(angle) * localBevelWidth;

                Vector3 ringP =
                    outerTopP +
                    GetBevelInsetVector(
                        srcVertIdx,
                        outerTopP,
                        inset) -
                    (signedExtrudeDir * down);

                int idx = AddExtrudedVertexCopy(srcVertIdx, ringP);
                bevelRingVerts[cacheKey] = idx;
                return idx;
            }
            Dictionary<Vector3Int, int> generatedSkirtBaseVerts = new();

            int GetGeneratedSkirtBaseVertex(int srcVertIdx)
            {
                Vector3Int key = PosKey(sourcePositions[srcVertIdx]);
                if (generatedSkirtBaseVerts.TryGetValue(key, out int existing))
                {
                    return existing;
                }

                int newIdx = verts.Count;
                verts.Add(sourcePositions[srcVertIdx]);

                GetGeneratedAttributes(
                    srcVertIdx,
                    out Color32 generatedColor,
                    out Vector4 generatedUV2);

                colors.Add(generatedColor);
                uv0.Add(uv0[srcVertIdx]);
                uv2.Add(generatedUV2);
                uv3.Add(uv3[srcVertIdx]);

                generatedSkirtBaseVerts[key] = newIdx;
                return newIdx;
            }
            List<int> newTris = new(tris);
            int skirtStartTriIdx = newTris.Count;

            List<int>[][] roundedFootprintSides = null;
            List<List<int>> roundedRing0Loops = null;
            List<List<int>> roundedSourceLoops = null;
            List<List<Vector3Int>> roundedKeyLoops = null;

            void AddSkirtQuad(int lowerA, int lowerB, int upperA, int upperB)
            {
                newTris.Add(lowerA); newTris.Add(upperB); newTris.Add(upperA);
                newTris.Add(lowerA); newTris.Add(lowerB); newTris.Add(upperB);
            }

            void AddDirectedTriangle(int a, int b, int c, Vector3 desiredOutward)
            {
                Vector3 normal = Vector3.Cross(
                    verts[b] - verts[a],
                    verts[c] - verts[a]);

                if (normal.sqrMagnitude <= 1e-12f)
                {
                    return;
                }

                newTris.Add(a);
                newTris.Add(b);
                newTris.Add(c);
            }

            void AddDirectedQuad(
                int lowerA,
                int lowerB,
                int upperA,
                int upperB,
                Vector3 desiredOutward)
            {
                AddDirectedTriangle(
                    lowerA,
                    upperB,
                    upperA,
                    desiredOutward);

                AddDirectedTriangle(
                    lowerA,
                    lowerB,
                    upperB,
                    desiredOutward);
            }
            int AddTerrainVertexCopy(int srcVertIdx, Vector3 position)
            {
                int newIdx = verts.Count;
                verts.Add(position);
                colors.Add(colors[srcVertIdx]);
                uv0.Add(uv0[srcVertIdx]);
                uv2.Add(uv2[srcVertIdx]);
                uv3.Add(uv3[srcVertIdx]);
                return newIdx;
            }

            Dictionary<Vector3Int, Vector3Int> incomingBoundary = new();
            Dictionary<Vector3Int, Vector3Int> outgoingBoundary = new();
            Dictionary<Vector3Int, int> boundarySourceVertex = new();

            foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> edge in directedEdges)
            {
                Vector3Int a = edge.Key.Item1;
                Vector3Int b = edge.Key.Item2;

                outgoingBoundary[a] = b;
                incomingBoundary[b] = a;

                _ = boundarySourceVertex.TryAdd(a, edge.Value.vA);
                _ = boundarySourceVertex.TryAdd(b, edge.Value.vB);
            }
            Dictionary<Vector3Int, List<int>> groundCornerArcs = new();
            Dictionary<Vector3Int, List<int>> wallBaseCornerArcs = new();
            Dictionary<(Vector3Int key, int ring), List<int>> bevelCornerArcs = new();
            Dictionary<Vector3Int, Vector3> cornerOutwardDirs = new();
            Dictionary<Vector3Int, float> cornerRadiusByKey = new();
            bool TryGetCornerDirections(
                Vector3 center,
                Vector3 prev,
                Vector3 next,
                out Vector3 prevDir,
                out Vector3 nextDir)
            {
                prevDir = Vector3.ProjectOnPlane(
                    prev - center,
                    signedExtrudeDir);

                nextDir = Vector3.ProjectOnPlane(
                    next - center,
                    signedExtrudeDir);

                if (prevDir.sqrMagnitude < 1e-10f ||
                    nextDir.sqrMagnitude < 1e-10f)
                {
                    return false;
                }

                prevDir.Normalize();
                nextDir.Normalize();
                return true;
            }

            List<Vector3> BuildCornerArcPositions(
                Vector3 center,
                Vector3 prevDir,
                Vector3 nextDir,
                float radius)
            {
                List<Vector3> points = new(bevelSegCount + 1);

                Vector3 start =
                    center + (prevDir * radius);

                Vector3 finish =
                    center + (nextDir * radius);

                for (int segment = 0;
                     segment <= bevelSegCount;
                     segment++)
                {
                    float tCorner =
                        segment / (float)bevelSegCount;

                    float inv = 1f - tCorner;
                    Vector3 point =
                        (inv * inv * start) +
                        (2f * inv * tCorner * center) +
                        (tCorner * tCorner * finish);

                    points.Add(point);
                }

                return points;
            }
            bool useRoundedBevelFootprintCorners = true;

            if (useBevel && useRoundedBevelFootprintCorners)
            {
                foreach (KeyValuePair<Vector3Int, int> cornerEntry
                         in boundarySourceVertex)
                {
                    Vector3Int cornerKey =
                        cornerEntry.Key;

                    int srcCorner =
                        cornerEntry.Value;

                    if (!incomingBoundary.TryGetValue(
                            cornerKey,
                            out Vector3Int prevKey) ||
                        !outgoingBoundary.TryGetValue(
                            cornerKey,
                            out Vector3Int nextKey) ||
                        prevKey == nextKey ||
                        !boundarySourceVertex.TryGetValue(
                            prevKey,
                            out int srcPrev) ||
                        !boundarySourceVertex.TryGetValue(
                            nextKey,
                            out int srcNext))
                    {
                        continue;
                    }

                    Vector3 baseCorner =
                        verts[srcCorner];

                    Vector3 basePrev =
                        verts[srcPrev];

                    Vector3 baseNext =
                        verts[srcNext];

                    if (!TryGetCornerDirections(
                            baseCorner,
                            basePrev,
                            baseNext,
                            out Vector3 basePrevDir,
                            out Vector3 baseNextDir))
                    {
                        continue;
                    }
                    Vector3 ring0Corner =
                        verts[GetBevelRingVertex(
                            srcCorner,
                            0)];

                    Vector3 ring0Prev =
                        verts[GetBevelRingVertex(
                            srcPrev,
                            0)];

                    Vector3 ring0Next =
                        verts[GetBevelRingVertex(
                            srcNext,
                            0)];

                    if (!TryGetCornerDirections(
                            ring0Corner,
                            ring0Prev,
                            ring0Next,
                            out _,
                            out _))
                    {
                        continue;
                    }

                    float basePrevLen =
                        Vector3.ProjectOnPlane(
                            basePrev - baseCorner,
                            signedExtrudeDir).magnitude;

                    float baseNextLen =
                        Vector3.ProjectOnPlane(
                            baseNext - baseCorner,
                            signedExtrudeDir).magnitude;

                    float ring0PrevLen =
                        Vector3.ProjectOnPlane(
                            ring0Prev - ring0Corner,
                            signedExtrudeDir).magnitude;

                    float ring0NextLen =
                        Vector3.ProjectOnPlane(
                            ring0Next - ring0Corner,
                            signedExtrudeDir).magnitude;

                    float localWidth =
                        GetBevelWidthForVertex(
                            srcCorner);

                    float cornerRadius =
                        Mathf.Min(
                            localWidth,
                            Mathf.Min(
                                Mathf.Min(
                                    basePrevLen,
                                    baseNextLen),
                                Mathf.Min(
                                    ring0PrevLen,
                                    ring0NextLen)) *
                            0.42f);

                    if (cornerRadius <= 0.0001f)
                    {
                        continue;
                    }

                    cornerRadiusByKey[cornerKey] =
                        cornerRadius;
                    Vector3 incomingOutward =
                        GetBoundaryEdgeOutward(
                            ring0Prev,
                            ring0Corner);

                    Vector3 outgoingOutward =
                        GetBoundaryEdgeOutward(
                            ring0Corner,
                            ring0Next);

                    Vector3 outward =
                        incomingOutward + outgoingOutward;

                    if (outward.sqrMagnitude < 1e-10f)
                    {
                        outward = outgoingOutward.sqrMagnitude > 1e-10f
                            ? outgoingOutward
                            : incomingOutward;
                    }
                    else
                    {
                        outward.Normalize();
                    }

                    cornerOutwardDirs[cornerKey] =
                        outward;
                    List<Vector3> baseArcPositions =
                        BuildCornerArcPositions(
                            baseCorner,
                            basePrevDir,
                            baseNextDir,
                            cornerRadius);

                    List<int> groundArc =
                        new(bevelSegCount + 1);

                    List<int> wallBaseArc =
                        new(bevelSegCount + 1);

                    for (int p = 0;
                         p < baseArcPositions.Count;
                         p++)
                    {
                        Vector3 point =
                            baseArcPositions[p];

                        groundArc.Add(
                            AddTerrainVertexCopy(
                                srcCorner,
                                point));

                        wallBaseArc.Add(
                            AddExtrudedVertexCopy(
                                srcCorner,
                                point));
                    }

                    groundCornerArcs[cornerKey] =
                        groundArc;

                    wallBaseCornerArcs[cornerKey] =
                        wallBaseArc;
                    for (int ring = 0;
                         ring < bevelSegCount;
                         ring++)
                    {
                        Vector3 center =
                            verts[GetBevelRingVertex(
                                srcCorner,
                                ring)];

                        Vector3 prev =
                            verts[GetBevelRingVertex(
                                srcPrev,
                                ring)];

                        Vector3 next =
                            verts[GetBevelRingVertex(
                                srcNext,
                                ring)];

                        if (!TryGetCornerDirections(
                                center,
                                prev,
                                next,
                                out Vector3 prevDir,
                                out Vector3 nextDir))
                        {
                            continue;
                        }

                        float tBevel =
                            ring /
                            (float)bevelSegCount;

                        float angle =
                            tBevel *
                            Mathf.PI *
                            0.5f;
                        float ringRadius =
                            cornerRadius *
                            Mathf.Cos(angle);
                        float ringEdgeLength = Mathf.Min(
                            Vector3.ProjectOnPlane(prev - center, signedExtrudeDir).magnitude,
                            Vector3.ProjectOnPlane(next - center, signedExtrudeDir).magnitude);
                        ringRadius = Mathf.Clamp(ringRadius, 0f, ringEdgeLength * 0.42f);

                        List<Vector3> ringPositions =
                            BuildCornerArcPositions(
                                center,
                                prevDir,
                                nextDir,
                                ringRadius);

                        List<int> ringArc =
                            new(bevelSegCount + 1);

                        for (int p = 0;
                             p < ringPositions.Count;
                             p++)
                        {
                            ringArc.Add(
                                AddExtrudedVertexCopy(
                                    srcCorner,
                                    ringPositions[p]));
                        }

                        bevelCornerArcs[
                            (cornerKey, ring)] =
                            ringArc;
                    }
                }
            }

            bool TryGetCornerArc(
                Dictionary<Vector3Int, List<int>> map,
                Vector3Int key,
                out List<int> arc)
            {
                if (map.TryGetValue(
                        key,
                        out arc) &&
                    arc != null &&
                    arc.Count >= 2)
                {
                    return true;
                }

                arc = null;
                return false;
            }

            bool TryGetBevelCornerArc(
                Vector3Int key,
                int ring,
                out List<int> arc)
            {
                if (bevelCornerArcs.TryGetValue(
                        (key, ring),
                        out arc) &&
                    arc != null &&
                    arc.Count >= 2)
                {
                    return true;
                }

                arc = null;
                return false;
            }

            Vector3 GetBoundaryEdgeOutward(
                Vector3 a,
                Vector3 b)
            {
                Vector3 edgeDir = Vector3.ProjectOnPlane(
                    b - a,
                    extrudeDir);

                if (edgeDir.sqrMagnitude <= 1e-10f)
                {
                    return Vector3.zero;
                }

                edgeDir.Normalize();

                Vector3 outward =
                    Vector3.Cross(
                        edgeDir,
                        signedExtrudeDir);

                if (outward.sqrMagnitude > 1e-10f)
                {
                    outward.Normalize();
                }

                return outward;
            }

            Vector3 GetEdgeOutward(
                int a0,
                int b0,
                int a1,
                int b1)
            {
                Vector3 lowerOutward =
                    GetBoundaryEdgeOutward(
                        verts[a0],
                        verts[b0]);

                Vector3 upperOutward =
                    GetBoundaryEdgeOutward(
                        verts[a1],
                        verts[b1]);

                Vector3 outward =
                    lowerOutward + upperOutward;

                if (outward.sqrMagnitude <= 1e-10f)
                {
                    outward = lowerOutward.sqrMagnitude > 1e-10f
                        ? lowerOutward
                        : upperOutward;
                }
                else
                {
                    outward.Normalize();
                }

                return outward;
            }
            if (useBevel &&
                useRoundedBevelFootprintCorners &&
                boundarySourceVertex.Count > 0 &&
                outgoingBoundary.Count > 0)
            {
                Vector3 frameUp =
                    extrudeDir.sqrMagnitude > 1e-10f
                        ? extrudeDir.normalized
                        : Vector3.up;

                Matrix4x4 frameToLocal =
                    Matrix4x4.TRS(
                        centroid,
                        Quaternion.FromToRotation(
                            Vector3.up,
                            frameUp),
                        Vector3.one);

                Matrix4x4 localToFrame =
                    frameToLocal.inverse;

                List<Vector3[]> roundedFootprintsFrame = new();
                roundedRing0Loops = new List<List<int>>();
                roundedSourceLoops = new List<List<int>>();
                roundedKeyLoops = new List<List<Vector3Int>>();

                HashSet<Vector3Int> visitedBoundaryKeys = new();
                bool everyBoundaryLoopClosed = true;

                foreach (Vector3Int startKey in outgoingBoundary.Keys)
                {
                    if (visitedBoundaryKeys.Contains(startKey))
                    {
                        continue;
                    }

                    List<Vector3> footprint = new();
                    List<int> ring0Loop = new();
                    List<int> sourceLoop = new();
                    List<Vector3Int> keyLoop = new();

                    Vector3Int current = startKey;
                    bool closed = false;
                    int guard = 0;

                    while (guard++ <= outgoingBoundary.Count + 1)
                    {
                        if (visitedBoundaryKeys.Contains(current))
                        {
                            closed = current == startKey;
                            break;
                        }

                        if (!TryGetBevelCornerArc(
                                current,
                                0,
                                out List<int> ring0Arc) ||
                            ring0Arc == null ||
                            ring0Arc.Count < 2 ||
                            !boundarySourceVertex.TryGetValue(
                                current,
                                out int srcCorner))
                        {
                            break;
                        }
                        Vector3 sourceGroundFrame =
                            localToFrame.MultiplyPoint3x4(
                                verts[srcCorner]);

                        for (int p = 0; p < ring0Arc.Count; p++)
                        {
                            int ring0Vertex = ring0Arc[p];

                            if (ring0Vertex < 0 ||
                                ring0Vertex >= verts.Count)
                            {
                                everyBoundaryLoopClosed = false;
                                break;
                            }

                            Vector3 footprintPoint =
                                localToFrame.MultiplyPoint3x4(
                                    verts[ring0Vertex]);

                            footprintPoint.y =
                                sourceGroundFrame.y;

                            footprint.Add(footprintPoint);
                            ring0Loop.Add(ring0Vertex);
                            sourceLoop.Add(srcCorner);
                            keyLoop.Add(current);
                        }

                        if (!everyBoundaryLoopClosed)
                        {
                            break;
                        }

                        _ = visitedBoundaryKeys.Add(current);

                        if (!outgoingBoundary.TryGetValue(
                                current,
                                out Vector3Int next))
                        {
                            break;
                        }

                        current = next;

                        if (current == startKey)
                        {
                            closed = true;
                            break;
                        }
                    }

                    if (!closed || footprint.Count < 3)
                    {
                        everyBoundaryLoopClosed = false;
                        break;
                    }

                    roundedFootprintsFrame.Add(
                        footprint.ToArray());

                    roundedRing0Loops.Add(
                        ring0Loop);

                    roundedSourceLoops.Add(
                        sourceLoop);

                    roundedKeyLoops.Add(
                        keyLoop);
                }

                if (everyBoundaryLoopClosed &&
                    roundedFootprintsFrame.Count > 0 &&
                    visitedBoundaryKeys.Count == boundarySourceVertex.Count)
                {
                    List<int> terrainOnlyTriangles =
                        new(tris);
                    List<Vector3> fittedVerts = new(verts);
                    List<Color32> fittedColors = new(colors);
                    List<Vector2> fittedUV0 = new(uv0);
                    List<Vector4> fittedUV2 = new(uv2), fittedUV3 = new(uv3);
                    bool attached =
                        DPT_ArchFootprintTopology.Attach(
                            fittedVerts,
                            fittedColors,
                            fittedUV0,
                            fittedUV2,
                            fittedUV3,
                            localToFrame,
                            frameToLocal,
                            terrainOnlyTriangles,
                            roundedFootprintsFrame.ToArray(),
                            null,
                            out List<int> fittedGround,
                            out List<int>[][] fittedSides,
                            out _, allowBorderVertexMoves: false);

                    bool validAttachedSides =
                        attached &&
                        fittedGround != null &&
                        fittedSides != null &&
                        fittedSides.Length == roundedFootprintsFrame.Count;

                    if (validAttachedSides)
                    {
                        for (int footprintIndex = 0;
                             footprintIndex < fittedSides.Length &&
                             validAttachedSides;
                             footprintIndex++)
                        {
                            List<int>[] sides =
                                fittedSides[footprintIndex];

                            if (sides == null ||
                                footprintIndex >= roundedRing0Loops.Count ||
                                sides.Length != roundedRing0Loops[footprintIndex].Count)
                            {
                                validAttachedSides = false;
                                break;
                            }

                            for (int side = 0;
                                 side < sides.Length;
                                 side++)
                            {
                                if (sides[side] == null ||
                                    sides[side].Count < 2)
                                {
                                    validAttachedSides = false;
                                    break;
                                }
                            }
                        }
                    }

                    if (validAttachedSides)
                    {
                        verts = fittedVerts; colors = fittedColors; uv0 = fittedUV0; uv2 = fittedUV2; uv3 = fittedUV3;
                        roundedFootprintAttached = true;
                        roundedFootprintSides = fittedSides;
                        newTris = fittedGround;
                    }
                    else
                    {
                        groundCornerArcs.Clear();
                        wallBaseCornerArcs.Clear();
                        bevelCornerArcs.Clear();
                    }
                }
            }

            if (useBevel &&
                useRoundedBevelFootprintCorners &&
                !roundedFootprintAttached)
            {
                groundCornerArcs.Clear();
                wallBaseCornerArcs.Clear();
                bevelCornerArcs.Clear();
            }

            if (roundedFootprintAttached)
            {
                HashSet<int> rebuiltCapSelection = new();

                foreach (int tri in triangleIndices)
                {
                    int baseI = tri * 3;

                    int newCapTri =
                        newTris.Count / 3;

                    newTris.Add(
                        GetElevatedVertex(
                            tris[baseI]));

                    newTris.Add(
                        GetElevatedVertex(
                            tris[baseI + 1]));

                    newTris.Add(
                        GetElevatedVertex(
                            tris[baseI + 2]));

                    _ = rebuiltCapSelection.Add(
                        newCapTri);
                }

                triangleIndices =
                    rebuiltCapSelection;
            }
            else
            {
                foreach (int tri in triangleIndices)
                {
                    int baseI = tri * 3;

                    newTris[baseI] =
                        GetElevatedVertex(
                            tris[baseI]);

                    newTris[baseI + 1] =
                        GetElevatedVertex(
                            tris[baseI + 1]);

                    newTris[baseI + 2] =
                        GetElevatedVertex(
                            tris[baseI + 2]);
                }
            }

            skirtStartTriIdx =
                newTris.Count;
            if (roundedFootprintAttached &&
                roundedFootprintSides != null &&
                roundedRing0Loops != null &&
                roundedSourceLoops != null &&
                roundedKeyLoops != null)
            {
                Dictionary<int, int> fittedTerrainToWallVertex = new();

                int GetAttachedWallBaseVertex(
                    int terrainVertex,
                    int sourceVertex)
                {
                    if (fittedTerrainToWallVertex.TryGetValue(
                            terrainVertex,
                            out int existing))
                    {
                        return existing;
                    }

                    if (terrainVertex < 0 ||
                        terrainVertex >= verts.Count)
                    {
                        return -1;
                    }

                    int wallVertex =
                        AddExtrudedVertexCopy(
                            sourceVertex,
                            verts[terrainVertex]);

                    fittedTerrainToWallVertex[terrainVertex] =
                        wallVertex;

                    return wallVertex;
                }

                for (int footprintIndex = 0;
                     footprintIndex < roundedFootprintSides.Length;
                     footprintIndex++)
                {
                    List<int>[] sides =
                        roundedFootprintSides[footprintIndex];

                    if (sides == null ||
                        footprintIndex >= roundedRing0Loops.Count ||
                        footprintIndex >= roundedSourceLoops.Count ||
                        footprintIndex >= roundedKeyLoops.Count)
                    {
                        continue;
                    }

                    List<int> ring0Loop =
                        roundedRing0Loops[footprintIndex];

                    List<int> sourceLoop =
                        roundedSourceLoops[footprintIndex];

                    List<Vector3Int> keyLoop =
                        roundedKeyLoops[footprintIndex];

                    int sideCount =
                        Mathf.Min(
                            sides.Length,
                            ring0Loop.Count);

                    for (int side = 0;
                         side < sideCount;
                         side++)
                    {
                        int next =
                            (side + 1) %
                            ring0Loop.Count;

                        if (next >= ring0Loop.Count ||
                            side >= sourceLoop.Count ||
                            side >= keyLoop.Count)
                        {
                            continue;
                        }

                        List<int> baseVertices =
                            sides[side];

                        if (baseVertices == null ||
                            baseVertices.Count < 2)
                        {
                            continue;
                        }

                        int topA =
                            ring0Loop[side];

                        int topB =
                            ring0Loop[next];

                        int sourceVertex =
                            sourceLoop[side];

                        List<int> wallBaseVertices =
                            new(baseVertices.Count);

                        for (int i = 0;
                             i < baseVertices.Count;
                             i++)
                        {
                            int wallBase =
                                GetAttachedWallBaseVertex(
                                    baseVertices[i],
                                    sourceVertex);

                            if (wallBase >= 0)
                            {
                                wallBaseVertices.Add(
                                    wallBase);
                            }
                        }

                        if (wallBaseVertices.Count < 2)
                        {
                            continue;
                        }
                        Vector3 desiredOutward =
                            GetBoundaryEdgeOutward(
                                verts[topA],
                                verts[topB]);

                        for (int i = 0;
                             i + 1 < wallBaseVertices.Count;
                             i++)
                        {
                            AddDirectedTriangle(
                                topA,
                                wallBaseVertices[i],
                                wallBaseVertices[i + 1],
                                desiredOutward);
                        }

                        AddDirectedTriangle(
                            topA,
                            wallBaseVertices[^1],
                            topB,
                            desiredOutward);
                    }
                }
            }

            foreach (KeyValuePair<
                         (Vector3Int, Vector3Int),
                         (int vA, int vB)> edge
                     in directedEdges)
            {
                int origVA =
                    edge.Value.vA;

                int origVB =
                    edge.Value.vB;

                int baseVA =
                    GetGeneratedSkirtBaseVertex(
                        origVA);

                int baseVB =
                    GetGeneratedSkirtBaseVertex(
                        origVB);

                if (!useBevel || (GetBevelWidthForVertex(origVA) <= .0001f && GetBevelWidthForVertex(origVB) <= .0001f))
                {
                    int topVA =
                        GetElevatedVertex(
                            origVA);

                    int topVB =
                        GetElevatedVertex(
                            origVB);

                    AddSkirtQuad(
                        baseVA,
                        baseVB,
                        topVA,
                        topVB);

                    continue;
                }

                Vector3Int keyA =
                    edge.Key.Item1;

                Vector3Int keyB =
                    edge.Key.Item2;

                bool hasBaseA =
                    TryGetCornerArc(
                        wallBaseCornerArcs,
                        keyA,
                        out List<int> baseArcA);

                bool hasBaseB =
                    TryGetCornerArc(
                        wallBaseCornerArcs,
                        keyB,
                        out List<int> baseArcB);

                bool hasRing0A =
                    TryGetBevelCornerArc(
                        keyA,
                        0,
                        out List<int> ring0ArcA);

                bool hasRing0B =
                    TryGetBevelCornerArc(
                        keyB,
                        0,
                        out List<int> ring0ArcB);

                if (!roundedFootprintAttached)
                {
                    if (hasBaseA &&
                        hasBaseB &&
                        hasRing0A &&
                        hasRing0B)
                    {
                        int lowerA =
                            baseArcA[^1];

                        int lowerB =
                            baseArcB[0];

                        int upperA =
                            ring0ArcA[^1];

                        int upperB =
                            ring0ArcB[0];

                        Vector3 desiredOutward =
                            GetEdgeOutward(
                                lowerA,
                                lowerB,
                                upperA,
                                upperB);

                        AddDirectedQuad(
                            lowerA,
                            lowerB,
                            upperA,
                            upperB,
                            desiredOutward);
                    }
                    else
                    {
                        int firstA =
                            GetBevelRingVertex(
                                origVA,
                                0);

                        int firstB =
                            GetBevelRingVertex(
                                origVB,
                                0);

                        Vector3 desiredOutward =
                            GetBoundaryEdgeOutward(
                                verts[firstA],
                                verts[firstB]);

                        AddDirectedQuad(
                            baseVA,
                            baseVB,
                            firstA,
                            firstB,
                            desiredOutward);
                    }
                }
                for (int ring = 0;
                     ring < bevelSegCount - 1;
                     ring++)
                {
                    bool hasCurrentA =
                        TryGetBevelCornerArc(
                            keyA,
                            ring,
                            out List<int> currentA);

                    bool hasCurrentB =
                        TryGetBevelCornerArc(
                            keyB,
                            ring,
                            out List<int> currentB);

                    bool hasNextA =
                        TryGetBevelCornerArc(
                            keyA,
                            ring + 1,
                            out List<int> nextA);

                    bool hasNextB =
                        TryGetBevelCornerArc(
                            keyB,
                            ring + 1,
                            out List<int> nextB);

                    if (hasCurrentA &&
                        hasCurrentB &&
                        hasNextA &&
                        hasNextB)
                    {
                        int lowerA =
                            currentA[^1];

                        int lowerB =
                            currentB[0];

                        int upperA =
                            nextA[^1];

                        int upperB =
                            nextB[0];

                        Vector3 desiredOutward =
                            GetEdgeOutward(
                                lowerA,
                                lowerB,
                                upperA,
                                upperB);

                        AddDirectedQuad(
                            lowerA,
                            lowerB,
                            upperA,
                            upperB,
                            desiredOutward);
                    }
                    else
                    {
                        int lowerA =
                            GetBevelRingVertex(
                                origVA,
                                ring);

                        int lowerB =
                            GetBevelRingVertex(
                                origVB,
                                ring);

                        int upperA =
                            GetBevelRingVertex(
                                origVA,
                                ring + 1);

                        int upperB =
                            GetBevelRingVertex(
                                origVB,
                                ring + 1);

                        Vector3 desiredOutward =
                            GetBoundaryEdgeOutward(
                                verts[lowerA],
                                verts[lowerB]);

                        AddDirectedQuad(
                            lowerA,
                            lowerB,
                            upperA,
                            upperB,
                            desiredOutward);
                    }
                }
                int finalRing =
                    bevelSegCount - 1;

                bool hasFinalA =
                    TryGetBevelCornerArc(
                        keyA,
                        finalRing,
                        out List<int> finalA);

                bool hasFinalB =
                    TryGetBevelCornerArc(
                        keyB,
                        finalRing,
                        out List<int> finalB);

                int capA =
                    GetElevatedVertex(
                        origVA);

                int capB =
                    GetElevatedVertex(
                        origVB);

                if (hasFinalA &&
                    hasFinalB)
                {
                    int lowerA =
                        finalA[^1];

                    int lowerB =
                        finalB[0];

                    Vector3 desiredOutward =
                        GetEdgeOutward(
                            lowerA,
                            lowerB,
                            capA,
                            capB);

                    AddDirectedQuad(
                        lowerA,
                        lowerB,
                        capA,
                        capB,
                        desiredOutward);
                }
                else
                {
                    int lowerA =
                        GetBevelRingVertex(
                            origVA,
                            finalRing);

                    int lowerB =
                        GetBevelRingVertex(
                            origVB,
                            finalRing);

                    Vector3 desiredOutward =
                        GetBoundaryEdgeOutward(
                            verts[lowerA],
                            verts[lowerB]);

                    AddDirectedQuad(
                        lowerA,
                        lowerB,
                        capA,
                        capB,
                        desiredOutward);
                }
            }
            foreach (KeyValuePair<
                         Vector3Int,
                         List<int>> pair
                     in wallBaseCornerArcs)
            {
                Vector3Int key =
                    pair.Key;

                List<int> baseArc =
                    pair.Value;

                if (baseArc == null ||
                    baseArc.Count < 2 ||
                    !boundarySourceVertex.TryGetValue(
                        key,
                        out int srcCorner) ||
                    !TryGetBevelCornerArc(
                        key,
                        0,
                        out List<int> ring0Arc))
                {
                    continue;
                }

                Vector3 desiredOutward =
                    cornerOutwardDirs.TryGetValue(
                        key,
                        out Vector3 outward)
                        ? outward
                        : Vector3.zero;
                if (!roundedFootprintAttached)
                {
                    int segmentCount =
                        Mathf.Min(
                            baseArc.Count,
                            ring0Arc.Count) -
                        1;

                    for (int segment = 0;
                         segment < segmentCount;
                         segment++)
                    {
                        AddDirectedQuad(
                            baseArc[segment],
                            baseArc[segment + 1],
                            ring0Arc[segment],
                            ring0Arc[segment + 1],
                            desiredOutward);
                    }
                }
                for (int ring = 0;
                     ring < bevelSegCount - 1;
                     ring++)
                {
                    if (!TryGetBevelCornerArc(
                            key,
                            ring,
                            out List<int> currentArc) ||
                        !TryGetBevelCornerArc(
                            key,
                            ring + 1,
                            out List<int> nextArc))
                    {
                        continue;
                    }

                    int count =
                        Mathf.Min(
                            currentArc.Count,
                            nextArc.Count) -
                        1;

                    for (int segment = 0;
                         segment < count;
                         segment++)
                    {
                        AddDirectedQuad(
                            currentArc[segment],
                            currentArc[segment + 1],
                            nextArc[segment],
                            nextArc[segment + 1],
                            desiredOutward);
                    }
                }
                int finalRing =
                    bevelSegCount - 1;

                if (TryGetBevelCornerArc(
                        key,
                        finalRing,
                        out List<int> finalArc))
                {
                    int capCenter =
                        GetElevatedVertex(
                            srcCorner);

                    for (int segment = 0;
                         segment <
                         finalArc.Count - 1;
                         segment++)
                    {
                        AddDirectedTriangle(
                            capCenter,
                            finalArc[segment],
                            finalArc[segment + 1],
                            desiredOutward);
                    }
                }
                if (!roundedFootprintAttached &&
                    TryGetCornerArc(
                        groundCornerArcs,
                        key,
                        out List<int> groundArc))
                {
                    int baseCenter =
                        srcCorner;

                    for (int segment = 0;
                         segment <
                         groundArc.Count - 1;
                         segment++)
                    {
                        AddDirectedTriangle(
                            baseCenter,
                            groundArc[segment],
                            groundArc[segment + 1],
                            extrudeDir);
                    }
                }
            }
            for (int tri = skirtStartTriIdx; tri < newTris.Count; tri += 3)
            {
                int i0 = newTris[tri];
                int i1 = newTris[tri + 1];
                int i2 = newTris[tri + 2];
                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, colors, uv2, null);
            }

            foreach (int tri in triangleIndices)
            {
                int i0 = newTris[tri * 3];
                int i1 = newTris[(tri * 3) + 1];
                int i2 = newTris[(tri * 3) + 2];
                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, colors, uv2, null);
            }

            mesh.SetVertices(verts);
            mesh.colors32 = colors.ToArray();
            mesh.uv = uv0.ToArray();
            mesh.SetUVs(2, uv2);
            if (hasUV3)
            {
                mesh.SetUVs(3, uv3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }
            mesh.triangles = newTris.ToArray();
            Dictionary<Vector3Int, Vector3> elevatedPositions = new();
            foreach (KeyValuePair<Vector3Int, int> pair in posKeyToElevatedVert)
            {
                elevatedPositions[pair.Key] = verts[pair.Value];
            }

            if (targetObj != null)
            {
                HashSet<Vector3Int> referencedPositions = new();
                foreach (int vertex in newTris)
                {
                    _ = referencedPositions.Add(PosKey(verts[vertex]));
                }

                foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTile(targetObj))
                {
                    bool isA = seam.tileAGo == targetObj;
                    foreach (SeamNode node in seam.nodes)
                    {
                        Vector3 position = isA ? node.localPosA : node.localPosB;
                        Vector3Int key = PosKey(position);
                        if (referencedPositions.Contains(key) || !elevatedPositions.TryGetValue(key, out Vector3 capPosition))
                        {
                            continue;
                        }

                        if (isA)
                        {
                            node.localPosA = capPosition;
                        }
                        else
                        {
                            node.localPosB = capPosition;
                        }
                    }
                }
            }

            bool isSmooth = settings == null || settings.isSmoothShaded;
            Transform tr = targetObj != null ? targetObj.transform : null;
            FinalizeMeshTopology(mesh, tr, isSmooth, includeSeamPartners: false);

            HashSet<int> activeExtrudedTris = new();
            int preDynTriCount = newTris.Count / 3;
            foreach (int tri in triangleIndices)
            {
                if (tri < preDynTriCount)
                {
                    _ = activeExtrudedTris.Add(tri);
                }
            }

            bool dynTopoRan = false;
            float maxExtrudeRad = 0f;
            if (settings != null && settings.enableDynamicTopology)
            {
                Vector3 centerWorld = tr != null ? tr.TransformPoint(centroid + (extrudeDir * (height * 0.5f))) : centroid + (extrudeDir * (height * 0.5f));
                float edgeLen = (settings.maxEdgeLength > 0.05f) ? settings.maxEdgeLength : 1.0f;

                HashSet<int> extrudedVertIndices = new();
                foreach (int tri in triangleIndices)
                {
                    _ = extrudedVertIndices.Add(newTris[tri * 3]);
                    _ = extrudedVertIndices.Add(newTris[(tri * 3) + 1]);
                    _ = extrudedVertIndices.Add(newTris[(tri * 3) + 2]);
                }
                for (int i = skirtStartTriIdx; i < newTris.Count; i++)
                {
                    _ = extrudedVertIndices.Add(newTris[i]);
                }

                foreach (int vIdx in extrudedVertIndices)
                {
                    if (vIdx >= 0 && vIdx < verts.Count)
                    {
                        Vector3 wPos = tr != null ? tr.TransformPoint(verts[vIdx]) : verts[vIdx];
                        maxExtrudeRad = Mathf.Max(maxExtrudeRad, Vector3.Distance(centerWorld, wPos));
                    }
                }
                float subdivRadius = maxExtrudeRad + 0.2f;

                List<DPT_GroundBrushUtility.TerrainTileContext> tileList = new()
                {
                    new DPT_GroundBrushUtility.TerrainTileContext
                    {
                        gameObject = targetObj,
                        transform = tr,
                        mesh = mesh,
                        meshFilter = targetObj != null ? targetObj.GetComponent<MeshFilter>() : null,
                        collider = targetObj != null ? targetObj.GetComponent<MeshCollider>() : null
                    }
                };

                const int maxSubdivPasses = 5;
                for (int pass = 0; pass < maxSubdivPasses; pass++)
                {
                    if (mesh.vertexCount > 60000)
                    {
                        break;
                    }

                    bool passModified = DPT_SurfaceMathUtility.SubdivideMultiTileStretchedEdgesUnthrottled(
                        tileList, centerWorld, subdivRadius, edgeLen, isSmooth, out int[] parentTris);

                    if (!passModified || parentTris == null)
                    {
                        break;
                    }

                    dynTopoRan = true;
                    HashSet<int> nextSelection = new();
                    for (int i = 0; i < parentTris.Length; i++)
                    {
                        if (activeExtrudedTris.Contains(parentTris[i]))
                        {
                            _ = nextSelection.Add(i);
                        }
                    }
                    activeExtrudedTris = nextSelection;
                }

                if (dynTopoRan)
                {
                    FinalizeMeshTopology(mesh, tr, isSmooth, includeSeamPartners: false);
                }
            }

            if (outElevatedVertRemap != null)
            {
                outElevatedVertRemap.Clear();
                Vector3[] finalPositions = mesh.vertices;
                Dictionary<Vector3Int, int> finalIndices = new();
                foreach (int vertex in mesh.triangles)
                {
                    _ = finalIndices.TryAdd(PosKey(finalPositions[vertex]), vertex);
                }

                for (int vertex = 0; vertex < inputPositions.Length; vertex++)
                {
                    if (elevatedPositions.TryGetValue(PosKey(inputPositions[vertex]), out Vector3 capPosition) &&
                        finalIndices.TryGetValue(PosKey(capPosition), out int finalVertex))
                    {
                        outElevatedVertRemap[vertex] = finalVertex;
                    }
                }
            }

            return activeExtrudedTris;
        }
        private static HashSet<int> GenerateInSurfaceFrame(
            GameObject targetObj, Mesh mesh, HashSet<int> selection, bool alignToSurface,
            Vector3? direction, GroundBrushSettings brushSettings,
            DPT_ArchFootprintTopology.Context context, string undoLabel,
            System.Func<Mesh, Matrix4x4, HashSet<int>> generate)
        {
            if (mesh == null || selection == null || selection.Count == 0) { return new(); }
            Matrix4x4 localToWorld = targetObj != null ? targetObj.transform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 worldToLocal = localToWorld.inverse;
            Vector3[] source = mesh.vertices;
            int[] triangles = mesh.triangles;
            Vector3 center = Vector3.zero, normal = Vector3.zero;
            int count = 0;
            foreach (int tri in selection)
            {
                if (tri < 0 || tri >= triangles.Length / 3) { continue; }
                Vector3 a = localToWorld.MultiplyPoint3x4(source[triangles[tri * 3]]);
                Vector3 b = localToWorld.MultiplyPoint3x4(source[triangles[(tri * 3) + 1]]);
                Vector3 c = localToWorld.MultiplyPoint3x4(source[triangles[(tri * 3) + 2]]);
                center += a + b + c; count += 3;
                normal += Vector3.Cross(b - a, c - a);
            }
            if (count == 0) { return new(); }
            center /= count;
            Vector3 up = direction ?? (alignToSurface ? normal : Vector3.up);
            if (up.sqrMagnitude < 1e-12f)
            {
                Debug.LogWarning("The selected faces do not define a consistent extrusion direction. Select a smaller surface patch.", targetObj);
                return new();
            }
            Matrix4x4 frameToWorld = Matrix4x4.TRS(center, Quaternion.FromToRotation(Vector3.up, up.normalized), Vector3.one);
            Matrix4x4 worldToFrame = frameToWorld.inverse;
            Mesh working = UnityEngine.Object.Instantiate(mesh);
            Dictionary<Vector3Int, Vector3Int> originalKeys = new();
            List<int> previousOwners = context != null ? new(context.triangleOwners) : null;
            Dictionary<Vector3Int, Vector3> previousMoves = context != null ? new(context.movedVertices) : null;
            try
            {
                Vector3[] framed = new Vector3[source.Length];
                for (int i = 0; i < source.Length; i++)
                {
                    Vector3 world = localToWorld.MultiplyPoint3x4(source[i]);
                    framed[i] = worldToFrame.MultiplyPoint3x4(world);
                    originalKeys[DPT_ArchFootprintTopology.PositionKey(framed[i])] = DPT_ArchFootprintTopology.PositionKey(world);
                }
                working.vertices = framed;
                working.RecalculateNormals();
                working.RecalculateBounds();
                HashSet<int> result = generate(working, worldToFrame);
                if (result == null || result.Count == 0)
                {
                    if (context != null) { context.triangleOwners = previousOwners; context.movedVertices = previousMoves; }
                    return new();
                }
                Vector3[] output = working.vertices;
                for (int i = 0; i < output.Length; i++)
                { output[i] = worldToLocal.MultiplyPoint3x4(frameToWorld.MultiplyPoint3x4(output[i])); }
                working.vertices = output;
                if (context != null)
                {
                    Dictionary<Vector3Int, Vector3> worldMoves = new();
                    foreach (KeyValuePair<Vector3Int, Vector3> move in context.movedVertices)
                    {
                        Vector3Int key = originalKeys.TryGetValue(move.Key, out Vector3Int original) ? original :
                            DPT_ArchFootprintTopology.PositionKey(frameToWorld.MultiplyPoint3x4((Vector3)move.Key * DPT_ArchFootprintTopology.Tolerance));
                        worldMoves[key] = frameToWorld.MultiplyPoint3x4(move.Value);
                    }
                    context.movedVertices = worldMoves;
                }
                else { DPT_UndoUtility.RecordTileUndo(mesh, undoLabel, targetObj); }
                string meshName = mesh.name;
                EditorUtility.CopySerialized(working, mesh);
                mesh.name = meshName;
                mesh.RecalculateBounds();
                if (context == null)
                {
                    FinalizeMeshTopology(mesh, targetObj != null ? targetObj.transform : null,
                        brushSettings == null || brushSettings.isSmoothShaded);
                }
                return result;
            }
            finally { UnityEngine.Object.DestroyImmediate(working); }
        }

        public static HashSet<int> ExtrudePillars(
            GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, PillarExtrudeSettings settings,
            GroundBrushSettings brushSettings = null, Vector3? overrideWorldCentroid = null,
            Vector3? overrideWorldExtrudeDir = null, bool bevelEdges = false,
            float bevelWidth = 0.15f, int bevelSegments = 1)
        {
            return settings == null
                ? new()
                : GenerateInSurfaceFrame(targetObj, mesh, triangleIndices, settings.alignToSurface,
                overrideWorldExtrudeDir, brushSettings, null, "Generate Pillar",
                (working, worldToFrame) => ExtrudePillarsInFrame(null, working, new(triangleIndices), settings,
                    brushSettings, overrideWorldCentroid.HasValue ? worldToFrame.MultiplyPoint3x4(overrideWorldCentroid.Value) : null,
                    Vector3.up, bevelEdges, bevelWidth, bevelSegments));
        }

        private static HashSet<int> ExtrudePillarsInFrame(
            GameObject targetObj,
            Mesh mesh,
            HashSet<int> triangleIndices,
            PillarExtrudeSettings settings,
            GroundBrushSettings brushSettings = null,
            Vector3? overrideWorldCentroid = null,
            Vector3? overrideWorldExtrudeDir = null,
            bool bevelEdges = false,
            float bevelWidth = 0.15f,
            int bevelSegments = 1)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0 || settings == null)
            {
                return new HashSet<int>();
            }

            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, targetObj != null ? targetObj.transform : null, triangleIndices);
            int[] tris = mesh.triangles;
            int triCount = tris.Length / 3;
            _ = triangleIndices.RemoveWhere(t => t < 0 || t >= triCount);
            if (triangleIndices.Count == 0)
            {
                return new HashSet<int>();
            }

            List<Vector3> verts = new(mesh.vertices);
            Color32[] rawColors = mesh.colors32;
            List<Color32> colors = (rawColors != null && rawColors.Length == verts.Count)
                ? new List<Color32>(rawColors)
                : new List<Color32>();
            while (colors.Count < verts.Count)
            {
                colors.Add(new Color32(255, 255, 255, 255));
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> uv0 = (rawUV0 != null && rawUV0.Length == verts.Count)
                ? new List<Vector2>(rawUV0)
                : new List<Vector2>();
            while (uv0.Count < verts.Count)
            {
                uv0.Add(Vector2.zero);
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            while (uv2.Count < verts.Count)
            {
                uv2.Add(new Vector4(1f, -99f, 0f, 0f));
            }

            List<Vector4> uv3 = new();
            mesh.GetUVs(3, uv3);
            bool hasUV3 = uv3.Count > 0;
            while (uv3.Count < verts.Count)
            {
                uv3.Add(Vector4.zero);
            }

            Transform tr = targetObj != null ? targetObj.transform : null;
            Matrix4x4 localToWorld = tr != null ? tr.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 worldToLocal = tr != null ? tr.worldToLocalMatrix : Matrix4x4.identity;

            static (Vector3Int, Vector3Int) EdgeKey(Vector3Int a, Vector3Int b)
            {
                bool aFirst = a.x != b.x
                    ? a.x < b.x
                    : a.y != b.y
                        ? a.y < b.y
                        : a.z < b.z;
                return aFirst ? (a, b) : (b, a);
            }
            Dictionary<(Vector3Int, Vector3Int), List<int>> edgeToSelectedTriangles = new();

            void AddSelectedEdge(int tri, int indexA, int indexB)
            {
                Vector3Int a = DPT_ArchFootprintTopology.PositionKey(verts[indexA]);
                Vector3Int b = DPT_ArchFootprintTopology.PositionKey(verts[indexB]);
                if (a == b)
                {
                    return;
                }

                (Vector3Int, Vector3Int) key = EdgeKey(a, b);
                if (!edgeToSelectedTriangles.TryGetValue(key, out List<int> adjacent))
                {
                    adjacent = new List<int>(2);
                    edgeToSelectedTriangles[key] = adjacent;
                }

                adjacent.Add(tri);
            }

            void CountBoundaryEdge(
                Dictionary<(Vector3Int, Vector3Int), (Vector3 a, Vector3 b, int count)> edgeCounts,
                int indexA,
                int indexB)
            {
                Vector3 a = verts[indexA];
                Vector3 b = verts[indexB];
                Vector3Int keyA = DPT_ArchFootprintTopology.PositionKey(a);
                Vector3Int keyB = DPT_ArchFootprintTopology.PositionKey(b);
                if (keyA == keyB)
                {
                    return;
                }

                (Vector3Int, Vector3Int) key = EdgeKey(keyA, keyB);
                if (edgeCounts.TryGetValue(
                    key,
                    out (Vector3 a, Vector3 b, int count) edge))
                {
                    edge.count++;
                    edgeCounts[key] = edge;
                }
                else
                {
                    edgeCounts[key] = (a, b, 1);
                }
            }

            foreach (int tri in triangleIndices)
            {
                int baseIndex = tri * 3;
                int i0 = tris[baseIndex];
                int i1 = tris[baseIndex + 1];
                int i2 = tris[baseIndex + 2];
                AddSelectedEdge(tri, i0, i1);
                AddSelectedEdge(tri, i1, i2);
                AddSelectedEdge(tri, i2, i0);
            }

            Dictionary<int, List<int>> selectedNeighbours = new();
            foreach (int tri in triangleIndices)
            {
                selectedNeighbours[tri] = new List<int>(3);
            }

            foreach (List<int> adjacent in edgeToSelectedTriangles.Values)
            {
                for (int i = 0; i < adjacent.Count; i++)
                {
                    for (int j = i + 1; j < adjacent.Count; j++)
                    {
                        int a = adjacent[i];
                        int b = adjacent[j];
                        if (a == b)
                        {
                            continue;
                        }

                        if (!selectedNeighbours[a].Contains(b))
                        {
                            selectedNeighbours[a].Add(b);
                        }

                        if (!selectedNeighbours[b].Contains(a))
                        {
                            selectedNeighbours[b].Add(a);
                        }
                    }
                }
            }

            List<HashSet<int>> components = new();
            HashSet<int> unvisited = new(triangleIndices);
            Queue<int> componentQueue = new();

            while (unvisited.Count > 0)
            {
                int seed = -1;
                foreach (int tri in unvisited)
                {
                    seed = tri;
                    break;
                }

                if (seed < 0)
                {
                    break;
                }

                HashSet<int> component = new();
                componentQueue.Clear();
                componentQueue.Enqueue(seed);
                _ = unvisited.Remove(seed);

                while (componentQueue.Count > 0)
                {
                    int current = componentQueue.Dequeue();
                    _ = component.Add(current);

                    if (!selectedNeighbours.TryGetValue(current, out List<int> neighbours))
                    {
                        continue;
                    }

                    for (int i = 0; i < neighbours.Count; i++)
                    {
                        int next = neighbours[i];
                        if (unvisited.Remove(next))
                        {
                            componentQueue.Enqueue(next);
                        }
                    }
                }

                if (component.Count > 0)
                {
                    components.Add(component);
                }
            }

            if (components.Count == 0)
            {
                return new HashSet<int>();
            }

            bool usePillarBevel =
                bevelEdges &&
                bevelWidth > 0.0001f;

            int bevelSegCount = Mathf.Clamp(bevelSegments, 1, 4);
            bool squareProfile = settings.profile == PillarProfileStyle.SquarePedestal;

            int radialSides = squareProfile && usePillarBevel
                ? 4 * (bevelSegCount + 1)
                : squareProfile
                    ? 4
                    : 24;

            List<(float u, float rScale)> tiers = new();
            switch (settings.profile)
            {
                case PillarProfileStyle.Classical:
                    tiers.Add((0.00f, 1.30f));
                    tiers.Add((0.06f, 1.30f));
                    tiers.Add((0.10f, 1.15f));
                    tiers.Add((0.15f, 0.95f));
                    tiers.Add((0.85f, 0.90f * settings.taper));
                    tiers.Add((0.92f, 1.15f * settings.taper));
                    tiers.Add((0.97f, 1.30f * settings.taper));
                    tiers.Add((1.00f, 1.35f * settings.taper));
                    break;

                case PillarProfileStyle.SquarePedestal:
                    tiers.Add((0.00f, 1.25f));
                    tiers.Add((0.15f, 1.25f));
                    tiers.Add((0.16f, 0.95f));
                    tiers.Add((0.85f, 0.95f * settings.taper));
                    tiers.Add((0.86f, 1.20f * settings.taper));
                    tiers.Add((1.00f, 1.20f * settings.taper));
                    break;

                default:
                    int segs = Mathf.Clamp(settings.segments, 3, 16);
                    for (int s = 0; s <= segs; s++)
                    {
                        float u = (float)s / segs;
                        tiers.Add((u, Mathf.Lerp(1.0f, settings.taper, u)));
                    }
                    break;
            }

            if (tiers.Count < 2)
            {
                return new HashSet<int>();
            }

            float maxProfileScale = 0f;
            for (int t = 0; t < tiers.Count; t++)
            {
                maxProfileScale = Mathf.Max(maxProfileScale, Mathf.Abs(tiers[t].rScale));
            }

            if (maxProfileScale <= 0.0001f)
            {
                return new HashSet<int>();
            }

            Vector3 extrudeDir = Vector3.up;
            if (overrideWorldExtrudeDir.HasValue && tr != null)
            {
                extrudeDir = tr.InverseTransformDirection(overrideWorldExtrudeDir.Value).normalized;
            }

            Vector3[] BuildRingOffsets(float ringRadius)
            {
                ringRadius = Mathf.Max(0.0001f, ringRadius);

                if (!squareProfile)
                {
                    Vector3[] circle = new Vector3[radialSides];
                    for (int i = 0; i < radialSides; i++)
                    {
                        float angle = 2f * Mathf.PI * i / radialSides;
                        circle[i] = new Vector3(
                            Mathf.Cos(angle) * ringRadius,
                            0f,
                            Mathf.Sin(angle) * ringRadius);
                    }

                    return circle;
                }

                if (!usePillarBevel)
                {
                    Vector3[] square = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = (Mathf.PI * 0.25f) + (Mathf.PI * 0.5f * i);
                        square[i] = new Vector3(
                            Mathf.Cos(angle) * ringRadius,
                            0f,
                            Mathf.Sin(angle) * ringRadius);
                    }

                    return square;
                }

                float halfExtent = ringRadius * 0.70710678f;
                float sideBevel = Mathf.Min(
                    bevelWidth,
                    halfExtent * 0.49f);

                Vector3[] roundedSquare = new Vector3[radialSides];
                int dst = 0;

                for (int corner = 0; corner < 4; corner++)
                {
                    float cornerAngle = 45f + (corner * 90f);
                    float centerAngle = cornerAngle * Mathf.Deg2Rad;
                    float signX = Mathf.Sign(Mathf.Cos(centerAngle));
                    float signZ = Mathf.Sign(Mathf.Sin(centerAngle));

                    Vector2 arcCenter = new(
                        signX * (halfExtent - sideBevel),
                        signZ * (halfExtent - sideBevel));

                    float startAngle = (cornerAngle - 45f) * Mathf.Deg2Rad;
                    float endAngle = (cornerAngle + 45f) * Mathf.Deg2Rad;

                    for (int s = 0; s <= bevelSegCount; s++)
                    {
                        float t = s / (float)bevelSegCount;
                        float angle = Mathf.Lerp(startAngle, endAngle, t);
                        roundedSquare[dst++] = new Vector3(
                            arcCenter.x + (Mathf.Cos(angle) * sideBevel),
                            0f,
                            arcCenter.y + (Mathf.Sin(angle) * sideBevel));
                    }
                }

                return roundedSquare;
            }

            List<Vector2> BuildPillarProfile(float baseRadius)
            {
                List<Vector2> raw = new(tiers.Count);
                for (int i = 0; i < tiers.Count; i++)
                {
                    raw.Add(new Vector2(
                        baseRadius * tiers[i].rScale,
                        settings.height * tiers[i].u));
                }

                if (!usePillarBevel || raw.Count < 2)
                {
                    return raw;
                }

                float profileBevelWidth =
                    squareProfile
                        ? bevelWidth * 1.41421356f
                        : bevelWidth;

                List<Vector2> profile = new(raw.Count * (bevelSegCount + 1))
                {
                    raw[0]
                };

                static bool NearlySame(Vector2 a, Vector2 b)
                {
                    return (a - b).sqrMagnitude <= 1e-10f;
                }

                void AddUnique(Vector2 p)
                {
                    if (profile.Count == 0 || !NearlySame(profile[^1], p))
                    {
                        profile.Add(p);
                    }
                }

                for (int i = 1; i < raw.Count - 1; i++)
                {
                    Vector2 prev = raw[i - 1];
                    Vector2 corner = raw[i];
                    Vector2 next = raw[i + 1];

                    Vector2 inVec = corner - prev;
                    Vector2 outVec = next - corner;
                    float inLen = inVec.magnitude;
                    float outLen = outVec.magnitude;

                    if (inLen <= 0.0001f || outLen <= 0.0001f)
                    {
                        AddUnique(corner);
                        continue;
                    }

                    Vector2 inDir = inVec / inLen;
                    Vector2 outDir = outVec / outLen;
                    float cross = Mathf.Abs((inDir.x * outDir.y) - (inDir.y * outDir.x));
                    float dot = Vector2.Dot(inDir, outDir);

                    if (cross < 0.0005f && dot > 0.999f)
                    {
                        AddUnique(corner);
                        continue;
                    }

                    float d = Mathf.Min(
                        profileBevelWidth,
                        Mathf.Min(inLen, outLen) * 0.40f);

                    if (d <= 0.0001f)
                    {
                        AddUnique(corner);
                        continue;
                    }

                    Vector2 start = corner - (inDir * d);
                    Vector2 end = corner + (outDir * d);
                    AddUnique(start);

                    if (bevelSegCount > 1)
                    {
                        for (int s = 1; s < bevelSegCount; s++)
                        {
                            float t = s / (float)bevelSegCount;
                            float inv = 1f - t;
                            Vector2 rounded =
                                (inv * inv * start) +
                                (2f * inv * t * corner) +
                                (t * t * end);
                            AddUnique(rounded);
                        }
                    }

                    AddUnique(end);
                }

                Vector2 top = raw[^1];
                Vector2 beforeTop = raw[^2];
                Vector2 topIn = top - beforeTop;
                float topInLen = topIn.magnitude;

                if (topInLen <= 0.0001f)
                {
                    AddUnique(top);
                    return profile;
                }

                Vector2 topInDir = topIn / topInLen;
                float sideDistance = Mathf.Min(
                    profileBevelWidth,
                    topInLen * 0.45f);

                float capInset = Mathf.Min(
                    profileBevelWidth,
                    Mathf.Max(0f, top.x) * 0.45f);

                if (sideDistance <= 0.0001f || capInset <= 0.0001f)
                {
                    AddUnique(top);
                    return profile;
                }

                Vector2 topStart = top - (topInDir * sideDistance);
                Vector2 topEnd = new(
                    Mathf.Max(0.0001f, top.x - capInset),
                    top.y);

                AddUnique(topStart);

                if (bevelSegCount > 1)
                {
                    for (int s = 1; s < bevelSegCount; s++)
                    {
                        float t = s / (float)bevelSegCount;
                        float inv = 1f - t;
                        Vector2 rounded =
                            (inv * inv * topStart) +
                            (2f * inv * t * top) +
                            (t * t * topEnd);
                        AddUnique(rounded);
                    }
                }

                AddUnique(topEnd);
                return profile;
            }

            const float maskFootprintInset = 0.95f;

            List<Vector3> componentCentroids = new(components.Count);
            List<float> componentRadii = new(components.Count);
            List<Vector3[]> componentFootprints = new(components.Count);
            List<float[]> componentBaseLocalY = new(components.Count);
            List<float> componentAverageBaseY = new(components.Count);
            List<int> componentTemplateVerts = new(components.Count);

            float SampleGroundY(Vector3 targetXZ, float fallback, HashSet<int> sourceFaces)
            {
                return SampleMaskedGroundY(targetXZ, fallback, verts, tris, localToWorld, sourceFaces);
            }
            for (int componentIndex = 0; componentIndex < components.Count; componentIndex++)
            {
                HashSet<int> component = components[componentIndex];
                HashSet<int> uniqueVerts = new();
                Dictionary<(Vector3Int, Vector3Int), (Vector3 a, Vector3 b, int count)> selectedEdges = new();

                foreach (int tri in component)
                {
                    int baseIndex = tri * 3;
                    int i0 = tris[baseIndex];
                    int i1 = tris[baseIndex + 1];
                    int i2 = tris[baseIndex + 2];

                    _ = uniqueVerts.Add(i0);
                    _ = uniqueVerts.Add(i1);
                    _ = uniqueVerts.Add(i2);

                    CountBoundaryEdge(selectedEdges, i0, i1);
                    CountBoundaryEdge(selectedEdges, i1, i2);
                    CountBoundaryEdge(selectedEdges, i2, i0);
                }

                if (uniqueVerts.Count == 0)
                {
                    continue;
                }

                Vector3 centroid = Vector3.zero;
                foreach (int v in uniqueVerts)
                {
                    centroid += verts[v];
                }
                centroid /= uniqueVerts.Count;

                Vector3 worldCentroid = localToWorld.MultiplyPoint3x4(centroid);
                if (components.Count == 1 && overrideWorldCentroid.HasValue)
                {
                    worldCentroid = overrideWorldCentroid.Value;
                    centroid = worldToLocal.MultiplyPoint3x4(worldCentroid);
                }

                Vector2 centroidXZ = new(centroid.x, centroid.z);
                float maskInnerRadius = float.MaxValue;
                int boundaryEdgeCount = 0;

                foreach (KeyValuePair<(Vector3Int, Vector3Int), (Vector3 a, Vector3 b, int count)> pair in selectedEdges)
                {
                    if (pair.Value.count != 1)
                    {
                        continue;
                    }

                    boundaryEdgeCount++;
                    Vector2 a = new(pair.Value.a.x, pair.Value.a.z);
                    Vector2 b = new(pair.Value.b.x, pair.Value.b.z);
                    Vector2 ab = b - a;
                    float sqrLength = ab.sqrMagnitude;
                    float edgeT = sqrLength > 1e-10f
                        ? Mathf.Clamp01(Vector2.Dot(centroidXZ - a, ab) / sqrLength)
                        : 0f;
                    Vector2 closest = a + (ab * edgeT);
                    float distance = Vector2.Distance(centroidXZ, closest);

                    if (distance > 0.0001f)
                    {
                        maskInnerRadius = Mathf.Min(maskInnerRadius, distance);
                    }
                }

                if (boundaryEdgeCount == 0 ||
                    float.IsInfinity(maskInnerRadius) ||
                    maskInnerRadius == float.MaxValue ||
                    maskInnerRadius <= 0.0001f)
                {
                    Debug.LogWarning(
                        $"Pillar {componentIndex + 1} could not determine a usable closed boundary from its masked faces.",
                        targetObj);
                    return new HashSet<int>();
                }

                float allowedOuterRadius = maskInnerRadius * maskFootprintInset;
                float radius = allowedOuterRadius / maxProfileScale;
                if (radius <= 0.0001f)
                {
                    Debug.LogWarning(
                        $"Masked area {componentIndex + 1} is too small to generate this pillar profile.",
                        targetObj);
                    return new HashSet<int>();
                }

                float footprintRadius = radius * tiers[0].rScale;
                Vector3[] footprintOffsets = BuildRingOffsets(footprintRadius);
                Vector3[] footprintWorld = new Vector3[radialSides];
                float[] baseLocalY = new float[radialSides];
                float sumBaseY = 0f;

                for (int i = 0; i < radialSides; i++)
                {
                    Vector3 localGroundProbe = centroid + footprintOffsets[i];
                    Vector3 worldProbe = localToWorld.MultiplyPoint3x4(localGroundProbe);
                    float gyWorld = SampleGroundY(
                        worldProbe,
                        worldCentroid.y,
                        component);
                    Vector3 worldGround = new(worldProbe.x, gyWorld, worldProbe.z);
                    Vector3 localGround = worldToLocal.MultiplyPoint3x4(worldGround);

                    footprintWorld[i] = worldGround;
                    baseLocalY[i] = localGround.y;
                    sumBaseY += localGround.y;
                }

                int templateVert = -1;
                foreach (int v in uniqueVerts)
                {
                    templateVert = v;
                    break;
                }

                if (templateVert < 0)
                {
                    return new HashSet<int>();
                }

                componentCentroids.Add(centroid);
                componentRadii.Add(radius);
                componentFootprints.Add(footprintWorld);
                componentBaseLocalY.Add(baseLocalY);
                componentAverageBaseY.Add(sumBaseY / radialSides);
                componentTemplateVerts.Add(templateVert);
            }

            if (componentFootprints.Count == 0)
            {
                return new HashSet<int>();
            }

            List<int> newTris = new(tris);
            Vector3[][] pillarFootprints = componentFootprints.ToArray();

            if (!DPT_ArchFootprintTopology.Attach(
                    verts,
                    colors,
                    uv0,
                    uv2,
                    uv3,
                    localToWorld,
                    worldToLocal,
                    newTris,
                    pillarFootprints,
                    null,
                    out List<int> fittedGround,
                    out List<int>[][] footprintSides,
                    out string failure))
            {
                Debug.LogWarning($"Pillar footprint could not be welded to the terrain. {failure}", targetObj);
                return new HashSet<int>();
            }

            newTris = fittedGround;
            int pillarTriStart = newTris.Count;

            if (footprintSides == null || footprintSides.Length != componentFootprints.Count)
            {
                Debug.LogWarning("Pillar footprint weld did not return all expected terrain boundaries.", targetObj);
                return new HashSet<int>();
            }

            HashSet<int> pillarDeckTris = new();

            void AddDirectedTriangle(int i0, int i1, int i2, Vector3 desiredNormal, bool isDeck = false)
            {
                Vector3 p0 = verts[i0];
                Vector3 p1 = verts[i1];
                Vector3 p2 = verts[i2];
                Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                int tIdx = newTris.Count / 3;

                if (Vector3.Dot(fn, desiredNormal) < 0f)
                {
                    newTris.Add(i0);
                    newTris.Add(i2);
                    newTris.Add(i1);
                }
                else
                {
                    newTris.Add(i0);
                    newTris.Add(i1);
                    newTris.Add(i2);
                }

                if (isDeck)
                {
                    _ = pillarDeckTris.Add(tIdx);
                }
            }

            void AddDirectedQuad(int a, int b, int c, int d, Vector3 desiredNormal)
            {
                AddDirectedTriangle(a, b, c, desiredNormal);
                AddDirectedTriangle(a, c, d, desiredNormal);
            }

            for (int componentIndex = 0; componentIndex < componentFootprints.Count; componentIndex++)
            {
                Vector3 centroid = componentCentroids[componentIndex];
                float radius = componentRadii[componentIndex];
                Vector3[] footprintWorld = componentFootprints[componentIndex];
                float[] baseLocalY = componentBaseLocalY[componentIndex];
                float avgBaseLocalY = componentAverageBaseY[componentIndex];
                int templateVert = componentTemplateVerts[componentIndex];

                if (footprintSides[componentIndex] == null)
                {
                    Debug.LogWarning(
                        $"Pillar {componentIndex + 1} footprint weld did not return a usable terrain boundary.",
                        targetObj);
                    return new HashSet<int>();
                }

                Color32 templColor = colors[templateVert];
                Vector4 templUV2 = uv2[templateVert];
                Vector4 templUV3 = uv3[templateVert];

                int AddPillarVert(Vector3 localP)
                {
                    int idx = verts.Count;
                    verts.Add(localP);

                    Color32 pillarColor = templColor;
                    Vector4 pillarUV2 = templUV2;

                    if (brushSettings != null && brushSettings.activeGroundID >= 0)
                    {
                        int groundID = brushSettings.activeGroundID;
                        pillarColor = new Color32(
                            (byte)groundID,
                            (byte)groundID,
                            (byte)groundID,
                            templColor.a);

                        float preserveY = templUV2.y > -50f ? templUV2.y : -99f;
                        float preserveZ = templUV2.z;
                        pillarUV2 = new Vector4(1f, preserveY, preserveZ, 0f);
                    }

                    colors.Add(pillarColor);
                    uv0.Add(Vector2.zero);
                    uv2.Add(pillarUV2);
                    uv3.Add(templUV3);
                    return idx;
                }

                List<Vector2> pillarProfile = BuildPillarProfile(radius);
                if (pillarProfile.Count < 2)
                {
                    continue;
                }

                List<int[]> profileRings = new(pillarProfile.Count - 1);
                for (int pIdx = 1; pIdx < pillarProfile.Count; pIdx++)
                {
                    Vector2 profilePoint = pillarProfile[pIdx];
                    float tierR = Mathf.Max(0.0001f, profilePoint.x);
                    float tHeight = profilePoint.y;
                    float u = settings.height > 0.0001f
                        ? Mathf.Clamp01(tHeight / settings.height)
                        : 1f;
                    float blendToFlat = Mathf.Clamp01(u * 3.5f);
                    Vector3[] ringOffsets = BuildRingOffsets(tierR);
                    int[] ring = new int[radialSides];

                    for (int i = 0; i < radialSides; i++)
                    {
                        float y = Mathf.Lerp(baseLocalY[i], avgBaseLocalY, blendToFlat) + tHeight;
                        Vector3 p = new(
                            centroid.x + ringOffsets[i].x,
                            y,
                            centroid.z + ringOffsets[i].z);

                        ring[i] = AddPillarVert(p);
                    }

                    profileRings.Add(ring);
                }

                if (profileRings.Count == 0)
                {
                    continue;
                }

                Vector3 footprintCenter = Vector3.zero;
                for (int i = 0; i < footprintWorld.Length; i++)
                {
                    footprintCenter += footprintWorld[i];
                }
                footprintCenter /= Mathf.Max(1, footprintWorld.Length);

                for (int side = 0; side < radialSides; side++)
                {
                    int next = (side + 1) % radialSides;
                    int topA = profileRings[0][side];
                    int topB = profileRings[0][next];

                    List<int> baseVertices = footprintSides[componentIndex][side];
                    if (baseVertices == null || baseVertices.Count < 2)
                    {
                        continue;
                    }

                    List<int> pillarBaseVertices = new(baseVertices.Count);
                    foreach (int v in baseVertices)
                    {
                        if (v < 0 || v >= verts.Count)
                        {
                            continue;
                        }

                        pillarBaseVertices.Add(AddPillarVert(verts[v]));
                    }

                    if (pillarBaseVertices.Count < 2)
                    {
                        continue;
                    }

                    Vector3 outwardWorld =
                        ((footprintWorld[side] + footprintWorld[next]) * 0.5f) -
                        footprintCenter;
                    outwardWorld.y = 0f;

                    Vector3 outward = tr != null
                        ? tr.InverseTransformDirection(outwardWorld).normalized
                        : outwardWorld.normalized;

                    if (outward.sqrMagnitude < 0.000001f)
                    {
                        Vector3 localMid =
                            ((verts[topA] + verts[topB]) * 0.5f) - centroid;
                        localMid.y = 0f;
                        outward = localMid.sqrMagnitude > 0.000001f
                            ? localMid.normalized
                            : Vector3.forward;
                    }

                    for (int i = 0; i + 1 < pillarBaseVertices.Count; i++)
                    {
                        AddDirectedTriangle(
                            topA,
                            pillarBaseVertices[i],
                            pillarBaseVertices[i + 1],
                            outward);
                    }

                    AddDirectedTriangle(
                        topA,
                        pillarBaseVertices[^1],
                        topB,
                        outward);
                }

                for (int ringIndex = 0; ringIndex < profileRings.Count - 1; ringIndex++)
                {
                    int[] bottomRing = profileRings[ringIndex];
                    int[] topRing = profileRings[ringIndex + 1];

                    for (int i = 0; i < radialSides; i++)
                    {
                        int nextI = (i + 1) % radialSides;
                        int botA = bottomRing[i];
                        int botB = bottomRing[nextI];
                        int topA = topRing[i];
                        int topB = topRing[nextI];

                        Vector3 midP =
                            (verts[botA] + verts[botB] + verts[topA] + verts[topB]) * 0.25f;
                        Vector3 radialOut = new(
                            midP.x - centroid.x,
                            0f,
                            midP.z - centroid.z);

                        if (radialOut.sqrMagnitude < 1e-6f)
                        {
                            radialOut = Vector3.forward;
                        }

                        radialOut.Normalize();
                        AddDirectedQuad(botA, topA, topB, botB, radialOut);
                    }
                }

                int[] capRing = profileRings[^1];
                int capCells = radialSides / 4;
                int[,] capGrid = new int[capCells + 1, capCells + 1];
                for (int y = 0; y <= capCells; y++)
                {
                    for (int x = 0; x <= capCells; x++)
                    {
                        if (y == 0)
                        {
                            capGrid[x, y] = capRing[x];
                        }
                        else if (x == capCells)
                        {
                            capGrid[x, y] = capRing[capCells + y];
                        }
                        else if (y == capCells)
                        {
                            capGrid[x, y] = capRing[(3 * capCells) - x];
                        }
                        else if (x == 0)
                        {
                            capGrid[x, y] = capRing[(radialSides - y) % radialSides];
                        }
                        else
                        {
                            float u = x / (float)capCells, v = y / (float)capCells;
                            Vector3 bottom = verts[capRing[x]], top = verts[capRing[(3 * capCells) - x]];
                            Vector3 left = verts[capRing[(radialSides - y) % radialSides]], right = verts[capRing[capCells + y]];
                            Vector3 corners = Vector3.Lerp(
                                Vector3.Lerp(verts[capRing[0]], verts[capRing[capCells]], u),
                                Vector3.Lerp(verts[capRing[3 * capCells]], verts[capRing[2 * capCells]], u), v);
                            capGrid[x, y] = AddPillarVert(Vector3.Lerp(bottom, top, v) + Vector3.Lerp(left, right, u) - corners);
                        }
                    }
                }

                for (int y = 0; y < capCells; y++)
                {
                    for (int x = 0; x < capCells; x++)
                    {
                        int a = capGrid[x, y], b = capGrid[x + 1, y], c = capGrid[x + 1, y + 1], d = capGrid[x, y + 1];
                        AddDirectedTriangle(a, b, c, extrudeDir, isDeck: true);
                        AddDirectedTriangle(a, c, d, extrudeDir, isDeck: true);
                    }
                }
            }

            for (int tri = pillarTriStart; tri < newTris.Count; tri += 3)
            {
                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                    newTris[tri],
                    newTris[tri + 1],
                    newTris[tri + 2],
                    colors,
                    uv2,
                    null);
            }

            mesh.SetVertices(verts);
            mesh.colors32 = colors.ToArray();
            mesh.uv = uv0.ToArray();
            mesh.SetUVs(2, uv2);
            if (hasUV3)
            {
                mesh.SetUVs(3, uv3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }

            mesh.triangles = newTris.ToArray();
            if (brushSettings != null && brushSettings.enableDynamicTopology && brushSettings.maxEdgeLength > 0.05f)
            {
                HashSet<int> generated = new();
                for (int tri = pillarTriStart / 3; tri < newTris.Count / 3; tri++) generated.Add(tri);
                DPT_SurfaceMathUtility.RefineGeneratedFaces(mesh, generated, pillarDeckTris, brushSettings.maxEdgeLength);
            }
            return pillarDeckTris;
        }

        public static HashSet<int> ExtrudeArch(
            GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, ArchExtrudeSettings settings,
            GroundBrushSettings brushSettings = null, DPT_ArchFootprintTopology.Context topologyContext = null)
        {
            return settings == null
                ? new()
                : GenerateInSurfaceFrame(targetObj, mesh, triangleIndices, settings.alignToSurface,
                null, brushSettings, topologyContext, "Generate Arch",
                (working, _) => ExtrudeArchInFrame(null, working, new(triangleIndices), settings, brushSettings, topologyContext));
        }

        private static HashSet<int> ExtrudeArchInFrame(
         GameObject targetObj,
         Mesh mesh,
         HashSet<int> triangleIndices,
         ArchExtrudeSettings settings,
         GroundBrushSettings brushSettings = null,
         DPT_ArchFootprintTopology.Context topologyContext = null)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0 || settings == null)
            {
                return new HashSet<int>();
            }

            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, targetObj != null ? targetObj.transform : null, triangleIndices);
            int[] tris = mesh.triangles;
            int triCount = tris.Length / 3;

            _ = triangleIndices.RemoveWhere(t => t < 0 || t >= triCount);

            if (triangleIndices.Count == 0)
            {
                return new HashSet<int>();
            }

            List<Vector3> verts = new(mesh.vertices);

            Color32[] rawColors = mesh.colors32;
            List<Color32> colors =
                (rawColors != null && rawColors.Length == verts.Count)
                    ? new List<Color32>(rawColors)
                    : new List<Color32>();

            while (colors.Count < verts.Count)
            {
                colors.Add(new Color32(255, 255, 255, 255));
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> uv0 =
                (rawUV0 != null && rawUV0.Length == verts.Count)
                    ? new List<Vector2>(rawUV0)
                    : new List<Vector2>();

            while (uv0.Count < verts.Count)
            {
                uv0.Add(Vector2.zero);
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);

            while (uv2.Count < verts.Count)
            {
                uv2.Add(new Vector4(1f, -99f, 0f, 0f));
            }

            List<Vector4> uv3 = new();
            mesh.GetUVs(3, uv3);
            bool hasUV3 = uv3.Count > 0;

            while (uv3.Count < verts.Count)
            {
                uv3.Add(Vector4.zero);
            }

            Transform tr = targetObj != null
                ? targetObj.transform
                : null;

            Matrix4x4 localToWorld =
                tr != null
                    ? tr.localToWorldMatrix
                    : Matrix4x4.identity;

            Matrix4x4 worldToLocal =
                tr != null
                    ? tr.worldToLocalMatrix
                    : Matrix4x4.identity;

            HashSet<int> uniqueVerts = new();

            foreach (int tri in triangleIndices)
            {
                _ = uniqueVerts.Add(tris[tri * 3]);
                _ = uniqueVerts.Add(tris[(tri * 3) + 1]);
                _ = uniqueVerts.Add(tris[(tri * 3) + 2]);
            }

            Vector3 worldCentroid = Vector3.zero;

            foreach (int v in uniqueVerts)
            {
                worldCentroid +=
                    localToWorld.MultiplyPoint3x4(verts[v]);
            }

            if (uniqueVerts.Count > 0)
            {
                worldCentroid /= uniqueVerts.Count;
            }
            float sumXX = 0f;
            float sumZZ = 0f;
            float sumXZ = 0f;

            foreach (int v in uniqueVerts)
            {
                Vector3 wp =
                    localToWorld.MultiplyPoint3x4(verts[v]);

                float dx = wp.x - worldCentroid.x;
                float dz = wp.z - worldCentroid.z;

                sumXX += dx * dx;
                sumZZ += dz * dz;
                sumXZ += dx * dz;
            }

            float trace = sumXX + sumZZ;
            float det = (sumXX * sumZZ) - (sumXZ * sumXZ);

            float lambda =
                (trace * 0.5f) +
                Mathf.Sqrt(
                    Mathf.Max(
                        0f,
                        (trace * trace * 0.25f) - det));

            Vector3 spanDir =
                new(
                    lambda - sumZZ,
                    0f,
                    sumXZ);

            if (spanDir.sqrMagnitude < 1e-4f)
            {
                spanDir =
                    new(
                        sumXZ,
                        0f,
                        lambda - sumXX);
            }

            if (spanDir.sqrMagnitude < 1e-4f)
            {
                spanDir = Vector3.forward;
            }

            spanDir.Normalize();

            Vector3 rightDir =
                new(
                    spanDir.z,
                    0f,
                    -spanDir.x);

            float minP = float.MaxValue;
            float maxP = float.MinValue;
            float minR = float.MaxValue;
            float maxR = float.MinValue;

            foreach (int v in uniqueVerts)
            {
                Vector3 wp =
                    localToWorld.MultiplyPoint3x4(verts[v]);

                Vector3 delta =
                    wp - worldCentroid;

                float p =
                    Vector3.Dot(delta, spanDir);

                float r =
                    Vector3.Dot(delta, rightDir);

                if (p < minP)
                {
                    minP = p;
                }

                if (p > maxP)
                {
                    maxP = p;
                }

                if (r < minR)
                {
                    minR = r;
                }

                if (r > maxR)
                {
                    maxR = r;
                }
            }

            float midP =
                (minP + maxP) * 0.5f;

            float midR =
                (minR + maxR) * 0.5f;

            Vector3 archCenter =
                worldCentroid +
                (spanDir * midP) +
                (rightDir * midR);

            float spanLength =
                Mathf.Max(
                    1.5f,
                    maxP - minP);

            float halfWidth =
                Mathf.Max(
                    0.5f,
                    (maxR - minR) * 0.5f);

            Vector3 footA =
                archCenter -
                (spanDir * (spanLength * 0.5f));

            Vector3 footB =
                archCenter +
                (spanDir * (spanLength * 0.5f));
            float archThickness = Mathf.Clamp(settings.thickness, 0.05f, Mathf.Min(spanLength * 0.4f, Mathf.Max(0.05f, settings.height * 1.5f)));
            float footingDepth = archThickness * 0.5f;

            float pierClearHeight =
                Mathf.Clamp(
                    settings.height * 0.20f,
                    0.3f,
                    2.5f);

            const float embedDepth = 0f;

            float vaultSpan =
                Mathf.Max(
                    0.1f,
                    spanLength - (2f * footingDepth));
            int templateVert = 0;

            foreach (int v in uniqueVerts)
            {
                templateVert = v;
                break;
            }

            Color32 templColor =
                colors[templateVert];

            Vector4 templUV2 =
                uv2[templateVert];

            int activeGroundID =
                brushSettings != null &&
                brushSettings.activeGroundID >= 0
                    ? brushSettings.activeGroundID
                    : -1;

            int AddArchVert(Vector3 worldP)
            {
                int idx = verts.Count;

                verts.Add(
                    worldToLocal.MultiplyPoint3x4(worldP));

                Color32 archColor =
                    templColor;

                Vector4 archUV2 =
                    templUV2;
                if (activeGroundID >= 0)
                {
                    archColor =
                        new Color32(
                            (byte)activeGroundID,
                            (byte)activeGroundID,
                            (byte)activeGroundID,
                            templColor.a);

                    float preserveY =
                        templUV2.y > -50f
                            ? templUV2.y
                            : -99f;

                    float preserveZ =
                        templUV2.z;

                    archUV2 =
                        new Vector4(
                            1f,
                            preserveY,
                            preserveZ,
                            0f);
                }

                colors.Add(archColor);
                uv0.Add(Vector2.zero);
                uv2.Add(archUV2);
                uv3.Add(Vector4.zero);

                return idx;
            }

            List<int> newTris = new(tris);
            HashSet<int> archDeckTris = new();

            void AddDirectedTriangle(
                int i0,
                int i1,
                int i2,
                Vector3 desiredOutwardNormal)
            {
                Vector3 p0 =
                    localToWorld.MultiplyPoint3x4(
                        verts[i0]);

                Vector3 p1 =
                    localToWorld.MultiplyPoint3x4(
                        verts[i1]);

                Vector3 p2 =
                    localToWorld.MultiplyPoint3x4(
                        verts[i2]);

                Vector3 fn =
                    Vector3.Cross(
                        p1 - p0,
                        p2 - p0);

                int tIdx =
                    newTris.Count / 3;

                if (Vector3.Dot(
                        fn,
                        desiredOutwardNormal) < 0f)
                {
                    newTris.Add(i0);
                    newTris.Add(i2);
                    newTris.Add(i1);
                }
                else
                {
                    newTris.Add(i0);
                    newTris.Add(i1);
                    newTris.Add(i2);
                }

                _ = archDeckTris.Add(tIdx);
            }

            void AddDirectedQuad(
                int a,
                int b,
                int c,
                int d,
                Vector3 desiredOutwardNormal)
            {
                AddDirectedTriangle(
                    a,
                    b,
                    c,
                    desiredOutwardNormal);

                AddDirectedTriangle(
                    a,
                    c,
                    d,
                    desiredOutwardNormal);
            }

            float SampleGroundY(Vector3 targetXZ, float fallback)
            {
                return SampleMaskedGroundY(targetXZ, fallback, verts, tris, localToWorld, triangleIndices);
            }
            Vector3 wFootAL =
                footA -
                (rightDir * halfWidth);

            Vector3 wFootAR =
                footA +
                (rightDir * halfWidth);

            Vector3 wFootBL =
                footB -
                (rightDir * halfWidth);

            Vector3 wFootBR =
                footB +
                (rightDir * halfWidth);

            float groundFootAL =
                SampleGroundY(
                    wFootAL,
                    worldCentroid.y) -
                embedDepth;

            float groundFootAR =
                SampleGroundY(
                    wFootAR,
                    worldCentroid.y) -
                embedDepth;

            float groundFootBL =
                SampleGroundY(
                    wFootBL,
                    worldCentroid.y) -
                embedDepth;

            float groundFootBR =
                SampleGroundY(
                    wFootBR,
                    worldCentroid.y) -
                embedDepth;

            float footAvgYA =
                (groundFootAL +
                 groundFootAR) * 0.5f;

            float footAvgYB =
                (groundFootBL +
                 groundFootBR) * 0.5f;

            void GetVaultProfile(
                float t,
                out float x01,
                out float rise01)
            {
                t = Mathf.Clamp01(t);

                switch (settings.profile)
                {
                    case ArchProfile.SemiCircular:
                        {
                            float angle = Mathf.PI * t;
                            x01 = (1f - Mathf.Cos(angle)) * 0.5f;
                            rise01 = Mathf.Sin(angle);
                            break;
                        }

                    case ArchProfile.Segmental:
                        {
                            x01 = t;
                            rise01 = 4f * t * (1f - t);
                            break;
                        }

                    case ArchProfile.GothicPointed:
                        {
                            x01 = t;
                            rise01 = Mathf.Pow(
                                Mathf.Max(0f, 1f - Mathf.Abs((2f * t) - 1f)),
                                0.7f);
                            break;
                        }

                    default:
                        {
                            x01 = t;
                            rise01 = Mathf.Sin(Mathf.PI * t);
                            break;
                        }
                }

                x01 = Mathf.Clamp01(x01);
                rise01 = Mathf.Clamp01(rise01);
            }
            float terrainEdgeLength = float.PositiveInfinity;

            if (brushSettings != null &&
                brushSettings.enableDynamicTopology)
            {
                List<float> selectedEdgeLengths = new(
                    Mathf.Min(triangleIndices.Count * 3, 4096));

                void SampleTerrainEdge(int a, int b)
                {
                    if (a < 0 || b < 0 ||
                        a >= verts.Count || b >= verts.Count)
                    {
                        return;
                    }

                    float len = Vector3.Distance(
                        localToWorld.MultiplyPoint3x4(verts[a]),
                        localToWorld.MultiplyPoint3x4(verts[b]));

                    if (len > 0.0001f && !float.IsNaN(len) && !float.IsInfinity(len))
                    {
                        selectedEdgeLengths.Add(len);
                    }
                }

                foreach (int tri in triangleIndices)
                {
                    int baseIndex = tri * 3;
                    if (baseIndex < 0 || baseIndex + 2 >= tris.Length)
                    {
                        continue;
                    }

                    int a = tris[baseIndex];
                    int b = tris[baseIndex + 1];
                    int c = tris[baseIndex + 2];

                    SampleTerrainEdge(a, b);
                    SampleTerrainEdge(b, c);
                    SampleTerrainEdge(c, a);
                }

                if (selectedEdgeLengths.Count > 0)
                {
                    selectedEdgeLengths.Sort();
                    terrainEdgeLength =
                        selectedEdgeLengths[selectedEdgeLengths.Count / 2];

                    if (brushSettings.maxEdgeLength > 0.05f)
                    {
                        terrainEdgeLength = Mathf.Min(
                            terrainEdgeLength,
                            brushSettings.maxEdgeLength);
                    }

                    terrainEdgeLength = Mathf.Max(
                        terrainEdgeLength,
                        0.02f);
                }
            }
            int N_vault = Mathf.Clamp(settings.segments, 8, 64);
            if (brushSettings != null &&
                brushSettings.enableDynamicTopology &&
                brushSettings.maxEdgeLength > 0.05f)
            {
                const int estimateSamples = 32;
                float estimatedLength = 0f;
                Vector3 previous = Vector3.zero;

                for (int sample = 0; sample <= estimateSamples; sample++)
                {
                    float tEstimate = sample / (float)estimateSamples;
                    GetVaultProfile(tEstimate, out float xEstimate01, out float riseEstimate01);

                    float xEstimate = footingDepth + (vaultSpan * xEstimate01);
                    float baseEstimateY = Mathf.Lerp(
                        footAvgYA,
                        footAvgYB,
                        Mathf.Clamp01(xEstimate / spanLength));

                    Vector3 estimatePoint = footA + (spanDir * xEstimate);
                    estimatePoint.y = baseEstimateY +
                                      pierClearHeight +
                                      (Mathf.Max(0.01f, settings.height - pierClearHeight) * riseEstimate01);

                    if (sample > 0)
                    {
                        estimatedLength += Vector3.Distance(previous, estimatePoint);
                    }

                    previous = estimatePoint;
                }

                int dynamicSegments = Mathf.CeilToInt(estimatedLength / brushSettings.maxEdgeLength);
                N_vault = Mathf.Clamp(Mathf.Max(N_vault, dynamicSegments), 8, 128);
            }

            Vector3[] centreline = new Vector3[N_vault + 1];

            float vaultRise = Mathf.Max(0.01f, settings.height - pierClearHeight);

            for (int i = 0; i <= N_vault; i++)
            {
                float tVault = i / (float)N_vault;

                GetVaultProfile(
                    tVault,
                    out float x01,
                    out float rise01);

                float x = footingDepth + (vaultSpan * x01);
                float baseY =
                    Mathf.Lerp(
                        footAvgYA,
                        footAvgYB,
                        Mathf.Clamp01(x / spanLength));

                float centerY =
                    baseY +
                    pierClearHeight +
                    (vaultRise * rise01);

                centreline[i] = footA + (spanDir * x);
                centreline[i].y = centerY;
            }
            int bevelSegments = Mathf.Clamp(settings.bevelSegments, 1, 4);
            int[][] sectionLoops = new int[N_vault + 1][];
            Vector3[] sectionCenters = new Vector3[N_vault + 1];
            int depthStraightSegments = 1;
            int thicknessStraightSegments = 1;

            if (brushSettings != null &&
                brushSettings.enableDynamicTopology &&
                !float.IsNaN(terrainEdgeLength) && !float.IsInfinity(terrainEdgeLength))
            {
                float nominalHalfThickness = archThickness * 0.5f;
                float nominalBevel = settings.bevelEdges
                    ? Mathf.Min(
                        settings.bevelWidth,
                        Mathf.Min(halfWidth, nominalHalfThickness) * 0.49f)
                    : 0f;

                float straightDepth =
                    Mathf.Max(0f, (halfWidth * 2f) - (nominalBevel * 2f));

                float straightThickness =
                    Mathf.Max(0f, archThickness - (nominalBevel * 2f));

                depthStraightSegments = Mathf.Clamp(
                    Mathf.CeilToInt(straightDepth / terrainEdgeLength),
                    1,
                    64);

                thicknessStraightSegments = Mathf.Clamp(
                    Mathf.CeilToInt(straightThickness / terrainEdgeLength),
                    1,
                    32);
            }

            List<Vector2> BuildSectionPoints(
                float halfDepth,
                float halfThick,
                float bevelAmount)
            {
                List<Vector2> points = new();

                void AddLineTo(Vector2 destination, int segmentCount, bool includeEnd = true)
                {
                    segmentCount = Mathf.Max(1, segmentCount);

                    Vector2 startPoint = points[^1];
                    int last = includeEnd ? segmentCount : segmentCount - 1;

                    for (int s = 1; s <= last; s++)
                    {
                        float tLine = s / (float)segmentCount;
                        points.Add(Vector2.Lerp(
                            startPoint,
                            destination,
                            tLine));
                    }
                }

                void AddArcTo(
                    Vector2 center,
                    float radius,
                    float startDeg,
                    float endDeg,
                    bool includeEnd = true)
                {
                    int last = includeEnd
                        ? bevelSegments
                        : bevelSegments - 1;
                    for (int s = 1; s <= last; s++)
                    {
                        float tArc = s / (float)bevelSegments;
                        float angle =
                            Mathf.Lerp(startDeg, endDeg, tArc) *
                            Mathf.Deg2Rad;

                        points.Add(
                            center +
                            (new Vector2(
                                Mathf.Cos(angle),
                                Mathf.Sin(angle)) *
                            radius));
                    }
                }

                if (!settings.bevelEdges)
                {
                    Vector2 topLeft = new(-halfDepth, halfThick);
                    Vector2 topRight = new(halfDepth, halfThick);
                    Vector2 bottomRight = new(halfDepth, -halfThick);
                    Vector2 bottomLeft = new(-halfDepth, -halfThick);

                    points.Add(topLeft);
                    AddLineTo(topRight, depthStraightSegments);
                    AddLineTo(bottomRight, thicknessStraightSegments);
                    AddLineTo(bottomLeft, depthStraightSegments);
                    AddLineTo(
                        topLeft,
                        thicknessStraightSegments,
                        includeEnd: false);

                    return points;
                }

                float b = Mathf.Clamp(
                    bevelAmount,
                    0f,
                    Mathf.Min(halfDepth, halfThick) * 0.49f);

                Vector2 topLeftTangent = new(-halfDepth + b, halfThick);
                Vector2 topRightTangent = new(halfDepth - b, halfThick);
                Vector2 rightTopTangent = new(halfDepth, halfThick - b);
                Vector2 rightBottomTangent = new(halfDepth, -halfThick + b);
                Vector2 bottomRightTangent = new(halfDepth - b, -halfThick);
                Vector2 bottomLeftTangent = new(-halfDepth + b, -halfThick);
                Vector2 leftBottomTangent = new(-halfDepth, -halfThick + b);
                Vector2 leftTopTangent = new(-halfDepth, halfThick - b);

                points.Add(topLeftTangent);

                AddLineTo(
                    topRightTangent,
                    depthStraightSegments);

                AddArcTo(
                    new Vector2(halfDepth - b, halfThick - b),
                    b,
                    90f,
                    0f);

                AddLineTo(
                    rightBottomTangent,
                    thicknessStraightSegments);

                AddArcTo(
                    new Vector2(halfDepth - b, -halfThick + b),
                    b,
                    0f,
                    -90f);

                AddLineTo(
                    bottomLeftTangent,
                    depthStraightSegments);

                AddArcTo(
                    new Vector2(-halfDepth + b, -halfThick + b),
                    b,
                    -90f,
                    -180f);

                AddLineTo(
                    leftTopTangent,
                    thicknessStraightSegments);
                AddArcTo(
                    new Vector2(-halfDepth + b, halfThick - b),
                    b,
                    180f,
                    90f,
                    includeEnd: false);

                return points;
            }

            for (int i = 0; i <= N_vault; i++)
            {
                GetVaultProfile(i / (float)N_vault, out float x01, out float rise01);
                float halfThickness = archThickness * 0.5f;
                float outerX = footingDepth - halfThickness + ((vaultSpan + archThickness) * x01);
                float innerX = footingDepth + halfThickness + ((vaultSpan - archThickness) * x01);

                Vector3 outerCenter = footA + (spanDir * outerX);
                Vector3 innerCenter = footA + (spanDir * innerX);
                outerCenter.y = centreline[i].y + (halfThickness * rise01);
                innerCenter.y = centreline[i].y - (halfThickness * rise01);

                Vector3 radial = outerCenter - innerCenter;
                float sectionThickness = radial.magnitude;
                Vector3 radialDir = sectionThickness > 0.0001f ? radial / sectionThickness : Vector3.up;
                Vector3 sectionCenter = (outerCenter + innerCenter) * 0.5f;
                sectionCenters[i] = sectionCenter;
                float maxBevel = Mathf.Min(halfWidth, sectionThickness * 0.5f) * 0.49f;
                float bevelAmount = settings.bevelEdges
                    ? Mathf.Min(settings.bevelWidth, maxBevel)
                    : 0f;

                List<Vector2> sectionPoints = BuildSectionPoints(
                    halfWidth,
                    sectionThickness * 0.5f,
                    bevelAmount);

                sectionLoops[i] = new int[sectionPoints.Count];
                for (int p = 0; p < sectionPoints.Count; p++)
                {
                    Vector2 sp = sectionPoints[p];
                    Vector3 worldPoint = sectionCenter +
                                         (rightDir * sp.x) +
                                         (radialDir * sp.y);
                    sectionLoops[i][p] = AddArchVert(worldPoint);
                }
            }
            Vector3[][] footCorners = new Vector3[2][];
            int[][] springLoops =
            {
                sectionLoops[0],
                sectionLoops[N_vault]
            };
            for (int foot = 0; foot < 2; foot++)
            {
                int[] springLoop = springLoops[foot];
                footCorners[foot] = new Vector3[springLoop.Length];

                for (int corner = 0; corner < springLoop.Length; corner++)
                {
                    Vector3 p = localToWorld.MultiplyPoint3x4(verts[springLoop[corner]]);
                    p.y = SampleGroundY(p, worldCentroid.y);
                    footCorners[foot][corner] = p;
                }
            }
            if (!DPT_ArchFootprintTopology.Attach(verts, colors, uv0, uv2, uv3,
                    localToWorld, worldToLocal, newTris, footCorners, topologyContext,
                    out List<int> fittedGround, out List<int>[][] footSides, out string failure))
            {
                Debug.LogWarning(failure, targetObj);
                return new HashSet<int>();
            }
            newTris = fittedGround;
            for (int foot = 0; foot < 2; foot++)
            {
                Vector3 footCenter = Vector3.zero;
                foreach (Vector3 corner in footCorners[foot])
                {
                    footCenter += corner;
                }

                footCenter /= Mathf.Max(1, footCorners[foot].Length);

                int[] springLoop = springLoops[foot];

                for (int side = 0; side < footCorners[foot].Length; side++)
                {
                    int topA = springLoop[side];
                    int topB = springLoop[(side + 1) % springLoop.Length];

                    List<int> baseVertices = footSides[foot][side];
                    if (baseVertices == null || baseVertices.Count < 2)
                    {
                        continue;
                    }

                    List<int> rockVertices = new(baseVertices.Count);
                    foreach (int v in baseVertices)
                    {
                        rockVertices.Add(
                            AddArchVert(
                                localToWorld.MultiplyPoint3x4(verts[v])));
                    }

                    Vector3 outward =
                        ((footCorners[foot][side] +
                          footCorners[foot][(side + 1) % footCorners[foot].Length]) * 0.5f) -
                        footCenter;

                    outward.y = 0f;
                    if (outward.sqrMagnitude < 0.000001f)
                    {
                        outward = Vector3.up;
                    }

                    for (int i = 0; i + 1 < rockVertices.Count; i++)
                    {
                        AddDirectedTriangle(
                            topA,
                            rockVertices[i],
                            rockVertices[i + 1],
                            outward);
                    }

                    AddDirectedTriangle(
                        topA,
                        rockVertices[^1],
                        topB,
                        outward);
                }
            }


            for (int i = 0; i < N_vault; i++)
            {
                int[] loopA = sectionLoops[i];
                int[] loopB = sectionLoops[i + 1];

                for (int edge = 0; edge < loopA.Length; edge++)
                {
                    int next = (edge + 1) % loopA.Length;

                    Vector3 a0 = localToWorld.MultiplyPoint3x4(verts[loopA[edge]]);
                    Vector3 a1 = localToWorld.MultiplyPoint3x4(verts[loopA[next]]);
                    Vector3 b0 = localToWorld.MultiplyPoint3x4(verts[loopB[edge]]);
                    Vector3 b1 = localToWorld.MultiplyPoint3x4(verts[loopB[next]]);
                    Vector3 edgeMid = (a0 + a1 + b0 + b1) * 0.25f;
                    Vector3 sectionMid = (sectionCenters[i] + sectionCenters[i + 1]) * 0.5f;
                    Vector3 desiredOutward = edgeMid - sectionMid;

                    if (desiredOutward.sqrMagnitude < 0.000001f)
                    {
                        desiredOutward = Vector3.up;
                    }
                    else
                    {
                        desiredOutward.Normalize();
                    }

                    AddDirectedQuad(
                        loopA[edge],
                        loopB[edge],
                        loopB[next],
                        loopA[next],
                        desiredOutward);
                }
            }
            if (topologyContext != null)
            {
                while (topologyContext.triangleOwners.Count < newTris.Count / 3)
                {
                    topologyContext.triangleOwners.Add(0);
                }
            }

            mesh.SetVertices(verts);
            mesh.colors32 = colors.ToArray();
            mesh.uv = uv0.ToArray();
            mesh.SetUVs(2, uv2);

            if (hasUV3)
            {
                mesh.SetUVs(3, uv3);
            }
            else
            {
                mesh.SetUVs(
                    3,
                    (List<Vector4>)null);
            }

            mesh.triangles =
                newTris.ToArray();

            return archDeckTris;
        }

        public static HashSet<int> ExtrudeBoulder(
            GameObject targetObj,
            Mesh mesh,
            HashSet<int> triangleIndices,
            BoulderExtrudeSettings settings,
            GroundBrushSettings brushSettings = null,
            Dictionary<int, int> outElevatedVertRemap = null)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0 || settings == null)
            {
                return new HashSet<int>();
            }

            int[] tris = mesh.triangles;
            int triCount = tris.Length / 3;
            _ = triangleIndices.RemoveWhere(t => t < 0 || t >= triCount);
            if (triangleIndices.Count == 0)
            {
                return new HashSet<int>();
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Generate Boulder", targetObj);
            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, targetObj != null ? targetObj.transform : null, triangleIndices);
            tris = mesh.triangles;

            List<Vector3> verts = new(mesh.vertices);
            Color32[] rawColors = mesh.colors32;
            List<Color32> colors = (rawColors != null && rawColors.Length == verts.Count) ? new List<Color32>(rawColors) : new List<Color32>();
            while (colors.Count < verts.Count)
            {
                colors.Add(new Color32(255, 255, 255, 255));
            }

            Vector2[] rawUV0 = mesh.uv;
            List<Vector2> uv0 = (rawUV0 != null && rawUV0.Length == verts.Count) ? new List<Vector2>(rawUV0) : new List<Vector2>();
            while (uv0.Count < verts.Count)
            {
                uv0.Add(Vector2.zero);
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            while (uv2.Count < verts.Count)
            {
                uv2.Add(new Vector4(1f, -99f, 0f, 0f));
            }

            List<Vector4> uv3 = new();
            mesh.GetUVs(3, uv3);
            bool hasUV3 = uv3.Count > 0;
            while (uv3.Count < verts.Count)
            {
                uv3.Add(Vector4.zero);
            }

            const float tol = 0.001f;
            const float invTol = 1f / tol;
            static Vector3Int PosKey(Vector3 p)
            {
                return new(
                Mathf.RoundToInt(p.x * invTol),
                Mathf.RoundToInt(p.y * invTol),
                Mathf.RoundToInt(p.z * invTol));
            }

            Dictionary<(Vector3Int, Vector3Int), (int vA, int vB)> directedEdges = new();
            HashSet<(Vector3Int, Vector3Int)> internalEdges = new();

            foreach (int tri in triangleIndices)
            {
                int i0 = tris[tri * 3];
                int i1 = tris[(tri * 3) + 1];
                int i2 = tris[(tri * 3) + 2];

                Vector3Int k0 = PosKey(verts[i0]);
                Vector3Int k1 = PosKey(verts[i1]);
                Vector3Int k2 = PosKey(verts[i2]);

                void ProcessEdge(Vector3Int a, Vector3Int b, int vA, int vB)
                {
                    if (a == b)
                    {
                        return;
                    }

                    if (directedEdges.ContainsKey((b, a)))
                    {
                        _ = directedEdges.Remove((b, a));
                        _ = internalEdges.Add((a, b));
                        _ = internalEdges.Add((b, a));
                    }
                    else if (!internalEdges.Contains((a, b)))
                    {
                        directedEdges[(a, b)] = (vA, vB);
                    }
                }

                ProcessEdge(k0, k1, i0, i1);
                ProcessEdge(k1, k2, i1, i2);
                ProcessEdge(k2, k0, i2, i0);
            }

            Vector3 centroid = Vector3.zero;
            int sampleCount = 0;
            foreach (int tri in triangleIndices)
            {
                centroid += verts[tris[tri * 3]] + verts[tris[(tri * 3) + 1]] + verts[tris[(tri * 3) + 2]];
                sampleCount += 3;
            }
            if (sampleCount > 0)
            {
                centroid /= sampleCount;
            }

            float maxRad = 0.5f;
            foreach (int tri in triangleIndices)
            {
                for (int c = 0; c < 3; c++)
                {
                    Vector3 p = verts[tris[(tri * 3) + c]];
                    float d = Mathf.Sqrt(((p.x - centroid.x) * (p.x - centroid.x)) + ((p.z - centroid.z) * (p.z - centroid.z)));
                    if (d > maxRad)
                    {
                        maxRad = d;
                    }
                }
            }

            HashSet<int> unmaskedVerts = new();
            for (int t = 0; t < triCount; t++)
            {
                if (!triangleIndices.Contains(t))
                {
                    _ = unmaskedVerts.Add(tris[t * 3]);
                    _ = unmaskedVerts.Add(tris[(t * 3) + 1]);
                    _ = unmaskedVerts.Add(tris[(t * 3) + 2]);
                }
            }

            HashSet<int> skirtBaseVerts = new();
            foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> edge in directedEdges)
            {
                _ = skirtBaseVerts.Add(edge.Value.vA);
                _ = skirtBaseVerts.Add(edge.Value.vB);
            }

            bool isDirect = brushSettings != null && brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor;
            int rockID = brushSettings != null ? Mathf.Clamp(brushSettings.activeGroundID, 0, 255) : 0;
            DPT_BiomeLibrary paintLibrary = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.groundLibrary : null;
            BiomePreset rockPreset = paintLibrary != null ? paintLibrary.GetBiomeByID(rockID, isDirect ? SurfacePipelineMode.DirectVertexColor : SurfacePipelineMode.TerrainAtlas) : null;

            void PaintRockVertex(int index, int sourceIndex)
            {
                if (!settings.autoPaintBiome)
                {
                    return;
                }

                if (isDirect)
                {
                    if (rockPreset == null)
                    {
                        return;
                    }

                    Color c = rockPreset.directBaseColor;
                    colors[index] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
                        DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, rockPreset.emissiveIntensity, rockPreset.zoneID));
                    uv2[index] = new Vector4(Mathf.Clamp01(rockPreset.ambientOcclusion), rockPreset.featureID, 0f, 0f);
                    uv3[index] = new Vector4(Mathf.Clamp01(rockPreset.metallic), Mathf.Floor(rockPreset.tilingScale * 10f) + Mathf.Clamp(rockPreset.roughness, 0f, 0.999f), 0f, 0f);
                    hasUV3 = true;
                }
                else
                {
                    colors[index] = new Color32((byte)rockID, (byte)rockID, (byte)rockID, colors[sourceIndex].a);
                    uv2[index] = new Vector4(1f, -99f, uv2[sourceIndex].z, 0f);
                }
            }
            Dictionary<int, int> sourceToElevatedVert = new();

            int GetBoulderVert(int srcVertIdx)
            {
                Vector3 origP = verts[srcVertIdx];
                if (sourceToElevatedVert.TryGetValue(srcVertIdx, out int elevIdx))
                {
                    return elevIdx;
                }

                float r = Mathf.Sqrt(((origP.x - centroid.x) * (origP.x - centroid.x)) + ((origP.z - centroid.z) * (origP.z - centroid.z)));
                float dNorm = Mathf.Clamp01(r / Mathf.Max(0.1f, maxRad));
                float domeH = settings.profile switch
                {
                    BoulderProfile.SmoothDome => settings.height * Mathf.Sqrt(Mathf.Max(0f, 1f - (dNorm * dNorm))),
                    BoulderProfile.JaggedSpire => settings.height * Mathf.Pow(1f - dNorm, 0.8f),
                    _ => settings.height * (1f - Mathf.Pow(dNorm, 1.6f)),
                };
                float nx = Mathf.Sin((origP.x * 1.3f) + (origP.z * 0.9f)) * Mathf.Cos(origP.y * 1.5f);
                float ny = Mathf.Cos((origP.x * 0.8f) - (origP.z * 1.2f)) * Mathf.Sin(origP.y * 0.9f);
                float nz = Mathf.Sin((origP.z * 1.1f) - (origP.x * 1.4f)) * Mathf.Cos(origP.y * 1.1f);
                Vector3 noise = new Vector3(nx, Mathf.Abs(ny) * 0.5f, nz) * (settings.noiseStrength * settings.height * 0.35f);

                Vector3 elevatedP = origP + (Vector3.up * domeH) + noise;
                if (settings.profile == BoulderProfile.FacetedCrag)
                {
                    const float q = 0.12f;
                    elevatedP = new Vector3(
                        Mathf.Round(elevatedP.x / q) * q,
                        Mathf.Round(elevatedP.y / q) * q,
                        Mathf.Round(elevatedP.z / q) * q);
                }


                bool needsBase = unmaskedVerts.Contains(srcVertIdx) || skirtBaseVerts.Contains(srcVertIdx);
                if (!needsBase)
                {
                    verts[srcVertIdx] = elevatedP;
                    PaintRockVertex(srcVertIdx, srcVertIdx);
                    sourceToElevatedVert[srcVertIdx] = srcVertIdx;
                    return srcVertIdx;
                }

                int newIdx = verts.Count;
                verts.Add(elevatedP);

                colors.Add(colors[srcVertIdx]);
                uv0.Add(uv0[srcVertIdx]);
                uv2.Add(uv2[srcVertIdx]);
                uv3.Add(uv3[srcVertIdx]);
                PaintRockVertex(newIdx, srcVertIdx);

                sourceToElevatedVert[srcVertIdx] = newIdx;
                if (outElevatedVertRemap != null)
                {
                    outElevatedVertRemap[srcVertIdx] = newIdx;
                }

                return newIdx;
            }
            Dictionary<int, int> boulderBaseVertRemap = new();

            int GetBoulderBaseVert(int srcVertIdx)
            {
                if (boulderBaseVertRemap.TryGetValue(srcVertIdx, out int existingIdx))
                {
                    return existingIdx;
                }

                int newIdx = verts.Count;
                verts.Add(verts[srcVertIdx]);
                colors.Add(colors[srcVertIdx]);
                uv0.Add(uv0[srcVertIdx]);
                uv2.Add(uv2[srcVertIdx]);
                uv3.Add(uv3[srcVertIdx]);
                PaintRockVertex(newIdx, srcVertIdx);

                boulderBaseVertRemap[srcVertIdx] = newIdx;
                return newIdx;
            }
            List<int> newTris = new(tris);

            foreach (int tri in triangleIndices)
            {
                int baseI = tri * 3;
                newTris[baseI] = GetBoulderVert(tris[baseI]);
                newTris[baseI + 1] = GetBoulderVert(tris[baseI + 1]);
                newTris[baseI + 2] = GetBoulderVert(tris[baseI + 2]);
            }

            int skirtStartTriIdx = newTris.Count;
            bool isNegativeExtrude = settings.height < 0f;

            foreach (KeyValuePair<(Vector3Int, Vector3Int), (int vA, int vB)> edge in directedEdges)
            {
                int origVA = edge.Value.vA;
                int origVB = edge.Value.vB;
                int topVA = GetBoulderVert(origVA);
                int topVB = GetBoulderVert(origVB);

                int baseVA = settings.autoPaintBiome
                    ? GetBoulderBaseVert(origVA)
                    : origVA;

                int baseVB = settings.autoPaintBiome
                    ? GetBoulderBaseVert(origVB)
                    : origVB;
                if (!isNegativeExtrude)
                {
                    newTris.Add(baseVA); newTris.Add(topVB); newTris.Add(topVA);
                    newTris.Add(baseVA); newTris.Add(baseVB); newTris.Add(topVB);
                }
                else
                {
                    newTris.Add(baseVA); newTris.Add(topVA); newTris.Add(topVB);
                    newTris.Add(baseVA); newTris.Add(topVB); newTris.Add(baseVB);
                }
            }

            if (!isDirect)
            {

                void IsolatePaintedTriangle(int triangleOffset)
                {
                    if (settings.autoPaintBiome)
                    {
                        return;
                    }

                    for (int corner = 0; corner < 3; corner++)
                    {
                        int source = newTris[triangleOffset + corner];
                        int copy = verts.Count;
                        verts.Add(verts[source]);
                        colors.Add(colors[source]);
                        uv0.Add(uv0[source]);
                        uv2.Add(uv2[source]);
                        uv3.Add(uv3[source]);
                        newTris[triangleOffset + corner] = copy;
                    }
                }
                for (int tri = skirtStartTriIdx; tri < newTris.Count; tri += 3)
                {
                    IsolatePaintedTriangle(tri);
                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(newTris[tri], newTris[tri + 1], newTris[tri + 2], colors, uv2, null);
                }

                foreach (int tri in triangleIndices)
                {
                    int baseI = tri * 3;
                    IsolatePaintedTriangle(baseI);
                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(newTris[baseI], newTris[baseI + 1], newTris[baseI + 2], colors, uv2, null);
                }

            }

            if (verts.Count > 65535)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(verts);
            mesh.colors32 = colors.ToArray();
            mesh.uv = uv0.ToArray();
            mesh.SetUVs(2, uv2);
            if (hasUV3)
            {
                mesh.SetUVs(3, uv3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }
            mesh.triangles = newTris.ToArray();

            Transform tr = targetObj != null ? targetObj.transform : null;
            bool isSmooth = brushSettings == null || brushSettings.isSmoothShaded;
            FinalizeMeshTopology(mesh, tr, isSmooth);

            HashSet<int> capTris = new(triangleIndices);
            return capTris;
        }

        public static void FlattenMaskedFaces(GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, float? targetWorldY = null, bool isSmooth = false)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return;
            }

            triangleIndices = DPT_EditingMaskUtility.ConstrainFaces(mesh, triangleIndices);
            var maskLocks = DPT_EditingMaskUtility.GeometryLocks(new List<DPT_GroundBrushUtility.TerrainTileContext>
            {
                new() { mesh = mesh, transform = targetObj != null ? targetObj.transform : null, gameObject = targetObj }
            });
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, targetObj != null ? targetObj.transform : null);

            DPT_UndoUtility.RecordTileUndo(mesh, "Flatten Mask Selection", targetObj);
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            int triLimit = tris.Length;
            Transform tr = targetObj != null ? targetObj.transform : null;
            Matrix4x4 mat = tr != null ? tr.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 invMat = tr != null ? tr.worldToLocalMatrix : Matrix4x4.identity;

            const float tol = 0.005f;
            const float invTol = 1f / tol;
            static Vector3Int WorldKey(Vector3 wp)
            {
                return new(
                Mathf.RoundToInt(wp.x * invTol),
                Mathf.RoundToInt(wp.y * invTol),
                Mathf.RoundToInt(wp.z * invTol));
            }

            HashSet<Vector3Int> positionsToLevel = new();
            float sumWorldY = 0f;
            int count = 0;

            foreach (int tri in triangleIndices)
            {
                int baseI = tri * 3;
                if (baseI + 2 < triLimit)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int v = tris[baseI + c];
                        if (v < verts.Length)
                        {
                            Vector3 wp = mat.MultiplyPoint3x4(verts[v]);
                            if (positionsToLevel.Add(WorldKey(wp)))
                            {
                                sumWorldY += wp.y;
                                count++;
                            }
                        }
                    }
                }
            }

            if (positionsToLevel.Count == 0)
            {
                return;
            }

            float finalWorldY = targetWorldY ?? (sumWorldY / Mathf.Max(1, count));
            bool modified = false;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 wp = mat.MultiplyPoint3x4(verts[i]);
                if ((maskLocks == null || !maskLocks[0].Contains(i)) && positionsToLevel.Contains(WorldKey(wp)))
                {
                    Vector3 newWp = new(wp.x, finalWorldY, wp.z);
                    verts[i] = invMat.MultiplyPoint3x4(newWp);
                    modified = true;
                }
            }

            if (modified)
            {
                mesh.vertices = verts;
                FinalizeMeshTopology(mesh, tr, isSmooth);
            }
        }
        public static void SelectFacesBySlope(
            Mesh mesh,
            Transform transform,
            HashSet<int> maskedTriangles,
            float minAngle,
            float maxAngle)
        {
            if (mesh == null || maskedTriangles == null)
            {
                return;
            }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            Matrix4x4 l2w = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity;
            int triCount = tris.Length / 3;

            for (int t = 0; t < triCount; t++)
            {
                int baseI = t * 3;
                Vector3 p0 = l2w.MultiplyPoint3x4(verts[tris[baseI]]);
                Vector3 p1 = l2w.MultiplyPoint3x4(verts[tris[baseI + 1]]);
                Vector3 p2 = l2w.MultiplyPoint3x4(verts[tris[baseI + 2]]);

                Vector3 faceNorm = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                float angle = Vector3.Angle(Vector3.up, faceNorm);

                if (angle >= minAngle && angle <= maxAngle)
                {
                    _ = maskedTriangles.Add(t);
                }
            }
        }

        public static void SelectFacesByBiome(
            Mesh mesh,
            HashSet<int> maskedTriangles,
            int targetBiomeID)
        {
            if (mesh == null || maskedTriangles == null)
            {
                return;
            }

            Color32[] colors = mesh.colors32;
            int[] tris = mesh.triangles;
            if (colors == null || colors.Length != mesh.vertexCount)
            {
                return;
            }

            int triCount = tris.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                int c0 = colors[tris[t * 3]].r;
                int c1 = colors[tris[(t * 3) + 1]].r;
                int c2 = colors[tris[(t * 3) + 2]].r;

                if (c0 == targetBiomeID || c1 == targetBiomeID || c2 == targetBiomeID)
                {
                    _ = maskedTriangles.Add(t);
                }
            }
        }

        public static void FloodSelectConnectedFaces(
            Mesh mesh,
            int startTri,
            float angleTolerance,
            HashSet<int> maskedTriangles,
            bool deselect)
        {
            if (mesh == null || maskedTriangles == null || startTri < 0)
            {
                return;
            }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            int triCount = tris.Length / 3;
            if (startTri >= triCount)
            {
                return;
            }
            Dictionary<int, List<int>> vertToTris = new();
            for (int t = 0; t < triCount; t++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int v = tris[(t * 3) + c];
                    if (!vertToTris.TryGetValue(v, out List<int> list))
                    {
                        list = new List<int>(6);
                        vertToTris[v] = list;
                    }
                    list.Add(t);
                }
            }

            Vector3 GetNormal(int t)
            {
                int b = t * 3;
                return Vector3.Cross(verts[tris[b + 1]] - verts[tris[b]], verts[tris[b + 2]] - verts[tris[b]]).normalized;
            }

            Vector3 startNorm = GetNormal(startTri);
            Queue<int> queue = new();
            HashSet<int> visited = new();

            queue.Enqueue(startTri);
            _ = visited.Add(startTri);

            while (queue.Count > 0)
            {
                int curr = queue.Dequeue();

                _ = deselect ? maskedTriangles.Remove(curr) : maskedTriangles.Add(curr);
                _ = GetNormal(curr);

                for (int c = 0; c < 3; c++)
                {
                    int v = tris[(curr * 3) + c];
                    if (vertToTris.TryGetValue(v, out List<int> nbrs))
                    {
                        for (int n = 0; n < nbrs.Count; n++)
                        {
                            int nbr = nbrs[n];
                            if (visited.Add(nbr))
                            {
                                Vector3 nbrNorm = GetNormal(nbr);
                                if (Vector3.Angle(startNorm, nbrNorm) <= angleTolerance)
                                {
                                    queue.Enqueue(nbr);
                                }
                            }
                        }
                    }
                }
            }
        }
        public static void FillBiomeOnMaskedFaces(GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, int biomeID)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return;
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Fill Biome On Mask", targetObj);
            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, targetObj != null ? targetObj.transform : null, triangleIndices);
            Color32[] colors = mesh.colors32;
            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            int[] tris = mesh.triangles;

            HashSet<int> affectedVerts = new();
            foreach (int tri in triangleIndices)
            {
                for (int c = 0; c < 3; c++)
                {
                    int v = tris[(tri * 3) + c];
                    if (affectedVerts.Add(v))
                    {
                        colors[v] = new Color32((byte)biomeID, (byte)biomeID, (byte)biomeID, colors[v].a);
                        uv2[v] = new Vector4(1f, uv2[v].y, 0f, 0f);
                    }
                }
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2);
            _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, targetObj != null ? targetObj.transform : null);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        private static bool TryProjectHoleRim(
            List<Vector3> positions,
            ref Vector3 normal,
            out List<Vector2> projected,
            out float scale)
        {
            Vector3 origin = Vector3.zero;
            for (int i = 0; i < positions.Count; i++)
            {
                origin += positions[i];
            }

            origin /= positions.Count;

            bool TryDirection(Vector3 direction, out List<Vector2> points, out float size)
            {
                Vector3 reference = Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.right;
                Vector3 u = Vector3.Cross(reference, direction).normalized;
                Vector3 v = Vector3.Cross(direction, u).normalized;
                points = new List<Vector2>(positions.Count);
                Vector2 min = new(float.MaxValue, float.MaxValue);
                Vector2 max = new(float.MinValue, float.MinValue);
                for (int i = 0; i < positions.Count; i++)
                {
                    Vector3 d = positions[i] - origin;
                    Vector2 p = new(Vector3.Dot(d, u), Vector3.Dot(d, v));
                    points.Add(p);
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
                size = Mathf.Max(0.001f, Mathf.Max(max.x - min.x, max.y - min.y));
                double eps = Math.Max(1e-14, (double)size * size * 1e-12);
                double distanceEps = Math.Max(1e-9, size * 1e-9);

                double Turn(Vector2 a, Vector2 b, Vector2 c)
                {
                    return (((double)b.x - a.x) * ((double)c.y - a.y)) -
                           (((double)b.y - a.y) * ((double)c.x - a.x));
                }

                bool OnSegment(Vector2 p, Vector2 a, Vector2 b)
                {
                    return p.x >= Math.Min(a.x, b.x) - distanceEps &&
                           p.x <= Math.Max(a.x, b.x) + distanceEps &&
                           p.y >= Math.Min(a.y, b.y) - distanceEps &&
                           p.y <= Math.Max(a.y, b.y) + distanceEps;
                }

                double area = 0.0;
                for (int i = 0; i < points.Count; i++)
                {
                    int nextI = (i + 1) % points.Count;
                    Vector2 a = points[i], b = points[nextI];
                    if ((b - a).sqrMagnitude <= distanceEps * distanceEps)
                    {
                        return false;
                    }

                    area += ((double)a.x * b.y) - ((double)b.x * a.y);
                    for (int j = i + 1; j < points.Count; j++)
                    {
                        int nextJ = (j + 1) % points.Count;
                        if (nextI == j || nextJ == i)
                        {
                            continue;
                        }

                        Vector2 c = points[j], d = points[nextJ];
                        double abC = Turn(a, b, c), abD = Turn(a, b, d);
                        double cdA = Turn(c, d, a), cdB = Turn(c, d, b);
                        bool crosses =
                            ((abC > eps && abD < -eps) || (abC < -eps && abD > eps)) &&
                            ((cdA > eps && cdB < -eps) || (cdA < -eps && cdB > eps));
                        if (crosses ||
                            (Math.Abs(abC) <= eps && OnSegment(c, a, b)) ||
                            (Math.Abs(abD) <= eps && OnSegment(d, a, b)) ||
                            (Math.Abs(cdA) <= eps && OnSegment(a, c, d)) ||
                            (Math.Abs(cdB) <= eps && OnSegment(b, c, d)))
                        {
                            return false;
                        }
                    }
                }
                return Math.Abs(area) > eps;
            }

            Vector3 preferred = normal.normalized;
            if (TryDirection(preferred, out projected, out scale))
            {
                return true;
            }

            const int directionCount = 128;
            List<Vector3> candidates = new(directionCount + 3)
            {
                Vector3.right, Vector3.up, Vector3.forward
            };
            for (int i = 0; i < directionCount; i++)
            {
                double y = 1.0 - (2.0 * (i + 0.5) / directionCount);
                double angle = i * 2.399963229728653;
                double radius = Math.Sqrt(1.0 - (y * y));
                candidates.Add(new Vector3(
                    (float)(Math.Cos(angle) * radius), (float)y,
                    (float)(Math.Sin(angle) * radius)));
            }
            for (int i = 0; i < candidates.Count; i++)
            {
                if (Vector3.Dot(candidates[i], preferred) < 0f)
                {
                    candidates[i] = -candidates[i];
                }
            }
            candidates.Sort((a, b) => Vector3.Dot(b, preferred).CompareTo(Vector3.Dot(a, preferred)));
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!TryDirection(candidates[i], out projected, out scale))
                {
                    continue;
                }

                normal = candidates[i];
                return true;
            }

            projected = null;
            scale = 0f;
            return false;
        }


        public static HashSet<int> FillMaskedHoles(
            GameObject targetObj,
            Mesh mesh,
            HashSet<int> triangleIndices,
            out HashSet<int> filledBoundaryVerts)
        {
            filledBoundaryVerts = new HashSet<int>();
            HashSet<int> addedTriangles = new();

            if (targetObj == null || mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return addedTriangles;
            }

            int[] tris = mesh.triangles;
            Vector3[] verts = mesh.vertices;
            int triCount = tris.Length / 3;
            List<Vector3> outputVerts = new(verts);

            Color32[] rawColors = mesh.colors32;
            List<Color32> outputColors =
                rawColors != null && rawColors.Length == verts.Length
                    ? new List<Color32>(rawColors)
                    : new List<Color32>(verts.Length);
            while (outputColors.Count < outputVerts.Count)
            {
                outputColors.Add(new Color32(255, 255, 255, 255));
            }

            List<Vector2> outputUV0 = new();
            mesh.GetUVs(0, outputUV0);
            while (outputUV0.Count < outputVerts.Count)
            {
                outputUV0.Add(Vector2.zero);
            }

            List<Vector4> outputUV2 = new();
            mesh.GetUVs(2, outputUV2);
            while (outputUV2.Count < outputVerts.Count)
            {
                outputUV2.Add(Vector4.zero);
            }

            List<Vector4> outputUV3 = new();
            mesh.GetUVs(3, outputUV3);
            bool preserveUV3 = outputUV3.Count == outputVerts.Count && outputUV3.Count > 0;
            if (!preserveUV3)
            {
                outputUV3.Clear();
            }

            int[] midpointBiomeIds = new int[6];
            float[] midpointBiomeWeights = new float[6];

            void BlendBiomeMidpointAttributes(
                int a,
                int b,
                out Color32 blendedColor,
                out Vector4 blendedUV2)
            {
                for (int i = 0; i < midpointBiomeIds.Length; i++)
                {
                    midpointBiomeIds[i] = -1;
                    midpointBiomeWeights[i] = 0f;
                }

                int biomeCount = 0;

                void AddBiome(int biomeId, float weight)
                {
                    if (weight <= 0.00001f)
                    {
                        return;
                    }

                    for (int i = 0; i < biomeCount; i++)
                    {
                        if (midpointBiomeIds[i] == biomeId)
                        {
                            midpointBiomeWeights[i] += weight;
                            return;
                        }
                    }

                    if (biomeCount < midpointBiomeIds.Length)
                    {
                        midpointBiomeIds[biomeCount] = biomeId;
                        midpointBiomeWeights[biomeCount] = weight;
                        biomeCount++;
                    }
                }

                void AddVertexBiomeData(Color32 c, Vector4 u, float factor)
                {
                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    AddBiome(c.r, w0 * factor);
                    AddBiome(c.g, w1 * factor);
                    AddBiome(c.b, w2 * factor);
                }

                AddVertexBiomeData(outputColors[a], outputUV2[a], 0.5f);
                AddVertexBiomeData(outputColors[b], outputUV2[b], 0.5f);

                for (int i = 0; i < biomeCount - 1; i++)
                {
                    int best = i;
                    for (int j = i + 1; j < biomeCount; j++)
                    {
                        if (midpointBiomeWeights[j] > midpointBiomeWeights[best])
                        {
                            best = j;
                        }
                    }

                    if (best != i)
                    {
                        (midpointBiomeIds[i], midpointBiomeIds[best]) =
                            (midpointBiomeIds[best], midpointBiomeIds[i]);
                        (midpointBiomeWeights[i], midpointBiomeWeights[best]) =
                            (midpointBiomeWeights[best], midpointBiomeWeights[i]);
                    }
                }

                int id0 = biomeCount > 0 ? midpointBiomeIds[0] : 0;
                int id1 = biomeCount > 1 ? midpointBiomeIds[1] : id0;
                int id2 = biomeCount > 2 ? midpointBiomeIds[2] : id0;

                float bw0 = biomeCount > 0 ? midpointBiomeWeights[0] : 1f;
                float bw1 = biomeCount > 1 ? midpointBiomeWeights[1] : 0f;
                float bw2 = biomeCount > 2 ? midpointBiomeWeights[2] : 0f;
                float total = bw0 + bw1 + bw2;

                if (total > 0.00001f)
                {
                    bw0 /= total;
                    bw1 /= total;
                    bw2 /= total;
                }
                else
                {
                    bw0 = 1f;
                    bw1 = 0f;
                    bw2 = 0f;
                }

                byte alpha = (byte)Mathf.Clamp(
                    Mathf.RoundToInt((outputColors[a].a + outputColors[b].a) * 0.5f),
                    0,
                    255);

                blendedColor = new Color32(
                    (byte)Mathf.Clamp(id0, 0, 255),
                    (byte)Mathf.Clamp(id1, 0, 255),
                    (byte)Mathf.Clamp(id2, 0, 255),
                    alpha);

                Vector4 ua = outputUV2[a];
                Vector4 ub = outputUV2[b];
                blendedUV2 = new Vector4(
                    bw0,
                    Mathf.Lerp(ua.y, ub.y, 0.5f),
                    Mathf.Lerp(ua.z, ub.z, 0.5f),
                    bw1);
            }

            int AddInteriorMidpoint(int a, int b)
            {
                int idx = outputVerts.Count;
                outputVerts.Add((outputVerts[a] + outputVerts[b]) * 0.5f);

                BlendBiomeMidpointAttributes(
                    a,
                    b,
                    out Color32 midpointColor,
                    out Vector4 midpointUV2);

                outputColors.Add(midpointColor);
                outputUV0.Add(Vector2.Lerp(outputUV0[a], outputUV0[b], 0.5f));
                outputUV2.Add(midpointUV2);

                if (preserveUV3)
                {
                    outputUV3.Add(Vector4.Lerp(outputUV3[a], outputUV3[b], 0.5f));
                }

                return idx;
            }

            _ = triangleIndices.RemoveWhere(t => t < 0 || t >= triCount);
            if (triangleIndices.Count == 0 || verts == null || verts.Length == 0)
            {
                return addedTriangles;
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Fill Masked Hole", targetObj);

            const float positionTolerance = 0.0001f;
            const float inverseTolerance = 1f / positionTolerance;

            Vector3Int PositionKey(Vector3 p)
            {
                return new Vector3Int(
                    Mathf.RoundToInt(p.x * inverseTolerance),
                    Mathf.RoundToInt(p.y * inverseTolerance),
                    Mathf.RoundToInt(p.z * inverseTolerance));
            }

            (Vector3Int, Vector3Int) MakeEdgeKey(Vector3Int a, Vector3Int b)
            {
                bool aFirst =
                    a.x < b.x ||
                    (a.x == b.x &&
                     (a.y < b.y ||
                      (a.y == b.y && a.z <= b.z)));

                return aFirst ? (a, b) : (b, a);
            }

            Dictionary<Vector3Int, int> representativeVertex = new();
            Dictionary<Vector3Int, List<int>> allVerticesAtKey = new();

            for (int v = 0; v < verts.Length; v++)
            {
                Vector3Int key = PositionKey(verts[v]);
                if (!representativeVertex.ContainsKey(key))
                {
                    representativeVertex[key] = v;
                }

                if (!allVerticesAtKey.TryGetValue(key, out List<int> samePosition))
                {
                    samePosition = new List<int>();
                    allVerticesAtKey[key] = samePosition;
                }
                samePosition.Add(v);
            }

            HashSet<Vector3Int> selectedKeys = new();
            foreach (int tri in triangleIndices)
            {
                int baseIndex = tri * 3;
                _ = selectedKeys.Add(PositionKey(verts[tris[baseIndex]]));
                _ = selectedKeys.Add(PositionKey(verts[tris[baseIndex + 1]]));
                _ = selectedKeys.Add(PositionKey(verts[tris[baseIndex + 2]]));
            }
            HashSet<Vector3Int> permanentBoundaryKeys = new();
            HashSet<int> permanentBoundaryVerts =
                DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(targetObj, mesh);

            if (permanentBoundaryVerts != null)
            {
                foreach (int vi in permanentBoundaryVerts)
                {
                    if (vi >= 0 && vi < verts.Length)
                    {
                        _ = permanentBoundaryKeys.Add(PositionKey(verts[vi]));
                    }
                }
            }
            HashSet<Vector3Int> tunnelBoundaryKeys = new();
            List<TileSeam> tileSeams = DPT_TileSeamLedger.GetSeamsForTile(targetObj);
            for (int s = 0; s < tileSeams.Count; s++)
            {
                TileSeam seam = tileSeams[s];
                if (seam == null || seam.featureNodes == null)
                {
                    continue;
                }

                bool isTileA = seam.tileAGo != null
                    ? seam.tileAGo == targetObj
                    : seam.tileAName == targetObj.name;
                bool isTileB = seam.tileBGo != null
                    ? seam.tileBGo == targetObj
                    : seam.tileBName == targetObj.name;
                if (isTileA == isTileB)
                {
                    continue;
                }

                for (int n = 0; n < seam.featureNodes.Count; n++)
                {
                    SeamNode node = seam.featureNodes[n];
                    if (node == null)
                    {
                        continue;
                    }

                    List<int> nodeIndices = isTileA ? node.vertIndicesA : node.vertIndicesB;
                    if (nodeIndices == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < nodeIndices.Count; i++)
                    {
                        int vi = nodeIndices[i];
                        if (vi >= 0 && vi < verts.Length)
                        {
                            _ = tunnelBoundaryKeys.Add(PositionKey(verts[vi]));
                        }
                    }
                }
            }
            permanentBoundaryKeys.ExceptWith(tunnelBoundaryKeys);

            Dictionary<(Vector3Int, Vector3Int), int> edgeCounts = new();
            Dictionary<(Vector3Int, Vector3Int), int> edgeOwnerTriangle = new();

            void RegisterEdge(Vector3Int a, Vector3Int b, int ownerTriangle)
            {
                if (a == b)
                {
                    return;
                }

                (Vector3Int, Vector3Int) key = MakeEdgeKey(a, b);
                if (!edgeCounts.TryGetValue(key, out int count))
                {
                    edgeCounts[key] = 1;
                    edgeOwnerTriangle[key] = ownerTriangle;
                }
                else
                {
                    edgeCounts[key] = count + 1;
                }
            }

            for (int t = 0; t < triCount; t++)
            {
                int baseIndex = t * 3;
                Vector3Int k0 = PositionKey(verts[tris[baseIndex]]);
                Vector3Int k1 = PositionKey(verts[tris[baseIndex + 1]]);
                Vector3Int k2 = PositionKey(verts[tris[baseIndex + 2]]);

                RegisterEdge(k0, k1, t);
                RegisterEdge(k1, k2, t);
                RegisterEdge(k2, k0, t);
            }
            HashSet<(Vector3Int, Vector3Int)> expectedBorderEdges = new();
            HashSet<Vector3Int> referencedKeys = new();
            foreach (int index in tris)
            {
                _ = referencedKeys.Add(PositionKey(verts[index]));
            }

            HashSet<TileEdge> ledgerSides = new();
            HashSet<(Vector3Int, Vector3Int)> knownBorderEnds = new();
            void AddExpectedBorder(List<Vector3Int> chain)
            {
                if (chain.Count > 1)
                {
                    _ = knownBorderEnds.Add(MakeEdgeKey(chain[0], chain[^1]));
                }

                for (int i = 0; i + 1 < chain.Count; i++)
                {
                    Vector3Int a = chain[i], b = chain[i + 1];
                    if (a == b || tunnelBoundaryKeys.Contains(a) || tunnelBoundaryKeys.Contains(b))
                    {
                        continue;
                    }

                    _ = expectedBorderEdges.Add(MakeEdgeKey(a, b));
                }
            }
            Vector3Int RetainBorderPoint(Vector3 position)
            {
                Vector3Int key = PositionKey(position);
                if (!representativeVertex.ContainsKey(key))
                {
                    int nearest = 0;
                    float distance = float.MaxValue;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        float candidate = (verts[i] - position).sqrMagnitude;
                        if (candidate < distance) { distance = candidate; nearest = i; }
                    }
                    int index = outputVerts.Count;
                    outputVerts.Add(position);
                    outputColors.Add(outputColors[nearest]); outputUV0.Add(outputUV0[nearest]);
                    outputUV2.Add(outputUV2[nearest]);
                    if (preserveUV3)
                    {
                        outputUV3.Add(outputUV3[nearest]);
                    }

                    representativeVertex[key] = index;
                    allVerticesAtKey[key] = new List<int> { index };
                }
                return key;
            }
            foreach (TileSeam seam in tileSeams)
            {
                if (seam == null || seam.nodes == null || seam.nodes.Count < 2)
                {
                    continue;
                }

                bool sideA = seam.tileAGo == targetObj;
                bool sideB = seam.tileBGo == targetObj;
                if (sideA == sideB)
                {
                    continue;
                }

                GameObject partner = sideA ? seam.tileBGo : seam.tileAGo;
                if (partner != null)
                {
                    (float width, float length, int resolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                    if (DPT_CanonicalTileTopology.TryGetAdjacentEdges(targetObj.transform.position,
                        partner.transform.position, width, targetObj.transform.rotation,
                        out TileEdge recordedSide, out _))
                    {
                        _ = ledgerSides.Add(recordedSide);
                    }
                }
                List<Vector3Int> chain = new(seam.nodes.Count);
                foreach (SeamNode node in seam.nodes)
                {
                    if (node == null) { AddExpectedBorder(chain); chain.Clear(); continue; }
                    chain.Add(RetainBorderPoint(sideA ? node.localPosA : node.localPosB));
                }
                AddExpectedBorder(chain);
            }
            if (!DPT_SurfaceTileManager.IsPlanetoidTile(targetObj) && !DPT_SurfaceTileManager.IsIslandTile(targetObj))
            {
                (float width, float length, int _) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                foreach (TileEdge side in new[] { TileEdge.South_NegZ, TileEdge.North_PosZ,
                    TileEdge.West_NegX, TileEdge.East_PosX })
                {
                    if (ledgerSides.Contains(side))
                    {
                        continue;
                    }

                    bool xSide = side is TileEdge.West_NegX or TileEdge.East_PosX;
                    float fixedCoordinate = (side is TileEdge.West_NegX or TileEdge.South_NegZ ? -1f : 1f)
                        * (xSide ? width : length) * .5f;
                    float span = (xSide ? length : width) * .5f;
                    SortedDictionary<int, Vector3Int> points = new();
                    bool ambiguous = false;
                    foreach (KeyValuePair<Vector3Int, int> pair in representativeVertex)
                    {
                        if (pair.Value >= verts.Length)
                        {
                            continue;
                        }

                        Vector3 point = verts[pair.Value];
                        float across = xSide ? point.x : point.z, along = xSide ? point.z : point.x;
                        if (Mathf.Abs(across - fixedCoordinate) > positionTolerance ||
                            along < -span - positionTolerance || along > span + positionTolerance)
                        {
                            continue;
                        }

                        int parameter = Mathf.RoundToInt(along * inverseTolerance);
                        if (points.TryGetValue(parameter, out Vector3Int existing) && existing != pair.Key)
                        { ambiguous = true; break; }
                        points[parameter] = pair.Key;
                    }
                    int first = Mathf.RoundToInt(-span * inverseTolerance), last = -first;
                    if (!ambiguous && points.ContainsKey(first) && points.ContainsKey(last))
                    {
                        List<Vector3Int> chain = new(points.Values);
                        bool missing = false, hasRetainedMissingPoint = false;
                        for (int i = 0; i + 1 < chain.Count; i++)
                        {
                            if (!edgeCounts.ContainsKey(MakeEdgeKey(chain[i], chain[i + 1])))
                            {
                                missing = true;
                                hasRetainedMissingPoint |= !referencedKeys.Contains(chain[i]) || !referencedKeys.Contains(chain[i + 1]);
                            }
                        }

                        if (missing && !hasRetainedMissingPoint)
                        {
                            continue;
                        }

                        AddExpectedBorder(chain);
                        _ = ledgerSides.Add(side);
                    }
                }
            }

            HashSet<(Vector3Int, Vector3Int)> unknownBorderEdges = new();
            if (expectedBorderEdges.Count > 0)
            {
                (float width, float length, int resolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                DPT_CanonicalTileTopology.EdgeNodeLookup lookup = new();
                foreach (TileEdge side in new[] { TileEdge.South_NegZ, TileEdge.North_PosZ,
                    TileEdge.West_NegX, TileEdge.East_PosX })
                {
                    if (ledgerSides.Contains(side))
                    {
                        continue;
                    }

                    List<int>[] nodes = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(mesh, verts,
                        side, resolution, width, length, lookup: lookup);
                    if (nodes == null || nodes.Length < 2 || nodes[0].Count == 0 || nodes[^1].Count == 0)
                    {
                        continue;
                    }

                    if (knownBorderEnds.Contains(MakeEdgeKey(PositionKey(verts[nodes[0][0]]),
                        PositionKey(verts[nodes[^1][0]]))))
                    {
                        continue;
                    }

                    for (int i = 0; i + 1 < nodes.Length; i++)
                    {
                        if (nodes[i].Count > 0 && nodes[i + 1].Count > 0)
                        {
                            (Vector3Int, Vector3Int) edge = MakeEdgeKey(PositionKey(verts[nodes[i][0]]), PositionKey(verts[nodes[i + 1][0]]));
                            if (!tunnelBoundaryKeys.Contains(edge.Item1) && !tunnelBoundaryKeys.Contains(edge.Item2))
                            {
                                _ = unknownBorderEdges.Add(edge);
                            }
                        }
                    }
                }
            }

            Dictionary<Vector3Int, List<Vector3Int>> boundaryAdjacency = new();

            void AddBoundaryNeighbour(Vector3Int a, Vector3Int b)
            {
                if (!boundaryAdjacency.TryGetValue(a, out List<Vector3Int> list))
                {
                    list = new List<Vector3Int>(2);
                    boundaryAdjacency[a] = list;
                }

                if (!list.Contains(b))
                {
                    list.Add(b);
                }
            }

            List<(Vector3Int a, Vector3Int b)> boundaryEdges = new();

            foreach (KeyValuePair<(Vector3Int, Vector3Int), int> edge in edgeCounts)
            {
                if (edge.Value != 1)
                {
                    continue;
                }

                Vector3Int a = edge.Key.Item1;
                Vector3Int b = edge.Key.Item2;
                if (expectedBorderEdges.Contains(edge.Key) || unknownBorderEdges.Contains(edge.Key) ||
                    (expectedBorderEdges.Count == 0 && permanentBoundaryKeys.Contains(a) && permanentBoundaryKeys.Contains(b)))
                {
                    continue;
                }

                AddBoundaryNeighbour(a, b);
                AddBoundaryNeighbour(b, a);
                boundaryEdges.Add((a, b));
            }

            foreach ((Vector3Int, Vector3Int) edge in expectedBorderEdges)
            {
                if (edgeCounts.ContainsKey(edge))
                {
                    continue;
                }

                AddBoundaryNeighbour(edge.Item1, edge.Item2);
                AddBoundaryNeighbour(edge.Item2, edge.Item1);
                boundaryEdges.Add((edge.Item1, edge.Item2));
            }

            if (boundaryAdjacency.Count < 3 || boundaryEdges.Count < 3)
            {
                return addedTriangles;
            }
            bool EdgeMatches(
                Vector3Int a0,
                Vector3Int b0,
                Vector3Int a1,
                Vector3Int b1)
            {
                return (a0 == a1 && b0 == b1) ||
                       (a0 == b1 && b0 == a1);
            }

            List<List<Vector3Int>> boundaryLoops = new();
            bool simpleBoundaryGraph = true;
            foreach (KeyValuePair<Vector3Int, List<Vector3Int>> pair in boundaryAdjacency)
            {
                if (pair.Value == null || pair.Value.Count != 2)
                {
                    simpleBoundaryGraph = false;
                    break;
                }
            }

            if (simpleBoundaryGraph)
            {
                HashSet<(Vector3Int, Vector3Int)> visitedBoundaryEdges = new();

                for (int e = 0; e < boundaryEdges.Count; e++)
                {
                    Vector3Int startA = boundaryEdges[e].a;
                    Vector3Int startB = boundaryEdges[e].b;
                    (Vector3Int, Vector3Int) firstEdgeKey = MakeEdgeKey(startA, startB);

                    if (visitedBoundaryEdges.Contains(firstEdgeKey))
                    {
                        continue;
                    }

                    List<Vector3Int> loop = new();
                    Vector3Int previous = startA;
                    Vector3Int current = startB;

                    loop.Add(startA);
                    _ = visitedBoundaryEdges.Add(firstEdgeKey);

                    bool closed = false;
                    bool touchedSelection =
                        selectedKeys.Contains(startA) ||
                        selectedKeys.Contains(startB);

                    int guard = boundaryEdges.Count + 4;

                    while (guard-- > 0)
                    {
                        if (current == startA)
                        {
                            closed = true;
                            break;
                        }

                        loop.Add(current);
                        touchedSelection |= selectedKeys.Contains(current);

                        if (!boundaryAdjacency.TryGetValue(
                                current,
                                out List<Vector3Int> neighbours) ||
                            neighbours == null ||
                            neighbours.Count != 2)
                        {
                            break;
                        }

                        Vector3Int next =
                            neighbours[0] == previous
                                ? neighbours[1]
                                : neighbours[0];

                        (Vector3Int, Vector3Int) edgeKey =
                            MakeEdgeKey(current, next);

                        if (visitedBoundaryEdges.Contains(edgeKey))
                        {
                            if (next == startA)
                            {
                                closed = true;
                            }
                            break;
                        }

                        _ = visitedBoundaryEdges.Add(edgeKey);
                        previous = current;
                        current = next;
                    }

                    if (!closed || !touchedSelection || loop.Count < 3)
                    {
                        continue;
                    }

                    HashSet<Vector3Int> uniqueLoopKeys = new(loop);
                    if (uniqueLoopKeys.Count == loop.Count)
                    {
                        boundaryLoops.Add(loop);
                    }
                }
            }
            else
            {
                bool TryFindAlternatePath(
                    Vector3Int from,
                    Vector3Int to,
                    Vector3Int excludedA,
                    Vector3Int excludedB,
                    out List<Vector3Int> path)
                {
                    path = null;

                    Queue<Vector3Int> queue = new();
                    HashSet<Vector3Int> visited = new();
                    Dictionary<Vector3Int, Vector3Int> parent = new();

                    queue.Enqueue(from);
                    _ = visited.Add(from);

                    bool found = false;
                    while (queue.Count > 0 && !found)
                    {
                        Vector3Int current = queue.Dequeue();
                        if (!boundaryAdjacency.TryGetValue(
                                current,
                                out List<Vector3Int> neighbours) ||
                            neighbours == null)
                        {
                            continue;
                        }

                        for (int n = 0; n < neighbours.Count; n++)
                        {
                            Vector3Int next = neighbours[n];
                            if (EdgeMatches(
                                    current,
                                    next,
                                    excludedA,
                                    excludedB))
                            {
                                continue;
                            }

                            if (!visited.Add(next))
                            {
                                continue;
                            }

                            parent[next] = current;
                            if (next == to)
                            {
                                found = true;
                                break;
                            }

                            queue.Enqueue(next);
                        }
                    }

                    if (!found)
                    {
                        return false;
                    }

                    List<Vector3Int> reversed = new();
                    Vector3Int cursor = to;
                    reversed.Add(cursor);

                    int guard = boundaryAdjacency.Count + 4;
                    while (cursor != from && guard-- > 0)
                    {
                        if (!parent.TryGetValue(cursor, out Vector3Int prev))
                        {
                            return false;
                        }

                        cursor = prev;
                        reversed.Add(cursor);
                    }

                    if (cursor != from)
                    {
                        return false;
                    }

                    reversed.Reverse();
                    path = reversed;
                    return path.Count >= 2;
                }

                string BuildLoopSignature(List<Vector3Int> loop)
                {
                    List<string> edgeParts = new(loop.Count);
                    for (int i = 0; i < loop.Count; i++)
                    {
                        Vector3Int a = loop[i];
                        Vector3Int b = loop[(i + 1) % loop.Count];
                        (Vector3Int, Vector3Int) edgeKey = MakeEdgeKey(a, b);
                        Vector3Int p = edgeKey.Item1;
                        Vector3Int q = edgeKey.Item2;
                        edgeParts.Add(
                            $"{p.x},{p.y},{p.z}|{q.x},{q.y},{q.z}");
                    }

                    edgeParts.Sort(StringComparer.Ordinal);
                    return string.Join(";", edgeParts);
                }

                HashSet<string> seenLoopSignatures = new();

                for (int e = 0; e < boundaryEdges.Count; e++)
                {
                    Vector3Int a = boundaryEdges[e].a;
                    Vector3Int b = boundaryEdges[e].b;
                    if (!selectedKeys.Contains(a) &&
                        !selectedKeys.Contains(b))
                    {
                        continue;
                    }

                    if (!TryFindAlternatePath(
                            b,
                            a,
                            a,
                            b,
                            out List<Vector3Int> pathFromBToA))
                    {
                        continue;
                    }

                    List<Vector3Int> loop =
                        new(pathFromBToA.Count)
                        {
                            a
                        };
                    for (int i = 0;
                         i < pathFromBToA.Count - 1;
                         i++)
                    {
                        Vector3Int key = pathFromBToA[i];
                        if (loop.Count == 0 || loop[^1] != key)
                        {
                            loop.Add(key);
                        }
                    }

                    if (loop.Count < 3)
                    {
                        continue;
                    }

                    HashSet<Vector3Int> uniqueLoopKeys = new(loop);
                    if (uniqueLoopKeys.Count != loop.Count)
                    {
                        continue;
                    }

                    string signature = BuildLoopSignature(loop);
                    if (!seenLoopSignatures.Add(signature))
                    {
                        continue;
                    }

                    boundaryLoops.Add(loop);
                }
            }

            if (boundaryLoops.Count == 0)
            {
                Debug.LogWarning(
                    $"[Vertex3DTerrain] Fill Hole found open boundary edges touched by the mask on '{targetObj.name}', but could not trace a closed fillable loop.",
                    targetObj);
                return addedTriangles;
            }

            List<int> newTris = new(tris);
            int filledLoopCount = 0;

            double Cross2D(Vector2 a, Vector2 b, Vector2 c)
            {
                double abX = (double)b.x - a.x;
                double abY = (double)b.y - a.y;
                double acX = (double)c.x - a.x;
                double acY = (double)c.y - a.y;
                return (abX * acY) - (abY * acX);
            }

            for (int loopIndex = 0; loopIndex < boundaryLoops.Count; loopIndex++)
            {
                List<Vector3Int> orderedKeys = boundaryLoops[loopIndex];
                if (orderedKeys == null || orderedKeys.Count < 3)
                {
                    continue;
                }

                List<int> loopVerts = new(orderedKeys.Count);
                List<Vector3> loopPositions = new(orderedKeys.Count);
                bool hasAllRepresentatives = true;

                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    Vector3Int key = orderedKeys[i];
                    if (!representativeVertex.TryGetValue(key, out int vi))
                    {
                        hasAllRepresentatives = false;
                        break;
                    }

                    loopVerts.Add(vi);
                    loopPositions.Add(outputVerts[vi]);
                }

                if (!hasAllRepresentatives || loopVerts.Count < 3)
                {
                    continue;
                }
                Vector3 surroundingNormal = Vector3.zero;
                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    Vector3Int aKey = orderedKeys[i];
                    Vector3Int bKey = orderedKeys[(i + 1) % orderedKeys.Count];
                    (Vector3Int, Vector3Int) edgeKey = MakeEdgeKey(aKey, bKey);

                    if (!edgeOwnerTriangle.TryGetValue(edgeKey, out int ownerTri))
                    {
                        continue;
                    }

                    int baseIndex = ownerTri * 3;
                    int i0 = tris[baseIndex];
                    int i1 = tris[baseIndex + 1];
                    int i2 = tris[baseIndex + 2];
                    Vector3 faceNormal = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                    if (faceNormal.sqrMagnitude > 0.0000001f)
                    {
                        surroundingNormal += faceNormal.normalized;
                    }
                }
                Vector3 polygonNormal = Vector3.zero;
                for (int i = 0; i < loopPositions.Count; i++)
                {
                    Vector3 p = loopPositions[i];
                    Vector3 q = loopPositions[(i + 1) % loopPositions.Count];
                    polygonNormal.x += (p.y - q.y) * (p.z + q.z);
                    polygonNormal.y += (p.z - q.z) * (p.x + q.x);
                    polygonNormal.z += (p.x - q.x) * (p.y + q.y);
                }

                if (polygonNormal.sqrMagnitude < 0.0000001f)
                {
                    polygonNormal = surroundingNormal;
                }

                if (polygonNormal.sqrMagnitude < 0.0000001f)
                {
                    continue;
                }

                polygonNormal.Normalize();
                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    Vector3Int aKey = orderedKeys[i], bKey = orderedKeys[(i + 1) % orderedKeys.Count];
                    if (!edgeOwnerTriangle.TryGetValue(MakeEdgeKey(aKey, bKey), out int windingOwner))
                    {
                        continue;
                    }

                    for (int e = 0; e < 3; e++)
                    {
                        int offset = windingOwner * 3;
                        if (PositionKey(verts[tris[offset + e]]) == aKey &&
                            PositionKey(verts[tris[offset + ((e + 1) % 3)]]) == bKey)
                        {
                            polygonNormal = -polygonNormal;
                            break;
                        }
                    }
                    break;
                }
                if (!TryProjectHoleRim(loopPositions, ref polygonNormal,
                        out List<Vector2> projected, out float projectionScale))
                {
                    Debug.LogWarning(
                        $"[Vertex3DTerrain] Fill Hole could not find a non-overlapping projection of the boundary loop on '{targetObj.name}' after trying alternate directions.",
                        targetObj);
                    continue;
                }
                double crossEps = Math.Max(1e-14, (double)projectionScale * projectionScale * 1e-12);
                float pointEps = Mathf.Max(0.0000001f, projectionScale * 0.0000001f);

                double signedArea = 0.0;
                for (int i = 0; i < projected.Count; i++)
                {
                    Vector2 a = projected[i];
                    Vector2 b = projected[(i + 1) % projected.Count];
                    signedArea += ((double)a.x * b.y) - ((double)b.x * a.y);
                }

                if (Math.Abs(signedArea) <= crossEps)
                {
                    Debug.LogWarning(
                        $"[Vertex3DTerrain] Fill Hole skipped a boundary loop on '{targetObj.name}' because its projected area collapsed.",
                        targetObj);
                    continue;
                }

                bool ccw = signedArea > 0f;
                List<int> polygon = new(projected.Count);
                for (int i = 0; i < projected.Count; i++)
                {
                    polygon.Add(i);
                }

                bool PointOnSegment2D(Vector2 p, Vector2 a, Vector2 b, float eps)
                {
                    return Math.Abs(Cross2D(a, b, p)) <= eps * projectionScale && p.x >= Mathf.Min(a.x, b.x) - eps &&
                           p.x <= Mathf.Max(a.x, b.x) + eps &&
                           p.y >= Mathf.Min(a.y, b.y) - eps &&
                           p.y <= Mathf.Max(a.y, b.y) + eps;
                }

                bool PointInsideOrOnTriangle2D(
                    Vector2 p,
                    Vector2 a,
                    Vector2 b,
                    Vector2 c,
                    bool windingCcw)
                {
                    double c0 = Cross2D(a, b, p);
                    double c1 = Cross2D(b, c, p);
                    double c2 = Cross2D(c, a, p);
                    return windingCcw
                        ? c0 >= -crossEps && c1 >= -crossEps && c2 >= -crossEps
                        : c0 <= crossEps && c1 <= crossEps && c2 <= crossEps;
                }

                bool SegmentsIntersect2D(
                    Vector2 a,
                    Vector2 b,
                    Vector2 c,
                    Vector2 d)
                {
                    double o1 = Cross2D(a, b, c);
                    double o2 = Cross2D(a, b, d);
                    double o3 = Cross2D(c, d, a);
                    double o4 = Cross2D(c, d, b);

                    bool proper =
                        ((o1 > crossEps && o2 < -crossEps) || (o1 < -crossEps && o2 > crossEps)) &&
                        ((o3 > crossEps && o4 < -crossEps) || (o3 < -crossEps && o4 > crossEps));
                    if (proper)
                    {
                        return true;
                    }

                    return Math.Abs(o1) <= crossEps && PointOnSegment2D(c, a, b, pointEps) || (Math.Abs(o2) <= crossEps && PointOnSegment2D(d, a, b, pointEps)) || (Math.Abs(o3) <= crossEps && PointOnSegment2D(a, c, d, pointEps)) || (Math.Abs(o4) <= crossEps && PointOnSegment2D(b, c, d, pointEps));
                }

                bool PointInsidePolygon2D(Vector2 p, List<int> poly)
                {
                    bool inside = false;
                    for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                    {
                        Vector2 a = projected[poly[j]];
                        Vector2 b = projected[poly[i]];

                        if (PointOnSegment2D(p, a, b, pointEps))
                        {
                            return true;
                        }

                        bool crosses = (a.y > p.y) != (b.y > p.y);
                        if (!crosses)
                        {
                            continue;
                        }

                        float denom = b.y - a.y;
                        if (Mathf.Abs(denom) <= pointEps)
                        {
                            continue;
                        }

                        float xAtY = a.x + ((p.y - a.y) * (b.x - a.x) / denom);
                        if (p.x < xAtY)
                        {
                            inside = !inside;
                        }
                    }
                    return inside;
                }

                bool DiagonalIsClear(int aIndex, int bIndex, List<int> poly)
                {
                    Vector2 a = projected[aIndex];
                    Vector2 b = projected[bIndex];

                    for (int i = 0; i < poly.Count; i++)
                    {
                        int e0 = poly[i];
                        int e1 = poly[(i + 1) % poly.Count];

                        if (e0 == aIndex || e1 == aIndex || e0 == bIndex || e1 == bIndex)
                        {
                            continue;
                        }

                        if (SegmentsIntersect2D(a, b, projected[e0], projected[e1]))
                        {
                            return false;
                        }
                    }

                    return PointInsidePolygon2D((a + b) * 0.5f, poly);
                }
                bool simpleProjection = true;
                for (int i = 0; i < projected.Count && simpleProjection; i++)
                {
                    int nextI = (i + 1) % projected.Count;
                    for (int j = i + 1; j < projected.Count; j++)
                    {
                        int nextJ = (j + 1) % projected.Count;
                        if (nextI == j || nextJ == i)
                        {
                            continue;
                        }
                        if (SegmentsIntersect2D(projected[i], projected[nextI], projected[j], projected[nextJ]))
                        {
                            simpleProjection = false;
                            break;
                        }
                    }
                }
                if (!simpleProjection)
                {
                    Debug.LogWarning(
                        $"[Vertex3DTerrain] Fill Hole skipped a boundary loop on '{targetObj.name}' because its projected rim crosses or overlaps itself.",
                        targetObj);
                    continue;
                }

                List<(int a, int b, int c)> capTriangles = new();

                bool TryQualityPreservingFastEarClip(
                    out List<(int a, int b, int c)> result)
                {
                    int count = projected.Count;
                    result = new List<(int a, int b, int c)>(
                        Mathf.Max(0, count - 2));

                    if (count < 3)
                    {
                        return false;
                    }
                    Vector2 gridMin = new(float.MaxValue, float.MaxValue);
                    Vector2 gridMax = new(float.MinValue, float.MinValue);

                    for (int i = 0; i < count; i++)
                    {
                        Vector2 p = projected[i];
                        gridMin.x = Mathf.Min(gridMin.x, p.x);
                        gridMin.y = Mathf.Min(gridMin.y, p.y);
                        gridMax.x = Mathf.Max(gridMax.x, p.x);
                        gridMax.y = Mathf.Max(gridMax.y, p.y);
                    }

                    int gridResolution = Mathf.Clamp(
                        Mathf.CeilToInt(Mathf.Sqrt(count)),
                        16,
                        128);

                    float spanX = Mathf.Max(
                        pointEps * 4f,
                        gridMax.x - gridMin.x);

                    float spanY = Mathf.Max(
                        pointEps * 4f,
                        gridMax.y - gridMin.y);

                    float cellSizeX = spanX / gridResolution;
                    float cellSizeY = spanY / gridResolution;

                    int CellX(float x)
                    {
                        return Mathf.Clamp(
                            Mathf.FloorToInt(
                                (x - gridMin.x) /
                                Mathf.Max(cellSizeX, pointEps)),
                            0,
                            gridResolution - 1);
                    }

                    int CellY(float y)
                    {
                        return Mathf.Clamp(
                            Mathf.FloorToInt(
                                (y - gridMin.y) /
                                Mathf.Max(cellSizeY, pointEps)),
                            0,
                            gridResolution - 1);
                    }

                    int CellKey(int x, int y)
                    {
                        return x + (y * gridResolution);
                    }

                    Dictionary<int, List<int>> pointGrid = new();
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 p = projected[i];
                        int key = CellKey(
                            CellX(p.x),
                            CellY(p.y));

                        if (!pointGrid.TryGetValue(
                                key,
                                out List<int> bucket))
                        {
                            bucket = new List<int>(4);
                            pointGrid[key] = bucket;
                        }

                        bucket.Add(i);
                    }

                    bool[] active = new bool[count];
                    for (int i = 0; i < count; i++)
                    {
                        active[i] = true;
                    }

                    bool ContainsOtherActivePoint(
                        int prevPoly,
                        int currPoly,
                        int nextPoly)
                    {
                        Vector2 a = projected[prevPoly];
                        Vector2 b = projected[currPoly];
                        Vector2 c = projected[nextPoly];

                        float minX = Mathf.Min(
                            a.x,
                            Mathf.Min(b.x, c.x)) - pointEps;

                        float maxX = Mathf.Max(
                            a.x,
                            Mathf.Max(b.x, c.x)) + pointEps;

                        float minY = Mathf.Min(
                            a.y,
                            Mathf.Min(b.y, c.y)) - pointEps;

                        float maxY = Mathf.Max(
                            a.y,
                            Mathf.Max(b.y, c.y)) + pointEps;

                        int minCellX = CellX(minX);
                        int maxCellX = CellX(maxX);
                        int minCellY = CellY(minY);
                        int maxCellY = CellY(maxY);

                        for (int gy = minCellY;
                             gy <= maxCellY;
                             gy++)
                        {
                            for (int gx = minCellX;
                                 gx <= maxCellX;
                                 gx++)
                            {
                                if (!pointGrid.TryGetValue(
                                        CellKey(gx, gy),
                                        out List<int> bucket))
                                {
                                    continue;
                                }

                                for (int k = 0;
                                     k < bucket.Count;
                                     k++)
                                {
                                    int candidate = bucket[k];

                                    if (!active[candidate] ||
                                        candidate == prevPoly ||
                                        candidate == currPoly ||
                                        candidate == nextPoly)
                                    {
                                        continue;
                                    }

                                    if (PointInsideOrOnTriangle2D(
                                            projected[candidate],
                                            a,
                                            b,
                                            c,
                                            ccw))
                                    {
                                        return true;
                                    }
                                }
                            }
                        }

                        return false;
                    }

                    polygon.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        polygon.Add(i);
                    }

                    int earGuard =
                        Mathf.Max(
                            64,
                            polygon.Count * polygon.Count * 2);

                    while (polygon.Count > 3 &&
                           earGuard-- > 0)
                    {
                        int bestEarListIndex = -1;
                        int bestPrevPoly = -1;
                        int bestCurrPoly = -1;
                        int bestNextPoly = -1;
                        float bestDiagonalSqr = float.MaxValue;

                        for (int pIndex = 0;
                             pIndex < polygon.Count;
                             pIndex++)
                        {
                            int prevPoly =
                                polygon[
                                    (pIndex - 1 + polygon.Count) %
                                    polygon.Count];

                            int currPoly = polygon[pIndex];

                            int nextPoly =
                                polygon[
                                    (pIndex + 1) %
                                    polygon.Count];

                            double cornerCross = Cross2D(
                                projected[prevPoly],
                                projected[currPoly],
                                projected[nextPoly]);

                            if ((ccw &&
                                 cornerCross <= crossEps) ||
                                (!ccw &&
                                 cornerCross >= -crossEps))
                            {
                                continue;
                            }

                            if (ContainsOtherActivePoint(
                                    prevPoly,
                                    currPoly,
                                    nextPoly))
                            {
                                continue;
                            }

                            float diagonalSqr =
                                (projected[nextPoly] -
                                 projected[prevPoly])
                                .sqrMagnitude;
                            if (diagonalSqr >= bestDiagonalSqr)
                            {
                                continue;
                            }

                            if (!DiagonalIsClear(
                                    prevPoly,
                                    nextPoly,
                                    polygon))
                            {
                                continue;
                            }

                            bestDiagonalSqr =
                                diagonalSqr;

                            bestEarListIndex = pIndex;
                            bestPrevPoly = prevPoly;
                            bestCurrPoly = currPoly;
                            bestNextPoly = nextPoly;
                        }

                        if (bestEarListIndex < 0)
                        {
                            return false;
                        }

                        result.Add((
                            bestPrevPoly,
                            bestCurrPoly,
                            bestNextPoly));

                        active[bestCurrPoly] = false;
                        polygon.RemoveAt(bestEarListIndex);
                    }

                    if (polygon.Count != 3)
                    {
                        return false;
                    }

                    double finalCross = Cross2D(
                        projected[polygon[0]],
                        projected[polygon[1]],
                        projected[polygon[2]]);

                    if (ccw
                        ? finalCross <= crossEps
                        : finalCross >= -crossEps)
                    {
                        return false;
                    }

                    result.Add((
                        polygon[0],
                        polygon[1],
                        polygon[2]));

                    return result.Count == count - 2;
                }

                bool usedFastQualityClip =
                    projected.Count >= 128 &&
                    TryQualityPreservingFastEarClip(
                        out capTriangles);

                if (!usedFastQualityClip)
                {
                    capTriangles.Clear();
                    polygon.Clear();
                    for (int i = 0; i < projected.Count; i++)
                    {
                        polygon.Add(i);
                    }

                    int earGuard =
                        Mathf.Max(
                            64,
                            polygon.Count * polygon.Count * 2);

                    while (polygon.Count > 3 &&
                           earGuard-- > 0)
                    {
                        int bestEarListIndex = -1;
                        int bestPrevPoly = -1;
                        int bestCurrPoly = -1;
                        int bestNextPoly = -1;
                        float bestDiagonalSqr = float.MaxValue;

                        for (int pIndex = 0;
                             pIndex < polygon.Count;
                             pIndex++)
                        {
                            int prevPoly =
                                polygon[
                                    (pIndex - 1 + polygon.Count) %
                                    polygon.Count];

                            int currPoly = polygon[pIndex];

                            int nextPoly =
                                polygon[
                                    (pIndex + 1) %
                                    polygon.Count];

                            double cornerCross = Cross2D(
                                projected[prevPoly],
                                projected[currPoly],
                                projected[nextPoly]);

                            if ((ccw &&
                                 cornerCross <= crossEps) ||
                                (!ccw &&
                                 cornerCross >= -crossEps))
                            {
                                continue;
                            }

                            if (!DiagonalIsClear(
                                    prevPoly,
                                    nextPoly,
                                    polygon))
                            {
                                continue;
                            }

                            bool containsOtherPoint = false;

                            for (int testIndex = 0;
                                 testIndex < polygon.Count;
                                 testIndex++)
                            {
                                int candidate =
                                    polygon[testIndex];

                                if (candidate == prevPoly ||
                                    candidate == currPoly ||
                                    candidate == nextPoly)
                                {
                                    continue;
                                }

                                if (PointInsideOrOnTriangle2D(
                                        projected[candidate],
                                        projected[prevPoly],
                                        projected[currPoly],
                                        projected[nextPoly],
                                        ccw))
                                {
                                    containsOtherPoint = true;
                                    break;
                                }
                            }

                            if (containsOtherPoint)
                            {
                                continue;
                            }

                            float diagonalSqr =
                                (projected[nextPoly] -
                                 projected[prevPoly])
                                .sqrMagnitude;

                            if (diagonalSqr < bestDiagonalSqr)
                            {
                                bestDiagonalSqr =
                                    diagonalSqr;

                                bestEarListIndex = pIndex;
                                bestPrevPoly = prevPoly;
                                bestCurrPoly = currPoly;
                                bestNextPoly = nextPoly;
                            }
                        }

                        if (bestEarListIndex < 0)
                        {
                            break;
                        }

                        capTriangles.Add((
                            bestPrevPoly,
                            bestCurrPoly,
                            bestNextPoly));

                        polygon.RemoveAt(bestEarListIndex);
                    }

                    if (polygon.Count == 3 &&
                        (ccw
                            ? Cross2D(
                                projected[polygon[0]],
                                projected[polygon[1]],
                                projected[polygon[2]]) > crossEps
                            : Cross2D(
                                projected[polygon[0]],
                                projected[polygon[1]],
                                projected[polygon[2]]) < -crossEps))
                    {
                        capTriangles.Add((
                            polygon[0],
                            polygon[1],
                            polygon[2]));
                    }
                }

                if (capTriangles.Count != loopVerts.Count - 2)
                {
                    Debug.LogWarning(
                        $"[Vertex3DTerrain] Fill Hole skipped a boundary loop on '{targetObj.name}' because the loop is non-simple or too non-planar to triangulate safely ({capTriangles.Count}/{loopVerts.Count - 2} triangles).",
                        targetObj);
                    continue;
                }
                List<(int a, int b, int c)> refinedTriangles = new(capTriangles.Count);

                (int a, int b, int c) FaceForward(int a, int b, int c)
                {
                    Vector3 n = Vector3.Cross(
                        outputVerts[b] - outputVerts[a],
                        outputVerts[c] - outputVerts[a]);
                    if (Vector3.Dot(n, polygonNormal) < 0f)
                    {
                        (b, c) = (c, b);
                    }
                    return (a, b, c);
                }

                for (int i = 0; i < capTriangles.Count; i++)
                {
                    (int pa, int pb, int pc) = capTriangles[i];
                    refinedTriangles.Add(FaceForward(
                        loopVerts[pa],
                        loopVerts[pb],
                        loopVerts[pc]));
                }
                HashSet<long> fixedBoundaryEdges = new();
                Dictionary<int, float> desiredSpacing =
                    new(loopVerts.Count * 2);

                for (int i = 0; i < loopVerts.Count; i++)
                {
                    int prev = loopVerts[(i - 1 + loopVerts.Count) % loopVerts.Count];
                    int cur = loopVerts[i];
                    int next = loopVerts[(i + 1) % loopVerts.Count];

                    _ = fixedBoundaryEdges.Add(
                        DPT_TileSeamLedger.PackEdgeKey(cur, next));

                    float prevLen = Vector3.Distance(
                        outputVerts[prev],
                        outputVerts[cur]);
                    float nextLen = Vector3.Distance(
                        outputVerts[cur],
                        outputVerts[next]);
                    desiredSpacing[cur] = Mathf.Max(
                        0.001f,
                        (prevLen + nextLen) * 0.5f);
                }
                const float adaptiveEdgeMultiplier = 1.85f;
                const float inwardSpacingGrowth = 1.08f;
                const int maxAdaptivePasses = 32;
                int maxAdaptiveSplits = Mathf.Min(
                    4096,
                    Mathf.Max(64, loopVerts.Count * 6));

                int adaptiveSplitCount = 0;
                int adaptivePass = 0;

                while (adaptiveSplitCount < maxAdaptiveSplits &&
                       adaptivePass++ < maxAdaptivePasses)
                {
                    Dictionary<long, List<int>> edgeToTriangles = new();
                    Dictionary<long, (int a, int b)> edgeVertices = new();

                    void RegisterAdaptiveEdge(int a, int b, int triIndex)
                    {
                        long key = DPT_TileSeamLedger.PackEdgeKey(a, b);
                        if (!edgeToTriangles.TryGetValue(
                                key,
                                out List<int> owners))
                        {
                            owners = new List<int>(2);
                            edgeToTriangles[key] = owners;
                            edgeVertices[key] = (a, b);
                        }

                        owners.Add(triIndex);
                    }

                    for (int i = 0; i < refinedTriangles.Count; i++)
                    {
                        (int a, int b, int c) = refinedTriangles[i];
                        RegisterAdaptiveEdge(a, b, i);
                        RegisterAdaptiveEdge(b, c, i);
                        RegisterAdaptiveEdge(c, a, i);
                    }

                    List<(long key, int a, int b, float ratio)> candidates = new();

                    foreach (KeyValuePair<long, List<int>> pair in edgeToTriangles)
                    {
                        if (fixedBoundaryEdges.Contains(pair.Key) ||
                            pair.Value.Count != 2)
                        {
                            continue;
                        }

                        (int a, int b) = edgeVertices[pair.Key];
                        if (!desiredSpacing.TryGetValue(a, out float spacingA) ||
                            !desiredSpacing.TryGetValue(b, out float spacingB))
                        {
                            continue;
                        }
                        float finerSpacing = Mathf.Min(spacingA, spacingB);
                        float coarserSpacing = Mathf.Max(spacingA, spacingB);
                        float localSpacing = Mathf.Lerp(
                            finerSpacing,
                            coarserSpacing,
                            0.35f);

                        float allowedLength = Mathf.Max(
                            0.001f,
                            localSpacing * adaptiveEdgeMultiplier);

                        float length = Vector3.Distance(
                            outputVerts[a],
                            outputVerts[b]);

                        if (length > allowedLength)
                        {
                            candidates.Add((
                                pair.Key,
                                a,
                                b,
                                length / allowedLength));
                        }
                    }

                    if (candidates.Count == 0)
                    {
                        break;
                    }

                    candidates.Sort(
                        (lhs, rhs) => rhs.ratio.CompareTo(lhs.ratio));

                    bool[] claimedTriangles =
                        new bool[refinedTriangles.Count];

                    Dictionary<
                        int,
                        (int edgeA, int edgeB, int midpoint)>
                        splitByTriangle = new();

                    int selectedThisPass = 0;

                    for (int i = 0;
                         i < candidates.Count &&
                         adaptiveSplitCount < maxAdaptiveSplits;
                         i++)
                    {
                        (long key, int a, int b, float ratio) = candidates[i];
                        List<int> owners = edgeToTriangles[key];
                        int t0 = owners[0];
                        int t1 = owners[1];

                        if (claimedTriangles[t0] || claimedTriangles[t1])
                        {
                            continue;
                        }

                        int midpoint = AddInteriorMidpoint(
                            a,
                            b);

                        float parentSpacing = Mathf.Max(
                            desiredSpacing[a],
                            desiredSpacing[b]);

                        desiredSpacing[midpoint] = Mathf.Max(
                            0.001f,
                            parentSpacing * inwardSpacingGrowth);

                        splitByTriangle[t0] =
                            (a, b, midpoint);
                        splitByTriangle[t1] =
                            (a, b, midpoint);

                        claimedTriangles[t0] = true;
                        claimedTriangles[t1] = true;
                        adaptiveSplitCount++;
                        selectedThisPass++;
                    }

                    if (selectedThisPass == 0)
                    {
                        break;
                    }

                    bool TryGetThirdVertex(
                        (int a, int b, int c) tri,
                        int edgeA,
                        int edgeB,
                        out int third)
                    {
                        third = -1;

                        bool hasA =
                            tri.a == edgeA ||
                            tri.b == edgeA ||
                            tri.c == edgeA;

                        bool hasB =
                            tri.a == edgeB ||
                            tri.b == edgeB ||
                            tri.c == edgeB;

                        if (!hasA || !hasB)
                        {
                            return false;
                        }

                        third = tri.a != edgeA && tri.a != edgeB ? tri.a : tri.b != edgeA && tri.b != edgeB ? tri.b : tri.c;

                        return third >= 0;
                    }

                    List<(int a, int b, int c)> nextTriangles =
                        new(
                            refinedTriangles.Count +
                            (selectedThisPass * 2));

                    for (int i = 0; i < refinedTriangles.Count; i++)
                    {
                        (int a, int b, int c) tri = refinedTriangles[i];

                        if (!splitByTriangle.TryGetValue(
                                i,
                                out (int edgeA, int edgeB, int midpoint) split))
                        {
                            nextTriangles.Add(tri);
                            continue;
                        }

                        if (!TryGetThirdVertex(
                                tri,
                                split.edgeA,
                                split.edgeB,
                                out int third))
                        {
                            nextTriangles.Add(tri);
                            continue;
                        }

                        nextTriangles.Add(
                            FaceForward(
                                split.edgeA,
                                split.midpoint,
                                third));

                        nextTriangles.Add(
                            FaceForward(
                                split.midpoint,
                                split.edgeB,
                                third));
                    }

                    refinedTriangles = nextTriangles;
                }

                float TriangleQuality(int a, int b, int c)
                {
                    Vector3 ab = outputVerts[b] - outputVerts[a];
                    Vector3 bc = outputVerts[c] - outputVerts[b];
                    Vector3 ca = outputVerts[a] - outputVerts[c];
                    float area2 = Vector3.Cross(ab, outputVerts[c] - outputVerts[a]).magnitude;
                    float denom = ab.sqrMagnitude + bc.sqrMagnitude + ca.sqrMagnitude;
                    return denom > 0.0000001f
                        ? 2f * Mathf.Sqrt(3f) * area2 / denom
                        : 0f;
                }

                float SignedCapTurn(int a, int b, int c)
                {
                    return Vector3.Dot(
                        Vector3.Cross(
                            outputVerts[b] - outputVerts[a],
                            outputVerts[c] - outputVerts[a]),
                        polygonNormal);
                }
                int maxQualityFlips =
                    refinedTriangles.Count > 8192
                        ? 256
                        : refinedTriangles.Count > 4096
                            ? 512
                            : refinedTriangles.Count > 2048
                                ? 1024
                                : 2048;

                int flipCount = 0;

                while (flipCount < maxQualityFlips)
                {
                    Dictionary<long, List<int>> edgeOwners = new();
                    Dictionary<long, (int a, int b)> edgeEnds = new();

                    void RegisterQualityEdge(int a, int b, int triIndex)
                    {
                        long key = DPT_TileSeamLedger.PackEdgeKey(a, b);
                        if (!edgeOwners.TryGetValue(key, out List<int> owners))
                        {
                            owners = new List<int>(2);
                            edgeOwners[key] = owners;
                            edgeEnds[key] = (a, b);
                        }
                        owners.Add(triIndex);
                    }

                    for (int i = 0; i < refinedTriangles.Count; i++)
                    {
                        (int a, int b, int c) = refinedTriangles[i];
                        RegisterQualityEdge(a, b, i);
                        RegisterQualityEdge(b, c, i);
                        RegisterQualityEdge(c, a, i);
                    }
                    Dictionary<int, int> internalDegree = new();
                    foreach (KeyValuePair<long, List<int>> degreePair in edgeOwners)
                    {
                        if (fixedBoundaryEdges.Contains(degreePair.Key) ||
                            degreePair.Value.Count != 2)
                        {
                            continue;
                        }

                        (int da, int db) = edgeEnds[degreePair.Key];
                        _ = internalDegree.TryGetValue(da, out int degreeA);
                        _ = internalDegree.TryGetValue(db, out int degreeB);
                        internalDegree[da] = degreeA + 1;
                        internalDegree[db] = degreeB + 1;
                    }

                    const float minimumQualityImprovement = 0.0005f;
                    const float maximumQualitySacrificeForFanReduction = 0.03f;
                    const float fanBalanceWeight = 0.015f;
                    float bestScore = 0f;
                    float bestQualityImprovement = float.MinValue;
                    float bestDiagonalGain = float.MinValue;
                    int bestT0 = -1;
                    int bestT1 = -1;
                    int bestA = -1;
                    int bestB = -1;
                    int bestC = -1;
                    int bestD = -1;

                    foreach (KeyValuePair<long, List<int>> pair in edgeOwners)
                    {
                        if (fixedBoundaryEdges.Contains(pair.Key) || pair.Value.Count != 2)
                        {
                            continue;
                        }

                        int t0 = pair.Value[0];
                        int t1 = pair.Value[1];
                        (int a, int b) = edgeEnds[pair.Key];
                        (int a, int b, int c) tri0 = refinedTriangles[t0];
                        (int a, int b, int c) tri1 = refinedTriangles[t1];

                        int c =
                            tri0.a != a && tri0.a != b ? tri0.a :
                            tri0.b != a && tri0.b != b ? tri0.b : tri0.c;
                        int d =
                            tri1.a != a && tri1.a != b ? tri1.a :
                            tri1.b != a && tri1.b != b ? tri1.b : tri1.c;

                        if (c == d)
                        {
                            continue;
                        }

                        long replacementEdge = DPT_TileSeamLedger.PackEdgeKey(c, d);
                        if (edgeOwners.ContainsKey(replacementEdge))
                        {
                            continue;
                        }
                        float s0 = SignedCapTurn(a, b, c);
                        float s1 = SignedCapTurn(a, b, d);
                        float s2 = SignedCapTurn(c, d, a);
                        float s3 = SignedCapTurn(c, d, b);
                        const float turnEps = 0.000001f;
                        if ((s0 * s1) >= -turnEps || (s2 * s3) >= -turnEps)
                        {
                            continue;
                        }

                        float oldDiagonalLengthSqr =
                            (outputVerts[a] - outputVerts[b]).sqrMagnitude;
                        float replacementLengthSqr =
                            (outputVerts[c] - outputVerts[d]).sqrMagnitude;

                        float oldQuality = Mathf.Min(
                            TriangleQuality(a, b, c),
                            TriangleQuality(a, b, d));
                        float newQuality = Mathf.Min(
                            TriangleQuality(c, d, a),
                            TriangleQuality(c, d, b));
                        float qualityImprovement = newQuality - oldQuality;
                        float diagonalGain =
                            oldDiagonalLengthSqr - replacementLengthSqr;

                        _ = internalDegree.TryGetValue(a, out int degreeA);
                        _ = internalDegree.TryGetValue(b, out int degreeB);
                        _ = internalDegree.TryGetValue(c, out int degreeC);
                        _ = internalDegree.TryGetValue(d, out int degreeD);
                        float oldFanPenalty =
                            (degreeA * degreeA) +
                            (degreeB * degreeB) +
                            (degreeC * degreeC) +
                            (degreeD * degreeD);

                        int newDegreeA = Mathf.Max(0, degreeA - 1);
                        int newDegreeB = Mathf.Max(0, degreeB - 1);
                        int newDegreeC = degreeC + 1;
                        int newDegreeD = degreeD + 1;

                        float newFanPenalty =
                            (newDegreeA * newDegreeA) +
                            (newDegreeB * newDegreeB) +
                            (newDegreeC * newDegreeC) +
                            (newDegreeD * newDegreeD);

                        float fanImprovement = oldFanPenalty - newFanPenalty;

                        bool improvesShape =
                            qualityImprovement >= minimumQualityImprovement;

                        bool reducesFanWithoutBadTriangles =
                            fanImprovement > 0f &&
                            newQuality >= oldQuality - maximumQualitySacrificeForFanReduction &&
                            newQuality > 0.02f;

                        if (!improvesShape && !reducesFanWithoutBadTriangles)
                        {
                            continue;
                        }

                        float score =
                            qualityImprovement +
                            (fanImprovement * fanBalanceWeight);

                        bool betterScore = score > bestScore + 0.000001f;
                        bool equalScoreBetterQuality =
                            Mathf.Abs(score - bestScore) <= 0.000001f &&
                            qualityImprovement > bestQualityImprovement + 0.000001f;
                        bool equalScoreAndQualityButShorter =
                            Mathf.Abs(score - bestScore) <= 0.000001f &&
                            Mathf.Abs(qualityImprovement - bestQualityImprovement) <= 0.000001f &&
                            diagonalGain > bestDiagonalGain;

                        if (betterScore ||
                            equalScoreBetterQuality ||
                            equalScoreAndQualityButShorter)
                        {
                            bestScore = score;
                            bestQualityImprovement = qualityImprovement;
                            bestDiagonalGain = diagonalGain;
                            bestT0 = t0;
                            bestT1 = t1;
                            bestA = a;
                            bestB = b;
                            bestC = c;
                            bestD = d;
                        }
                    }

                    if (bestT0 < 0 || bestT1 < 0)
                    {
                        break;
                    }

                    refinedTriangles[bestT0] = FaceForward(bestC, bestD, bestA);
                    refinedTriangles[bestT1] = FaceForward(bestD, bestC, bestB);
                    flipCount++;
                }

                int firstNewTri = newTris.Count / 3;
                for (int i = 0; i < refinedTriangles.Count; i++)
                {
                    (int a, int b, int c) = refinedTriangles[i];
                    newTris.Add(a);
                    newTris.Add(b);
                    newTris.Add(c);
                    _ = addedTriangles.Add(firstNewTri + i);
                }
                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    if (allVerticesAtKey.TryGetValue(orderedKeys[i], out List<int> samePosition))
                    {
                        for (int v = 0; v < samePosition.Count; v++)
                        {
                            _ = filledBoundaryVerts.Add(samePosition[v]);
                        }
                    }
                }

                filledLoopCount++;
            }

            if (filledLoopCount == 0 || addedTriangles.Count == 0)
            {
                filledBoundaryVerts.Clear();
                addedTriangles.Clear();
                return addedTriangles;
            }
            int CopyCapCorner(int source)
            {
                int copy = outputVerts.Count;
                outputVerts.Add(outputVerts[source]);
                outputColors.Add(outputColors[source]);
                outputUV0.Add(outputUV0[source]);
                outputUV2.Add(outputUV2[source]);
                if (preserveUV3)
                {
                    outputUV3.Add(outputUV3[source]);
                }
                return copy;
            }

            foreach (int triangle in addedTriangles)
            {
                int offset = triangle * 3;
                int i0 = CopyCapCorner(newTris[offset]);
                int i1 = CopyCapCorner(newTris[offset + 1]);
                int i2 = CopyCapCorner(newTris[offset + 2]);
                newTris[offset] = i0;
                newTris[offset + 1] = i1;
                newTris[offset + 2] = i2;
                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                    i0, i1, i2, outputColors, outputUV2, null);
            }

            if (outputVerts.Count > 65535)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(outputVerts);
            mesh.colors32 = outputColors.ToArray();
            mesh.uv = outputUV0.ToArray();
            mesh.SetUVs(2, outputUV2);
            if (preserveUV3)
            {
                mesh.SetUVs(3, outputUV3);
            }
            else
            {
                mesh.SetUVs(3, (List<Vector4>)null);
            }
            mesh.triangles = newTris.ToArray();
            EditorUtility.SetDirty(mesh);
            return addedTriangles;
        }

        public static void DeleteMaskedFaces(GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, bool isSmooth = false)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return;
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Delete Masked Faces", targetObj);
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, targetObj.transform);
            triangleIndices = DPT_EditingMaskUtility.ConstrainFaces(mesh, triangleIndices);
            int[] tris = mesh.triangles;
            List<int> remainingTris = new(tris.Length);
            var parents = new List<int>();

            int triCount = tris.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                if (!triangleIndices.Contains(t))
                {
                    parents.Add(t);
                    remainingTris.Add(tris[t * 3]);
                    remainingTris.Add(tris[(t * 3) + 1]);
                    remainingTris.Add(tris[(t * 3) + 2]);
                }
            }

            mesh.triangles = remainingTris.ToArray();
            DPT_EditingMaskUtility.Remap(mesh, parents.ToArray());
            FinalizeMeshTopology(mesh, targetObj.transform, isSmooth);
            triangleIndices.Clear();
        }

        public static void SubdivideMaskedFaces(GameObject targetObj, Mesh mesh, HashSet<int> triangleIndices, bool isSmooth = false)
        {
            if (mesh == null || triangleIndices == null || triangleIndices.Count == 0)
            {
                return;
            }

            DPT_UndoUtility.RecordTileUndo(mesh, "Subdivide Mask Selection", targetObj);
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, targetObj.transform);
            if (DPT_EditingMaskUtility.Active)
            {
                var selected = DPT_EditingMaskUtility.ConstrainFaces(mesh, triangleIndices);
                if (DPT_SurfaceMathUtility.SubdivideEditingMaskFaces(mesh, selected, isSmooth))
                    FinalizeMeshTopology(mesh, targetObj.transform, isSmooth);
                triangleIndices.Clear();
                return;
            }
            List<Vector3> verts = new(mesh.vertices);
            List<Color32> colors = new(mesh.colors32);
            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            int[] tris = mesh.triangles;

            Dictionary<(int, int), int> midpoints = new();
            int GetMidpoint(int a, int b)
            {
                (int, int) key = a < b ? (a, b) : (b, a);
                if (midpoints.TryGetValue(key, out int mid))
                {
                    return mid;
                }

                int idx = verts.Count;
                verts.Add((verts[a] + verts[b]) * 0.5f);
                colors.Add(Color32.Lerp(colors[a], colors[b], 0.5f));
                uv2.Add(Vector4.Lerp(uv2[a], uv2[b], 0.5f));

                midpoints[key] = idx;
                return idx;
            }

            List<int> newTris = new();
            var parents = new List<int>();
            int triCount = tris.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                int i0 = tris[t * 3];
                int i1 = tris[(t * 3) + 1];
                int i2 = tris[(t * 3) + 2];

                if (triangleIndices.Contains(t))
                {
                    for (int child = 0; child < 4; child++) parents.Add(t);
                    int m01 = GetMidpoint(i0, i1);
                    int m12 = GetMidpoint(i1, i2);
                    int m20 = GetMidpoint(i2, i0);

                    newTris.Add(i0); newTris.Add(m01); newTris.Add(m20);
                    newTris.Add(m01); newTris.Add(i1); newTris.Add(m12);
                    newTris.Add(m20); newTris.Add(m12); newTris.Add(i2);
                    newTris.Add(m01); newTris.Add(m12); newTris.Add(m20);
                }
                else
                {
                    parents.Add(t);
                    newTris.Add(i0); newTris.Add(i1); newTris.Add(i2);
                }
            }

            mesh.SetVertices(verts);
            mesh.colors32 = colors.ToArray();
            mesh.SetUVs(2, uv2);
            mesh.triangles = newTris.ToArray();
            DPT_EditingMaskUtility.Remap(mesh, parents.ToArray());

            FinalizeMeshTopology(mesh, targetObj.transform, isSmooth);
            triangleIndices.Clear();
        }
        private static void ApplySeamAndBoundaryConstraints(
                     ref Vector3 targetPos,
                     int myTile,
                     List<(int tileIdx, int vertIdx)> groupEntries,
                     float[] tileHalfW,
                     float[] tileHalfL,
                     bool[,] tileHasNeighbor,
                     HashSet<int>[] tileBoundarySets,
                     Vector3 initLocal,
                     List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                     HashSet<int>[] tileTunnelMouthSets = null)
        {
            if (myTile < 0 || myTile >= tiles.Count || tiles[myTile].transform == null || DPT_SurfaceTileManager.IsPlanetoidTile(tiles[myTile].gameObject) || DPT_SurfaceTileManager.IsIslandTile(tiles[myTile].gameObject))
            {
                return;
            }
            if (tileBoundarySets == null || myTile >= tileBoundarySets.Length || tileBoundarySets[myTile] == null || groupEntries == null || groupEntries.Count == 0)
            {
                return;
            }

            if (tileTunnelMouthSets != null)
            {
                for (int i = 0; i < groupEntries.Count; i++)
                {
                    (int ti, int vi) = groupEntries[i];
                    if (ti >= 0 && ti < tileTunnelMouthSets.Length && tileTunnelMouthSets[ti] != null && tileTunnelMouthSets[ti].Contains(vi))
                    {
                        return;
                    }
                }
            }

            bool isPerimeterBoundary = false;
            for (int i = 0; i < groupEntries.Count; i++)
            {
                (int ti, int vi) = groupEntries[i];
                if (ti >= 0 && ti < tileBoundarySets.Length && tileBoundarySets[ti] != null && tileBoundarySets[ti].Contains(vi))
                {
                    isPerimeterBoundary = true;
                    break;
                }
            }

            if (!isPerimeterBoundary)
            {
                return;
            }

            float hw = tileHalfW[myTile];
            float hl = tileHalfL[myTile];

            bool onEast = initLocal.x >= hw - 0.25f;
            bool onWest = initLocal.x <= -hw + 0.25f;
            bool onNorth = initLocal.z >= hl - 0.25f;
            bool onSouth = initLocal.z <= -hl + 0.25f;
            bool clampEast = onEast && !tileHasNeighbor[myTile, (int)TileEdge.East_PosX];
            bool clampWest = onWest && !tileHasNeighbor[myTile, (int)TileEdge.West_NegX];
            bool clampNorth = onNorth && !tileHasNeighbor[myTile, (int)TileEdge.North_PosZ];
            bool clampSouth = onSouth && !tileHasNeighbor[myTile, (int)TileEdge.South_NegZ];

            if (!clampEast && !clampWest && !clampNorth && !clampSouth)
            {
                return;
            }

            Vector3 localPos = tiles[myTile].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);

            if (clampEast)
            {
                localPos.x = hw;
            }
            if (clampWest)
            {
                localPos.x = -hw;
            }
            if (clampNorth)
            {
                localPos.z = hl;
            }
            if (clampSouth)
            {
                localPos.z = -hl;
            }

            targetPos = tiles[myTile].transform.localToWorldMatrix.MultiplyPoint3x4(localPos);
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.hierarchyChanged -= HandleBoundaryHierarchyChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleBoundarySceneClosing;
            EditorApplication.playModeStateChanged -= HandleBoundaryPlayModeChanged;
        }
#endif
    }
}
