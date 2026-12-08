using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceChunkUtility
    {
        public const string DefaultLODDirectory = "Assets/DPTGames/Vertex_3D_Terrain/Generated/LODs";

        public struct ChunkGenerationSettings
        {
            public int gridX;
            public int gridZ;
            public float lod1Ratio;
            public float lod2Ratio;
            public float aggression;
            public float lod0ScreenHeight;
            public float lod1ScreenHeight;
            public float lod2ScreenHeight;
            public bool addMeshCollider;
            public bool hideOriginalMesh;
            public bool animateCrossFading;
        }

        public static ChunkGenerationSettings DefaultSettings => new()
        {
            gridX = 2,
            gridZ = 2,
            lod1Ratio = 0.50f,
            lod2Ratio = 0.20f,
            aggression = .35f,
            lod0ScreenHeight = 0.28f,
            lod1ScreenHeight = 0.10f,
            lod2ScreenHeight = 0.02f,
            addMeshCollider = true,
            hideOriginalMesh = true,
            animateCrossFading = true
        };
        public static List<GameObject> GenerateChunksAndLODs(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            ChunkGenerationSettings settings, DPT_BiomeLibrary library = null)
        {
            List<GameObject> createdRoots = new();
            if (tiles == null || tiles.Count == 0)
            {
                return createdRoots;
            }

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Generate Terrain Chunks and LODs");

            try
            {
                for (int i = 0; i < tiles.Count; i++)
                {
                    DPT_GroundBrushUtility.TerrainTileContext tile = tiles[i];
                    if (tile.gameObject == null || tile.mesh == null)
                    {
                        continue;
                    }

                    EditorUtility.DisplayProgressBar(
                                      "Generating Terrain LODs",
                                      $"Processing tile {i + 1}/{tiles.Count}: {tile.gameObject.name}",
                                      (float)i / tiles.Count);

                    GameObject root = GenerateChunksAndLODs(tile.gameObject, settings, refreshAssetDatabase: false, library: library);
                    if (root != null)
                    {
                        createdRoots.Add(root);
                    }
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            return createdRoots;
        }
        public static GameObject GenerateChunksAndLODs(GameObject targetTerrain, ChunkGenerationSettings settings, bool refreshAssetDatabase = true, DPT_BiomeLibrary library = null)
        {
            if (targetTerrain == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Target Selected"), DPT_Localization.T("Please select a Vertex Terrain object in the Hierarchy first."), DPT_Localization.T("OK"));
                return null;
            }

            MeshFilter mf = targetTerrain.GetComponent<MeshFilter>();
            Mesh sourceMesh = mf != null ? mf.sharedMesh : null;
            if (sourceMesh == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Mesh Found"), DPT_Localization.T("Selected GameObject does not have a valid MeshFilter or Mesh."), DPT_Localization.T("OK"));
                return null;
            }

            MeshRenderer mr = targetTerrain.GetComponent<MeshRenderer>();
            Material terrainMat = mr != null ? mr.sharedMaterial : null;

            DPT_ScatterRenderer sourceScatter = FindScatterSource(mf);
            DPT_ScatterProfile profile = sourceScatter != null ? sourceScatter.profile : library != null ? library.scatterProfile : null;
            DPT_TerrainSurfaceTarget sourceTarget = targetTerrain.GetComponent<DPT_TerrainSurfaceTarget>();

            int gridX = Mathf.Clamp(settings.gridX, 1, 8);
            int gridZ = Mathf.Clamp(settings.gridZ, 1, 8);

            Vector3[] origVerts = sourceMesh.vertices;
            int[] origTris = sourceMesh.triangles;
            Vector3[] origNorms = sourceMesh.normals;
            if (origNorms == null || origNorms.Length != origVerts.Length)
            {
                origNorms = DPT_SurfaceMathUtility.CalculateTerrainNormals(origVerts, origTris, true);
                sourceMesh.normals = origNorms;
            }
            Color32[] origColors = sourceMesh.colors32;
            List<Vector4> origUV2 = new();
            sourceMesh.GetUVs(2, origUV2);
            List<Vector4> origUV3 = new();
            sourceMesh.GetUVs(3, origUV3);

            int triCount = origTris.Length / 3;
            if (triCount == 0 || origVerts.Length == 0)
            {
                return null;
            }

            Bounds meshBounds = sourceMesh.bounds;
            Vector3 min = meshBounds.min;
            Vector3 max = meshBounds.max;
            Vector3 size = meshBounds.size;

            float chunkWidthX = size.x / gridX;
            float chunkWidthZ = size.z / gridZ;
            string terrainCleanName = targetTerrain.name.Replace(" ", "_");

            string sourceMeshPath = AssetDatabase.GetAssetPath(sourceMesh);
            string baseFolder = !string.IsNullOrEmpty(sourceMeshPath)
                ? Path.GetDirectoryName(sourceMeshPath).Replace('\\', '/')
                : $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{terrainCleanName}";
            DPT_SurfaceIOUtility.EnsureDirectoryExists($"{baseFolder}/LODs");
            string lodFolder = AssetDatabase.GenerateUniqueAssetPath($"{baseFolder}/LODs/{terrainCleanName}");
            if (!Directory.Exists(lodFolder))
            {
                _ = Directory.CreateDirectory(lodFolder);
                AssetDatabase.Refresh();
            }
            List<int>[] chunkTriIndices = new List<int>[gridX * gridZ];
            for (int i = 0; i < chunkTriIndices.Length; i++)
            {
                chunkTriIndices[i] = new List<int>();
            }

            for (int t = 0; t < triCount; t++)
            {
                int i0 = origTris[t * 3];
                int i1 = origTris[(t * 3) + 1];
                int i2 = origTris[(t * 3) + 2];

                Vector3 v0 = origVerts[i0];
                Vector3 v1 = origVerts[i1];
                Vector3 v2 = origVerts[i2];
                Vector3 centroid = (v0 + v1 + v2) / 3f;

                int cx = Mathf.Clamp(Mathf.FloorToInt((centroid.x - min.x) / Mathf.Max(chunkWidthX, 0.00001f)), 0, gridX - 1);
                int cz = Mathf.Clamp(Mathf.FloorToInt((centroid.z - min.z) / Mathf.Max(chunkWidthZ, 0.00001f)), 0, gridZ - 1);
                int chunkIdx = (cz * gridX) + cx;

                chunkTriIndices[chunkIdx].Add(t);
            }
            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Generate Terrain Chunks and LODs");
            GameObject rootGo = new($"{targetTerrain.name}_LODs");
            rootGo.SetActive(false);
            SceneManager.MoveGameObjectToScene(rootGo, targetTerrain.scene);
            rootGo.transform.SetParent(targetTerrain.transform.parent, false);
            rootGo.transform.SetLocalPositionAndRotation(
                targetTerrain.transform.localPosition, targetTerrain.transform.localRotation);
            rootGo.transform.localScale = targetTerrain.transform.localScale;
            rootGo.layer = targetTerrain.layer;

            int totalChunks = gridX * gridZ;
            int generatedCount = 0;
            int failedLodChunks = 0;
            int stalledLodChunks = 0;
            string stalledLodExample = null;
            try
            {
                for (int cz = 0; cz < gridZ; cz++)
                {
                    for (int cx = 0; cx < gridX; cx++)
                    {
                        int chunkIdx = (cz * gridX) + cx;
                        List<int> triList = chunkTriIndices[chunkIdx];
                        if (triList.Count == 0)
                        {
                            continue;
                        }

                        float progress = (float)generatedCount / totalChunks;
                        EditorUtility.DisplayProgressBar("Generating Terrain LODs", $"Building Chunk [{cx}, {cz}]...", progress);
                        float cMinX = min.x + (cx * chunkWidthX);
                        float cMaxX = (cx == gridX - 1) ? max.x : (cMinX + chunkWidthX);
                        float cMinZ = min.z + (cz * chunkWidthZ);
                        float cMaxZ = (cz == gridZ - 1) ? max.z : (cMinZ + chunkWidthZ);
                        Bounds chunkLocalBounds = new(
                                                    new Vector3((cMinX + cMaxX) * 0.5f, meshBounds.center.y, (cMinZ + cMaxZ) * 0.5f),
                                                    new Vector3(cMaxX - cMinX, size.y + 10f, cMaxZ - cMinZ));
                        List<Vector3> cVerts = new();
                        List<Vector3> cNorms = new();
                        List<Color32> cColors = new();
                        List<Vector4> cUV2 = new();
                        List<Vector4> cUV3 = new();
                        List<int> cTris = new();
                        Dictionary<int, int> origToNew = new();

                        int GetOrAddVert(int origIdx)
                        {
                            if (!origToNew.TryGetValue(origIdx, out int newIdx))
                            {
                                newIdx = cVerts.Count;
                                cVerts.Add(origVerts[origIdx]);
                                cNorms.Add(origNorms[origIdx]);
                                cColors.Add((origColors != null && origColors.Length > origIdx) ? origColors[origIdx] : new Color32(0, 0, 0, 255));
                                cUV2.Add((origUV2 != null && origUV2.Count > origIdx) ? origUV2[origIdx] : new Vector4(1f, -99.0f, 0.0f, 0f));
                                cUV3.Add((origUV3 != null && origUV3.Count > origIdx) ? origUV3[origIdx] : Vector4.zero);
                                origToNew[origIdx] = newIdx;
                            }
                            return newIdx;
                        }

                        for (int k = 0; k < triList.Count; k++)
                        {
                            int t = triList[k];
                            cTris.Add(GetOrAddVert(origTris[t * 3]));
                            cTris.Add(GetOrAddVert(origTris[(t * 3) + 1]));
                            cTris.Add(GetOrAddVert(origTris[(t * 3) + 2]));
                        }

                        Vector3[] flatVerts = cVerts.ToArray();
                        int[] flatTris = cTris.ToArray();

                        Mesh lod0Mesh = new()
                        {
                            name = $"{terrainCleanName}_Chunk_{cx}_{cz}_LOD0",
                            indexFormat = flatVerts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16,
                            vertices = flatVerts,
                            normals = cNorms.ToArray(),
                            colors32 = cColors.ToArray(),
                            triangles = flatTris
                        };
                        lod0Mesh.SetUVs(2, cUV2);
                        if (origUV3.Count > 0)
                        {
                            lod0Mesh.SetUVs(3, cUV3);
                        }

                        DPT_SurfaceMeshProcessor.RebakeMeshUVsAndTangents(lod0Mesh, targetTerrain.transform);
                        lod0Mesh.RecalculateBounds();

                        Mesh lod1Mesh = DPT_SurfaceDecimationUtility.GenerateLODMeshForExport(
                            lod0Mesh, settings.lod1Ratio, lockChunkBorders: true, chunkLocalBounds, borderEpsilon: 0.1f, aggression: settings.aggression);
                        if (lod1Mesh != null)
                        {
                            lod1Mesh.name = $"{terrainCleanName}_Chunk_{cx}_{cz}_LOD1";
                            DPT_SurfaceMeshProcessor.RebakeMeshUVsAndTangents(lod1Mesh, targetTerrain.transform);
                        }

                        Mesh lod2Mesh = DPT_SurfaceDecimationUtility.GenerateLODMeshForExport(
                            lod0Mesh, settings.lod2Ratio, lockChunkBorders: true, chunkLocalBounds, borderEpsilon: 0.1f, aggression: settings.aggression);
                        if (lod2Mesh != null)
                        {
                            lod2Mesh.name = $"{terrainCleanName}_Chunk_{cx}_{cz}_LOD2";
                            DPT_SurfaceMeshProcessor.RebakeMeshUVsAndTangents(lod2Mesh, targetTerrain.transform);
                        }
                        int lod0Triangles = (int)lod0Mesh.GetIndexCount(0) / 3;
                        int lod1Triangles = lod1Mesh != null ? (int)lod1Mesh.GetIndexCount(0) / 3 : lod0Triangles;
                        int lod2Triangles = lod2Mesh != null ? (int)lod2Mesh.GetIndexCount(0) / 3 : lod0Triangles;
                        if (lod1Mesh == null || lod2Mesh == null) failedLodChunks++;
                        int lod2TargetTriangles = Mathf.Max(4, Mathf.RoundToInt(lod0Triangles * Mathf.Clamp01(settings.lod2Ratio)));
                        int requestedFurtherReduction = Mathf.Max(0, lod1Triangles - lod2TargetTriangles);
                        int achievedFurtherReduction = lod1Triangles - lod2Triangles;
                        if (settings.lod2Ratio < settings.lod1Ratio && lod0Triangles > 4 &&
                            requestedFurtherReduction > 0 &&
                            achievedFurtherReduction < Mathf.Max(2, Mathf.CeilToInt(requestedFurtherReduction * 0.1f)))
                        {
                            stalledLodChunks++;
                            stalledLodExample ??= $"Chunk [{cx}, {cz}]: {lod0Triangles} -> {lod1Triangles} -> {lod2Triangles} triangles (LOD2 target {lod2TargetTriangles})";
                        }

                        if (settings.addMeshCollider)
                        {
                            DPT_TerrainCollisionUtility.EnablePreBake(lod0Mesh);
                        }

                        string pLOD0 = $"{lodFolder}/{lod0Mesh.name}.asset";
                        string pLOD1 = $"{lodFolder}/{(lod1Mesh != null ? lod1Mesh.name : "lod1")}.asset";
                        string pLOD2 = $"{lodFolder}/{(lod2Mesh != null ? lod2Mesh.name : "lod2")}.asset";

                        AssetDatabase.CreateAsset(lod0Mesh, pLOD0);
                        if (lod1Mesh != null)
                        {
                            AssetDatabase.CreateAsset(lod1Mesh, pLOD1);
                        }

                        if (lod2Mesh != null)
                        {
                            AssetDatabase.CreateAsset(lod2Mesh, pLOD2);
                        }

                        GameObject chunkGo = new($"Chunk_{cx}_{cz}");
                        chunkGo.transform.SetParent(rootGo.transform, false);
                        GameObject lod0Go = new("LOD0");
                        lod0Go.transform.SetParent(chunkGo.transform, false);
                        MeshFilter mf0 = lod0Go.AddComponent<MeshFilter>();
                        mf0.sharedMesh = lod0Mesh;
                        MeshRenderer mr0 = lod0Go.AddComponent<MeshRenderer>();
                        mr0.sharedMaterial = terrainMat;
                        GameObject lod1Go = new("LOD1");
                        lod1Go.transform.SetParent(chunkGo.transform, false);
                        MeshFilter mf1 = lod1Go.AddComponent<MeshFilter>();
                        mf1.sharedMesh = lod1Mesh != null ? lod1Mesh : lod0Mesh;
                        MeshRenderer mr1 = lod1Go.AddComponent<MeshRenderer>();
                        mr1.sharedMaterial = terrainMat;
                        GameObject lod2Go = new("LOD2");
                        lod2Go.transform.SetParent(chunkGo.transform, false);
                        MeshFilter mf2 = lod2Go.AddComponent<MeshFilter>();
                        mf2.sharedMesh = lod2Mesh != null ? lod2Mesh : lod0Mesh;
                        MeshRenderer mr2 = lod2Go.AddComponent<MeshRenderer>();
                        mr2.sharedMaterial = terrainMat;
                        LODGroup lodGroup = chunkGo.AddComponent<LODGroup>();
                        LOD[] lods = new LOD[3];
                        lods[0] = new LOD(settings.lod0ScreenHeight, new Renderer[] { mr0 });
                        lods[1] = new LOD(settings.lod1ScreenHeight, new Renderer[] { mr1 });
                        lods[2] = new LOD(settings.lod2ScreenHeight, new Renderer[] { mr2 });
                        lods[0].screenRelativeTransitionHeight = Mathf.Clamp(settings.lod0ScreenHeight, 0.002f, 1f);
                        lods[1].screenRelativeTransitionHeight = Mathf.Clamp(settings.lod1ScreenHeight, 0.001f, lods[0].screenRelativeTransitionHeight - 0.001f);
                        lods[2].screenRelativeTransitionHeight = Mathf.Clamp(settings.lod2ScreenHeight, 0f, lods[1].screenRelativeTransitionHeight - 0.001f);
                        lodGroup.SetLODs(lods);

                        if (settings.animateCrossFading)
                        {
                            lodGroup.fadeMode = LODFadeMode.CrossFade;
                            lodGroup.animateCrossFading = true;
                        }

                        lodGroup.RecalculateBounds();
                        if (settings.addMeshCollider)
                        {
                            MeshCollider mc = chunkGo.AddComponent<MeshCollider>();
                            mc.sharedMesh = lod0Mesh;
                            BakeChunkData(chunkGo, mc.sharedMesh, library, lodFolder,
                                lod0Mesh.name + "_Collision", false, sourceTarget);
                            chunkGo.GetComponent<DPT_TerrainSurfaceTarget>().materialSource = mr0;
                        }
                        if (profile != null)
                        {
                            BakeChunkData(lod0Go, lod0Mesh, library, lodFolder, lod0Mesh.name, true, sourceTarget);
                            DPT_ScatterRenderer scatter = chunkGo.AddComponent<DPT_ScatterRenderer>();
                            if (sourceScatter != null)
                            {
                                EditorUtility.CopySerialized(sourceScatter, scatter);
                            }

                            scatter.profile = profile;
                            scatter.terrainRoot = chunkGo.transform;
                            scatter.sources = new[] { mf0 };
                            Transform up = sourceScatter != null
                                ? sourceScatter.upReference != null ? sourceScatter.upReference
                                    : sourceScatter.terrainRoot != null ? sourceScatter.terrainRoot : sourceScatter.transform
                                : targetTerrain.transform;
                            if (sourceScatter != null && sourceScatter.slopeUp != DPT_ScatterRenderer.UpMode.WorldUp)
                            {
                                GameObject reference = new("Scatter Up Reference");
                                reference.transform.SetParent(chunkGo.transform, false);
                                reference.transform.SetPositionAndRotation(up.position, up.rotation);
                                scatter.upReference = reference.transform;
                            }
                            else
                            {
                                scatter.upReference = null;
                            }
                        }
                        foreach (Transform child in chunkGo.GetComponentsInChildren<Transform>(true))
                        {
                            child.gameObject.layer = targetTerrain.layer;
                        }

                        generatedCount++;
                    }
                }

                if (failedLodChunks > 0 || stalledLodChunks > 0)
                {
                    Debug.LogWarning($"{targetTerrain.name}: LOD2 provided little or no additional reduction on " +
                        $"{stalledLodChunks}/{generatedCount} chunks; {failedLodChunks} chunks returned a null LOD " +
                        $"{stalledLodExample} " +
                        "Protected boundaries, paint or surface geometry may limit the achievable triangle reduction.",
                        targetTerrain);
                }

                if (settings.hideOriginalMesh)
                {
                    Undo.RecordObject(targetTerrain, "Hide Original Terrain Mesh");
                    targetTerrain.SetActive(false);
                }

                rootGo.SetActive(true);
                Undo.RegisterCreatedObjectUndo(rootGo, "DPT Terrain: Generate Terrain Chunks and LODs");
                if (sourceScatter != null && sourceScatter.isActiveAndEnabled)
                {
                    sourceScatter.RefreshSources();
                }

                if (refreshAssetDatabase)
                {
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }

                Selection.activeGameObject = rootGo;
                return rootGo;
            }
            finally
            {
                if (refreshAssetDatabase)
                {
                    EditorUtility.ClearProgressBar();
                }
            }
        }
        private static DPT_ScatterRenderer FindScatterSource(MeshFilter source)
        {
            foreach (DPT_ScatterRenderer renderer in source.GetComponentsInParent<DPT_ScatterRenderer>(true))
            {
                if (renderer.UsesSource(source))
                {
                    return renderer;
                }
            }

            foreach (DPT_ScatterRenderer renderer in DPT_EditorCompat.FindSceneObjects<DPT_ScatterRenderer>(FindObjectsInactive.Include))
            {
                if (renderer.gameObject.scene == source.gameObject.scene && renderer.UsesSource(source))
                {
                    return renderer;
                }
            }

            return null;
        }

        private static void BakeChunkData(GameObject target, Mesh mesh, DPT_BiomeLibrary library,
            string folder, string name, bool scatter, DPT_TerrainSurfaceTarget original)
        {
            DPT_TerrainSurfaceData data = DPT_SurfaceDataBaker.BakeSurfaceDataForMesh(target, mesh, library, folder, scatter, name, saveAssets: false, recordUndo: false);
            if (data != null && library == null && original != null && original.surfaceData != null)
            {
                data.biomeNames = original.surfaceData.biomeNames;
                EditorUtility.SetDirty(data);
            }
        }
    }
}
