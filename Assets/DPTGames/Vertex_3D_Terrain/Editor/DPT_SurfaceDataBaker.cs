using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceDataBaker
    {
        public static DPT_TerrainSurfaceData BakeSurfaceDataForObject(GameObject terrainObj, DPT_BiomeLibrary library, string targetFolder = null, bool? includeScatterGeometry = null)
        {
            MeshFilter filter = terrainObj != null ? terrainObj.GetComponent<MeshFilter>() : null;
            return BakeSurfaceDataForMesh(terrainObj, filter != null ? filter.sharedMesh : null,
                library, targetFolder, includeScatterGeometry);
        }
        public static DPT_TerrainSurfaceData BakeSurfaceDataForMesh(GameObject terrainObj, Mesh mesh,
            DPT_BiomeLibrary library, string targetFolder = null, bool? includeScatterGeometry = null,
            string assetName = null, bool saveAssets = true, bool recordUndo = true)
        {
            if (terrainObj == null || mesh == null) return null;
            if (!mesh.isReadable)
            {
                Debug.LogError("[Surface Data Baker] Enable Read/Write on the source mesh while baking. The saved surface data can be used after Read/Write is disabled.", terrainObj);
                return null;
            }
            MeshCollider collider = terrainObj.GetComponentInParent<MeshCollider>(true);
            if (collider != null)
            {
                DPT_TerrainCollisionUtility.EnablePreBake(collider.sharedMesh, collider.convex);
            }
            string terrainName = (assetName ?? terrainObj.name).Trim().Replace(" ", "_");
            if (string.IsNullOrEmpty(targetFolder))
            {
                string meshPath = AssetDatabase.GetAssetPath(mesh);
                targetFolder = !string.IsNullOrEmpty(meshPath)
                    ? System.IO.Path.GetDirectoryName(meshPath).Replace('\\', '/')
                    : $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{terrainName}";
            }

            DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);

            string assetPath = $"{targetFolder}/{terrainName}_SurfaceData.asset";
            int[] triangles = mesh.triangles;
            int triCount = triangles.Length / 3;
            Color32[] colors = mesh.colors32;
            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);

            byte[] dustingZones = new byte[triangles.Length];
            for (int corner = 0; corner < triangles.Length; corner++)
            {
                int vertex = triangles[corner];
                dustingZones[corner] = colors != null && vertex < colors.Length
                    ? DPT_TerrainSurfaceData.DecodeDustingZone(colors[vertex].a) : (byte)0;
            }

            byte[] biomes = new byte[triCount];
            byte[] candBiomes = new byte[triCount * 3];
            byte[] candWeights = new byte[triCount * 2];
            Dictionary<int, float> weights = new();

            void AddWeight(int id, float w)
            {
                if (w > 0.001f)
                {
                    weights[id] = weights.TryGetValue(id, out float current) ? current + w : w;
                }
            }

            void Accumulate(int vertIdx)
            {
                if (colors != null && vertIdx < colors.Length)
                {
                    Color32 c = colors[vertIdx];
                    Vector4 u = (uv2 != null && vertIdx < uv2.Count) ? uv2[vertIdx] : new Vector4(1f, -99f, 0f, 0f);
                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    AddWeight(c.r, w0);
                    AddWeight(c.g, w1);
                    AddWeight(c.b, w2);
                }
            }

            Dictionary<int, int> biomePriorities = new();
            if (library != null && library.terrainBiomes != null)
            {
                for (int i = 0; i < library.terrainBiomes.Count; i++)
                {
                    BiomePreset bp = library.terrainBiomes[i];
                    if (bp != null)
                    {
                        biomePriorities[bp.id] = bp.surfacePriority;
                    }
                }
            }

            const float MIN_PRESENCE_THRESHOLD = 0.10f;
            for (int t = 0; t < triCount; t++)
            {
                int baseIdx = t * 3;
                int i0 = triangles[baseIdx];
                int i1 = triangles[baseIdx + 1];
                int i2 = triangles[baseIdx + 2];

                weights.Clear();

                Accumulate(i0);
                Accumulate(i1);
                Accumulate(i2);

                float totalW = 0f;
                foreach (KeyValuePair<int, float> kvp in weights)
                {
                    totalW += kvp.Value;
                }

                int dominantID = 0;
                int highestPriority = int.MinValue;
                float maxWeightInHighestPriority = -1f;

                int fallbackID = 0;
                float fallbackMaxW = -1f;

                foreach (KeyValuePair<int, float> kvp in weights)
                {
                    int bID = kvp.Key;
                    float w = kvp.Value;

                    if (w > fallbackMaxW)
                    {
                        fallbackMaxW = w;
                        fallbackID = bID;
                    }

                    float normW = totalW > 0.0001f ? (w / totalW) : 0f;
                    if (normW >= MIN_PRESENCE_THRESHOLD)
                    {
                        _ = biomePriorities.TryGetValue(bID, out int prio);

                        if (prio > highestPriority)
                        {
                            highestPriority = prio;
                            dominantID = bID;
                            maxWeightInHighestPriority = w;
                        }
                        else if (prio == highestPriority && w > maxWeightInHighestPriority)
                        {
                            dominantID = bID;
                            maxWeightInHighestPriority = w;
                        }
                    }
                }

                if (highestPriority == int.MinValue)
                {
                    dominantID = fallbackID;
                }

                biomes[t] = (byte)Mathf.Clamp(dominantID, 0, 255);
                int candBase = t * 3;
                int weightBase = t * 2;
                int slot = 0;
                List<KeyValuePair<int, float>> sortedWeights = new(weights);
                sortedWeights.Sort((a, b) => b.Value.CompareTo(a.Value));

                foreach (KeyValuePair<int, float> kvp in sortedWeights)
                {
                    if (slot >= 3)
                    {
                        break;
                    }

                    candBiomes[candBase + slot] = (byte)Mathf.Clamp(kvp.Key, 0, 255);
                    if (slot < 2)
                    {
                        float normW = totalW > 0.0001f ? (kvp.Value / totalW) : 0f;
                        candWeights[weightBase + slot] = (byte)Mathf.RoundToInt(normW * 255.0f);
                    }
                    slot++;
                }
            }

            bool bakeScatter = includeScatterGeometry ?? (library != null && library.scatterProfile != null ||
            terrainObj.GetComponentInParent<DPT_ScatterRenderer>() is DPT_ScatterRenderer scatterRenderer && scatterRenderer.profile != null);
            Vector3[] scatterVertices = bakeScatter ? mesh.vertices : null;
            Vector3[] scatterNormals = bakeScatter ? mesh.normals : null;
            Vector4[] scatterUV = bakeScatter ? uv2.ToArray() : null;

            string[] names = new string[library != null && library.terrainBiomes != null ? library.terrainBiomes.Count : 0];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = (library != null && library.terrainBiomes[i] != null && !string.IsNullOrEmpty(library.terrainBiomes[i].name))
                    ? library.terrainBiomes[i].name
                    : $"Biome_{i}";
            }
            DPT_TerrainSurfaceData dataAsset = AssetDatabase.LoadAssetAtPath<DPT_TerrainSurfaceData>(assetPath);
            if (dataAsset == null)
            {
                dataAsset = ScriptableObject.CreateInstance<DPT_TerrainSurfaceData>();
                try
                {
                    AssetDatabase.CreateAsset(dataAsset, assetPath);
                    if (!EditorUtility.IsPersistent(dataAsset)) return null;
                }
                finally
                {
                    if (dataAsset != null && !EditorUtility.IsPersistent(dataAsset)) Object.DestroyImmediate(dataAsset);
                }
            }

            dataAsset.terrainName = terrainName;
            dataAsset.totalTriangles = triCount;
            dataAsset.triangleBiomes = biomes;
            dataAsset.triangleDustingZones = dustingZones;
            dataAsset.candidateBiomes = candBiomes;
            dataAsset.candidateWeights = candWeights;
            dataAsset.scatterSourceMesh = mesh;
            dataAsset.scatterVertices = scatterVertices;
            dataAsset.scatterNormals = scatterNormals;
            dataAsset.scatterTriangles = bakeScatter ? triangles : null;
            dataAsset.scatterColors = bakeScatter ? colors : null;
            dataAsset.scatterUV = scatterUV;
            dataAsset.biomeNames = names;

            EditorUtility.SetDirty(dataAsset);
            if (saveAssets) AssetDatabase.SaveAssets();

            if (!terrainObj.TryGetComponent(out DPT_TerrainSurfaceTarget target))
            {
                if (Undo.isProcessing) return dataAsset;
                target = Undo.AddComponent<DPT_TerrainSurfaceTarget>(terrainObj);
            }
            else if (recordUndo)
            {
                Undo.RecordObject(target, "Assign Surface Data");
            }

            if (target != null)
            {
                target.surfaceData = dataAsset;
                EditorUtility.SetDirty(target);
                EditorUtility.SetDirty(terrainObj);
            }

            DPT_ScatterRenderer.NotifyMeshChanged(mesh);
            return dataAsset;
        }
        public static int BakeAllActiveTiles(List<DPT_Vertex3DTerrainUI.TerrainTileEntry> tiles, DPT_BiomeLibrary library)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return 0;
            }

            int bakedCount = 0;
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i] != null && tiles[i].isActive && tiles[i].tile != null)
                {
                    GameObject tileObj = tiles[i].tile;
                    DPT_TerrainSurfaceData data = BakeSurfaceDataForObject(tileObj, library);
                    if (data != null)
                    {
                        bakedCount++;
                    }
                }
            }
            return bakedCount;
        }
    }
}
