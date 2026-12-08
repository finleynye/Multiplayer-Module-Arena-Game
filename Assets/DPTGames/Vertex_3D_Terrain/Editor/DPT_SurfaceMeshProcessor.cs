using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_SurfaceMeshProcessor
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, (int vertCount, int[] seamIndices)> _seamIndicesCache = new();

        public static void ClearSeamIndicesCache()
        {
            _seamIndicesCache.Clear();
        }

        [InitializeOnLoadMethod]
        private static void RegisterSeamProcessorLifecycle()
        {
            EditorApplication.playModeStateChanged -= HandleProcessorPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleProcessorPlayModeChanged;
        }

        private static void HandleProcessorPlayModeChanged(PlayModeStateChange change)
        {
            ClearSeamIndicesCache();
        }

        public static void PackPBRToUVs(float metallic, float roughness, float ao, float featureID, float scaleValue, out Vector2 uv2, out Vector2 uv3)
        {
            uv2 = new Vector2(Mathf.Clamp01(ao), featureID);
            uv3 = new Vector2(Mathf.Clamp01(metallic), Mathf.Clamp01(roughness) + Mathf.Floor(scaleValue));
        }

        public static byte GetPackedVertexAlpha(bool isPacked, float emissiveIntensity, int zoneID = 1)
        {
            uint byteVal = 0;
            if (isPacked)
            {
                byteVal |= 1u;
            }

            byteVal |= ((uint)zoneID & 7u) << 1;
            float clampedEmissive = Mathf.Clamp01(emissiveIntensity);
            float curvedEmissive = Mathf.Pow(clampedEmissive, 1.0f / 1.2f);

            uint intensity4Bit = (uint)Mathf.Clamp(Mathf.RoundToInt(curvedEmissive * 15f), 0, 15);
            intensity4Bit = 15u - intensity4Bit;

            byteVal |= intensity4Bit << 4;
            return (byte)byteVal;
        }

        public static void SafeOverwriteMesh(Mesh source, Mesh destination)
        {
            if (source == null || destination == null || source == destination)
            {
                return;
            }

            destination.Clear();
            destination.indexFormat = source.indexFormat;
            destination.vertices = source.vertices;
            destination.normals = source.normals;
            destination.tangents = source.tangents;
            destination.colors32 = source.colors32;
            destination.uv = source.uv;

            List<Vector4> uvs = new();
            for (int ch = 1; ch < 8; ch++)
            {
                source.GetUVs(ch, uvs);
                if (uvs.Count == 0) continue;
                int dimension = source.GetVertexAttributeDimension((UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch));
                if (dimension == 2) destination.SetUVs(ch, uvs.ConvertAll(v => new Vector2(v.x, v.y)));
                else if (dimension == 3) destination.SetUVs(ch, uvs.ConvertAll(v => new Vector3(v.x, v.y, v.z)));
                else destination.SetUVs(ch, uvs);
            }

            destination.subMeshCount = source.subMeshCount;
            for (int sm = 0; sm < source.subMeshCount; sm++)
            {
                destination.SetTriangles(source.GetTriangles(sm), sm);
            }

            destination.bindposes = source.bindposes;
            destination.boneWeights = source.boneWeights;
            destination.bounds = source.bounds;
        }

        public static void UnweldMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            int indexCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) : 0;
            int vertexCount = mesh.vertexCount;
            if (indexCount == 0 || indexCount == vertexCount)
            {
                return;
            }

            int[] tris = mesh.triangles;
            if (tris == null || tris.Length == 0 || tris.Length == vertexCount)
            {
                return;
            }

            Vector3[] origVerts = mesh.vertices;
            Vector3[] origNorms = mesh.normals;
            Vector4[] origTangs = mesh.tangents;
            Color32[] origCols = mesh.colors32;
            List<Vector4> origUV2 = new(); mesh.GetUVs(2, origUV2);
            List<Vector4> origUV3 = new(); mesh.GetUVs(3, origUV3);
            Vector2[] origUV0 = mesh.uv;

            int newCount = tris.Length;
            Vector3[] newVerts = new Vector3[newCount];
            Vector3[] newNorms = (origNorms != null && origNorms.Length == vertexCount) ? new Vector3[newCount] : null;
            Vector4[] newTangs = (origTangs != null && origTangs.Length == vertexCount) ? new Vector4[newCount] : null;
            int[] newTris = new int[newCount];
            Color32[] newCols = (origCols != null && origCols.Length == vertexCount) ? new Color32[newCount] : null;
            List<Vector4> newUV2 = (origUV2 != null && origUV2.Count == vertexCount) ? new List<Vector4>(newCount) : null;
            List<Vector4> newUV3 = (origUV3 != null && origUV3.Count == vertexCount) ? new List<Vector4>(newCount) : null;
            Vector2[] newUV0 = (origUV0 != null && origUV0.Length == vertexCount) ? new Vector2[newCount] : null;

            for (int i = 0; i < newCount; i++)
            {
                int oldIdx = tris[i];
                newVerts[i] = origVerts[oldIdx];
                newTris[i] = i;
                if (newNorms != null)
                {
                    newNorms[i] = origNorms[oldIdx];
                }

                if (newTangs != null)
                {
                    newTangs[i] = origTangs[oldIdx];
                }

                if (newCols != null)
                {
                    newCols[i] = origCols[oldIdx];
                }

                newUV2?.Add(origUV2[oldIdx]);
                newUV3?.Add(origUV3[oldIdx]);
                if (newUV0 != null)
                {
                    newUV0[i] = origUV0[oldIdx];
                }
            }

            mesh.Clear();
            if (newCount > 65535)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.vertices = newVerts;
            mesh.triangles = newTris;
            if (newNorms != null)
            {
                mesh.normals = newNorms;
            }

            if (newTangs != null)
            {
                mesh.tangents = newTangs;
            }

            if (newCols != null)
            {
                mesh.colors32 = newCols;
            }

            if (newUV2 != null)
            {
                mesh.SetUVs(2, newUV2);
            }

            if (newUV3 != null)
            {
                mesh.SetUVs(3, newUV3);
            }

            if (newUV0 != null)
            {
                mesh.uv = newUV0;
            }

            mesh.RecalculateBounds();
            DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(mesh);
        }

        public static void RebakeWorldUVs(GameObject fallbackTarget = null, bool isSmoothShaded = true, DPT_BiomeLibrary library = null, bool recordUndo = true, float minSmoothDot = -1.0f, bool includeSeamPartners = true, bool recalculateNormals = true)
        {
            RebakeWorldUVs(null, fallbackTarget, isSmoothShaded, library, recordUndo, minSmoothDot, includeSeamPartners, recalculateNormals);
        }

        public static void RebakeWorldUVs(
            List<GameObject> targetTiles,
            bool isSmoothShaded = true,
            DPT_BiomeLibrary library = null,
            bool recordUndo = true,
            float minSmoothDot = -1.0f,
            bool includeSeamPartners = true,
            bool recalculateNormals = true)
        {
            if (targetTiles == null || targetTiles.Count == 0)
            {
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> contexts = new();
            foreach (GameObject go in targetTiles)
            {
                if (go != null && go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    _ = go.TryGetComponent(out MeshCollider mc);
                    contexts.Add(new DPT_GroundBrushUtility.TerrainTileContext
                    {
                        gameObject = go,
                        transform = go.transform,
                        meshFilter = mf,
                        mesh = mf.sharedMesh,
                        collider = mc
                    });
                }
            }

            RebakeWorldUVs(contexts, null, isSmoothShaded, library, recordUndo, minSmoothDot, includeSeamPartners, recalculateNormals);
        }

        public static void RebakeWorldUVs(
            List<DPT_GroundBrushUtility.TerrainTileContext> targetTiles,
            GameObject fallbackTarget = null,
            bool isSmoothShaded = true,
            DPT_BiomeLibrary library = null,
            bool recordUndo = true,
            float minSmoothDot = -1.0f,
            bool includeSeamPartners = true,
            bool recalculateNormals = true)
        {
            using var seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            static Color32[] GetMeshColors32(Mesh m)
            {
                return m.colors32;
            }

            if (library == null && DPT_Vertex3DTerrainUI.Instance != null)
            {
                library = DPT_Vertex3DTerrainUI.Instance.groundLibrary;
            }

            if (library == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:DPT_BiomeLibrary");
                if (guids.Length > 0)
                {
                    library = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }
            using var biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles;
            if (targetTiles != null && targetTiles.Count > 0)
            {
                allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>(targetTiles);
            }
            else if (fallbackTarget != null && DPT_GroundBrushUtility.IsTerrainTile(fallbackTarget))
            {
                allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>();
                if (fallbackTarget.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    _ = fallbackTarget.TryGetComponent(out MeshCollider mc);
                    allTiles.Add(new DPT_GroundBrushUtility.TerrainTileContext
                    {
                        gameObject = fallbackTarget,
                        transform = fallbackTarget.transform,
                        meshFilter = mf,
                        mesh = mf.sharedMesh,
                        collider = mc
                    });
                }
            }
            else
            {
                allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            }

            if (allTiles.Count == 0)
            {
                return;
            }
            if (includeSeamPartners) AddSeamPartners(allTiles);

            List<DPT_GroundBrushUtility.TerrainTileContext> vcTerrainTiles = new();
            foreach (DPT_GroundBrushUtility.TerrainTileContext t in allTiles)
            {
                if (DPT_GroundBrushUtility.IsTerrainTile(t.gameObject))
                {
                    vcTerrainTiles.Add(t);
                }
            }
            if (vcTerrainTiles.Count == 0)
            {
                return;
            }
            if (vcTerrainTiles.Count > 1 && (DPT_TileSeamLedger.ActiveSeams == null || DPT_TileSeamLedger.ActiveSeams.Count == 0))
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(vcTerrainTiles);
            }
            List<Vector3> vertsList = new();
            List<Vector2> uvsList = new();
            List<Vector3> normalsList = new();
            bool anyTileUnwelded = false;
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in vcTerrainTiles)
            {
                if (tile.mesh == null)
                {
                    continue;
                }
                if (recordUndo)
                {
                    DPT_UndoUtility.RecordTileUndo(tile, "Rebake World UVs");
                }
                if ((!isSmoothShaded || minSmoothDot > -0.99f) &&
                    DPT_SurfaceVertexSharing.PrepareFaces(tile.mesh, tile.transform))
                {
                    anyTileUnwelded = true;
                    if (tile.gameObject != null)
                    {
                        DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(tile.gameObject, tile.mesh);
                    }
                }

            }
            if (vcTerrainTiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(vcTerrainTiles, isSmoothShaded, updateColliders: false, uploadMeshData: false);
                foreach (var tile in vcTerrainTiles)
                {
                    if (tile.mesh != null) DPT_GroundBrushUtility.ClearMeshGeometryCache(tile.mesh);
                }
            }
            foreach (var tile in vcTerrainTiles)
            {
                if (tile.mesh == null) continue;
                normalsList.Clear();
                tile.mesh.GetNormals(normalsList);
                if (recalculateNormals || normalsList.Count != tile.mesh.vertexCount)
                    tile.mesh.SetNormals(DPT_SurfaceMathUtility.CalculateTerrainNormals(
                        // UNT0042: Read each tile's channels once for normal calculation.
#pragma warning disable UNT0042
                        tile.mesh.vertices, tile.mesh.triangles, isSmoothShaded, minSmoothDot));
#pragma warning restore UNT0042
            }
            if (recalculateNormals && isSmoothShaded && minSmoothDot <= -0.99f)
                JoinPlanetoidSurfaceNormals(vcTerrainTiles);

            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in vcTerrainTiles)
            {
                if (tile.mesh == null) continue;
                vertsList.Clear();
                uvsList.Clear();

                tile.mesh.GetVertices(vertsList);
                int[] tris = tile.mesh.triangles;
                Matrix4x4 l2w = tile.transform.localToWorldMatrix;
                Matrix4x4 w2l = tile.transform.worldToLocalMatrix;
                int count = vertsList.Count;
                bool isUnwelded = tris != null && tris.Length == count;

                Vector3[] currentSculptedVerts = null;

                RebakeMeshUVsAndTangents(tile.mesh, tile.transform, isSmoothShaded);
                vertsList.Clear(); tile.mesh.GetVertices(vertsList);
                tris = tile.mesh.triangles; count = vertsList.Count;
                currentSculptedVerts = null;
                isUnwelded = tris != null && tris.Length == count;
                tile.mesh.GetUVs(0, uvsList);

                List<Vector4> uv2List = new();
                tile.mesh.GetUVs(2, uv2List);
                if (uv2List.Count != count)
                {
                    uv2List = new List<Vector4>(new Vector4[count]);
                    for (int i = 0; i < count; i++)
                    {
                        uv2List[i] = new Vector4(1f, -99.0f, 0f, 0f);
                    }
                }

                currentSculptedVerts ??= vertsList.ToArray();
                Dictionary<Vector3Int, List<int>> posGroups = DPT_SurfaceMathUtility.BuildPositionVertexGroupMap(currentSculptedVerts, 0.001f);
                int[] repIdx = new int[count];
                foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
                {
                    int rep = kvp.Value[0];
                    for (int i = 0; i < kvp.Value.Count; i++)
                    {
                        repIdx[kvp.Value[i]] = rep;
                    }
                }

                bool[] isSeamVert = new bool[count];
                HashSet<int> tunnelMouthVerts = new();
                if (uvsList.Count == count)
                {
                    foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
                    {
                        List<int> group = kvp.Value;
                        if (group.Count < 2)
                        {
                            continue;
                        }

                        Vector2 firstUV = uvsList[group[0]];
                        for (int g = 1; g < group.Count; g++)
                        {
                            if ((uvsList[group[g]] - firstUV).sqrMagnitude > 1e-4f)
                            {
                                for (int j = 0; j < group.Count; j++)
                                {
                                    isSeamVert[group[j]] = true;
                                }

                                break;
                            }
                        }
                    }
                }
                List<TileSeam> tileSeams = DPT_TileSeamLedger.GetSeamsForTile(tile.gameObject);
                for (int s = 0; s < tileSeams.Count; s++)
                {
                    TileSeam seam = tileSeams[s];
                    bool isTileA = seam.tileAGo == tile.gameObject || seam.tileAName == tile.gameObject.name;
                    bool isTileB = seam.tileBGo == tile.gameObject || seam.tileBName == tile.gameObject.name;
                    if (!isTileA && !isTileB)
                    {
                        continue;
                    }

                    void MarkNodes(List<SeamNode> nodes, HashSet<int> tunnelTarget)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        for (int n = 0; n < nodes.Count; n++)
                        {
                            List<int> idxList = isTileA ? nodes[n].vertIndicesA : nodes[n].vertIndicesB;
                            if (idxList != null)
                            {
                                for (int vi = 0; vi < idxList.Count; vi++)
                                {
                                    int vIdx = idxList[vi];
                                    if (vIdx >= 0 && vIdx < count)
                                    {
                                        isSeamVert[vIdx] = true;
                                        if (tunnelTarget != null)
                                        {
                                            _ = tunnelTarget.Add(vIdx);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    MarkNodes(seam.nodes, null);
                    MarkNodes(seam.featureNodes, tunnelMouthVerts);
                }
                foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
                {
                    List<int> group = kvp.Value;
                    bool anySeam = false;
                    for (int g = 0; g < group.Count; g++)
                    {
                        if (isSeamVert[group[g]])
                        {
                            anySeam = true;
                            break;
                        }
                    }
                    if (anySeam)
                    {
                        for (int g = 0; g < group.Count; g++)
                        {
                            isSeamVert[group[g]] = true;
                        }
                    }
                }

                (float nomW, float nomL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tile.mesh);
                float halfW = nomW * 0.5f;
                float halfL = nomL * 0.5f;
                if (tris != null && tris.Length >= 3)
                {
                    MarkOpenBorderSeamVertices(tris, repIdx, vertsList, tunnelMouthVerts, isSeamVert, halfW, halfL, tile.mesh);
                }

                Color32[] meshColors = GetMeshColors32(tile.mesh);
                bool hasColors = meshColors != null && meshColors.Length == count;

                for (int i = 0; i < count; i++)
                {
                    Vector4 u = uv2List[i];
                    float baseID = Mathf.Round(u.y);

                    if (isSeamVert[i])
                    {
                        float blendStrength = 1.0f;
                        if (library != null && hasColors)
                        {
                            Color32 c = meshColors[i];
                            float w0 = Mathf.Clamp01(u.x);
                            float w1 = Mathf.Clamp01(u.w);
                            float w2 = Mathf.Clamp01(1.0f - w0 - w1);

                            BiomePreset b0 = library.GetBiomeByID(c.r);
                            BiomePreset b1 = library.GetBiomeByID(c.g);
                            BiomePreset b2 = library.GetBiomeByID(c.b);

                            float s0 = b0 != null ? b0.seamBlendStrength : 1.0f;
                            float s1 = b1 != null ? b1.seamBlendStrength : 1.0f;
                            float s2 = b2 != null ? b2.seamBlendStrength : 1.0f;

                            blendStrength = (s0 * w0) + (s1 * w1) + (s2 * w2);
                        }

                        u.y = baseID - (blendStrength * 0.49f);
                    }
                    else
                    {
                        u.y = baseID;
                    }

                    uv2List[i] = u;
                }

                List<int> seamIdxList = new();
                for (int i = 0; i < count; i++)
                {
                    if (isSeamVert[i])
                    {
                        seamIdxList.Add(i);
                    }
                }
                _seamIndicesCache[tile.mesh.GetEntityId()] = (count, seamIdxList.ToArray());

                tile.mesh.SetUVs(2, uv2List);

                tile.mesh.RecalculateBounds();
                tile.mesh.UploadMeshData(false);
            }
            if (vcTerrainTiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(vcTerrainTiles, isSmoothShaded, updateColliders: false, uploadMeshData: true);
            }

            foreach (var tile in vcTerrainTiles)
            {
                if (tile.mesh != null && DPT_SurfaceVertexSharing.CompactMesh(tile.mesh, tile.transform))
                {
                    anyTileUnwelded = true;
                    tile.mesh.UploadMeshData(false);
                }
            }
            if (anyTileUnwelded && vcTerrainTiles.Count > 0 && vcTerrainTiles[0].gameObject != null)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(vcTerrainTiles[0].gameObject);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }
            if (library != null) DPT_UndoUtility.NotifyBiomeSeamWeightsUpdated(vcTerrainTiles, library);
        }
        private static void JoinPlanetoidSurfaceNormals(List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            var planetTiles = new Dictionary<GameObject, DPT_GroundBrushUtility.TerrainTileContext>();
            foreach (var tile in tiles)
                if (tile.mesh != null && tile.transform != null && DPT_SurfaceTileManager.IsPlanetoidTile(tile.gameObject))
                    planetTiles[tile.gameObject] = tile;
            if (planetTiles.Count < 2) return;

            static Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 1000f),
                Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            var borderKeys = new HashSet<(Transform root, Vector3Int position)>();
            var borderVertices = new Dictionary<GameObject, HashSet<int>>();
            var positions = new Dictionary<GameObject, Vector3[]>();
            var positionKeys = new Dictionary<GameObject, Vector3Int[]>();
            foreach (var tile in planetTiles.Values)
            {
                // UNT0042: Snapshot each tile once before converting its vertices to world space.
#pragma warning disable UNT0042
                Vector3[] world = tile.mesh.vertices;
#pragma warning restore UNT0042
                Vector3Int[] keys = new Vector3Int[world.Length];
                Transform root = tile.transform.parent;
                Matrix4x4 toRoot = root != null ? Matrix4x4.TRS(tile.transform.localPosition,
                    tile.transform.localRotation, tile.transform.localScale) : tile.transform.localToWorldMatrix;
                Matrix4x4 toWorld = root != null ? root.localToWorldMatrix : Matrix4x4.identity;
                for (int i = 0; i < world.Length; i++)
                {
                    Vector3 point = toRoot.MultiplyPoint3x4(world[i]);
                    keys[i] = Key(point);
                    world[i] = toWorld.MultiplyVector(point);
                }
                positions[tile.gameObject] = world;
                positionKeys[tile.gameObject] = keys;
            }
            void Add(GameObject go, List<int> indices)
            {
                if (indices == null || !planetTiles.TryGetValue(go, out var tile)) return;
                if (!borderVertices.TryGetValue(go, out var selected)) borderVertices[go] = selected = new();
                foreach (int vertex in indices)
                {
                    if (vertex < 0 || vertex >= positions[go].Length) continue;
                    selected.Add(vertex);
                    borderKeys.Add((tile.transform.parent, positionKeys[go][vertex]));
                }
            }
            foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTiles(tiles))
            {
                if (seam == null || seam.tileAGo == null || seam.tileBGo == null ||
                    !planetTiles.ContainsKey(seam.tileAGo) || !planetTiles.ContainsKey(seam.tileBGo) ||
                    seam.tileAGo.transform.parent != seam.tileBGo.transform.parent) continue;
                foreach (SeamNode node in seam.nodes)
                {
                    Add(seam.tileAGo, node.vertIndicesA);
                    Add(seam.tileBGo, node.vertIndicesB);
                }
            }
            if (borderKeys.Count == 0) return;
            var sums = new Dictionary<(Transform root, Vector3Int position), Vector3>();
            foreach (var tile in planetTiles.Values)
            {
                Vector3[] world = positions[tile.gameObject];
                Vector3Int[] keys = positionKeys[tile.gameObject];
                Transform root = tile.transform.parent;
                int[] triangles = tile.mesh.triangles;
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    Vector3 p0 = world[triangles[t]], p1 = world[triangles[t + 1]], p2 = world[triangles[t + 2]];
                    Vector3 face = Vector3.Cross(p1 - p0, p2 - p0);
                    if (face.sqrMagnitude < 1e-12f) continue;
                    face.Normalize();
                    for (int c = 0; c < 3; c++)
                    {
                        Vector3 p = world[triangles[t + c]];
                        var key = (root, keys[triangles[t + c]]);
                        if (!borderKeys.Contains(key)) continue;
                        Vector3 a = world[triangles[t + (c + 1) % 3]] - p;
                        Vector3 b = world[triangles[t + (c + 2) % 3]] - p;
                        float angle = Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b));
                        sums.TryGetValue(key, out Vector3 sum);
                        sums[key] = sum + face * angle;
                    }
                }
            }
            foreach (var entry in borderVertices)
            {
                var tile = planetTiles[entry.Key];
                // UNT0042: Read each tile's normals once before updating its border vertices.
#pragma warning disable UNT0042
                Vector3[] normals = tile.mesh.normals;
#pragma warning restore UNT0042
                foreach (int vertex in entry.Value)
                    if (sums.TryGetValue((tile.transform.parent, positionKeys[entry.Key][vertex]), out Vector3 sum) &&
                        sum.sqrMagnitude > 1e-12f &&
                        Vector3.Dot(tile.transform.TransformDirection(normals[vertex]), sum) > 0f)
                        normals[vertex] = tile.transform.InverseTransformDirection(sum.normalized).normalized;
                tile.mesh.SetNormals(normals);
            }
        }
        internal static bool TryFinalizeLocalGeometryStroke(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, bool isSmoothShaded)
        {
            if (!DPT_BrushMeshCache.CanFinalizeLocally || !isSmoothShaded) return false;
            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, true, updateColliders: false, uploadMeshData: false);
                if (!DPT_BrushMeshCache.CanFinalizeLocally) return false;
                foreach (var tile in tiles)
                    if (tile.mesh != null && DPT_BrushMeshCache.TryGetDirty(tile.mesh, out var data))
                    {
                        var changed = new HashSet<int>(data.dirty);
                        foreach (int offset in data.IncidentTriangles(data.dirty))
                            for (int c = 0; c < 3; c++) changed.Add(data.triangles[offset + c]);
                        DPT_SurfaceMathUtility.UpdateBrushNormals(data, changed, true, meshTransform: tile.transform);
                    }
                DPT_TileSeamLedger.SynchronizeSeams(tiles, true, updateColliders: false, uploadMeshData: false);
            }
            var work = new List<(DPT_GroundBrushUtility.TerrainTileContext tile, DPT_BrushMeshCache.Data data)>();
            foreach (var tile in tiles)
            {
                if (tile.mesh == null || !DPT_BrushMeshCache.TryGetDirty(tile.mesh, out var data)) continue;
                if (tile.transform == null || data.charts == null || data.chartTransform != tile.transform.localToWorldMatrix ||
                    data.normals.Count != data.vertices.Count || data.tangents.Count != data.vertices.Count ||
                    !tile.mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0) ||
                    tile.mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord0) != 2) return false;
                Matrix4x4 l2w = tile.transform.localToWorldMatrix;
                foreach (int t in data.IncidentTriangles(data.dirty))
                {
                    int chart = DPT_BrushMeshCache.FaceChart(l2w.MultiplyPoint3x4(data.vertices[data.triangles[t]]),
                        l2w.MultiplyPoint3x4(data.vertices[data.triangles[t + 1]]), l2w.MultiplyPoint3x4(data.vertices[data.triangles[t + 2]]));
                    for (int c = 0; c < 3; c++) if (data.charts[data.triangles[t + c]] != chart) return false;
                }
                work.Add((tile, data));
            }
            if (work.Count == 0) return false;
            foreach (var entry in work)
            {
                var tile = entry.tile; var data = entry.data;
                Matrix4x4 l2w = tile.transform.localToWorldMatrix, w2l = tile.transform.worldToLocalMatrix;
                bool isPlanetoid = DPT_SurfaceTileManager.IsPlanetoidTile(tile.gameObject);
                Vector3 center = isPlanetoid && tile.transform.parent != null ? tile.transform.parent.position : Vector3.zero;
                if (data.uv.Count != data.vertices.Count) { data.uv.Clear(); tile.mesh.GetUVs(0, data.uv); }
                foreach (int v in data.dirty)
                {
                    int chart = data.charts[v];
                    if (chart < 0) continue;
                    float sign = (chart & 1) == 0 ? 1f : -1f;
                    Vector3 uDirection = chart < 2 ? new Vector3(sign, 0f, 0f) : chart < 4 ? new Vector3(0f, 0f, sign) : new Vector3(-sign, 0f, 0f);
                    Vector3 vDirection = chart < 2 ? Vector3.forward : Vector3.up;
                    Vector3 world = l2w.MultiplyPoint3x4(data.vertices[v]);
                    Vector3 point = isPlanetoid ? world - center : world;
                    data.uv[v] = new Vector2(Vector3.Dot(point, uDirection), Vector3.Dot(point, vDirection));
                    Vector3 normal = l2w.MultiplyVector(data.normals[v]).normalized;
                    if (normal.sqrMagnitude < 0.001f) normal = Vector3.up;
                    Vector3 tangent;
                    float handedness;
                    if (isPlanetoid) ComputePlanetoidTangent(normal, out tangent, out handedness);
                    else
                    {
                        tangent = (uDirection - Vector3.Dot(uDirection, normal) * normal).normalized;
                        if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.Cross(vDirection, normal).normalized;
                        handedness = Vector3.Dot(Vector3.Cross(normal, tangent), vDirection) < 0f ? -1f : 1f;
                    }
                    Vector3 localTangent = w2l.MultiplyVector(tangent).normalized;
                    data.tangents[v] = new Vector4(localTangent.x, localTangent.y, localTangent.z, handedness);
                }
                if (!DPT_BrushMeshCache.UploadRanges(tile.mesh, data.uv, UnityEngine.Rendering.VertexAttribute.TexCoord0, 2, data.dirty)) tile.mesh.SetUVs(0, data.uv);
                if (!DPT_BrushMeshCache.UploadRanges(tile.mesh, data.tangents, UnityEngine.Rendering.VertexAttribute.Tangent, 4, data.dirty)) tile.mesh.SetTangents(data.tangents);
                tile.mesh.RecalculateBounds();
                EditorUtility.SetDirty(tile.mesh);
                DPT_GroundBrushUtility.NotifyBrushPositionsChanged(tile.mesh);
            }
            return true;
        }

        private static void AddSeamPartners(List<DPT_GroundBrushUtility.TerrainTileContext> allTiles)
        {
            using var seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            List<DPT_GroundBrushUtility.TerrainTileContext> activeTerrainTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            HashSet<GameObject> existingGos = new();
            for (int i = 0; i < allTiles.Count; i++)
            {
                if (allTiles[i].gameObject != null)
                {
                    _ = existingGos.Add(allTiles[i].gameObject);
                }
            }

            int initialTileCount = allTiles.Count;
            for (int i = 0; i < initialTileCount; i++)
            {
                GameObject go = allTiles[i].gameObject;
                if (go == null)
                {
                    continue;
                }

                List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(go);
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    seam.EnsureGameObjectsLinked(activeTerrainTiles);
                    GameObject partner = (seam.tileAGo == go || seam.tileAName == go.name) ? seam.tileBGo : seam.tileAGo;
                    if (partner != null && existingGos.Add(partner))
                    {
                        DPT_GroundBrushUtility.TerrainTileContext partnerCtx = activeTerrainTiles.Find(t => t.gameObject == partner);
                        if (partnerCtx.gameObject != null && partnerCtx.mesh != null)
                        {
                            allTiles.Add(partnerCtx);
                        }
                    }
                }
            }
        }

        internal static void FinalizePaintedTiles(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, GameObject fallbackTarget, bool isSmoothShaded)
        {
            using var seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            if (tiles == null || tiles.Count == 0) return;
            AddSeamPartners(tiles);
            foreach (var tile in tiles)
            {
                Mesh mesh = tile.mesh;
                if (mesh == null) continue;
                if (mesh.subMeshCount == 0 ||
                    !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal) ||
                    !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent) ||
                    !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0) ||
                    mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord2) != 4)
                {
                    RebakeWorldUVs(tiles, fallbackTarget, isSmoothShaded, recordUndo: false, includeSeamPartners: false, recalculateNormals: false);
                    return;
                }
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> atlasTiles = new();
            foreach (var tile in tiles)
            {
                if (tile.gameObject == null || tile.mesh == null) continue;
                bool direct = tile.gameObject.TryGetComponent(out MeshRenderer renderer) &&
                    renderer.sharedMaterial != null && renderer.sharedMaterial.HasProperty("_PipelineMode") &&
                    renderer.sharedMaterial.GetFloat("_PipelineMode") >= 0.5f;
                if (!direct) atlasTiles.Add(tile);
            }
            UpdateSeamBlendWeightsRealtime(atlasTiles, null, uploadMeshData: false);
            foreach (var tile in tiles)
            {
                if (tile.mesh != null)
                {
                    DPT_SurfaceVertexSharing.CompactMesh(tile.mesh, tile.transform);
                    tile.mesh.UploadMeshData(false);
                    EditorUtility.SetDirty(tile.mesh);
                }
            }
        }

        public static int[] GetOrComputeSeamIndices(DPT_GroundBrushUtility.TerrainTileContext tile)
        {
            using var seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            if (tile.mesh == null)
            {
                return Array.Empty<int>();
            }

            EntityId id = tile.mesh.GetEntityId();
            int vCount = tile.mesh.vertexCount;
            if (_seamIndicesCache.TryGetValue(id, out (int vertCount, int[] seamIndices) cached) && cached.vertCount == vCount && cached.seamIndices != null)
            {
                return cached.seamIndices;
            }

            List<Vector3> vertsList = new();
            tile.mesh.GetVertices(vertsList);
            int count = vertsList.Count;
            if (count == 0)
            {
                return Array.Empty<int>();
            }

            int[] tris = tile.mesh.triangles;
            bool isUnwelded = tris != null && tris.Length == count;
            List<Vector2> uvsList = new();
            tile.mesh.GetUVs(0, uvsList);

            Dictionary<Vector3Int, List<int>> posGroups = DPT_SurfaceMathUtility.BuildPositionVertexGroupMap(vertsList.ToArray(), 0.001f);
            int[] repIdx = new int[count];
            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                int rep = kvp.Value[0];
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    repIdx[kvp.Value[i]] = rep;
                }
            }

            bool[] isSeamVert = new bool[count];
            HashSet<int> tunnelMouthVerts = new();
            if (uvsList.Count == count)
            {
                foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
                {
                    List<int> group = kvp.Value;
                    if (group.Count < 2)
                    {
                        continue;
                    }

                    Vector2 firstUV = uvsList[group[0]];
                    for (int g = 1; g < group.Count; g++)
                    {
                        if ((uvsList[group[g]] - firstUV).sqrMagnitude > 1e-4f)
                        {
                            for (int j = 0; j < group.Count; j++)
                            {
                                isSeamVert[group[j]] = true;
                            }

                            break;
                        }
                    }
                }
            }

            if (tile.gameObject != null)
            {
                List<TileSeam> tileSeams = DPT_TileSeamLedger.GetSeamsForTile(tile.gameObject);
                if (tileSeams != null)
                {
                    for (int s = 0; s < tileSeams.Count; s++)
                    {
                        TileSeam seam = tileSeams[s];
                        bool isTileA = seam.tileAGo == tile.gameObject || seam.tileAName == tile.gameObject.name;
                        bool isTileB = seam.tileBGo == tile.gameObject || seam.tileBName == tile.gameObject.name;
                        if (!isTileA && !isTileB)
                        {
                            continue;
                        }

                        void MarkNodes(List<SeamNode> nodes, HashSet<int> tunnelTarget)
                        {
                            if (nodes == null)
                            {
                                return;
                            }

                            for (int n = 0; n < nodes.Count; n++)
                            {
                                List<int> idxList = isTileA ? nodes[n].vertIndicesA : nodes[n].vertIndicesB;
                                if (idxList != null)
                                {
                                    for (int vi = 0; vi < idxList.Count; vi++)
                                    {
                                        int vIdx = idxList[vi];
                                        if (vIdx >= 0 && vIdx < count)
                                        {
                                            isSeamVert[vIdx] = true;
                                            if (tunnelTarget != null)
                                            {
                                                _ = tunnelTarget.Add(vIdx);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        MarkNodes(seam.nodes, null);
                        MarkNodes(seam.featureNodes, tunnelMouthVerts);
                    }
                }
            }
            foreach (KeyValuePair<Vector3Int, List<int>> kvp in posGroups)
            {
                List<int> group = kvp.Value;
                bool anySeam = false;
                for (int g = 0; g < group.Count; g++)
                {
                    if (isSeamVert[group[g]])
                    {
                        anySeam = true;
                        break;
                    }
                }
                if (anySeam)
                {
                    for (int g = 0; g < group.Count; g++)
                    {
                        isSeamVert[group[g]] = true;
                    }
                }
            }

            (float nomW, float nomL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tile.mesh);
            float halfW = nomW * 0.5f;
            float halfL = nomL * 0.5f;
            if (tris != null && tris.Length >= 3)
            {
                MarkOpenBorderSeamVertices(tris, repIdx, vertsList, tunnelMouthVerts, isSeamVert, halfW, halfL, tile.mesh);
            }

            List<int> result = new();
            for (int i = 0; i < count; i++)
            {
                if (isSeamVert[i])
                {
                    result.Add(i);
                }
            }

            int[] arr = result.ToArray();
            _seamIndicesCache[id] = (count, arr);
            return arr;
        }

        public static void UpdateSeamBlendWeightsRealtime(List<DPT_GroundBrushUtility.TerrainTileContext> tiles, DPT_BiomeLibrary library, bool uploadMeshData = true)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            if (library == null && DPT_Vertex3DTerrainUI.Instance != null)
            {
                library = DPT_Vertex3DTerrainUI.Instance.groundLibrary;
            }

            if (library == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:DPT_BiomeLibrary");
                if (guids.Length > 0)
                {
                    library = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            using var biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            using var seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            List<Vector4> uv2List = new();
            List<Color32> meshColors = new();

            for (int t = 0; t < tiles.Count; t++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = tiles[t];
                if (tile.mesh == null)
                {
                    continue;
                }

                int count = tile.mesh.vertexCount;
                int[] seamIndices = GetOrComputeSeamIndices(tile);
                if (seamIndices == null || seamIndices.Length == 0)
                {
                    continue;
                }

                uv2List.Clear();
                tile.mesh.GetUVs(2, uv2List);
                if (uv2List.Count != count)
                {
                    continue;
                }

                meshColors.Clear();
                tile.mesh.GetColors(meshColors);
                bool hasColors = meshColors.Count == count;

                for (int s = 0; s < seamIndices.Length; s++)
                {
                    int i = seamIndices[s];
                    if (i < 0 || i >= count)
                    {
                        continue;
                    }

                    Vector4 u = uv2List[i];
                    float baseID = Mathf.Round(u.y);
                    float blendStrength = 1.0f;

                    if (hasColors && library != null)
                    {
                        Color32 c = meshColors[i];

                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1.0f - w0 - w1);

                        BiomePreset b0 = library.GetBiomeByID(c.r);
                        BiomePreset b1 = library.GetBiomeByID(c.g);
                        BiomePreset b2 = library.GetBiomeByID(c.b);

                        float s0 = b0 != null ? b0.seamBlendStrength : 1.0f;
                        float s1 = b1 != null ? b1.seamBlendStrength : 1.0f;
                        float s2 = b2 != null ? b2.seamBlendStrength : 1.0f;

                        blendStrength = (s0 * w0) + (s1 * w1) + (s2 * w2);
                    }

                    u.y = baseID - (blendStrength * 0.49f);
                    uv2List[i] = u;
                }

                tile.mesh.SetUVs(2, uv2List);
                if (uploadMeshData) tile.mesh.UploadMeshData(false);
            }
            if (library != null) DPT_UndoUtility.NotifyBiomeSeamWeightsUpdated(tiles, library);
        }

        public static void ResetMeshPainting(Mesh mesh, DPT_BiomeLibrary library, SurfacePipelineMode pipelineMode)
        {
            if (mesh == null)
            {
                return;
            }

            if (pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                DPT_GroundBrushUtility.InitializeOrConvertMeshToDirectMode(mesh, library, 0);
            }
            else
            {
                DPT_GroundBrushUtility.InitializeOrConvertMeshToTerrainAtlasMode(mesh);
            }

            EditorUtility.SetDirty(mesh);
        }

        public static void ResetMeshSurface(
            Mesh mesh,
            DPT_BiomeLibrary library,
            SurfacePipelineMode pipelineMode,
            int resolution = 0,
            TerrainShapePreset preset = TerrainShapePreset.FlatPlane,
            float width = 0f,
            float length = 0f,
            bool isIsland = false,
            float islandDepth = 45f,
            IslandBottomShape islandBottomShape = IslandBottomShape.PointedSpire,
            IslandPlateauShape islandPlateauShape = IslandPlateauShape.Circular,
            float islandNoiseStrength = 0.35f,
            bool islandRoundEdges = false,
            float islandEdgeRoundness = 2.0f,
            int islandTopBiomeID = 0,
            int islandBottomBiomeID = 0,
            float islandBiomeBlendWidth = 3f)
        {
            if (mesh == null)
            {
                return;
            }

            MeshFilter[] allFilters = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
            Transform surfaceTransform = null;
            foreach (MeshFilter mf in allFilters)
            {
                if (mf != null && mf.sharedMesh == mesh && surfaceTransform == null)
                {
                    surfaceTransform = mf.transform;
                }

                if (mf != null && mf.sharedMesh == mesh && DPT_SurfaceTileManager.IsPlanetoidTile(mf.gameObject))
                {
                    DPT_SurfaceTileManager.ResetPlanetoid(mf.gameObject, library, pipelineMode, PlanetoidShapePreset.Planetoid);
                    return;
                }
            }

            if (!isIsland)
            {
                foreach (MeshFilter mf in allFilters)
                {
                    if (mf != null && mf.sharedMesh == mesh && DPT_SurfaceTileManager.IsIslandTile(mf.gameObject))
                    {
                        isIsland = true;
                        break;
                    }
                }
            }

            if (resolution <= 0 || width <= 0f || length <= 0f)
            {
                (float nomW, float nomL, int nomRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                if (width <= 0f && nomW > 1f)
                {
                    width = nomW;
                }

                if (length <= 0f && nomL > 1f)
                {
                    length = nomL;
                }

                if (resolution <= 0 && nomRes >= 8)
                {
                    resolution = nomRes;
                }
            }

            if (isIsland)
            {
                DPT_SurfaceMeshGenerator.RestoreIslandGeometry(
                    mesh,
                    width,
                    length,
                    islandDepth,
                    resolution,
                    islandBottomShape,
                    islandPlateauShape,
                    islandNoiseStrength,
                    preset,
                    islandRoundEdges,
                    islandEdgeRoundness,
                    library,
                    pipelineMode,
                    islandTopBiomeID,
                    islandBottomBiomeID,
                    islandBiomeBlendWidth);
                return;
            }

            DPT_SurfaceMeshGenerator.RestoreCleanFlatGeometry(mesh, resolution, preset, width, length, surfaceTransform);
            ResetMeshPainting(mesh, library, pipelineMode);
        }

        public static void RebakeMeshEmission(GameObject target, DPT_BiomeLibrary library)
        {
            using var biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            if (target == null || library == null)
            {
                return;
            }

            if (!DPT_GroundBrushUtility.IsTerrainTile(target))
            {
                return;
            }

            MeshFilter mf = target.GetComponent<MeshFilter>();
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            Color32[] cols = mesh.colors32;
            if (cols == null || cols.Length == 0)
            {
                return;
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            bool hasUV2 = uv2 != null && uv2.Count == cols.Length;

            for (int i = 0; i < cols.Length; i++)
            {
                Color32 c = cols[i];
                int id0 = c.r, id1 = c.g, id2 = c.b;
                float w0 = 1f, w1 = 0f, w2 = 0f;
                if (hasUV2)
                {
                    Vector4 u = uv2[i];
                    w0 = Mathf.Clamp01(u.x);
                    w1 = Mathf.Clamp01(u.w);
                    w2 = Mathf.Clamp01(1f - w0 - w1);
                }

                BiomePreset gp0 = library.GetBiomeByID(id0);
                BiomePreset gp1 = library.GetBiomeByID(id1);
                BiomePreset gp2 = library.GetBiomeByID(id2);
                float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
                float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
                float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;
                float totalEm = (em0 * w0) + (em1 * w1) + (em2 * w2);

                int existingZone = (c.a & 1) != 0 ? ((c.a >> 1) & 7) : 1;
                bool isPulse = (gp0 != null && gp0.enablePulse && w0 > 0.35f) ||
                               (gp1 != null && gp1.enablePulse && w1 > 0.35f) ||
                               (gp2 != null && gp2.enablePulse && w2 > 0.35f);
                int finalZone = isPulse ? 0 : (existingZone == 0 ? 1 : existingZone);

                cols[i].a = GetPackedVertexAlpha(true, totalEm, finalZone);
            }

            mesh.colors32 = cols;
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
            DPT_UndoUtility.NotifyBiomeEmissionRebaked(target, library);
        }

        public static void RebakeAllSceneTerrainEmission(DPT_BiomeLibrary library)
        {
            if (library == null)
            {
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.gameObject != null && DPT_GroundBrushUtility.IsTerrainTile(tile.gameObject))
                {
                    RebakeMeshEmission(tile.gameObject, library);
                }
            }
        }

        public static void SmoothMeshNormals(Mesh mesh, float angleThreshold = 60f)
        {
            if (mesh == null)
            {
                return;
            }

            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int count = verts.Length;

            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            Dictionary<Vector3Int, List<int>> posToVerts = new();
            for (int i = 0; i < count; i++)
            {
                Vector3 p = verts[i];
                Vector3Int pInt = new(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                if (!posToVerts.TryGetValue(pInt, out List<int> list))
                {
                    list = new List<int>(4);
                    posToVerts[pInt] = list;
                }
                list.Add(i);
            }

            float cosThreshold = Mathf.Cos(angleThreshold * Mathf.Deg2Rad);
            Vector3[] smoothNormals = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Vector3 p = verts[i];
                Vector3Int pInt = new(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                List<int> shared = posToVerts[pInt];

                Vector3 currentN = normals[i];
                Vector3 sumN = Vector3.zero;

                for (int s = 0; s < shared.Count; s++)
                {
                    Vector3 otherN = normals[shared[s]];
                    if (Vector3.Dot(currentN, otherN) >= cosThreshold)
                    {
                        sumN += otherN;
                    }
                }

                smoothNormals[i] = sumN.sqrMagnitude > 1e-6f ? sumN.normalized : currentN;
            }

            mesh.normals = smoothNormals;
        }
        private static void MarkOpenBorderSeamVertices(
            int[] tris,
            int[] repIdx,
            List<Vector3> vertsList,
            HashSet<int> tunnelMouthVerts,
            bool[] isSeamVert,
            float halfW,
            float halfL,
            Mesh mesh)
        {
            if (tris == null || tris.Length < 3)
            {
                return;
            }

            (float borderWidth, float borderLength, int borderResolution) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            CanonicalEdgeData borderTopology = DPT_CanonicalTileTopology.GetTopology(borderResolution, DPT_SurfaceTileManager.GetBoundaryMultiplier(mesh));
            Dictionary<long, int> edgeCounts = new(DPT_EdgeKeyComparer.Instance);
            for (int t = 0; t < tris.Length; t += 3)
            {
                long e01 = MakeEdgeKey(repIdx[tris[t]], repIdx[tris[t + 1]]);
                long e12 = MakeEdgeKey(repIdx[tris[t + 1]], repIdx[tris[t + 2]]);
                long e20 = MakeEdgeKey(repIdx[tris[t + 2]], repIdx[tris[t]]);

                edgeCounts[e01] = edgeCounts.TryGetValue(e01, out int c1) ? c1 + 1 : 1;
                edgeCounts[e12] = edgeCounts.TryGetValue(e12, out int c2) ? c2 + 1 : 1;
                edgeCounts[e20] = edgeCounts.TryGetValue(e20, out int c3) ? c3 + 1 : 1;
            }

            int GetBorderSideMask(int idx)
            {
                Vector3 p = vertsList[idx];
                int mask = 0;
                if (Mathf.Abs(Mathf.Abs(p.x) - halfW) <= 0.25f) mask |= 1;
                if (Mathf.Abs(Mathf.Abs(p.z) - halfL) <= 0.25f) mask |= 2;
                return mask;
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                bool QualifiesAsOpenBorderEdge(int a, int b, out int cleanSide)
                {
                    cleanSide = 0;
                    if (tunnelMouthVerts.Contains(a) || tunnelMouthVerts.Contains(b))
                    {
                        return false;
                    }

                    if (!edgeCounts.TryGetValue(MakeEdgeKey(repIdx[a], repIdx[b]), out int c) || c != 1)
                    {
                        return false;
                    }

                    int maskA = GetBorderSideMask(a);
                    int maskB = GetBorderSideMask(b);
                    bool onBorderA = maskA != 0 || DPT_CanonicalTileTopology.IsBorderVertex(a, vertsList, borderTopology, borderWidth, borderLength);
                    bool onBorderB = maskB != 0 || DPT_CanonicalTileTopology.IsBorderVertex(b, vertsList, borderTopology, borderWidth, borderLength);
                    if (!onBorderA || !onBorderB)
                    {
                        return false;
                    }

                    cleanSide = maskA & maskB;
                    return true;
                }

                bool e0 = QualifiesAsOpenBorderEdge(i0, i1, out int side0);
                bool e1 = QualifiesAsOpenBorderEdge(i1, i2, out int side1);
                bool e2 = QualifiesAsOpenBorderEdge(i2, i0, out int side2);

                int qualifyingCount = (e0 ? 1 : 0) + (e1 ? 1 : 0) + (e2 ? 1 : 0);

                bool isGenuineCorner =
                    (e0 && e1 && side0 != 0 && side1 != 0 && (side0 & side1) == 0) ||
                    (e1 && e2 && side1 != 0 && side2 != 0 && (side1 & side2) == 0) ||
                    (e2 && e0 && side2 != 0 && side0 != 0 && (side2 & side0) == 0);

                if (qualifyingCount <= 1 || isGenuineCorner)
                {
                    if (e0) { isSeamVert[i0] = true; isSeamVert[i1] = true; }
                    if (e1) { isSeamVert[i1] = true; isSeamVert[i2] = true; }
                    if (e2) { isSeamVert[i2] = true; isSeamVert[i0] = true; }
                }
                else
                {
                    if (e0 && side0 != 0) { isSeamVert[i0] = true; isSeamVert[i1] = true; }
                    else if (e1 && side1 != 0) { isSeamVert[i1] = true; isSeamVert[i2] = true; }
                    else if (e2 && side2 != 0) { isSeamVert[i2] = true; isSeamVert[i0] = true; }
                }
            }
        }
        public static void RebakeMeshUVsAndTangents(Mesh mesh, Transform transform, bool isSmoothShaded = true)
        {
            if (!DPT_SurfaceVertexSharing.Supports(mesh)) return;
            if (transform != null) DPT_MeshEditingRendering.Prepare(transform.gameObject);
            if (!isSmoothShaded && mesh.normals.Length != mesh.vertexCount)
                DPT_SurfaceVertexSharing.PrepareFaces(mesh, transform);
            var data = new DPT_SurfaceVertexSharing.Buffers(mesh);
            if (!data.hasNormals)
            {
                data.normals.Clear();
                data.normals.AddRange(DPT_SurfaceMathUtility.CalculateTerrainNormals(mesh.vertices, mesh.triangles, isSmoothShaded));
                data.hasNormals = true;
            }
            int count = data.vertices.Count;
            while (data.tangents.Count < count) data.tangents.Add(Vector4.zero);
            data.hasTangents = true;
            while (data.uv[0].Count < count) data.uv[0].Add(Vector4.zero);
            data.uvDimensions[0] = 2;
            Matrix4x4 l2w = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity;
            Matrix4x4 w2l = transform != null ? transform.worldToLocalMatrix : Matrix4x4.identity;
            bool isPlanetoid = transform != null && DPT_SurfaceTileManager.IsPlanetoidTile(transform.gameObject);
            Vector3 center = isPlanetoid && transform.parent != null ? transform.parent.position : Vector3.zero;
            var cornersByChart = new Dictionary<(int vertex, int chart), int>();
            var firstCharts = new Dictionary<int, int>();
            foreach (var triangles in data.triangles)
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    Vector3 w0 = l2w.MultiplyPoint3x4(data.vertices[triangles[t]]);
                    Vector3 w1 = l2w.MultiplyPoint3x4(data.vertices[triangles[t + 1]]);
                    Vector3 w2 = l2w.MultiplyPoint3x4(data.vertices[triangles[t + 2]]);
                    Vector3 face = Vector3.Cross(w1 - w0, w2 - w0).normalized;
                    if (face.sqrMagnitude < 0.001f) face = Vector3.up;
                    float x = Mathf.Abs(face.x), y = Mathf.Abs(face.y), z = Mathf.Abs(face.z);
                    int chart = y >= x && y >= z ? (face.y >= 0f ? 0 : 1) : x >= z ? (face.x >= 0f ? 2 : 3) : (face.z >= 0f ? 4 : 5);
                    float sign = (chart & 1) == 0 ? 1f : -1f;
                    Vector3 uDirection = chart < 2 ? new Vector3(sign, 0f, 0f) : chart < 4 ? new Vector3(0f, 0f, sign) : new Vector3(-sign, 0f, 0f);
                    Vector3 vDirection = chart < 2 ? Vector3.forward : Vector3.up;
                    for (int c = 0; c < 3; c++)
                    {
                        int source = triangles[t + c];
                        if (!cornersByChart.TryGetValue((source, chart), out int vertex))
                        {
                            if (firstCharts.ContainsKey(source)) vertex = data.Clone(source);
                            else { vertex = source; firstCharts.Add(source, chart); }
                            cornersByChart.Add((source, chart), vertex);
                            Vector3 world = l2w.MultiplyPoint3x4(data.vertices[vertex]);
                            Vector3 p = isPlanetoid ? world - center : world;
                            data.uv[0][vertex] = new Vector4(Vector3.Dot(p, uDirection), Vector3.Dot(p, vDirection), 0f, 0f);
                            Vector3 normal = l2w.MultiplyVector(data.normals[vertex]).normalized;
                            if (normal.sqrMagnitude < 0.001f) normal = face;
                            Vector3 tangent;
                            float handedness;
                            if (isPlanetoid) ComputePlanetoidTangent(normal, out tangent, out handedness);
                            else
                            {
                                tangent = (uDirection - Vector3.Dot(uDirection, normal) * normal).normalized;
                                if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.Cross(vDirection, normal).normalized;
                                handedness = Vector3.Dot(Vector3.Cross(normal, tangent), vDirection) < 0f ? -1f : 1f;
                            }
                            Vector3 localTangent = w2l.MultiplyVector(tangent).normalized;
                            data.tangents[vertex] = new Vector4(localTangent.x, localTangent.y, localTangent.z, handedness);
                        }
                        triangles[t + c] = vertex;
                    }
                }
            data.CanonicalizeUniformBiomes();
            data.Compact();
            data.Commit(mesh);
            DPT_SurfaceVertexSharing.LayoutChanged(mesh, transform);
        }
        internal static void ComputePlanetoidTangent(Vector3 normal, out Vector3 tangent, out float handedness)
        {
            if (normal.z < -0.99999f) tangent = Vector3.right;
            else
            {
                float inverse = 1f / (1f + normal.z);
                tangent = new Vector3(1f - normal.x * normal.x * inverse,
                    -normal.x * normal.y * inverse, -normal.x);
            }
            tangent = (tangent - normal * Vector3.Dot(tangent, normal)).normalized;
            handedness = -1f;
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
            EditorApplication.playModeStateChanged -= HandleProcessorPlayModeChanged;
        }
#endif
    }
    public static class DPT_SurfaceVertexSharing
    {
        internal sealed class Buffers
        {
            internal readonly List<Vector3> vertices = new();
            internal readonly List<Vector3> normals = new();
            internal readonly List<Vector4> tangents = new();
            internal readonly List<Color32> colors = new();
            internal readonly List<Color> floatColors = new();
            internal readonly List<Vector4>[] uv = new List<Vector4>[8];
            internal readonly int[] uvDimensions = new int[8];
            internal readonly List<int>[] triangles;
            internal readonly Bounds bounds;
            internal bool hasNormals, hasTangents, hasColors, colorsAreFloat;

            internal Buffers(Mesh mesh)
            {
                bounds = mesh.bounds;
                mesh.GetVertices(vertices); mesh.GetNormals(normals); mesh.GetTangents(tangents);
                hasNormals = normals.Count == vertices.Count;
                hasTangents = tangents.Count == vertices.Count;
                hasColors = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color);
                colorsAreFloat = hasColors && mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Color) != UnityEngine.Rendering.VertexAttributeFormat.UNorm8;
                if (hasColors) { if (colorsAreFloat) mesh.GetColors(floatColors); else mesh.GetColors(colors); }
                for (int c = 0; c < 8; c++)
                {
                    uv[c] = new(); mesh.GetUVs(c, uv[c]);
                    uvDimensions[c] = mesh.HasVertexAttribute((UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + c))
                        ? mesh.GetVertexAttributeDimension((UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + c)) : 0;
                }
                triangles = new List<int>[mesh.subMeshCount];
                for (int s = 0; s < triangles.Length; s++) { triangles[s] = new(); mesh.GetTriangles(triangles[s], s); }
            }

            internal int Clone(int source)
            {
                int next = vertices.Count;
                vertices.Add(vertices[source]);
                if (hasNormals) normals.Add(normals[source]);
                if (hasTangents) tangents.Add(tangents[source]);
                if (hasColors) { if (colorsAreFloat) floatColors.Add(floatColors[source]); else colors.Add(colors[source]); }
                for (int c = 0; c < 8; c++) if (uvDimensions[c] > 0) uv[c].Add(uv[c][source]);
                return next;
            }

            internal bool CanonicalizeUniformBiomes()
            {
                if (!hasColors || colorsAreFloat || uvDimensions[2] != 4) return false;
                bool changed = false;
                for (int i = 0; i < vertices.Count; i++)
                {
                    Color32 color = colors[i]; Vector4 value = uv[2][i];
                    if (color.r != color.g || color.g != color.b || value.y < -99.5f || value.y > -98.5f) continue;
                    if (value.x == 1f && value.w == 0f) continue;
                    value.x = 1f; value.w = 0f; uv[2][i] = value; changed = true;
                }
                return changed;
            }

            internal bool Compact()
            {
                int oldCount = vertices.Count;
                bool[] used = new bool[oldCount];
                foreach (var indices in triangles) foreach (int index in indices) used[index] = true;
                int[] map = new int[oldCount];
                var unique = new Dictionary<int, int>(oldCount, new VertexComparer(this));
                var kept = new List<int>(oldCount);
                for (int i = 0; i < oldCount; i++)
                {
                    if (!used[i]) continue;
                    if (!unique.TryGetValue(i, out int shared)) { shared = kept.Count; unique.Add(i, shared); kept.Add(i); }
                    map[i] = shared;
                }
                if (kept.Count == oldCount) return false;
                foreach (var indices in triangles) for (int i = 0; i < indices.Count; i++) indices[i] = map[indices[i]];
                CompactList(vertices, kept);
                if (hasNormals) CompactList(normals, kept);
                if (hasTangents) CompactList(tangents, kept);
                if (hasColors) { if (colorsAreFloat) CompactList(floatColors, kept); else CompactList(colors, kept); }
                for (int c = 0; c < 8; c++) if (uvDimensions[c] > 0) CompactList(uv[c], kept);
                return true;
            }

            private static void CompactList<T>(List<T> list, List<int> kept)
            {
                for (int i = 0; i < kept.Count; i++) list[i] = list[kept[i]];
                list.RemoveRange(kept.Count, list.Count - kept.Count);
            }

            internal void Commit(Mesh mesh, Vector3[] vertexSnapshot = null)
            {
                mesh.Clear(false);
                mesh.indexFormat = vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                if (vertexSnapshot != null) mesh.SetVertices(vertexSnapshot);
                else mesh.SetVertices(vertices);
                if (hasNormals) mesh.SetNormals(normals);
                if (hasTangents) mesh.SetTangents(tangents);
                if (hasColors) { if (colorsAreFloat) mesh.SetColors(floatColors); else mesh.SetColors(colors); }
                for (int c = 0; c < 8; c++)
                {
                    if (uvDimensions[c] == 2) mesh.SetUVs(c, uv[c].ConvertAll(v => new Vector2(v.x, v.y)));
                    else if (uvDimensions[c] == 3) mesh.SetUVs(c, uv[c].ConvertAll(v => new Vector3(v.x, v.y, v.z)));
                    else if (uvDimensions[c] > 0) mesh.SetUVs(c, uv[c]);
                }
                mesh.subMeshCount = triangles.Length;
                for (int s = 0; s < triangles.Length; s++) mesh.SetTriangles(triangles[s], s, false);
                mesh.bounds = bounds;
            }
        }

        private sealed class VertexComparer : IEqualityComparer<int>
        {
            private readonly Buffers data;
            internal VertexComparer(Buffers data) { this.data = data; }
            public bool Equals(int a, int b)
            {
                if (!data.vertices[a].Equals(data.vertices[b])) return false;
                if (data.hasNormals && !data.normals[a].Equals(data.normals[b])) return false;
                if (data.hasTangents && !data.tangents[a].Equals(data.tangents[b])) return false;
                if (data.hasColors && (data.colorsAreFloat ? !data.floatColors[a].Equals(data.floatColors[b]) : !data.colors[a].Equals(data.colors[b]))) return false;
                for (int c = 0; c < 8; c++) if (data.uvDimensions[c] > 0 && !data.uv[c][a].Equals(data.uv[c][b])) return false;
                return true;
            }
            public int GetHashCode(int index)
            {
                unchecked
                {
                    int hash = data.vertices[index].GetHashCode();
                    if (data.hasNormals) hash = hash * 31 + data.normals[index].GetHashCode();
                    if (data.hasTangents) hash = hash * 31 + data.tangents[index].GetHashCode();
                    if (data.hasColors) hash = hash * 31 + (data.colorsAreFloat ? data.floatColors[index].GetHashCode() : data.colors[index].GetHashCode());
                    for (int c = 0; c < 8; c++) if (data.uvDimensions[c] > 0) hash = hash * 31 + data.uv[c][index].GetHashCode();
                    return hash;
                }
            }
        }

        internal static bool Supports(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount == 0 || mesh.blendShapeCount != 0 ||
                mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.BlendWeight) ||
                mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.BlendIndices)) return false;
            for (int s = 0; s < mesh.subMeshCount; s++) if (mesh.GetTopology(s) != MeshTopology.Triangles) return false;
            return mesh.subMeshCount > 0;
        }

        internal static void LayoutChanged(Mesh mesh, Transform transform)
        {
            if (transform != null) DPT_MeshEditingRendering.Prepare(transform.gameObject);
            DPT_GroundBrushUtility.ClearMeshTopologyCache(mesh);
            DPT_GroundBrushUtility.ClearMeshGeometryCache(mesh);
            DPT_SurfaceMathUtility.InvalidateConnectivityCache(mesh);
            DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(mesh);
            DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
            if (transform != null) DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(transform.gameObject, mesh);
        }

        public static bool CompactMesh(Mesh mesh, Transform transform = null)
        {
            return CompactMesh(mesh, transform, false, out _);
        }

        internal static bool CompactMesh(Mesh mesh, out Vector3[] vertexSnapshot, Transform transform = null)
        {
            return CompactMesh(mesh, transform, true, out vertexSnapshot);
        }

        private static bool CompactMesh(Mesh mesh, Transform transform, bool captureVertices, out Vector3[] vertexSnapshot)
        {
            vertexSnapshot = null;
            if (!Supports(mesh)) return false;
            var data = new Buffers(mesh);
            bool normalized = data.CanonicalizeUniformBiomes();
            bool changed = data.Compact();
            if (changed)
            {
                if (captureVertices) vertexSnapshot = data.vertices.ToArray();
                data.Commit(mesh, vertexSnapshot);
                LayoutChanged(mesh, transform);
            }
            else if (normalized) mesh.SetUVs(2, data.uv[2]);
            return changed;
        }

        public static bool PrepareFaces(Mesh mesh, Transform transform = null, ISet<int> selectedFaces = null)
        {
            if (!Supports(mesh)) return false;
            var cached = mesh.subMeshCount == 1 ? DPT_BrushMeshCache.Get(mesh) : null;
            IList<int> indices = cached != null ? cached.triangles : mesh.triangles;
            int[] uses = null;
            int UseCount(int vertex) => cached != null ? cached.starts[vertex + 1] - cached.starts[vertex] : uses[vertex];
            if (cached == null) { uses = new int[mesh.vertexCount]; foreach (int index in indices) uses[index]++; }
            bool needsSplit = false;
            if (selectedFaces != null)
            {
                foreach (int f in selectedFaces)
                    for (int c = 0; c < 3; c++) if (UseCount(indices[f * 3 + c]) > 1) { needsSplit = true; break; }
            }
            else for (int i = 0; i < indices.Count; i++) if (UseCount(indices[i]) > 1) { needsSplit = true; break; }
            if (!needsSplit) return false;
            if (uses == null)
            {
                uses = new int[mesh.vertexCount];
                for (int v = 0; v < uses.Length; v++) uses[v] = cached.starts[v + 1] - cached.starts[v];
            }
            var data = new Buffers(mesh);
            int face = 0;
            foreach (var triangles in data.triangles)
                for (int t = 0; t < triangles.Count; t += 3, face++)
                {
                    if (selectedFaces != null && !selectedFaces.Contains(face)) continue;
                    for (int c = 0; c < 3; c++)
                    {
                        int source = triangles[t + c];
                        if (uses[source] <= 1) continue;
                        uses[source]--;
                        triangles[t + c] = data.Clone(source);
                    }
                }
            data.Commit(mesh); LayoutChanged(mesh, transform);
            return true;
        }

        public static bool PrepareBrushFaces(Mesh mesh, Transform transform, Vector3 worldCenter, float radius)
        {
            if (!Supports(mesh) || radius <= 0f) return false;
            Vector3 center = transform != null ? transform.InverseTransformPoint(worldCenter) : worldCenter;
            float localRadius = radius / (transform != null ? Mathf.Max(0.0001f, transform.lossyScale.x) : 1f);
            float radiusSquared = localRadius * localRadius;
            if (mesh.bounds.SqrDistance(center) > radiusSquared) return false;
            var cached = DPT_BrushMeshCache.Get(mesh);
            IList<Vector3> vertices = cached != null ? cached.vertices : DPT_GroundBrushUtility.GetCachedVertices(mesh);
            IList<int> indices = cached != null ? cached.triangles : DPT_SurfaceMathUtility.GetCachedTriangles(mesh);
            var selected = new HashSet<int>();
            List<int> candidates = cached?.IncidentTriangles(cached.Query(new Bounds(center, Vector3.one * (localRadius * 2f))));
            int count = candidates != null ? candidates.Count : indices.Count / 3;
            for (int f = 0; f < count; f++)
            {
                int t = candidates != null ? candidates[f] : f * 3;
                if ((vertices[indices[t]] - center).sqrMagnitude <= radiusSquared ||
                    (vertices[indices[t + 1]] - center).sqrMagnitude <= radiusSquared ||
                    (vertices[indices[t + 2]] - center).sqrMagnitude <= radiusSquared) selected.Add(t / 3);
            }
            return selected.Count > 0 && PrepareFaces(mesh, transform, selected);
        }
    }

}

