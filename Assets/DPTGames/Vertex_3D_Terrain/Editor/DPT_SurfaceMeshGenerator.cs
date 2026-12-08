using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public enum TerrainShapePreset
    {
        FlatPlane,
        IslandMountain,
        RiverValley,
        CraterBasin
    }

    public enum PlanetoidShapePreset
    {
        Planetoid,
        Cube
    }

    public enum PlanetoidStructure
    {
        SingleMesh,
        MultiTile
    }

    public enum ContinuousSphereTopology
    {
        CubeSphere,
        Icosphere,
        UVSphere
    }

    public enum SingleMeshPlanetoidShape
    {
        Sphere,
        Cube,
        RoundedCube
    }

    public enum SurfaceSpawnPosition
    {
        WorldOrigin = 0,
        PositionOffset = 3,
        SceneViewCenter = 1,
        GroundSnappedView = 2
    }

    public enum IslandBottomShape
    {
        PointedSpire,
        RoundedBowl,
        SteppedCrag,
        FlatTaper
    }

    public enum IslandPlateauShape
    {
        Circular,
        RoundedSquare,
        OvalLong
    }

    public struct SurfaceNoiseSettings
    {
        public bool enabled;
        public int seed;
        public float strength;
        public float featureSize;
        public int octaves;

        public SurfaceNoiseSettings(bool enabled, int seed, float strength, float featureSize, int octaves)
        {
            this.enabled = enabled;
            this.seed = seed;
            this.strength = Mathf.Max(0f, strength);
            this.featureSize = Mathf.Max(0.01f, featureSize);
            this.octaves = Mathf.Clamp(octaves, 1, 6);
        }

        public readonly bool IsActive => enabled && strength > 0.0001f;
    }

    public static class DPT_SurfaceMeshGenerator
    {
        public static void InitializeGeneratedBiomes(
     Mesh mesh,
     DPT_BiomeLibrary library,
     int biomeID,
     int? secondaryBiomeID = null,
     IReadOnlyList<float> primaryWeights = null,
     SurfacePipelineMode? pipelineMode = null)
        {
            if (mesh == null || mesh.vertexCount == 0)
            {
                return;
            }

            SurfacePipelineMode mode;

            if (pipelineMode.HasValue)
            {
                mode = pipelineMode.Value;
            }
            else
            {
                DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;

                mode = ui != null && ui.brushSettings != null ? ui.brushSettings.pipelineMode : SurfacePipelineMode.TerrainAtlas;
            }

            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery =
                library != null
                    ? library.BeginBiomeQuery(mode)
                    : null;

            BiomePreset primary =
                library != null
                    ? library.GetBiomeByID(biomeID, mode)
                    : null;

            if (primary == null && library != null)
            {
                primary = library.GetActiveBiomes(mode).Find(b => b != null);
            }

            BiomePreset secondary =
                library != null
                    ? library.GetBiomeByID(secondaryBiomeID ?? biomeID, mode)
                    : null;

            secondary ??= primary;

            biomeID =
                primary != null
                    ? primary.id
                    : Mathf.Clamp(biomeID, 0, 255);

            int secondID =
                secondary != null
                    ? secondary.id
                    : Mathf.Clamp(secondaryBiomeID ?? biomeID, 0, 255);

            if (mode == SurfacePipelineMode.DirectVertexColor && primary == null)
            {
                return;
            }

            int count = mesh.vertexCount;

            bool blend =
                biomeID != secondID &&
                primaryWeights != null &&
                primaryWeights.Count == count;

            Color32[] colors = new Color32[count];
            Vector4[] uv2 = new Vector4[count];

            List<Vector4> uv3 =
                mode == SurfacePipelineMode.DirectVertexColor
                    ? new List<Vector4>(count)
                    : null;

            for (int i = 0; i < count; i++)
            {
                float weight =
                    blend
                        ? Mathf.Clamp01(primaryWeights[i])
                        : 1f;

                float otherWeight = 1f - weight;

                float primaryEmission =
                    primary != null
                        ? primary.emissiveIntensity
                        : 0f;

                float secondaryEmission =
                    secondary != null
                        ? secondary.emissiveIntensity
                        : 0f;

                float emission =
                    (primaryEmission * weight) +
                    (secondaryEmission * otherWeight);

                BiomePreset dominant =
                    weight >= 0.5f
                        ? primary
                        : secondary;

                int zone =
                    Mathf.Clamp(
                        dominant != null
                            ? dominant.zoneID
                            : 1,
                        1,
                        7);

                if ((primary != null &&
                     primary.enablePulse &&
                     weight > 0.35f) ||
                    (secondary != null &&
                     secondary.enablePulse &&
                     otherWeight > 0.35f))
                {
                    zone = 0;
                }

                byte alpha =
                    DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(
                        true,
                        emission,
                        zone);

                if (mode == SurfacePipelineMode.TerrainAtlas)
                {
                    colors[i] = new Color32(
                        (byte)biomeID,
                        (byte)secondID,
                        (byte)biomeID,
                        alpha);

                    uv2[i] = new Vector4(
                        weight,
                        -99f,
                        0f,
                        otherWeight);
                }
                else
                {
                    Color32 color =
                        Color.Lerp(
                            secondary.directBaseColor,
                            primary.directBaseColor,
                            weight);

                    color.a = alpha;
                    colors[i] = color;

                    uv2[i] = new Vector4(
                        Mathf.Clamp01(
                            Mathf.Lerp(
                                secondary.ambientOcclusion,
                                primary.ambientOcclusion,
                                weight)),
                        dominant != null
                            ? dominant.featureID
                            : 0f,
                        0f,
                        0f);

                    float scale =
                        Mathf.Floor(
                            Mathf.Lerp(
                                secondary.tilingScale,
                                primary.tilingScale,
                                weight) * 10f);

                    float roughness =
                        Mathf.Clamp(
                            Mathf.Lerp(
                                secondary.roughness,
                                primary.roughness,
                                weight),
                            0f,
                            0.999f);

                    uv3.Add(
                        new Vector4(
                            Mathf.Clamp01(
                                Mathf.Lerp(
                                    secondary.metallic,
                                    primary.metallic,
                                    weight)),
                            scale + roughness,
                            0f,
                            0f));
                }
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2);
            mesh.SetUVs(3, uv3);
            mesh.UploadMeshData(false);

            EditorUtility.SetDirty(mesh);
        }

        public static GameObject CreateTerrainSurface(
            string objectName = "Terrain_Tile_0_0",
            float width = 30f,
            float length = 30f,
            int resolution = 64,
            TerrainShapePreset preset = TerrainShapePreset.FlatPlane,
            DPT_BiomeLibrary library = null,
            SurfaceSpawnPosition spawnPosition = SurfaceSpawnPosition.WorldOrigin,
            string targetFolder = null,
            Vector3? explicitPosition = null,
            Quaternion? explicitRotation = null,
            Transform parent = null,
            bool selectAndFrame = true,
            Material sharedMaterial = null,
            bool saveAssets = true,
            bool highDensityBorders = false,
            bool applySurfaceVariation = true,
            int biomeID = 0)
        {
            resolution = Mathf.Clamp(resolution, 8, 1024);

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Create Terrain Surface");

            Mesh mesh = GenerateStandardTerrainMesh(objectName, width, length, resolution, preset, highDensityBorders);
            DPT_SurfaceTileManager.SetNominalDimensions(mesh, width, length, resolution);

            InitializeGeneratedBiomes(mesh, library, biomeID);

            string sanitizedName = string.IsNullOrWhiteSpace(objectName) ? "DPT_Terrain_Surface" : objectName.Trim().Replace(" ", "_");
            string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(currentSceneName))
            {
                currentSceneName = "UnsavedScene";
            }

            string terrainFolder = string.IsNullOrEmpty(targetFolder)
                ? $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{currentSceneName}/{sanitizedName}"
                : targetFolder;
            EnsureDirectoryExists(terrainFolder);
            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{terrainFolder}/{sanitizedName}_Mesh.asset");
            DPT_TerrainCollisionUtility.EnablePreBake(mesh);
            AssetDatabase.CreateAsset(mesh, assetPath);
            DPT_SurfaceTileManager.SetHighDensityBorders(mesh, highDensityBorders, resolution);
            if (saveAssets)
            {
                AssetDatabase.SaveAssets();
            }
            GameObject go = new(sanitizedName);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            if (parent != null)
            {
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            if (explicitPosition.HasValue)
            {
                go.transform.SetPositionAndRotation(explicitPosition.Value, explicitRotation ?? Quaternion.identity);
            }
            else
            {
                switch (spawnPosition)
                {
                    case SurfaceSpawnPosition.PositionOffset:
                    case SurfaceSpawnPosition.WorldOrigin:
                        go.transform.position = Vector3.zero;
                        break;

                    case SurfaceSpawnPosition.SceneViewCenter:
                        go.transform.position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
                        break;

                    case SurfaceSpawnPosition.GroundSnappedView:
                        if (SceneView.lastActiveSceneView != null)
                        {
                            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
                            go.transform.position = new Vector3(pivot.x, 0f, pivot.z);
                        }
                        else
                        {
                            go.transform.position = Vector3.zero;
                        }
                        break;
                }
            }

            if (applySurfaceVariation)
            {
                ApplyPlanarSurfaceNoise(mesh, go.transform.localToWorldMatrix, GetCurrentSurfaceNoiseSettings());
                if (mc != null)
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mesh;
                }
                if (saveAssets)
                {
                    AssetDatabase.SaveAssets();
                }
            }

            if (sharedMaterial != null)
            {
                if (!go.TryGetComponent(out MeshRenderer mr))
                {
                    mr = go.AddComponent<MeshRenderer>();
                }
                mr.sharedMaterial = sharedMaterial;
                EditorUtility.SetDirty(mr);
            }
            else
            {
                AssignAndSetupMaterial(go, library);
            }

            if (selectAndFrame)
            {
                Selection.activeGameObject = go;
                if (SceneView.lastActiveSceneView != null)
                {
                    _ = SceneView.lastActiveSceneView.FrameSelected();
                }
            }

            Undo.RegisterCreatedObjectUndo(go, "DPT Terrain: Create Terrain Surface");
            return go;
        }

        private static Mesh BuildFlatTriangleMesh(
            string meshName,
            List<Vector3> sharedVerts,
            List<Vector2> sharedUVs,
            List<int> sharedTris,
            List<Color32> sharedColors = null)
        {
            int triCount = sharedTris.Count;
            Vector3[] flatVerts = new Vector3[triCount];
            Vector2[] flatUVs = new Vector2[triCount];
            Color32[] flatColors = new Color32[triCount];
            Vector4[] flatUV2 = new Vector4[triCount];
            int[] flatTris = new int[triCount];

            for (int i = 0; i < triCount; i += 3)
            {
                int i0 = sharedTris[i];
                int i1 = sharedTris[i + 1];
                int i2 = sharedTris[i + 2];

                flatVerts[i] = sharedVerts[i0];
                flatVerts[i + 1] = sharedVerts[i1];
                flatVerts[i + 2] = sharedVerts[i2];

                if (sharedUVs != null && sharedUVs.Count > 0)
                {
                    flatUVs[i] = sharedUVs[i0];
                    flatUVs[i + 1] = sharedUVs[i1];
                    flatUVs[i + 2] = sharedUVs[i2];
                }

                byte id0 = sharedColors != null && sharedColors.Count > i0 ? sharedColors[i0].r : (byte)0;
                byte id1 = sharedColors != null && sharedColors.Count > i1 ? sharedColors[i1].r : (byte)0;
                byte id2 = sharedColors != null && sharedColors.Count > i2 ? sharedColors[i2].r : (byte)0;
                byte alpha = sharedColors != null && sharedColors.Count > i0 && (sharedColors[i0].a & 1) != 0
                    ? sharedColors[i0].a
                    : DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, 0f, 1);

                flatColors[i] = new Color32(id0, id1, id2, alpha);
                flatColors[i + 1] = new Color32(id0, id1, id2, alpha);
                flatColors[i + 2] = new Color32(id0, id1, id2, alpha);

                flatUV2[i] = new Vector4(1f, -99.0f, 0.0f, 0f);
                flatUV2[i + 1] = new Vector4(0f, -99.0f, 0.0f, 1f);
                flatUV2[i + 2] = new Vector4(0f, -99.0f, 0.0f, 0f);

                flatTris[i] = i;
                flatTris[i + 1] = i + 1;
                flatTris[i + 2] = i + 2;
            }

            Vector3[] smoothNormals = DPT_SurfaceMathUtility.CalculateSmoothNormals(flatVerts, flatTris);

            Mesh mesh = new()
            {
                name = $"{meshName}_Mesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                vertices = flatVerts,
                normals = smoothNormals,
                triangles = flatTris,
                uv = flatUVs,
                colors32 = flatColors
            };

            mesh.SetUVs(2, flatUV2);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            DPT_SurfaceMeshProcessor.RebakeMeshUVsAndTangents(mesh, null, true);
            return mesh;
        }

        private static void BuildStandardTerrainSharedTopology(
            float width,
            float length,
            int resolution,
            TerrainShapePreset preset,
            bool highDensityBorders,
            out List<Vector3> verts,
            out List<Vector2> uvs,
            out List<int> triangles)
        {
            int boundaryMultiplier = highDensityBorders ? 2 : 1;
            CanonicalEdgeData topology = DPT_CanonicalTileTopology.GetTopology(resolution, boundaryMultiplier);
            List<Vector3> builtVerts = new(topology.sharedVertexCount);
            List<Vector2> builtUvs = new(topology.sharedVertexCount);

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;

            void AddVertex(float u, float v)
            {
                float px = (u * width) - halfW;
                float pz = (v * length) - halfL;
                float py = CalculatePresetHeight(u, v, width, preset);
                builtVerts.Add(new Vector3(px, py, pz));
                builtUvs.Add(new Vector2(px + halfW, pz + halfL));
            }
            for (int z = 0; z <= resolution; z++)
            {
                float v = (float)z / resolution;
                for (int x = 0; x <= resolution; x++)
                {
                    float u = (float)x / resolution;
                    AddVertex(u, v);
                }
            }

            if (highDensityBorders)
            {
                for (int x = 0; x < resolution; x++)
                {
                    AddVertex((x + 0.5f) / resolution, 0f);
                }
                for (int x = 0; x < resolution; x++)
                {
                    AddVertex((x + 0.5f) / resolution, 1f);
                }
                for (int z = 0; z < resolution; z++)
                {
                    AddVertex(0f, (z + 0.5f) / resolution);
                }
                for (int z = 0; z < resolution; z++)
                {
                    AddVertex(1f, (z + 0.5f) / resolution);
                }
            }

            verts = builtVerts;
            uvs = builtUvs;
            triangles = new List<int>(topology.sharedTriangles);
        }

        public static Mesh GenerateStandardTerrainMesh(
            string objectName,
            float width,
            float length,
            int resolution,
            TerrainShapePreset preset,
            bool highDensityBorders = false)
        {
            BuildStandardTerrainSharedTopology(
                width,
                length,
                resolution,
                preset,
                highDensityBorders,
                out List<Vector3> verts,
                out List<Vector2> uvs,
                out List<int> triangles);

            return BuildFlatTriangleMesh(objectName, verts, uvs, triangles);
        }

        public static SurfaceNoiseSettings GetCurrentSurfaceNoiseSettings()
        {
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            return ui == null
                ? new SurfaceNoiseSettings(false, 12345, 0f, 30f, 3)
                : new SurfaceNoiseSettings(
                    ui.surfaceVariationEnabled,
                    ui.surfaceNoiseSeed,
                    ui.surfaceNoiseStrength,
                    ui.surfaceNoiseFeatureSize,
                    ui.surfaceNoiseOctaves);
        }

        private static Vector2 GetSurfaceNoiseSeedOffset(int seed, int octave, uint salt)
        {
            unchecked
            {
                uint x = (uint)seed;
                x ^= salt + ((uint)octave * 0x9E3779B9u);
                x ^= x >> 16;
                x *= 0x7FEB352D;
                x ^= x >> 15;
                x *= 0x846CA68B;
                x ^= x >> 16;

                uint y = x ^ 0xA511E9B3u;
                y ^= y >> 16;
                y *= 0x7FEB352D;
                y ^= y >> 15;

                return new Vector2(
                    ((x & 0xFFFFu) * 0.01731f) + 137.17f,
                    ((y & 0xFFFFu) * 0.01973f) + 311.93f);
            }
        }

        public static float SampleSurfaceNoise2D(Vector2 position, SurfaceNoiseSettings settings)
        {
            if (!settings.IsActive)
            {
                return 0f;
            }

            float frequency = 1f / Mathf.Max(0.01f, settings.featureSize);
            float amplitude = 1f;
            float totalAmplitude = 0f;
            float value = 0f;
            int octaveCount = Mathf.Clamp(settings.octaves, 1, 6);

            for (int octave = 0; octave < octaveCount; octave++)
            {
                Vector2 offset = GetSurfaceNoiseSeedOffset(settings.seed, octave, 0x68BC21EBu);
                float sample = Mathf.PerlinNoise(
                    (position.x * frequency) + offset.x,
                    (position.y * frequency) + offset.y);

                value += ((sample * 2f) - 1f) * amplitude;
                totalAmplitude += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }

            return totalAmplitude > 0f ? value / totalAmplitude : 0f;
        }

        public static float SampleSurfaceNoise3D(Vector3 position, SurfaceNoiseSettings settings)
        {
            if (!settings.IsActive)
            {
                return 0f;
            }

            float frequency = 1f / Mathf.Max(0.01f, settings.featureSize);
            float amplitude = 1f;
            float totalAmplitude = 0f;
            float value = 0f;
            int octaveCount = Mathf.Clamp(settings.octaves, 1, 6);

            for (int octave = 0; octave < octaveCount; octave++)
            {
                Vector2 xyOffset = GetSurfaceNoiseSeedOffset(settings.seed, octave, 0xA24BAEDCu);
                Vector2 yzOffset = GetSurfaceNoiseSeedOffset(settings.seed, octave, 0x9FB21C65u);
                Vector2 zxOffset = GetSurfaceNoiseSeedOffset(settings.seed, octave, 0xC13FA9A9u);

                float x = position.x * frequency;
                float y = position.y * frequency;
                float z = position.z * frequency;

                float xy = (Mathf.PerlinNoise(x + xyOffset.x, y + xyOffset.y) * 2f) - 1f;
                float yz = (Mathf.PerlinNoise(y + yzOffset.x, z + yzOffset.y) * 2f) - 1f;
                float zx = (Mathf.PerlinNoise(z + zxOffset.x, x + zxOffset.y) * 2f) - 1f;

                value += (xy + yz + zx) / 3f * amplitude;
                totalAmplitude += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }

            return totalAmplitude > 0f ? value / totalAmplitude : 0f;
        }

        private static void RefreshNoiseDeformedMesh(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount == 0)
            {
                return;
            }

            int[] triangles = mesh.triangles;
            Vector3[] vertices = mesh.vertices;
            if (triangles != null && triangles.Length >= 3)
            {
                mesh.normals = DPT_SurfaceMathUtility.CalculateSmoothNormals(vertices, triangles);
            }
            else
            {
                mesh.RecalculateNormals();
            }

            if (mesh.uv != null && mesh.uv.Length == mesh.vertexCount)
            {
                mesh.RecalculateTangents();
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        public static void ApplyPlanarSurfaceNoise(Mesh mesh, Matrix4x4 localToWorld, SurfaceNoiseSettings settings)
        {
            if (mesh == null || !settings.IsActive)
            {
                return;
            }

            Vector3[] vertices = mesh.vertices;
            Dictionary<Vector3, float> displacementCache = new();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 original = vertices[i];
                if (!displacementCache.TryGetValue(original, out float displacement))
                {
                    Vector3 world = localToWorld.MultiplyPoint3x4(original);
                    displacement = SampleSurfaceNoise2D(new Vector2(world.x, world.z), settings) * settings.strength;
                    displacementCache[original] = displacement;
                }
                vertices[i].y = original.y + displacement;
            }

            mesh.vertices = vertices;
            RefreshNoiseDeformedMesh(mesh);
        }

        public static void ApplyPlanetoidSurfaceNoise(
            Mesh mesh,
            Matrix4x4 localToWorld,
            Vector3 planetCenter,
            SurfaceNoiseSettings settings,
            bool useSurfaceNormals = false)
        {
            if (mesh == null || !settings.IsActive)
            {
                return;
            }

            Matrix4x4 worldToLocal = localToWorld.inverse;
            Matrix4x4 normalToWorld = worldToLocal.transpose;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = useSurfaceNormals ? mesh.normals : null;
            bool hasSurfaceNormals = normals != null && normals.Length == vertices.Length;
            Dictionary<Vector3, Vector3> displacedCache = new();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 original = vertices[i];
                if (displacedCache.TryGetValue(original, out Vector3 displacedLocal))
                {
                    vertices[i] = displacedLocal;
                    continue;
                }

                Vector3 world = localToWorld.MultiplyPoint3x4(original);
                Vector3 relative = world - planetCenter;
                if (relative.sqrMagnitude < 0.000001f)
                {
                    displacedCache[original] = original;
                    continue;
                }

                Vector3 displacementDirection = relative.normalized;
                if (hasSurfaceNormals)
                {
                    Vector3 worldNormal = normalToWorld.MultiplyVector(normals[i]);
                    if (worldNormal.sqrMagnitude > 0.000001f)
                    {
                        worldNormal.Normalize();
                        if (Vector3.Dot(worldNormal, relative) < 0f)
                        {
                            worldNormal = -worldNormal;
                        }
                        displacementDirection = worldNormal;
                    }
                }

                float displacement = SampleSurfaceNoise3D(relative, settings) * settings.strength;
                Vector3 displacedWorld = world + (displacementDirection * displacement);
                displacedLocal = worldToLocal.MultiplyPoint3x4(displacedWorld);
                displacedCache[original] = displacedLocal;
                vertices[i] = displacedLocal;
            }

            mesh.vertices = vertices;
            RefreshNoiseDeformedMesh(mesh);
        }

        public static void ApplyPlanetoidSurfaceNoise(
            GameObject surface,
            Vector3 planetCenter,
            SurfaceNoiseSettings settings,
            bool useSurfaceNormals = false)
        {
            if (surface == null || !surface.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null || !settings.IsActive)
            {
                return;
            }

            ApplyPlanetoidSurfaceNoise(
                mf.sharedMesh,
                surface.transform.localToWorldMatrix,
                planetCenter,
                settings,
                useSurfaceNormals);
            if (surface.TryGetComponent(out MeshCollider mc))
            {
                mc.sharedMesh = null;
                mc.sharedMesh = mf.sharedMesh;
            }
        }


        public static float CalculatePresetHeight(float u, float v, float width, TerrainShapePreset preset)
        {
            switch (preset)
            {
                case TerrainShapePreset.IslandMountain:
                    float distFromCenter = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;
                    float mountainFalloff = Mathf.Clamp01(1f - distFromCenter);
                    return (Mathf.SmoothStep(0f, 1f, mountainFalloff) * (width * 0.35f))
                         + ((Mathf.PerlinNoise(u * 8f, v * 8f) - 0.5f) * (width * 0.06f) * mountainFalloff);

                case TerrainShapePreset.RiverValley:
                    float riverDist = Mathf.Abs(u - 0.5f + (Mathf.Sin(v * Mathf.PI * 2f) * 0.12f)) * 2f;
                    return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(riverDist)) * (width * 0.18f);

                case TerrainShapePreset.CraterBasin:
                    float craterDist = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;
                    return craterDist < 0.6f
                        ? -Mathf.Cos(craterDist / 0.6f * Mathf.PI * 0.5f) * (width * 0.15f)
                        : Mathf.Sin((craterDist - 0.6f) * Mathf.PI * 2f) * (width * 0.05f);

                default:
                    return 0f;
            }
        }
        public static Material ResolveDefaultTerrainMaterial(DPT_BiomeLibrary library = null)
        {
            if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.targetObject != null)
            {
                if (DPT_Vertex3DTerrainUI.Instance.targetObject.TryGetComponent(out MeshRenderer r) && r.sharedMaterial != null)
                {
                    return r.sharedMaterial;
                }
            }

            MeshRenderer[] existingRenderers = DPT_EditorCompat.FindSceneObjects<MeshRenderer>(FindObjectsInactive.Exclude);
            foreach (MeshRenderer r in existingRenderers)
            {
                if (r != null && r.sharedMaterial != null && DPT_GroundBrushUtility.IsTerrainTile(r.gameObject))
                {
                    return r.sharedMaterial;
                }
            }

            string sharedMaterialFolder = DPT_GroundAtlasCompiler.SharedMaterialFolder;
            EnsureDirectoryExists(sharedMaterialFolder);

            string matPath = DPT_GroundAtlasCompiler.DefaultMaterialPath;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);

            if (mat == null)
            {
                Shader vcShader = Shader.Find("Shader Graphs/SH_DPT_VCTerrain");
                if (vcShader == null)
                {
                    vcShader = Shader.Find("DPT/SH_DPT_VCTerrain");
                }

                if (vcShader != null)
                {
                    mat = new Material(vcShader) { name = "MAT_Vertex3DTerrain_Default" };
                    AssetDatabase.CreateAsset(mat, matPath);
                    AssetDatabase.SaveAssets();
                }
                else
                {
                    string defaultMatPath = "Assets/DPTGames/Vertex_3D_Terrain/Data/Shared_Materials/MAT_Vertex3DTerrain_Default.mat";
                    Material template = AssetDatabase.LoadAssetAtPath<Material>(defaultMatPath);
                    if (template != null)
                    {
                        mat = new Material(template) { name = "MAT_Vertex3DTerrain_Default" };
                        AssetDatabase.CreateAsset(mat, matPath);
                        AssetDatabase.SaveAssets();
                    }
                }
            }

            if (mat != null)
            {
                if (mat.IsKeywordEnabled("_DETAIL"))
                {
                    mat.DisableKeyword("_DETAIL");
                }
                if (mat.HasProperty("_DETAIL"))
                {
                    mat.SetFloat("_DETAIL", 0.0f);
                }
                if (mat.HasProperty("_Detail"))
                {
                    mat.SetFloat("_Detail", 0.0f);
                }
                if (mat.HasProperty("_Use_Detail"))
                {
                    mat.SetFloat("_Use_Detail", 0.0f);
                }
                if (mat.HasProperty("_USE_DETAIL"))
                {
                    mat.SetFloat("_USE_DETAIL", 0.0f);
                }

                if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
                {
                    mat.EnableKeyword("DPT_PIPELINE_DIRECT");
                    mat.DisableKeyword("DPT_PIPELINE_ATLAS");
                    mat.SetFloat("_PipelineMode", 1.0f);
                }
                else
                {
                    mat.EnableKeyword("DPT_PIPELINE_ATLAS");
                    mat.DisableKeyword("DPT_PIPELINE_DIRECT");
                    mat.SetFloat("_PipelineMode", 0.0f);
                }

                _ = DPT_GroundAtlasCompiler.GetMaterialOutputFolderAndPrefix(mat, out string prefix);
                string atlasFile = $"SYS_{prefix}_MicroAtlas.png";
                string detailFile = $"SYS_{prefix}_DetailArray.asset";

                if (library != null && (!mat.HasProperty("_PipelineMode") || mat.GetFloat("_PipelineMode") < 0.5f))
                {
                    DPT_UndoUtility.RegisterBiomeUndoBinding(library, sharedMaterialFolder, prefix, mat);
                }

                Texture2D microAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{sharedMaterialFolder}/{atlasFile}");
                Texture2DArray detailArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{sharedMaterialFolder}/{detailFile}");

                if ((microAtlas == null || detailArray == null) && library != null)
                {
                    microAtlas = DPT_GroundAtlasCompiler.CompileMicroAtlas(library, sharedMaterialFolder, atlasFile);
                    detailArray = DPT_GroundAtlasCompiler.CompileDetailArray(library, sharedMaterialFolder, detailFile);
                }

                DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(mat, microAtlas, detailArray, library != null ? library.terrainBiomes.Count : 16);
            }

            return mat;
        }

        private static void AssignAndSetupMaterial(GameObject go, DPT_BiomeLibrary library)
        {
            if (go == null)
            {
                return;
            }

            if (!go.TryGetComponent(out MeshRenderer mr))
            {
                mr = go.AddComponent<MeshRenderer>();
            }

            Material mat = ResolveDefaultTerrainMaterial(library);
            if (mat != null)
            {
                mr.sharedMaterial = mat;
                EditorUtility.SetDirty(mr);
            }
        }
        public static void RestoreCleanFlatGeometry(Mesh mesh, int fallbackResolution = 64, TerrainShapePreset preset = TerrainShapePreset.FlatPlane, float width = 0f, float length = 0f, Transform surfaceTransform = null)
        {
            if (mesh == null)
            {
                return;
            }

            if (width <= 0f || length <= 0f)
            {
                (float nomW, float nomL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                if (width <= 0f && nomW > 1f)
                {
                    width = nomW;
                }
                if (length <= 0f && nomL > 1f)
                {
                    length = nomL;
                }
            }

            if (width <= 0f || length <= 0f)
            {
                if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.NewTerrainWidth > 1f && DPT_Vertex3DTerrainUI.Instance.NewTerrainLength > 1f)
                {
                    if (width <= 0f)
                    {
                        width = DPT_Vertex3DTerrainUI.Instance.NewTerrainWidth;
                    }

                    if (length <= 0f)
                    {
                        length = DPT_Vertex3DTerrainUI.Instance.NewTerrainLength;
                    }
                }
            }

            if (width <= 0f || length <= 0f)
            {
                MeshFilter[] allTileFilters = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
                foreach (MeshFilter mf in allTileFilters)
                {
                    if (mf != null && mf.sharedMesh == mesh)
                    {
                        Vector3 myPos = mf.transform.position;
                        foreach (MeshFilter otherMf in allTileFilters)
                        {
                            if (otherMf != null && otherMf != mf && otherMf.sharedMesh != null && DPT_GroundBrushUtility.IsTerrainTile(otherMf.gameObject))
                            {
                                Vector3 diff = otherMf.transform.position - myPos;
                                float diffX = Mathf.Abs(diff.x);
                                float diffZ = Mathf.Abs(diff.z);
                                if (diffX > 1.0f && diffX < 2000f && (width <= 0f || diffX < width))
                                {
                                    width = diffX;
                                }

                                if (diffZ > 1.0f && diffZ < 2000f && (length <= 0f || diffZ < length))
                                {
                                    length = diffZ;
                                }
                            }
                        }
                        break;
                    }
                }
            }

            if (width <= 0f || length <= 0f)
            {
                Vector3[] existingVerts = mesh.vertices;
                if (existingVerts != null && existingVerts.Length > 0)
                {
                    float minX = float.MaxValue, maxX = float.MinValue;
                    float minZ = float.MaxValue, maxZ = float.MinValue;
                    for (int i = 0; i < existingVerts.Length; i++)
                    {
                        if (existingVerts[i].x < minX)
                        {
                            minX = existingVerts[i].x;
                        }

                        if (existingVerts[i].x > maxX)
                        {
                            maxX = existingVerts[i].x;
                        }

                        if (existingVerts[i].z < minZ)
                        {
                            minZ = existingVerts[i].z;
                        }

                        if (existingVerts[i].z > maxZ)
                        {
                            maxZ = existingVerts[i].z;
                        }
                    }
                    if (width <= 0f)
                    {
                        width = maxX - minX;
                    }

                    if (length <= 0f)
                    {
                        length = maxZ - minZ;
                    }
                }
            }
            if (width > 1.0f && Mathf.Abs(width - Mathf.Round(width)) < 0.45f)
            {
                width = Mathf.Round(width);
            }
            if (length > 1.0f && Mathf.Abs(length - Mathf.Round(length)) < 0.45f)
            {
                length = Mathf.Round(length);
            }

            if (width < 1.0f)
            {
                width = mesh.bounds.size.x > 1.0f ? mesh.bounds.size.x : 30f;
            }

            if (length < 1.0f)
            {
                length = mesh.bounds.size.z > 1.0f ? mesh.bounds.size.z : 30f;
            }

            int res = 0;
            if (fallbackResolution is >= 8 and <= 512)
            {
                res = fallbackResolution;
            }
            else
            {
                (_, _, int nomRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                if (nomRes is >= 8 and <= 512)
                {
                    res = nomRes;
                }
            }

            if (res < 8)
            {
                int triCount = mesh.triangles != null ? mesh.triangles.Length / 3 : (int)mesh.GetIndexCount(0) / 3;
                if (triCount > 0)
                {
                    int quadCount = Mathf.Max(1, triCount / 2);
                    int exactR = Mathf.RoundToInt(Mathf.Sqrt(quadCount));
                    if (exactR * exactR * 2 == triCount && exactR >= 8 && exactR <= 512)
                    {
                        res = exactR;
                    }
                }
            }

            if (res < 8 && mesh.vertexCount > 0)
            {
                int vertR = Mathf.RoundToInt(Mathf.Sqrt(mesh.vertexCount)) - 1;
                if ((vertR + 1) * (vertR + 1) == mesh.vertexCount && vertR >= 8 && vertR <= 512)
                {
                    res = vertR;
                }
            }

            if (res < 8)
            {
                res = (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.newTerrainResolution >= 8)
                    ? DPT_Vertex3DTerrainUI.Instance.newTerrainResolution
                    : 64;
            }

            res = Mathf.Clamp(res, 8, 512);
            DPT_SurfaceTileManager.SetNominalDimensions(mesh, width, length, res);

            bool highDensityBorders = DPT_SurfaceTileManager.HasHighDensityBorders(mesh);
            BuildStandardTerrainSharedTopology(
                width,
                length,
                res,
                preset,
                highDensityBorders,
                out List<Vector3> sharedVerts,
                out List<Vector2> sharedUVs,
                out List<int> sharedTris);

            int finalCount = sharedTris.Count;
            Vector3[] flatVerts = new Vector3[finalCount];
            Vector2[] flatUVs = new Vector2[finalCount];
            Color32[] flatColors = new Color32[finalCount];
            Vector4[] flatUV2 = new Vector4[finalCount];
            int[] flatTris = new int[finalCount];

            for (int i = 0; i < finalCount; i += 3)
            {
                int i0 = sharedTris[i];
                int i1 = sharedTris[i + 1];
                int i2 = sharedTris[i + 2];

                flatVerts[i] = sharedVerts[i0];
                flatVerts[i + 1] = sharedVerts[i1];
                flatVerts[i + 2] = sharedVerts[i2];

                flatUVs[i] = sharedUVs[i0];
                flatUVs[i + 1] = sharedUVs[i1];
                flatUVs[i + 2] = sharedUVs[i2];

                byte defaultAlpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, 0f, 1);
                flatColors[i] = new Color32(0, 0, 0, defaultAlpha);
                flatColors[i + 1] = new Color32(0, 0, 0, defaultAlpha);
                flatColors[i + 2] = new Color32(0, 0, 0, defaultAlpha);

                flatUV2[i] = new Vector4(1f, -99.0f, 0.0f, 0f);
                flatUV2[i + 1] = new Vector4(0f, -99.0f, 0.0f, 1f);
                flatUV2[i + 2] = new Vector4(0f, -99.0f, 0.0f, 0f);

                flatTris[i] = i;
                flatTris[i + 1] = i + 1;
                flatTris[i + 2] = i + 2;
            }

            SurfaceNoiseSettings surfaceNoise = GetCurrentSurfaceNoiseSettings();
            if (surfaceTransform != null && surfaceNoise.IsActive)
            {
                Matrix4x4 localToWorld = surfaceTransform.localToWorldMatrix;
                Dictionary<Vector3, float> displacementCache = new();
                for (int i = 0; i < flatVerts.Length; i++)
                {
                    Vector3 original = flatVerts[i];
                    if (!displacementCache.TryGetValue(original, out float displacement))
                    {
                        Vector3 world = localToWorld.MultiplyPoint3x4(original);
                        displacement = SampleSurfaceNoise2D(new Vector2(world.x, world.z), surfaceNoise) * surfaceNoise.strength;
                        displacementCache[original] = displacement;
                    }
                    flatVerts[i].y = original.y + displacement;
                }
            }

            Vector3[] smoothNormals = DPT_SurfaceMathUtility.CalculateSmoothNormals(flatVerts, flatTris);

            mesh.Clear();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = flatVerts;
            mesh.normals = smoothNormals;
            mesh.uv = flatUVs;
            mesh.colors32 = flatColors;
            mesh.SetUVs(2, flatUV2);
            mesh.triangles = flatTris;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            DPT_SurfaceMeshProcessor.RebakeMeshUVsAndTangents(mesh, null, true);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);

            MeshFilter[] allRenderers = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
            foreach (MeshFilter mf in allRenderers)
            {
                if (mf.sharedMesh == mesh && mf.TryGetComponent(out MeshCollider mc))
                {
                    mc.sharedMesh = mesh;
                }
            }
        }
        public static GameObject CreateSingleMeshPlanetoid(
            string objectName = "Planetoid_0",
            float radius = 100f,
            ContinuousSphereTopology topology = ContinuousSphereTopology.CubeSphere,
            int resolution = 64,
            Vector3? center = null,
            DPT_BiomeLibrary library = null,
            string targetFolder = null,
            Transform parent = null,
            bool selectAndFrame = true,
            SingleMeshPlanetoidShape shape = SingleMeshPlanetoidShape.Sphere,
            float roundness = 0.5f,
            int biomeID = 0)
        {
            string sanitizedName = string.IsNullOrWhiteSpace(objectName) ? "Planetoid_0" : objectName.Trim().Replace(" ", "_");
            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Create Continuous Planetoid");
            Mesh mesh = GenerateContinuousPlanetoidMesh(
                sanitizedName,
                radius,
                topology,
                resolution,
                shape,
                roundness);
            DPT_SurfaceTileManager.SetNominalDimensions(mesh, radius * 2f, radius * 2f, resolution);

            InitializeGeneratedBiomes(mesh, library, biomeID);

            string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(currentSceneName))
            {
                currentSceneName = "UnsavedScene";
            }

            string terrainFolder = string.IsNullOrEmpty(targetFolder)
                ? $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{currentSceneName}/{sanitizedName}"
                : targetFolder;
            EnsureDirectoryExists(terrainFolder);

            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{terrainFolder}/{sanitizedName}_Mesh.asset");
            DPT_TerrainCollisionUtility.EnablePreBake(mesh);
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();

            GameObject go = new(sanitizedName);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            if (parent != null)
            {
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            go.transform.position = center ?? (SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero);

            Material sharedMat = ResolveDefaultTerrainMaterial(library);
            if (!go.TryGetComponent(out MeshRenderer mr))
            {
                mr = go.AddComponent<MeshRenderer>();
            }
            mr.sharedMaterial = sharedMat;
            EditorUtility.SetDirty(mr);

            DPT_GroundBrushUtility.TerrainTileContext ctx = new()
            {
                gameObject = go,
                transform = go.transform,
                meshFilter = mf,
                mesh = mesh,
                collider = mc
            };

            bool isSmooth = DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.brushSettings == null || DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded;
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(new List<DPT_GroundBrushUtility.TerrainTileContext> { ctx }, null, isSmooth, library, recordUndo: false);

            if (selectAndFrame)
            {
                Selection.activeGameObject = go;
                if (SceneView.lastActiveSceneView != null)
                {
                    Bounds planetBounds = new(go.transform.position, Vector3.one * (radius * 2.5f));
                    _ = SceneView.lastActiveSceneView.Frame(planetBounds, instant: false);
                }
            }

            Undo.RegisterCreatedObjectUndo(go, "DPT Terrain: Create Continuous Planetoid");
            return go;
        }
        public static void RestoreIslandGeometry(
            Mesh mesh,
            float width,
            float length,
            float depth,
            int resolution,
            IslandBottomShape bottomShape,
            IslandPlateauShape plateauShape,
            float noiseStrength,
            TerrainShapePreset topPreset,
            bool roundEdges = false,
            float edgeRoundness = 2.0f,
            DPT_BiomeLibrary library = null,
            SurfacePipelineMode? pipelineMode = null,
            int topBiomeID = 0,
            int bottomBiomeID = 0,
            float biomeBlendWidth = 3f)
        {
            if (mesh == null)
            {
                return;
            }

            if (width <= 0f || length <= 0f)
            {
                (float nomW, float nomL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                if (width <= 0f)
                {
                    width = nomW > 1f ? nomW : 60f;
                }

                if (length <= 0f)
                {
                    length = nomL > 1f ? nomL : 60f;
                }
            }

            if (depth < 1f)
            {
                depth = 45f;
            }

            if (resolution < 8)
            {
                (_, _, int nomRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                resolution = nomRes is >= 8 and <= 256 ? nomRes : 64;
            }

            resolution = Mathf.Clamp(resolution, 8, 256);
            List<float> topBiomeWeights = new();
            Mesh generated = GenerateFloatingIslandMesh(
                mesh.name,
                width,
                length,
                depth,
                resolution,
                bottomShape,
                plateauShape,
                noiseStrength,
                topPreset,
                roundEdges,
                edgeRoundness,
                topBiomeWeights,
                biomeBlendWidth);

            InitializeGeneratedBiomes(generated, library, topBiomeID, bottomBiomeID,
                topBiomeWeights, pipelineMode);

            mesh.Clear();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = generated.vertices;
            mesh.normals = generated.normals;
            mesh.tangents = generated.tangents;
            mesh.uv = generated.uv;
            mesh.colors32 = generated.colors32;

            List<Vector4> uv2 = new();
            generated.GetUVs(2, uv2);
            mesh.SetUVs(2, uv2);
            List<Vector4> uv3 = new();
            generated.GetUVs(3, uv3);
            mesh.SetUVs(3, uv3);

            mesh.triangles = generated.triangles;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);

            UnityEngine.Object.DestroyImmediate(generated);

            DPT_SurfaceTileManager.SetNominalDimensions(mesh, width, length, resolution);

            MeshFilter[] allRenderers = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
            foreach (MeshFilter mf in allRenderers)
            {
                if (mf.sharedMesh == mesh && mf.TryGetComponent(out MeshCollider mc))
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mesh;
                }
            }
        }

        public static GameObject CreateFloatingIslandSurface(
            string objectName = "Floating_Island_0",
            float width = 60f,
            float length = 60f,
            float depth = 45f,
            int resolution = 64,
            IslandBottomShape bottomShape = IslandBottomShape.PointedSpire,
            IslandPlateauShape plateauShape = IslandPlateauShape.Circular,
            float noiseStrength = 0.35f,
            TerrainShapePreset topPreset = TerrainShapePreset.FlatPlane,
            DPT_BiomeLibrary library = null,
            SurfaceSpawnPosition spawnPosition = SurfaceSpawnPosition.SceneViewCenter,
            string targetFolder = null,
            Vector3? explicitPosition = null,
            Transform parent = null,
            bool selectAndFrame = true,
            Material sharedMaterial = null,
            bool saveAssets = true,
            bool roundEdges = false,
            float edgeRoundness = 2.0f,
            int topBiomeID = 0,
            int bottomBiomeID = 0,
            float biomeBlendWidth = 3f)
        {
            resolution = Mathf.Clamp(resolution, 8, 256);
            string sanitizedName = string.IsNullOrWhiteSpace(objectName) ? "Floating_Island_0" : objectName.Trim().Replace(" ", "_");
            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Create Floating Island");

            List<float> topBiomeWeights = new();
            Mesh mesh = GenerateFloatingIslandMesh(
                sanitizedName,
                width,
                length,
                depth,
                resolution,
                bottomShape,
                plateauShape,
                noiseStrength,
                topPreset,
                roundEdges,
                edgeRoundness,
                topBiomeWeights,
                biomeBlendWidth);

            DPT_SurfaceTileManager.SetNominalDimensions(mesh, width, length, resolution);

            InitializeGeneratedBiomes(mesh, library, topBiomeID, bottomBiomeID, topBiomeWeights);

            string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(currentSceneName))
            {
                currentSceneName = "UnsavedScene";
            }

            string terrainFolder = string.IsNullOrEmpty(targetFolder)
                ? $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{currentSceneName}/{sanitizedName}"
                : targetFolder;
            EnsureDirectoryExists(terrainFolder);

            string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{terrainFolder}/{sanitizedName}_Mesh.asset");
            DPT_TerrainCollisionUtility.EnablePreBake(mesh);
            AssetDatabase.CreateAsset(mesh, assetPath);
            if (saveAssets)
            {
                AssetDatabase.SaveAssets();
            }

            GameObject go = new(sanitizedName);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            if (parent != null)
            {
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            if (explicitPosition.HasValue)
            {
                go.transform.position = explicitPosition.Value;
            }
            else
            {
                switch (spawnPosition)
                {
                    case SurfaceSpawnPosition.PositionOffset:
                    case SurfaceSpawnPosition.WorldOrigin:
                        go.transform.position = Vector3.zero;
                        break;

                    case SurfaceSpawnPosition.SceneViewCenter:
                        go.transform.position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
                        break;

                    case SurfaceSpawnPosition.GroundSnappedView:
                        if (SceneView.lastActiveSceneView != null)
                        {
                            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
                            go.transform.position = new Vector3(pivot.x, 0f, pivot.z);
                        }
                        else
                        {
                            go.transform.position = Vector3.zero;
                        }
                        break;
                }
            }

            Material mat = sharedMaterial != null ? sharedMaterial : ResolveDefaultTerrainMaterial(library);
            if (!go.TryGetComponent(out MeshRenderer mr))
            {
                mr = go.AddComponent<MeshRenderer>();
            }
            mr.sharedMaterial = mat;
            EditorUtility.SetDirty(mr);

            DPT_GroundBrushUtility.TerrainTileContext ctx = new()
            {
                gameObject = go,
                transform = go.transform,
                meshFilter = mf,
                mesh = mesh,
                collider = mc
            };

            bool isSmooth = DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.brushSettings == null || DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded;
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(new List<DPT_GroundBrushUtility.TerrainTileContext> { ctx }, null, isSmooth, library, recordUndo: false);

            if (selectAndFrame)
            {
                Selection.activeGameObject = go;
                if (SceneView.lastActiveSceneView != null)
                {
                    Bounds islandBounds = new(go.transform.position, new Vector3(width * 1.5f, depth * 2f, length * 1.5f));
                    _ = SceneView.lastActiveSceneView.Frame(islandBounds, instant: false);
                }
            }

            Undo.RegisterCreatedObjectUndo(go, "DPT Terrain: Create Floating Island");
            return go;
        }

        public static Mesh GenerateFloatingIslandMesh(
            string meshName,
            float width,
            float length,
            float depth,
            int resolution,
            IslandBottomShape bottomShape,
            IslandPlateauShape plateauShape,
            float noiseStrength,
            TerrainShapePreset topPreset,
            bool roundEdges = false,
            float edgeRoundness = 2.0f,
            List<float> topBiomeWeights = null,
            float biomeBlendWidth = 3f)
        {
            int N = Mathf.Clamp(resolution, 8, 256);
            List<Vector3> sharedVerts = new();
            List<Vector2> sharedUVs = new();
            List<int> sharedTris = new();
            SurfaceNoiseSettings surfaceNoise = GetCurrentSurfaceNoiseSettings();
            List<float> sharedTopWeights = topBiomeWeights != null ? new List<float>() : null;
            float blendWidth = Mathf.Max(0.001f, biomeBlendWidth);

            float TopWeight(float signedRimDistance)
            {
                return Mathf.SmoothStep(0f, 1f, 0.5f + (signedRimDistance / (2f * blendWidth)));
            }

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;
            float maxRoundRadius = Mathf.Max(0.05f, Mathf.Min(Mathf.Min(halfW, halfL) * 0.25f, depth * 0.25f));
            float roundRadius = roundEdges
                ? Mathf.Clamp(edgeRoundness, 0.05f, maxRoundRadius)
                : 0f;
            float nominalGridSpacing =
                Mathf.Min(width, length) / Mathf.Max(1, N);

            int roundedEdgeSegments = roundRadius > 0f
                ? Mathf.Clamp(
                    Mathf.CeilToInt(roundRadius / Mathf.Max(0.001f, nominalGridSpacing)),
                    3,
                    Mathf.Max(3, Mathf.Min(12, N / 4)))
                : 0;

            (float hx, float hz) EvaluatePlateauCoords(float cx, float cz)
            {
                const float redistribution = 0.08f;

                float RedistributeAxis(float value)
                {
                    float value2 = value * value;
                    return value - (redistribution * value * value2 * (1f - value2));
                }

                float qx = RedistributeAxis(cx);
                float qz = RedistributeAxis(cz);

                float qx2 = qx * qx;
                float qz2 = qz * qz;
                float sx = qx * Mathf.Sqrt(Mathf.Max(0f, 1f - (qz2 * 0.5f)));
                float sz = qz * Mathf.Sqrt(Mathf.Max(0f, 1f - (qx2 * 0.5f)));

                return plateauShape switch
                {
                    IslandPlateauShape.Circular => (sx, sz),
                    IslandPlateauShape.RoundedSquare =>
                        (Mathf.Lerp(qx, sx, 0.40f), Mathf.Lerp(qz, sz, 0.40f)),
                    IslandPlateauShape.OvalLong => (sx * 1.35f, sz * 0.75f),
                    _ => (sx, sz)
                };
            }

            void EvaluateRoundedArcByLength(
                float horizontalRadius,
                float verticalRadius,
                float arcFraction,
                out float horizontalFraction,
                out float verticalFraction)
            {
                arcFraction = Mathf.Clamp01(arcFraction);

                if (arcFraction <= 0f)
                {
                    horizontalFraction = 0f;
                    verticalFraction = 0f;
                    return;
                }

                if (arcFraction >= 1f)
                {
                    horizontalFraction = 1f;
                    verticalFraction = 1f;
                    return;
                }

                horizontalRadius = Mathf.Max(0.000001f, horizontalRadius);
                verticalRadius = Mathf.Max(0.000001f, verticalRadius);

                const int arcSamples = 16;
                float previousX = 0f;
                float previousY = 0f;
                float totalLength = 0f;
                for (int s = 1; s <= arcSamples; s++)
                {
                    float phi = s / (float)arcSamples * Mathf.PI * 0.5f;
                    float x = horizontalRadius * Mathf.Sin(phi);
                    float y = verticalRadius * (1f - Mathf.Cos(phi));
                    float dx = x - previousX;
                    float dy = y - previousY;
                    totalLength += Mathf.Sqrt((dx * dx) + (dy * dy));
                    previousX = x;
                    previousY = y;
                }

                float targetLength = totalLength * arcFraction;
                float accumulated = 0f;
                previousX = 0f;
                previousY = 0f;
                float phiFinal = 0f;
                for (int s = 1; s <= arcSamples; s++)
                {
                    float phi = s / (float)arcSamples * Mathf.PI * 0.5f;
                    float x = horizontalRadius * Mathf.Sin(phi);
                    float y = verticalRadius * (1f - Mathf.Cos(phi));
                    float dx = x - previousX;
                    float dy = y - previousY;
                    float segmentLength = Mathf.Sqrt((dx * dx) + (dy * dy));

                    if (accumulated + segmentLength >= targetLength)
                    {
                        float localT = segmentLength > 0.000001f
                            ? (targetLength - accumulated) / segmentLength
                            : 0f;
                        float previousPhi = (s - 1) / (float)arcSamples * Mathf.PI * 0.5f;
                        phiFinal = Mathf.Lerp(previousPhi, phi, localT);
                        break;
                    }

                    accumulated += segmentLength;
                    previousX = x;
                    previousY = y;
                }

                horizontalFraction = Mathf.Sin(phiFinal);
                verticalFraction = 1f - Mathf.Cos(phiFinal);
            }

            int[,] topGrid = new int[N + 1, N + 1];
            for (int z = 0; z <= N; z++)
            {
                float v = (float)z / N;
                float cz = (v * 2f) - 1f;

                for (int x = 0; x <= N; x++)
                {
                    float u = (float)x / N;
                    float cx = (u * 2f) - 1f;

                    (float baseHx, float baseHz) = EvaluatePlateauCoords(cx, cz);
                    float posX = baseHx * halfW;
                    float posZ = baseHz * halfL;
                    float edgeDrop = 0f;

                    if (roundRadius > 0f && roundedEdgeSegments > 0)
                    {
                        int edgeLayer = Mathf.Min(
                            Mathf.Min(x, N - x),
                            Mathf.Min(z, N - z));

                        if (edgeLayer < roundedEdgeSegments)
                        {
                            float squareRadius = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));

                            if (squareRadius > 0.000001f)
                            {
                                float boundaryCx = cx / squareRadius;
                                float boundaryCz = cz / squareRadius;
                                (float boundaryHx, float boundaryHz) =
                                    EvaluatePlateauCoords(boundaryCx, boundaryCz);

                                Vector2 boundaryPoint = new(
                                    boundaryHx * halfW,
                                    boundaryHz * halfL);
                                float innerSquareRadius = Mathf.Clamp01(
                                    1f - (2f * roundedEdgeSegments / Mathf.Max(1f, N)));

                                (float innerHx, float innerHz) = EvaluatePlateauCoords(
                                    boundaryCx * innerSquareRadius,
                                    boundaryCz * innerSquareRadius);

                                Vector2 innerPoint = new(
                                    innerHx * halfW,
                                    innerHz * halfL);
                                float edgeT =
                                    (roundedEdgeSegments - edgeLayer) /
                                    (float)roundedEdgeSegments;

                                float horizontalRadius =
                                    Vector2.Distance(innerPoint, boundaryPoint);

                                EvaluateRoundedArcByLength(
                                    horizontalRadius,
                                    roundRadius,
                                    edgeT,
                                    out float horizontalT,
                                    out float verticalT);

                                Vector2 curvedPoint = Vector2.Lerp(
                                    innerPoint,
                                    boundaryPoint,
                                    horizontalT);

                                posX = curvedPoint.x;
                                posZ = curvedPoint.y;
                                edgeDrop = roundRadius * verticalT;
                            }
                        }
                    }

                    float posY =
                        (CalculatePresetHeight(u, v, width, topPreset) * 0.5f) -
                        edgeDrop;

                    if (surfaceNoise.IsActive)
                    {
                        int edgeLayer = Mathf.Min(
                            Mathf.Min(x, N - x),
                            Mathf.Min(z, N - z));
                        int fadeRows = Mathf.Max(2, Mathf.CeilToInt(N * 0.08f));
                        float edgeFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeLayer / (float)fadeRows));
                        float surfaceN = SampleSurfaceNoise2D(new Vector2(posX, posZ), surfaceNoise);
                        posY += surfaceN * surfaceNoise.strength * edgeFade;
                    }

                    int idx = sharedVerts.Count;
                    sharedVerts.Add(new Vector3(posX, posY, posZ));
                    sharedUVs.Add(new Vector2(posX + halfW, posZ + halfL));
                    if (sharedTopWeights != null)
                    {
                        float squareRadius = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                        float distance = blendWidth;
                        if (squareRadius > 0.000001f)
                        {
                            (float rimHx, float rimHz) = EvaluatePlateauCoords(cx / squareRadius, cz / squareRadius);
                            distance = Vector2.Distance(new Vector2(posX, posZ), new Vector2(rimHx * halfW, rimHz * halfL));
                        }
                        sharedTopWeights.Add(TopWeight(distance));
                    }
                    topGrid[z, x] = idx;
                }
            }

            for (int z = 0; z < N; z++)
            {
                for (int x = 0; x < N; x++)
                {
                    int botLeft = topGrid[z, x];
                    int botRight = topGrid[z, x + 1];
                    int topLeft = topGrid[z + 1, x];
                    int topRight = topGrid[z + 1, x + 1];

                    bool flip = (x + z) % 2 == 1;
                    if (flip)
                    {
                        sharedTris.Add(botLeft);
                        sharedTris.Add(topLeft);
                        sharedTris.Add(topRight);

                        sharedTris.Add(botLeft);
                        sharedTris.Add(topRight);
                        sharedTris.Add(botRight);
                    }
                    else
                    {
                        sharedTris.Add(botLeft);
                        sharedTris.Add(topLeft);
                        sharedTris.Add(botRight);

                        sharedTris.Add(botRight);
                        sharedTris.Add(topLeft);
                        sharedTris.Add(topRight);
                    }
                }
            }

            int apexIdx = sharedVerts.Count;
            sharedVerts.Add(new Vector3(0f, -depth, 0f));
            sharedUVs.Add(new Vector2(halfW, halfL));
            sharedTopWeights?.Add(0f);

            int[,] diagonalVerts = new int[4, N];

            (float taper, float posY) EvaluateBaseUndersideProfile(float v)
            {
                float t;
                float y;
                switch (bottomShape)
                {
                    case IslandBottomShape.PointedSpire:
                        t = Mathf.Pow(Mathf.Clamp01(1f - v), 1.35f);
                        y = -v * depth;
                        break;

                    case IslandBottomShape.RoundedBowl:
                        t = Mathf.Cos(v * Mathf.PI * 0.5f);
                        y = -Mathf.Sin(v * Mathf.PI * 0.5f) * depth;
                        break;

                    case IslandBottomShape.SteppedCrag:
                        float numSteps = 5f;
                        float stepIndex = Mathf.Floor(v * numSteps);
                        float stepFrac = (v * numSteps) - stepIndex;
                        float smoothStep = Mathf.SmoothStep(0f, 1f, stepFrac);
                        float effectiveV = (stepIndex + (smoothStep * 0.35f)) / numSteps;
                        t = Mathf.Pow(Mathf.Clamp01(1f - effectiveV), 1.25f);
                        y = -v * depth;
                        break;

                    case IslandBottomShape.FlatTaper:
                    default:
                        t = 1f - v;
                        y = -v * depth;
                        break;
                }

                return (t, y);
            }

            (float taper, float posY) EvaluateUndersideProfile(float v)
            {
                (float baseTaper, float baseY) = EvaluateBaseUndersideProfile(v);
                if (roundRadius <= 0f)
                {
                    return (baseTaper, baseY);
                }
                float rimV = Mathf.Clamp(
                    Mathf.Max(roundRadius / Mathf.Max(0.001f, depth) * 2.0f, 3f / N),
                    3f / N,
                    0.30f);

                if (v >= rimV)
                {
                    return (baseTaper, baseY);
                }

                (float targetTaper, float targetY) = EvaluateBaseUndersideProfile(rimV);
                float q = Mathf.Clamp01(v / Mathf.Max(0.000001f, rimV));
                float roundedTaper = Mathf.Lerp(1f, targetTaper, q);
                float roundedY = Mathf.Lerp(-roundRadius, targetY, q);
                return (roundedTaper, roundedY);
            }

            int CreateUndersideVertex(float cx, float cz, float v)
            {
                (float hx, float hz) = EvaluatePlateauCoords(cx, cz);
                (float taper, float posY) = EvaluateUndersideProfile(v);

                float posX = hx * halfW * taper;
                float posZ = hz * halfL * taper;
                float rimDistance = new Vector3(posX - (hx * halfW), posY + roundRadius, posZ - (hz * halfL)).magnitude;

                if (noiseStrength > 0.001f && v > 0.001f && v < 0.999f)
                {
                    float envelope = Mathf.Sin(v * Mathf.PI);
                    float freq1 = 0.08f;
                    float freq2 = 0.22f;
                    float n1 = (Mathf.PerlinNoise((posX + 500f) * freq1, (posY + posZ + 500f) * freq1) - 0.5f) * 2f;
                    float n2 = (Mathf.PerlinNoise((posX - posZ + 800f) * freq2, (posY + 800f) * freq2) - 0.5f) * 2f;
                    float combinedNoise = (n1 * 0.7f) + (n2 * 0.3f);

                    float disp = combinedNoise * noiseStrength * (halfW * 0.25f) * envelope;
                    Vector2 hDir = new(hx, hz);
                    if (hDir.sqrMagnitude > 0.001f)
                    {
                        hDir.Normalize();
                        posX += hDir.x * disp;
                        posZ += hDir.y * disp;
                    }
                    posY += combinedNoise * noiseStrength * (depth * 0.10f) * envelope;
                }

                int idx = sharedVerts.Count;
                sharedVerts.Add(new Vector3(posX, posY, posZ));
                sharedUVs.Add(new Vector2(posX + halfW, posZ + halfL));
                sharedTopWeights?.Add(TopWeight(-rimDistance));
                return idx;
            }

            (float rcx, float rcz)[] cornerCoords = new (float, float)[]
            {
                (-1f, 1f),
                (1f, 1f),
                (1f, -1f),
                (-1f, -1f)
            };

            for (int r = 1; r < N; r++)
            {
                float v = (float)r / N;
                for (int d = 0; d < 4; d++)
                {
                    diagonalVerts[d, r] = CreateUndersideVertex(cornerCoords[d].rcx, cornerCoords[d].rcz, v);
                }
            }

            for (int s = 0; s < 4; s++)
            {
                int leftRidge = s;
                int rightRidge = (s + 1) % 4;

                int[][] sideRows = new int[N + 1][];

                sideRows[0] = new int[N + 1];
                for (int j = 0; j <= N; j++)
                {
                    sideRows[0][j] = s switch
                    {
                        0 => topGrid[N, j],
                        1 => topGrid[N - j, N],
                        2 => topGrid[0, N - j],
                        3 => topGrid[j, 0],
                        _ => 0
                    };
                }

                for (int r = 1; r < N; r++)
                {
                    int rowCount = N + 1 - r;
                    sideRows[r] = new int[rowCount];
                    float v = (float)r / N;

                    sideRows[r][0] = diagonalVerts[leftRidge, r];
                    sideRows[r][rowCount - 1] = diagonalVerts[rightRidge, r];

                    for (int j = 1; j < rowCount - 1; j++)
                    {
                        float frac = (float)j / (rowCount - 1);
                        float cx, cz;
                        switch (s)
                        {
                            case 0:
                                cx = -1f + (2f * frac);
                                cz = 1f;
                                break;
                            case 1:
                                cx = 1f;
                                cz = 1f - (2f * frac);
                                break;
                            case 2:
                                cx = 1f - (2f * frac);
                                cz = -1f;
                                break;
                            case 3:
                            default:
                                cx = -1f;
                                cz = -1f + (2f * frac);
                                break;
                        }

                        sideRows[r][j] = CreateUndersideVertex(cx, cz, v);
                    }
                }

                sideRows[N] = new int[] { apexIdx };

                for (int r = 0; r < N; r++)
                {
                    int K = N - r;
                    for (int j = 0; j < K; j++)
                    {
                        int v0 = sideRows[r][j];
                        int v1 = sideRows[r][j + 1];
                        int v2 = sideRows[r + 1][j];
                        sharedTris.Add(v0);
                        sharedTris.Add(v2);
                        sharedTris.Add(v1);

                        if (j + 1 < K)
                        {
                            int v3 = sideRows[r + 1][j + 1];
                            sharedTris.Add(v1);
                            sharedTris.Add(v2);
                            sharedTris.Add(v3);
                        }
                    }
                }
            }

            Mesh mesh = BuildFlatTriangleMesh(meshName, sharedVerts, sharedUVs, sharedTris);
            if (topBiomeWeights != null)
            {
                Dictionary<Vector3, float> weightsByPosition = new(sharedVerts.Count);
                for (int i = 0; i < sharedVerts.Count; i++)
                {
                    weightsByPosition[sharedVerts[i]] = sharedTopWeights[i];
                }

                topBiomeWeights.Clear();
                foreach (Vector3 position in mesh.vertices)
                {
                    topBiomeWeights.Add(weightsByPosition[position]);
                }
            }
            return mesh;
        }

        public static Mesh GenerateContinuousPlanetoidMesh(
            string meshName,
            float radius,
            ContinuousSphereTopology topology,
            int resolution,
            SingleMeshPlanetoidShape shape = SingleMeshPlanetoidShape.Sphere,
            float roundness = 0.5f)
        {
            radius = Mathf.Max(0.001f, radius);

            return shape switch
            {
                SingleMeshPlanetoidShape.Cube =>
                    GenerateWeldedCubePlanetoid(meshName, radius, resolution, 0f),
                SingleMeshPlanetoidShape.RoundedCube =>
                    GenerateWeldedCubePlanetoid(meshName, radius, resolution, Mathf.Clamp01(roundness)),
                _ => GenerateContinuousSphereMesh(meshName, radius, topology, resolution)
            };
        }

        public static Mesh GenerateContinuousSphereMesh(
            string meshName,
            float radius,
            ContinuousSphereTopology topology,
            int resolution)
        {
            return topology switch
            {
                ContinuousSphereTopology.CubeSphere => GenerateWeldedCubeSphere(meshName, radius, resolution),
                ContinuousSphereTopology.Icosphere => GenerateIcosphere(meshName, radius, resolution),
                ContinuousSphereTopology.UVSphere => GenerateUVSphere(meshName, radius, Mathf.Max(8, resolution), Mathf.Max(16, resolution * 2)),
                _ => GenerateWeldedCubeSphere(meshName, radius, resolution)
            };
        }

        private static Mesh GenerateWeldedCubePlanetoid(string name, float radius, int N, float roundness)
        {
            N = Mathf.Clamp(N, 4, 256);
            roundness = Mathf.Clamp01(roundness);

            Mesh mesh = new()
            {
                name = name,
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };

            List<Vector3> vertices = new();
            List<Vector2> uvs = new();
            List<int> triangles = new();
            Dictionary<long, int> pointMap = new();

            (Vector3 fn, Vector3 fr, Vector3 fu)[] faces = new (Vector3, Vector3, Vector3)[]
            {
                (new Vector3(0, 1, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1)),
                (new Vector3(0, -1, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1)),
                (new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(0, 1, 0)),
                (new Vector3(0, 0, -1), new Vector3(-1, 0, 0), new Vector3(0, 1, 0)),
                (new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0)),
                (new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0))
            };

            int GetOrAddVertex(Vector3 cubePoint, int ix, int iy, int iz)
            {
                long key = ((long)ix << 32) | ((long)iy << 16) | (uint)iz;
                if (pointMap.TryGetValue(key, out int existingIdx))
                {
                    return existingIdx;
                }

                float x = cubePoint.x;
                float y = cubePoint.y;
                float z = cubePoint.z;
                float x2 = x * x;
                float y2 = y * y;
                float z2 = z * z;

                float sx = x * Mathf.Sqrt(Mathf.Max(0f, 1f - (y2 * 0.5f) - (z2 * 0.5f) + (y2 * z2 / 3f)));
                float sy = y * Mathf.Sqrt(Mathf.Max(0f, 1f - (z2 * 0.5f) - (x2 * 0.5f) + (z2 * x2 / 3f)));
                float sz = z * Mathf.Sqrt(Mathf.Max(0f, 1f - (x2 * 0.5f) - (y2 * 0.5f) + (x2 * y2 / 3f)));

                Vector3 sphereDirection = new Vector3(sx, sy, sz).normalized;
                Vector3 cubePosition = cubePoint * radius;
                Vector3 spherePosition = sphereDirection * radius;
                Vector3 position = Vector3.Lerp(cubePosition, spherePosition, roundness);

                Vector3 uvDirection = position.sqrMagnitude > 0.000001f
                    ? position.normalized
                    : sphereDirection;

                int index = vertices.Count;
                vertices.Add(position);
                uvs.Add(new Vector2(
                    0.5f + (Mathf.Atan2(uvDirection.z, uvDirection.x) / (2f * Mathf.PI)),
                    0.5f - (Mathf.Asin(Mathf.Clamp(uvDirection.y, -1f, 1f)) / Mathf.PI)));
                pointMap[key] = index;
                return index;
            }

            for (int f = 0; f < faces.Length; f++)
            {
                (Vector3 fn, Vector3 fr, Vector3 fu) = faces[f];
                int[,] gridIndices = new int[N + 1, N + 1];

                for (int r = 0; r <= N; r++)
                {
                    float vFrac = (float)r / N;
                    for (int c = 0; c <= N; c++)
                    {
                        float uFrac = (float)c / N;
                        Vector3 cubePoint = fn +
                                            (fr * ((uFrac * 2f) - 1f)) +
                                            (fu * ((vFrac * 2f) - 1f));

                        int ix = Mathf.RoundToInt((cubePoint.x + 1f) * 0.5f * N);
                        int iy = Mathf.RoundToInt((cubePoint.y + 1f) * 0.5f * N);
                        int iz = Mathf.RoundToInt((cubePoint.z + 1f) * 0.5f * N);
                        gridIndices[r, c] = GetOrAddVertex(cubePoint, ix, iy, iz);
                    }
                }

                for (int r = 0; r < N; r++)
                {
                    for (int c = 0; c < N; c++)
                    {
                        int p00 = gridIndices[r, c];
                        int p10 = gridIndices[r, c + 1];
                        int p11 = gridIndices[r + 1, c + 1];
                        int p01 = gridIndices[r + 1, c];

                        triangles.Add(p00);
                        triangles.Add(p10);
                        triangles.Add(p11);
                        triangles.Add(p00);
                        triangles.Add(p11);
                        triangles.Add(p01);
                    }
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static Mesh GenerateWeldedCubeSphere(string name, float radius, int N)
        {
            N = Mathf.Clamp(N, 4, 256);
            Mesh mesh = new()
            {
                name = name,
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };

            List<Vector3> vertices = new();
            List<Vector3> normals = new();
            List<Vector4> tangents = new();
            List<Vector2> uvs = new();
            List<int> triangles = new();

            Dictionary<long, int> pointMap = new();

            (Vector3 fn, Vector3 fr, Vector3 fu)[] faces = new (Vector3, Vector3, Vector3)[]
            {
                (new Vector3(0, 1, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1)),
                (new Vector3(0, -1, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1)),
                (new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(0, 1, 0)),
                (new Vector3(0, 0, -1), new Vector3(-1, 0, 0), new Vector3(0, 1, 0)),
                (new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0)),
                (new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0))
            };

            int GetOrAddVertex(Vector3 cubePoint, int ix, int iy, int iz)
            {
                long key = ((long)ix << 32) | ((long)iy << 16) | (uint)iz;
                if (pointMap.TryGetValue(key, out int existingIdx))
                {
                    return existingIdx;
                }

                float x = cubePoint.x;
                float y = cubePoint.y;
                float z = cubePoint.z;

                float x2 = x * x;
                float y2 = y * y;
                float z2 = z * z;

                float sx = x * Mathf.Sqrt(Mathf.Max(0f, 1f - (y2 * 0.5f) - (z2 * 0.5f) + (y2 * z2 / 3f)));
                float sy = y * Mathf.Sqrt(Mathf.Max(0f, 1f - (z2 * 0.5f) - (x2 * 0.5f) + (z2 * x2 / 3f)));
                float sz = z * Mathf.Sqrt(Mathf.Max(0f, 1f - (x2 * 0.5f) - (y2 * 0.5f) + (x2 * y2 / 3f)));

                Vector3 sphereNorm = new Vector3(sx, sy, sz).normalized;
                Vector3 pos = sphereNorm * radius;

                int idx = vertices.Count;
                vertices.Add(pos);
                normals.Add(sphereNorm);

                Vector3 tangentVec = Vector3.Cross(Vector3.up, sphereNorm);
                if (tangentVec.sqrMagnitude < 0.001f)
                {
                    tangentVec = Vector3.Cross(Vector3.right, sphereNorm);
                }
                tangentVec = tangentVec.normalized;
                tangents.Add(new Vector4(tangentVec.x, tangentVec.y, tangentVec.z, 1.0f));

                float uCoord = 0.5f + (Mathf.Atan2(sphereNorm.z, sphereNorm.x) / (2f * Mathf.PI));
                float vCoord = 0.5f - (Mathf.Asin(Mathf.Clamp(sphereNorm.y, -1f, 1f)) / Mathf.PI);
                uvs.Add(new Vector2(uCoord, vCoord));

                pointMap[key] = idx;
                return idx;
            }

            for (int f = 0; f < 6; f++)
            {
                (Vector3 fn, Vector3 fr, Vector3 fu) = faces[f];

                int[,] gridIndices = new int[N + 1, N + 1];

                for (int r = 0; r <= N; r++)
                {
                    float vFrac = (float)r / N;
                    for (int c = 0; c <= N; c++)
                    {
                        float uFrac = (float)c / N;
                        Vector3 cubeP = fn + (fr * ((uFrac * 2f) - 1f)) + (fu * ((vFrac * 2f) - 1f));

                        int ix = Mathf.RoundToInt((cubeP.x + 1f) * 0.5f * N);
                        int iy = Mathf.RoundToInt((cubeP.y + 1f) * 0.5f * N);
                        int iz = Mathf.RoundToInt((cubeP.z + 1f) * 0.5f * N);

                        gridIndices[r, c] = GetOrAddVertex(cubeP, ix, iy, iz);
                    }
                }

                for (int r = 0; r < N; r++)
                {
                    for (int c = 0; c < N; c++)
                    {
                        int p00 = gridIndices[r, c];
                        int p10 = gridIndices[r, c + 1];
                        int p11 = gridIndices[r + 1, c + 1];
                        int p01 = gridIndices[r + 1, c];

                        triangles.Add(p00);
                        triangles.Add(p10);
                        triangles.Add(p11);

                        triangles.Add(p00);
                        triangles.Add(p11);
                        triangles.Add(p01);
                    }
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static Mesh GenerateIcosphere(string name, float radius, int subdivisions)
        {
            subdivisions = Mathf.Clamp(subdivisions, 1, 7);
            Mesh mesh = new()
            {
                name = name,
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };

            List<Vector3> verts = new();
            List<int> tris = new();

            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;

            verts.Add(new Vector3(-1f, t, 0f).normalized);
            verts.Add(new Vector3(1f, t, 0f).normalized);
            verts.Add(new Vector3(-1f, -t, 0f).normalized);
            verts.Add(new Vector3(1f, -t, 0f).normalized);

            verts.Add(new Vector3(0f, -1f, t).normalized);
            verts.Add(new Vector3(0f, 1f, t).normalized);
            verts.Add(new Vector3(0f, -1f, -t).normalized);
            verts.Add(new Vector3(0f, 1f, -t).normalized);

            verts.Add(new Vector3(t, 0f, -1f).normalized);
            verts.Add(new Vector3(t, 0f, 1f).normalized);
            verts.Add(new Vector3(-t, 0f, -1f).normalized);
            verts.Add(new Vector3(-t, 0f, 1f).normalized);

            int[] baseTris = new int[]
            {
                0, 11, 5,   0, 5, 1,    0, 1, 7,    0, 7, 10,   0, 10, 11,
                1, 5, 9,    5, 11, 4,   11, 10, 2,  10, 7, 6,   7, 1, 8,
                3, 9, 4,    3, 4, 2,    3, 2, 6,    3, 6, 8,    3, 8, 9,
                4, 9, 5,    2, 4, 11,   6, 2, 10,   8, 6, 7,    9, 8, 1
            };
            tris.AddRange(baseTris);

            Dictionary<long, int> midpointCache = new();

            int GetMidpoint(int p1, int p2)
            {
                long key = p1 < p2 ? ((long)p1 << 32) | (uint)p2 : ((long)p2 << 32) | (uint)p1;
                if (midpointCache.TryGetValue(key, out int mid))
                {
                    return mid;
                }

                Vector3 v1 = verts[p1];
                Vector3 v2 = verts[p2];
                Vector3 middle = (v1 + v2).normalized;

                mid = verts.Count;
                verts.Add(middle);
                midpointCache[key] = mid;
                return mid;
            }

            for (int i = 0; i < subdivisions; i++)
            {
                List<int> newTris = new(tris.Count * 4);
                for (int j = 0; j < tris.Count; j += 3)
                {
                    int v1 = tris[j];
                    int v2 = tris[j + 1];
                    int v3 = tris[j + 2];

                    int a = GetMidpoint(v1, v2);
                    int b = GetMidpoint(v2, v3);
                    int c = GetMidpoint(v3, v1);

                    newTris.Add(v1); newTris.Add(a); newTris.Add(c);
                    newTris.Add(v2); newTris.Add(b); newTris.Add(a);
                    newTris.Add(v3); newTris.Add(c); newTris.Add(b);
                    newTris.Add(a); newTris.Add(b); newTris.Add(c);
                }
                tris = newTris;
            }

            Vector3[] finalVerts = new Vector3[verts.Count];
            Vector3[] normals = new Vector3[verts.Count];
            Vector4[] tangents = new Vector4[verts.Count];
            Vector2[] uvs = new Vector2[verts.Count];

            for (int k = 0; k < verts.Count; k++)
            {
                Vector3 n = verts[k];
                finalVerts[k] = n * radius;
                normals[k] = n;

                Vector3 tVec = Vector3.Cross(Vector3.up, n);
                if (tVec.sqrMagnitude < 0.001f)
                {
                    tVec = Vector3.Cross(Vector3.right, n);
                }
                tVec = tVec.normalized;
                tangents[k] = new Vector4(tVec.x, tVec.y, tVec.z, 1.0f);

                float u = 0.5f + (Mathf.Atan2(n.z, n.x) / (2f * Mathf.PI));
                float v = 0.5f - (Mathf.Asin(Mathf.Clamp(n.y, -1f, 1f)) / Mathf.PI);
                uvs[k] = new Vector2(u, v);
            }

            mesh.SetVertices(finalVerts);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static Mesh GenerateUVSphere(string name, float radius, int rings, int segments)
        {
            rings = Mathf.Clamp(rings, 8, 256);
            segments = Mathf.Clamp(segments, 8, 256);

            Mesh mesh = new()
            {
                name = name,
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };

            List<Vector3> verts = new();
            List<Vector3> norms = new();
            List<Vector4> tangents = new();
            List<Vector2> uvs = new();
            List<int> tris = new();

            verts.Add(new Vector3(0f, radius, 0f));
            norms.Add(Vector3.up);
            tangents.Add(new Vector4(1f, 0f, 0f, 1f));
            uvs.Add(new Vector2(0.5f, 1f));

            for (int r = 1; r < rings; r++)
            {
                float phi = Mathf.PI * r / rings;
                float y = Mathf.Cos(phi);
                float sinPhi = Mathf.Sin(phi);

                for (int s = 0; s < segments; s++)
                {
                    float theta = 2f * Mathf.PI * s / segments;
                    float x = sinPhi * Mathf.Cos(theta);
                    float z = sinPhi * Mathf.Sin(theta);

                    Vector3 norm = new(x, y, z);
                    verts.Add(norm * radius);
                    norms.Add(norm);

                    Vector3 tVec = new(-Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                    tangents.Add(new Vector4(tVec.x, tVec.y, tVec.z, 1f));

                    float u = (float)s / segments;
                    float v = 1f - ((float)r / rings);
                    uvs.Add(new Vector2(u, v));
                }
            }

            int southPoleIdx = verts.Count;
            verts.Add(new Vector3(0f, -radius, 0f));
            norms.Add(Vector3.down);
            tangents.Add(new Vector4(1f, 0f, 0f, 1f));
            uvs.Add(new Vector2(0.5f, 0f));

            for (int s = 0; s < segments; s++)
            {
                int nextS = (s + 1) % segments;
                int i0 = 0;
                int i1 = 1 + s;
                int i2 = 1 + nextS;

                tris.Add(i0);
                tris.Add(i2);
                tris.Add(i1);
            }

            for (int r = 0; r < rings - 2; r++)
            {
                int ringStart = 1 + (r * segments);
                int nextRingStart = ringStart + segments;

                for (int s = 0; s < segments; s++)
                {
                    int nextS = (s + 1) % segments;

                    int p00 = ringStart + s;
                    int p10 = ringStart + nextS;
                    int p01 = nextRingStart + s;
                    int p11 = nextRingStart + nextS;

                    tris.Add(p00);
                    tris.Add(p10);
                    tris.Add(p11);

                    tris.Add(p00);
                    tris.Add(p11);
                    tris.Add(p01);
                }
            }

            int lastRingStart = 1 + ((rings - 2) * segments);
            for (int s = 0; s < segments; s++)
            {
                int nextS = (s + 1) % segments;
                int i0 = lastRingStart + s;
                int i1 = lastRingStart + nextS;
                int i2 = southPoleIdx;

                tris.Add(i0);
                tris.Add(i1);
                tris.Add(i2);
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static void EnsureDirectoryExists(string assetFolder)
        {
            DPT_SurfaceIOUtility.EnsureDirectoryExists(assetFolder);
        }
    }
}
