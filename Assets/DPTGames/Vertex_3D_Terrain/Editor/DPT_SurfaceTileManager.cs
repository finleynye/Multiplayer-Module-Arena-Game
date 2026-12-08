using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_SurfaceTileManager
    {

        public enum NeighborDirection
        {
            North_PosZ,
            South_NegZ,
            East_PosX,
            West_NegX
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, (float w, float l, int res)> _nominalDimensionsCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, int> _boundaryMultiplierCache = new();
        private const string HighDensityBorderLabel = "DPT_HighDensityBorders_x2";
        private const string BaseResolutionLabelPrefix = "DPT_BaseResolution_";
        private const string SingleMeshTopologyLabelPrefix = "DPT_SphereTopology_";
        private const string SingleMeshResolutionLabelPrefix = "DPT_SphereResolution_";
        private const string SingleMeshRadiusLabelPrefix = "DPT_SphereRadius_";
        private const string SingleMeshShapeLabelPrefix = "DPT_PlanetoidShape_";
        private const string SingleMeshRoundnessLabelPrefix = "DPT_PlanetoidRoundness_";

        public static bool HasHighDensityBorders(Mesh mesh)
        {
            if (mesh == null)
            {
                return false;
            }

            EntityId meshId = mesh.GetEntityId();
            if (_boundaryMultiplierCache.TryGetValue(meshId, out int cachedMultiplier) && cachedMultiplier >= 2)
            {
                return true;
            }

            string path = AssetDatabase.GetAssetPath(mesh);
            if (!string.IsNullOrEmpty(path))
            {
                string[] labels = AssetDatabase.GetLabels(mesh);
                for (int i = 0; i < labels.Length; i++)
                {
                    if (string.Equals(labels[i], HighDensityBorderLabel, StringComparison.Ordinal))
                    {
                        _boundaryMultiplierCache[meshId] = 2;
                        return true;
                    }
                }
            }
            if (TryInferHighDensityBorderTopology(mesh))
            {
                _boundaryMultiplierCache[meshId] = 2;
                return true;
            }

            _boundaryMultiplierCache[meshId] = 1;
            return false;
        }

        private static bool TryInferHighDensityBorderTopology(Mesh mesh, int baseResolutionHint = -1)
        {
            return TryInferHighDensityBorderBaseResolution(mesh, baseResolutionHint, out _);
        }

        private static bool TryInferHighDensityBorderBaseResolution(
            Mesh mesh,
            int baseResolutionHint,
            out int inferredBaseResolution)
        {
            inferredBaseResolution = 0;
            if (mesh == null || mesh.vertexCount <= 0 || mesh.subMeshCount == 0)
            {
                return false;
            }

            int vertexCount = mesh.vertexCount;
            int indexCount = (int)mesh.GetIndexCount(0);
            if (indexCount != vertexCount || vertexCount % 3 != 0)
            {
                return false;
            }

            bool MatchesDenseResolution(int baseResolution)
            {
                if (baseResolution is < 4 or > 1024)
                {
                    return false;
                }

                CanonicalEdgeData dense = DPT_CanonicalTileTopology.GetTopology(baseResolution, 2);
                return dense != null && dense.flatVertexCount == vertexCount;
            }

            if (baseResolutionHint >= 4 && MatchesDenseResolution(baseResolutionHint))
            {
                inferredBaseResolution = baseResolutionHint;
                return true;
            }

            if (TryGetStoredBaseResolution(mesh, out int storedResolution) && MatchesDenseResolution(storedResolution))
            {
                inferredBaseResolution = storedResolution;
                return true;
            }
            double root = Math.Sqrt((vertexCount / 6.0) + 1.0);
            int solvedResolution = Mathf.RoundToInt((float)root) - 1;
            if (MatchesDenseResolution(solvedResolution))
            {
                inferredBaseResolution = solvedResolution;
                return true;
            }

            return false;
        }

        public static void SetHighDensityBorders(Mesh mesh, bool enabled, int baseResolution = -1)
        {
            if (mesh == null)
            {
                return;
            }
            _boundaryMultiplierCache[mesh.GetEntityId()] = enabled ? 2 : 1;

            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            string[] existing = AssetDatabase.GetLabels(mesh);
            List<string> labels = new(existing.Length + 2);
            bool foundDensityLabel = false;

            for (int i = 0; i < existing.Length; i++)
            {
                string label = existing[i];

                if (string.Equals(label, HighDensityBorderLabel, StringComparison.Ordinal))
                {
                    foundDensityLabel = true;
                    if (!enabled)
                    {
                        continue;
                    }
                }

                if (label.StartsWith(BaseResolutionLabelPrefix, StringComparison.Ordinal))
                {
                    if (!enabled)
                    {
                        continue;
                    }
                    if (baseResolution >= 4)
                    {
                        continue;
                    }
                }

                labels.Add(label);
            }

            if (enabled && !foundDensityLabel)
            {
                labels.Add(HighDensityBorderLabel);
            }

            if (enabled && baseResolution >= 4)
            {
                labels.Add(BaseResolutionLabelPrefix + Mathf.Clamp(baseResolution, 4, 1024));
            }

            AssetDatabase.SetLabels(mesh, labels.ToArray());
        }

        private static bool TryGetStoredBaseResolution(Mesh mesh, out int resolution)
        {
            resolution = 0;
            if (mesh == null)
            {
                return false;
            }

            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string[] labels = AssetDatabase.GetLabels(mesh);
            for (int i = 0; i < labels.Length; i++)
            {
                string label = labels[i];
                if (!label.StartsWith(BaseResolutionLabelPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string value = label[BaseResolutionLabelPrefix.Length..];
                if (int.TryParse(value, out int parsed) && parsed is >= 4 and <= 1024)
                {
                    resolution = parsed;
                    return true;
                }
            }

            return false;
        }

        public static int GetBoundaryMultiplier(Mesh mesh)
        {
            if (mesh == null)
            {
                return 1;
            }

            EntityId id = mesh.GetEntityId();
            if (_boundaryMultiplierCache.TryGetValue(id, out int cached))
            {
                return cached;
            }

            int multiplier = HasHighDensityBorders(mesh) ? 2 : 1;
            _boundaryMultiplierCache[id] = multiplier;
            return multiplier;
        }

        public static int GetBoundaryResolution(Mesh mesh, int fallbackResolution = -1)
        {
            int baseResolution = fallbackResolution;
            if (baseResolution < 4 && mesh != null)
            {
                (_, _, baseResolution) = GetTileNominalDimensions(mesh);
            }

            baseResolution = Mathf.Clamp(baseResolution < 4 ? 64 : baseResolution, 4, 1024);
            return baseResolution * GetBoundaryMultiplier(mesh);
        }

        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterCacheCleanup()
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleTileManagerSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += HandleTileManagerSceneClosing;
            UnityEditor.EditorApplication.playModeStateChanged -= HandleTileManagerPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleTileManagerPlayModeChanged;
        }

        private static void HandleTileManagerPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            ClearNominalDimensionsCache(null);
        }



        private static void HandleTileManagerSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            ClearNominalDimensionsCache(null);
        }

        public static void ClearNominalDimensionsCache(Mesh mesh = null)
        {
            if (mesh == null)
            {
                _nominalDimensionsCache.Clear();
                _boundaryMultiplierCache.Clear();
            }
            else
            {
                EntityId id = mesh.GetEntityId();
                _ = _nominalDimensionsCache.Remove(id);
                _ = _boundaryMultiplierCache.Remove(id);
            }
        }

        public static void SetNominalDimensions(Mesh mesh, float width, float length, int resolution)
        {
            if (mesh == null)
            {
                return;
            }

            EntityId meshId = mesh.GetEntityId();
            _nominalDimensionsCache[meshId] = (width, length, Mathf.Clamp(resolution, 8, 512));
        }

        private static void SetSingleMeshPlanetoidMetadata(
            Mesh mesh,
            ContinuousSphereTopology topology,
            int resolution,
            float radius,
            SingleMeshPlanetoidShape shape,
            float roundness)
        {
            if (mesh == null)
            {
                return;
            }
            _nominalDimensionsCache[mesh.GetEntityId()] =
                (radius * 2f, radius * 2f, Mathf.Clamp(resolution, 1, 512));

            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            string[] existing = AssetDatabase.GetLabels(mesh);
            List<string> labels = new(existing.Length + 5);

            for (int i = 0; i < existing.Length; i++)
            {
                string label = existing[i];
                if (label.StartsWith(SingleMeshTopologyLabelPrefix, StringComparison.Ordinal) ||
                    label.StartsWith(SingleMeshResolutionLabelPrefix, StringComparison.Ordinal) ||
                    label.StartsWith(SingleMeshRadiusLabelPrefix, StringComparison.Ordinal) ||
                    label.StartsWith(SingleMeshShapeLabelPrefix, StringComparison.Ordinal) ||
                    label.StartsWith(SingleMeshRoundnessLabelPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                labels.Add(label);
            }

            labels.Add(SingleMeshTopologyLabelPrefix + topology);
            labels.Add(SingleMeshResolutionLabelPrefix + Mathf.Clamp(resolution, 1, 512));
            labels.Add(
                SingleMeshRadiusLabelPrefix +
                Mathf.Max(0.001f, radius).ToString(
                    "R",
                    System.Globalization.CultureInfo.InvariantCulture));
            labels.Add(SingleMeshShapeLabelPrefix + shape);
            labels.Add(
                SingleMeshRoundnessLabelPrefix +
                Mathf.Clamp01(roundness).ToString(
                    "R",
                    System.Globalization.CultureInfo.InvariantCulture));

            AssetDatabase.SetLabels(mesh, labels.ToArray());
            EditorUtility.SetDirty(mesh);
        }

        private static bool TryReadSingleMeshPlanetoidMetadata(
            Mesh mesh,
            out ContinuousSphereTopology topology,
            out int resolution,
            out float radius,
            out SingleMeshPlanetoidShape shape,
            out float roundness)
        {
            topology = ContinuousSphereTopology.CubeSphere;
            resolution = 64;
            radius = 0f;
            shape = SingleMeshPlanetoidShape.Sphere;
            roundness = 0.5f;

            if (mesh == null)
            {
                return false;
            }

            string path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            bool hasTopology = false;
            bool hasResolution = false;
            bool hasRadius = false;

            string[] labels = AssetDatabase.GetLabels(mesh);
            for (int i = 0; i < labels.Length; i++)
            {
                string label = labels[i];

                if (label.StartsWith(SingleMeshTopologyLabelPrefix, StringComparison.Ordinal))
                {
                    string value = label[SingleMeshTopologyLabelPrefix.Length..];
                    if (Enum.TryParse(value, true, out ContinuousSphereTopology parsedTopology))
                    {
                        topology = parsedTopology;
                        hasTopology = true;
                    }
                }
                else if (label.StartsWith(SingleMeshResolutionLabelPrefix, StringComparison.Ordinal))
                {
                    string value = label[SingleMeshResolutionLabelPrefix.Length..];
                    if (int.TryParse(value, out int parsedResolution) &&
                        parsedResolution is >= 1 and <= 512)
                    {
                        resolution = parsedResolution;
                        hasResolution = true;
                    }
                }
                else if (label.StartsWith(SingleMeshRadiusLabelPrefix, StringComparison.Ordinal))
                {
                    string value = label[SingleMeshRadiusLabelPrefix.Length..];
                    if (float.TryParse(
                            value,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out float parsedRadius) &&
                        parsedRadius > 0.001f)
                    {
                        radius = parsedRadius;
                        hasRadius = true;
                    }
                }
                else if (label.StartsWith(SingleMeshShapeLabelPrefix, StringComparison.Ordinal))
                {
                    string value = label[SingleMeshShapeLabelPrefix.Length..];
                    if (Enum.TryParse(value, true, out SingleMeshPlanetoidShape parsedShape))
                    {
                        shape = parsedShape;
                    }
                }
                else if (label.StartsWith(SingleMeshRoundnessLabelPrefix, StringComparison.Ordinal))
                {
                    string value = label[SingleMeshRoundnessLabelPrefix.Length..];
                    if (float.TryParse(
                            value,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out float parsedRoundness))
                    {
                        roundness = Mathf.Clamp01(parsedRoundness);
                    }
                }
            }

            return hasTopology && hasResolution && hasRadius;
        }

        private static bool TryInferSingleMeshSphereSettings(
            Mesh mesh,
            ContinuousSphereTopology preferredTopology,
            out ContinuousSphereTopology topology,
            out int resolution)
        {
            topology = ContinuousSphereTopology.CubeSphere;
            resolution = 64;

            if (mesh == null || mesh.subMeshCount == 0)
            {
                return false;
            }

            int triangleCount = (int)mesh.GetIndexCount(0) / 3;
            if (triangleCount <= 0)
            {
                return false;
            }

            int cubeResolution = Mathf.RoundToInt(Mathf.Sqrt(triangleCount / 12f));
            bool cubeMatch =
                cubeResolution is >= 4 and <= 256 &&
                (12 * cubeResolution * cubeResolution) == triangleCount;

            int uvResolution = Mathf.RoundToInt((1f + Mathf.Sqrt(1f + triangleCount)) * 0.5f);
            bool uvMatch =
                uvResolution is >= 8 and <= 256 &&
                (4 * uvResolution * (uvResolution - 1)) == triangleCount;

            int icoResolution = 0;
            for (int s = 1; s <= 7; s++)
            {
                if ((20 * (1 << (2 * s))) == triangleCount)
                {
                    icoResolution = s;
                    break;
                }
            }
            bool icoMatch = icoResolution > 0;

            if (preferredTopology == ContinuousSphereTopology.CubeSphere && cubeMatch)
            {
                topology = ContinuousSphereTopology.CubeSphere;
                resolution = cubeResolution;
                return true;
            }

            if (preferredTopology == ContinuousSphereTopology.Icosphere && icoMatch)
            {
                topology = ContinuousSphereTopology.Icosphere;
                resolution = icoResolution;
                return true;
            }

            if (preferredTopology == ContinuousSphereTopology.UVSphere && uvMatch)
            {
                topology = ContinuousSphereTopology.UVSphere;
                resolution = uvResolution;
                return true;
            }

            int matchCount = (cubeMatch ? 1 : 0) + (icoMatch ? 1 : 0) + (uvMatch ? 1 : 0);
            if (matchCount != 1)
            {
                return false;
            }

            if (cubeMatch)
            {
                topology = ContinuousSphereTopology.CubeSphere;
                resolution = cubeResolution;
            }
            else if (icoMatch)
            {
                topology = ContinuousSphereTopology.Icosphere;
                resolution = icoResolution;
            }
            else
            {
                topology = ContinuousSphereTopology.UVSphere;
                resolution = uvResolution;
            }

            return true;
        }

        private static bool TryInferSingleMeshRadius(Mesh mesh, out float radius)
        {
            radius = 0f;
            if (mesh == null || mesh.vertexCount == 0)
            {
                return false;
            }

            Vector3[] verts = mesh.vertices;
            if (verts == null || verts.Length == 0)
            {
                return false;
            }
            const int maxSamples = 4096;
            int step = Mathf.Max(1, verts.Length / maxSamples);
            List<float> distances = new(Mathf.Min(maxSamples, verts.Length));

            for (int i = 0; i < verts.Length; i += step)
            {
                float distance = verts[i].magnitude;
                if (distance > 0.001f)
                {
                    distances.Add(distance);
                }
            }

            if (distances.Count == 0)
            {
                return false;
            }

            distances.Sort();
            radius = distances[distances.Count / 2];
            return radius > 0.001f;
        }

        private static bool IsFloatingIslandMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return false;
            }

            MeshFilter[] filters = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf != null && mf.sharedMesh == mesh && IsIslandTile(mf.gameObject))
                {
                    return true;
                }
            }

            return mesh.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryInferFloatingIslandNominalDimensions(
            Mesh mesh,
            out float width,
            out float length,
            out int resolution)
        {
            width = 0f;
            length = 0f;
            resolution = 0;

            if (mesh == null || mesh.subMeshCount == 0)
            {
                return false;
            }
            int triangleCount = (int)mesh.GetIndexCount(0) / 3;
            if (triangleCount <= 0)
            {
                return false;
            }

            int inferredResolution = Mathf.RoundToInt(Mathf.Sqrt(triangleCount / 6f));
            if (inferredResolution < 8 ||
                inferredResolution > 256 ||
                (6 * inferredResolution * inferredResolution) != triangleCount)
            {
                return false;
            }

            Vector3[] verts = mesh.vertices;
            int topFlatVertexCount = 6 * inferredResolution * inferredResolution;
            if (verts == null || verts.Length < topFlatVertexCount)
            {
                return false;
            }

            IslandPlateauShape plateauShape =
                DPT_Vertex3DTerrainUI.Instance != null
                    ? DPT_Vertex3DTerrainUI.Instance.newIslandPlateauShape
                    : IslandPlateauShape.Circular;

            double halfWSum = 0.0;
            double halfLSum = 0.0;
            int halfWCount = 0;
            int halfLCount = 0;

            static void EvaluatePlateauCoords(
                float cx,
                float cz,
                IslandPlateauShape shape,
                out float hx,
                out float hz)
            {
                float cx2 = cx * cx;
                float cz2 = cz * cz;
                float sx = cx * Mathf.Sqrt(Mathf.Max(0f, 1f - (cz2 * 0.5f)));
                float sz = cz * Mathf.Sqrt(Mathf.Max(0f, 1f - (cx2 * 0.5f)));

                switch (shape)
                {
                    case IslandPlateauShape.RoundedSquare:
                        hx = Mathf.Lerp(cx, sx, 0.40f);
                        hz = Mathf.Lerp(cz, sz, 0.40f);
                        break;

                    case IslandPlateauShape.OvalLong:
                        hx = sx * 1.35f;
                        hz = sz * 0.75f;
                        break;

                    case IslandPlateauShape.Circular:
                    default:
                        hx = sx;
                        hz = sz;
                        break;
                }
            }

            void Accumulate(Vector3 pos, int gx, int gz)
            {
                float u = gx / (float)inferredResolution;
                float v = gz / (float)inferredResolution;
                float cx = (u * 2f) - 1f;
                float cz = (v * 2f) - 1f;

                EvaluatePlateauCoords(cx, cz, plateauShape, out float hx, out float hz);

                if (Mathf.Abs(hx) > 0.15f)
                {
                    halfWSum += Mathf.Abs(pos.x / hx);
                    halfWCount++;
                }

                if (Mathf.Abs(hz) > 0.15f)
                {
                    halfLSum += Mathf.Abs(pos.z / hz);
                    halfLCount++;
                }
            }
            int N = inferredResolution;
            for (int z = 0; z < N; z++)
            {
                for (int x = 0; x < N; x++)
                {
                    int flatBase = ((z * N) + x) * 6;
                    bool flip = ((x + z) & 1) == 1;

                    Accumulate(verts[flatBase], x, z);
                    Accumulate(verts[flatBase + 1], x, z + 1);

                    if (flip)
                    {
                        Accumulate(verts[flatBase + 2], x + 1, z + 1);
                        Accumulate(verts[flatBase + 3], x, z);
                        Accumulate(verts[flatBase + 4], x + 1, z + 1);
                        Accumulate(verts[flatBase + 5], x + 1, z);
                    }
                    else
                    {
                        Accumulate(verts[flatBase + 2], x + 1, z);
                        Accumulate(verts[flatBase + 3], x + 1, z);
                        Accumulate(verts[flatBase + 4], x, z + 1);
                        Accumulate(verts[flatBase + 5], x + 1, z + 1);
                    }
                }
            }

            if (halfWCount == 0 || halfLCount == 0)
            {
                return false;
            }

            width = (float)(halfWSum / halfWCount * 2.0);
            length = (float)(halfLSum / halfLCount * 2.0);
            resolution = inferredResolution;

            return width > 1f && length > 1f;
        }

        public static (float width, float length, int resolution) GetTileNominalDimensions(Mesh mesh)
        {
            if (mesh == null)
            {
                float fallbackSize = 30f;
                int fallbackRes = 64;
                if (DPT_Vertex3DTerrainUI.Instance != null)
                {
                    if (DPT_Vertex3DTerrainUI.Instance.newTerrainSize > 1f)
                    {
                        fallbackSize = DPT_Vertex3DTerrainUI.Instance.newTerrainSize;
                    }

                    if (DPT_Vertex3DTerrainUI.Instance.newTerrainResolution >= 8)
                    {
                        fallbackRes = DPT_Vertex3DTerrainUI.Instance.newTerrainResolution;
                    }
                }
                return (fallbackSize, fallbackSize, fallbackRes);
            }

            EntityId meshId = mesh.GetEntityId();
            if (_nominalDimensionsCache.TryGetValue(meshId, out (float w, float l, int res) cached))
            {
                return (cached.w, cached.l, cached.res);
            }

            int boundaryMultiplier = GetBoundaryMultiplier(mesh);
            bool hasStoredBaseResolution = TryGetStoredBaseResolution(mesh, out int storedBaseResolution);
            if (IsFloatingIslandMesh(mesh) &&
                TryInferFloatingIslandNominalDimensions(
                    mesh,
                    out float islandWidth,
                    out float islandLength,
                    out int islandResolution))
            {
                _nominalDimensionsCache[meshId] = (islandWidth, islandLength, islandResolution);
                return (islandWidth, islandLength, islandResolution);
            }

            Vector3[] meshVerts = mesh.vertices;
            if (meshVerts == null || meshVerts.Length == 0)
            {
                return (30f, 30f, 64);
            }

            HashSet<int> boundaryVerts = DPT_TileSeamLedger.ComputeTopologicalBoundaryVertices(mesh);
            List<float> candidateHalfW = new();
            List<float> candidateHalfL = new();
            if (boundaryVerts != null && boundaryVerts.Count >= 4)
            {
                foreach (int vi in boundaryVerts)
                {
                    if (vi >= 0 && vi < meshVerts.Length)
                    {
                        Vector3 v = meshVerts[vi];
                        float absX = Mathf.Abs(v.x);
                        float absZ = Mathf.Abs(v.z);
                        if (absX >= absZ * 0.7f)
                        {
                            candidateHalfW.Add(absX);
                        }
                        if (absZ >= absX * 0.7f)
                        {
                            candidateHalfL.Add(absZ);
                        }
                    }
                }
            }

            float halfW, halfL;
            if (candidateHalfW.Count >= 4 && candidateHalfL.Count >= 4)
            {
                candidateHalfW.Sort();
                candidateHalfL.Sort();
                halfW = candidateHalfW[candidateHalfW.Count / 2];
                halfL = candidateHalfL[candidateHalfL.Count / 2];
            }
            else
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                for (int i = 0; i < meshVerts.Length; i++)
                {
                    Vector3 v = meshVerts[i];
                    if (v.x < minX)
                    {
                        minX = v.x;
                    }

                    if (v.x > maxX)
                    {
                        maxX = v.x;
                    }

                    if (v.z < minZ)
                    {
                        minZ = v.z;
                    }

                    if (v.z > maxZ)
                    {
                        maxZ = v.z;
                    }
                }
                halfW = Mathf.Max(Mathf.Abs(minX), Mathf.Abs(maxX));
                halfL = Mathf.Max(Mathf.Abs(minZ), Mathf.Abs(maxZ));
            }
            float size = Mathf.Max(Mathf.Round(halfW * 2f * 10f) / 10f, Mathf.Round(halfL * 2f * 10f) / 10f);
            _ = size * 0.5f;
            _ = size * 0.5f;

            int res = hasStoredBaseResolution ? storedBaseResolution : 64;
            bool resolved = hasStoredBaseResolution;
            if (!resolved && boundaryMultiplier > 1 &&
                TryInferHighDensityBorderBaseResolution(mesh, -1, out int denseBaseResolution))
            {
                res = denseBaseResolution;
                resolved = true;
            }

            if (!resolved && DPT_CanonicalTileTopology.TryInferBoundaryResolution(
                mesh, meshVerts, size, size, out int detectedEdgeResolution))
            {
                res = boundaryMultiplier > 1 && detectedEdgeResolution % boundaryMultiplier == 0
                    ? detectedEdgeResolution / boundaryMultiplier
                    : detectedEdgeResolution;
                resolved = true;
            }

            if (!resolved)
            {
                int triCount = (int)mesh.GetIndexCount(0) / 3;
                if (triCount > 0)
                {
                    if (boundaryMultiplier > 1)
                    {
                        int exactR = Mathf.RoundToInt(Mathf.Sqrt((triCount * 0.5f) + 1f) - 1f);
                        if (((2 * exactR * exactR) + (4 * exactR)) == triCount &&
                            exactR is >= 8 and <= 512)
                        {
                            res = exactR;
                        }
                    }
                    else
                    {
                        int quadCount = Mathf.Max(1, triCount / 2);
                        int exactR = Mathf.RoundToInt(Mathf.Sqrt(quadCount));
                        if (exactR * exactR * 2 == triCount && exactR is >= 8 and <= 512)
                        {
                            res = exactR;
                        }
                    }
                }
            }

            _nominalDimensionsCache[meshId] = (size, size, res);
            return (size, size, res);
        }
        private static bool NominalTileFootprintsOverlap(Transform source, Vector3 newCenter,
            float width, float length, Transform existing, float existingWidth, float existingLength)
        {
            const float tolerance = 0.2f;
            if (Mathf.Abs(Vector3.Dot(existing.position - newCenter, source.up)) > tolerance)
            {
                return false;
            }

            Vector2[] Corners(Transform transform, Vector3 center, float w, float l)
            {
                Vector2[] result = new Vector2[4];
                Vector3[] offsets = new[] { new Vector3(-w, 0, -l), new Vector3(w, 0, -l),
                    new Vector3(w, 0, l), new Vector3(-w, 0, l) };
                for (int i = 0; i < result.Length; i++)
                {
                    Vector3 point = center + transform.TransformVector(offsets[i] * .5f) - newCenter;
                    result[i] = new Vector2(Vector3.Dot(point, source.right), Vector3.Dot(point, source.forward));
                }
                return result;
            }
            Vector2[] a = Corners(source, newCenter, width, length);
            Vector2[] b = Corners(existing, existing.position, existingWidth, existingLength);
            foreach (Vector2[] polygon in new[] { a, b })
            {
                for (int i = 0; i < polygon.Length; i++)
                {
                    Vector2 edge = polygon[(i + 1) % polygon.Length] - polygon[i];
                    Vector2 axis = new Vector2(-edge.y, edge.x).normalized;
                    float minA = float.MaxValue, maxA = float.MinValue, minB = minA, maxB = maxA;
                    foreach (Vector2 point in a) { float p = Vector2.Dot(point, axis); minA = Mathf.Min(minA, p); maxA = Mathf.Max(maxA, p); }
                    foreach (Vector2 point in b) { float p = Vector2.Dot(point, axis); minB = Mathf.Min(minB, p); maxB = Mathf.Max(maxB, p); }
                    if (Mathf.Min(maxA, maxB) - Mathf.Max(minA, minB) <= tolerance * 2f)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        public static bool IsPlanetoidTile(GameObject go)
        {
            if (go == null)
            {
                return false;
            }
            if (go.name.IndexOf("Planetoid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                go.name.IndexOf("Planet", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            Transform p = go.transform.parent;
            if (p != null)
            {
                if (p.name.IndexOf("Planetoid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    p.name.IndexOf("Planet", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                for (int i = 0; i < p.childCount; i++)
                {
                    if (Quaternion.Angle(p.GetChild(i).rotation, go.transform.rotation) > 45f)
                    {
                        return true;
                    }
                }
            }
            if (go.transform.childCount > 1)
            {
                Transform c0 = go.transform.GetChild(0);
                for (int i = 1; i < go.transform.childCount; i++)
                {
                    if (Quaternion.Angle(c0.rotation, go.transform.GetChild(i).rotation) > 45f)
                    {
                        return true;
                    }
                }
            }
            string name = go.name;
            foreach (PlanetFace face in Enum.GetValues(typeof(PlanetFace)))
            {
                string faceStr = face.ToString();
                if (name.Contains($"_{faceStr}_") || name.StartsWith($"{faceStr}_") || name.EndsWith($"_{faceStr}"))
                {
                    return true;
                }
            }

            return TryParsePlanetoidTileName(name, out _, out _, out _, out _) || Vector3.Angle(go.transform.up, Vector3.up) > 45f;
        }

        public static bool IsIslandTile(GameObject go)
        {
            if (go == null)
            {
                return false;
            }
            if (go.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            Transform p = go.transform.parent;
            return p != null && p.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static GameObject CreateNeighborTile(GameObject sourceTile, NeighborDirection direction, DPT_BiomeLibrary library = null)
        {
            if (Selection.activeGameObject != null && DPT_GroundBrushUtility.IsTerrainTile(Selection.activeGameObject) && !IsPlanetoidTile(Selection.activeGameObject) && !IsIslandTile(Selection.activeGameObject))
            {
                sourceTile = Selection.activeGameObject;
            }

            if (sourceTile == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Source Tile"), DPT_Localization.T("Please select a Vertex Terrain tile to create a neighbor for."), DPT_Localization.T("OK"));
                return null;
            }

            if (IsPlanetoidTile(sourceTile) || IsIslandTile(sourceTile))
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Standalone Surface"), DPT_Localization.T("Cannot expand directional planar neighbor tiles from a Planetoid or Floating Island."), DPT_Localization.T("OK"));
                return null;
            }

            _ = sourceTile.TryGetComponent(out MeshFilter srcMf);
            Mesh srcMesh = srcMf != null ? srcMf.sharedMesh : null;
            if (srcMesh == null)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("No Mesh Found"), DPT_Localization.T("Selected GameObject does not contain a valid Mesh."), DPT_Localization.T("OK"));
                return null;
            }

            _ = sourceTile.TryGetComponent(out MeshRenderer srcMr);
            Material srcMat = srcMr != null ? srcMr.sharedMaterial : null;

            (float width, float length, int exactResolution) = GetTileNominalDimensions(srcMesh);
            Transform srcTileTrans = sourceTile.transform;
            srcTileTrans.GetPositionAndRotation(out Vector3 center, out Quaternion srcRotation);
            Vector3 offset = direction switch
            {
                NeighborDirection.North_PosZ => srcTileTrans.forward * length,
                NeighborDirection.South_NegZ => -srcTileTrans.forward * length,
                NeighborDirection.East_PosX => srcTileTrans.right * width,
                NeighborDirection.West_NegX => -srcTileTrans.right * width,
                _ => Vector3.zero
            };

            Vector3 newPosition = center + offset;
            List<DPT_GroundBrushUtility.TerrainTileContext> nearbyForOverlapCheck =
                DPT_GroundBrushUtility.GetIntersectingTerrainTiles(newPosition, Mathf.Max(width, length) * 1.5f);
            for (int i = 0; i < nearbyForOverlapCheck.Count; i++)
            {
                GameObject checkGo = nearbyForOverlapCheck[i].gameObject;
                Mesh checkMesh = nearbyForOverlapCheck[i].mesh;
                Transform checkTrans = nearbyForOverlapCheck[i].transform;
                if (checkGo == null || checkMesh == null || checkTrans == null || checkGo == sourceTile || IsPlanetoidTile(checkGo) || IsIslandTile(checkGo))
                {
                    continue;
                }

                (float width, float length, int resolution) existingDimensions = GetTileNominalDimensions(checkMesh);
                if (NominalTileFootprintsOverlap(srcTileTrans, newPosition, width, length,
                    checkTrans, existingDimensions.width, existingDimensions.length))
                {
                    Selection.activeGameObject = checkGo;
                    if (DPT_Vertex3DTerrainUI.Instance != null)
                    {
                        DPT_Vertex3DTerrainUI.Instance.targetObject = checkGo;
                        DPT_Vertex3DTerrainUI.Instance.Repaint();
                    }
                    SceneView.RepaintAll();
                    return checkGo;
                }
            }

            string srcMeshPath = AssetDatabase.GetAssetPath(srcMesh);
            string sharedFolder = null;
            string rootWorldName = "Terrain";
            if (!string.IsNullOrEmpty(srcMeshPath))
            {
                sharedFolder = System.IO.Path.GetDirectoryName(srcMeshPath).Replace('\\', '/');
                rootWorldName = System.IO.Path.GetFileName(sharedFolder);
            }

            int tileCoordX = Mathf.RoundToInt(newPosition.x / Mathf.Max(0.1f, width));
            int tileCoordZ = Mathf.RoundToInt(newPosition.z / Mathf.Max(0.1f, length));
            string newTileName = $"{rootWorldName}_Tile_{tileCoordX}_{tileCoordZ}";

            TerrainShapePreset neighborPreset = DPT_Vertex3DTerrainUI.Instance != null
                ? DPT_Vertex3DTerrainUI.Instance.newTerrainPreset
                : TerrainShapePreset.FlatPlane;

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Create Neighbor Terrain Tile");
            GameObject newTileGo = DPT_SurfaceMeshGenerator.CreateTerrainSurface(
                newTileName,
                width,
                length,
                exactResolution,
                neighborPreset,
                library,
                SurfaceSpawnPosition.WorldOrigin,
                sharedFolder,
                explicitPosition: newPosition,
                explicitRotation: srcRotation,
                sharedMaterial: srcMat,
                highDensityBorders: HasHighDensityBorders(srcMesh));

            if (newTileGo == null)
            {
                return null;
            }

            _ = newTileGo.TryGetComponent(out MeshFilter newMf);
            Mesh newMesh = newMf != null ? newMf.sharedMesh : null;

            bool isDirectMode = false;
            if (srcMesh != null)
            {
                List<Vector4> uv2Check = new();
                srcMesh.GetUVs(2, uv2Check);
                if (uv2Check.Count > 0 && uv2Check[0].y > -90f)
                {
                    isDirectMode = true;
                }
            }
            if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                isDirectMode = true;
            }

            if (newMesh != null)
            {
                DPT_UndoUtility.RecordTileUndo(newMesh, "Create Neighbor Terrain Tile", newTileGo);
                if (isDirectMode)
                {
                    DPT_GroundBrushUtility.InitializeOrConvertMeshToDirectMode(newMesh, library, 0);
                }
                List<DPT_GroundBrushUtility.TerrainTileContext> nearbyTiles = DPT_GroundBrushUtility.GetIntersectingTerrainTiles(newPosition, Mathf.Max(width, length) * 1.1f);
                _ = nearbyTiles.RemoveAll(t => t.gameObject == null || IsPlanetoidTile(t.gameObject));
                List<DPT_GroundBrushUtility.TerrainTileContext> allTilesToSync = new();
                const string undoLabel = "Create Neighbor Terrain Tile";
                DPT_UndoUtility.RecordTileUndo(srcMesh, undoLabel, sourceTile);
                DPT_UndoUtility.RecordTilesUndo(nearbyTiles, undoLabel);

                for (int i = 0; i < nearbyTiles.Count; i++)
                {
                    GameObject nbrGo = nearbyTiles[i].gameObject;
                    if (nbrGo != null && nbrGo != newTileGo && !IsPlanetoidTile(nbrGo))
                    {
                        if (DPT_CanonicalTileTopology.TryGetAdjacentEdges(nearbyTiles[i].transform.position, newPosition, width, srcRotation, out _, out _))
                        {
                            StitchTileBorders(nearbyTiles[i].mesh, newMesh, nearbyTiles[i].transform, newTileGo.transform);
                            if (!allTilesToSync.Exists(t => t.gameObject == nbrGo))
                            {
                                allTilesToSync.Add(nearbyTiles[i]);
                            }
                        }
                    }
                }

                if (!allTilesToSync.Exists(t => t.gameObject == sourceTile))
                {
                    StitchTileBorders(srcMesh, newMesh, sourceTile.transform, newTileGo.transform);
                    allTilesToSync.Add(new DPT_GroundBrushUtility.TerrainTileContext
                    {
                        gameObject = sourceTile,
                        transform = sourceTile.transform,
                        mesh = srcMesh,
                        meshFilter = srcMf,
                        collider = sourceTile.GetComponent<MeshCollider>()
                    });
                }

                allTilesToSync.Add(new DPT_GroundBrushUtility.TerrainTileContext
                {
                    gameObject = newTileGo,
                    transform = newTileGo.transform,
                    mesh = newMesh,
                    meshFilter = newMf,
                    collider = newTileGo.GetComponent<MeshCollider>()
                });

                if (allTilesToSync.Count > 1)
                {
                    DPT_TileSeamLedger.EnsureSeamsForTileSet(allTilesToSync);
                    DPT_TileSeamLedger.SynchronizeSeams(allTilesToSync, isSmooth: true);
                    string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(newTileGo);
                    if (!string.IsNullOrEmpty(folder))
                    {
                        DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                    }
                }

                DPT_SurfaceMeshProcessor.RebakeWorldUVs(allTilesToSync, null, isSmoothShaded: true, library);
            }

            Selection.activeGameObject = newTileGo;
            return newTileGo;
        }
        public static GameObject[,] GenerateCubeFace(
            PlanetFace face,
            Vector3 planetCenter,
            float radius,
            int tilesPerFace,
            float tileSize,
            int tileResolution,
            TerrainShapePreset preset,
            Transform parent = null,
            string namePrefix = "Planetoid",
            DPT_BiomeLibrary library = null,
            Material sharedMaterial = null,
            bool isPlanetoidSphere = true,
            bool saveAssets = true,
            bool highDensityBorders = false,
            int biomeID = 0)
        {
            tilesPerFace = Mathf.Max(1, tilesPerFace);
            Quaternion faceRotation = DPT_CanonicalTileTopology.GetPlanetFaceRotation(face);

            string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(currentSceneName))
            {
                currentSceneName = "UnsavedScene";
            }

            string faceFolder = $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{currentSceneName}/{namePrefix}";

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction($"Generate Planetoid Face ({face})");
            int undoGroup = Undo.GetCurrentGroup();

            GameObject[,] grid = new GameObject[tilesPerFace, tilesPerFace];
            GameObject firstTile = null;
            float half = (tilesPerFace - 1) * 0.5f;

            for (int row = 0; row < tilesPerFace; row++)
            {
                for (int col = 0; col < tilesPerFace; col++)
                {
                    float offsetX = (col - half) * tileSize;
                    float offsetZ = (row - half) * tileSize;
                    Vector3 worldPos = planetCenter + (faceRotation * new Vector3(offsetX, radius, offsetZ));

                    GameObject tile = DPT_SurfaceMeshGenerator.CreateTerrainSurface(
                        $"{namePrefix}_{face}_{row}_{col}",
                        tileSize,
                        tileSize,
                        tileResolution,
                        preset,
                        library,
                        SurfaceSpawnPosition.WorldOrigin,
                        faceFolder,
                        worldPos,
                        faceRotation,
                        parent,
                        selectAndFrame: false,
                        sharedMaterial: sharedMaterial,
                        saveAssets: saveAssets,
                        highDensityBorders: highDensityBorders,
                        applySurfaceVariation: false,
                        biomeID: biomeID);

                    if (tile == null)
                    {
                        continue;
                    }

                    grid[row, col] = tile;
                    if (firstTile == null)
                    {
                        firstTile = tile;
                    }

                    if (!isPlanetoidSphere)
                    {
                        Mesh tileMesh = tile.GetComponent<MeshFilter>().sharedMesh;

                        if (row > 0 && grid[row - 1, col] != null)
                        {
                            StitchTileBorders(grid[row - 1, col].GetComponent<MeshFilter>().sharedMesh, tileMesh, grid[row - 1, col].transform, tile.transform);
                        }
                        if (col > 0 && grid[row, col - 1] != null)
                        {
                            StitchTileBorders(grid[row, col - 1].GetComponent<MeshFilter>().sharedMesh, tileMesh, grid[row, col - 1].transform, tile.transform);
                        }
                    }
                }
            }

            if (parent == null && firstTile != null)
            {
                Selection.activeGameObject = firstTile;
                if (SceneView.lastActiveSceneView != null)
                {
                    _ = SceneView.lastActiveSceneView.FrameSelected();
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            return grid;
        }
        private static GameObject[] GetEdgeTilesInOrder(GameObject[,] grid, TileEdge edge)
        {
            int n = grid.GetLength(0);
            GameObject[] result = new GameObject[n];
            for (int i = 0; i < n; i++)
            {
                result[i] = edge switch
                {
                    TileEdge.South_NegZ => grid[0, i],
                    TileEdge.North_PosZ => grid[n - 1, i],
                    TileEdge.West_NegX => grid[i, 0],
                    TileEdge.East_PosX => grid[i, n - 1],
                    _ => null,
                };
            }
            return result;
        }

        private static GameObject GetGridCornerTile(GameObject[,] grid, TileCorner corner)
        {
            int n = grid.GetLength(0);
            return corner switch
            {
                TileCorner.SouthWest => grid[0, 0],
                TileCorner.SouthEast => grid[0, n - 1],
                TileCorner.NorthWest => grid[n - 1, 0],
                TileCorner.NorthEast => grid[n - 1, n - 1],
                _ => null,
            };
        }
        public static GameObject GeneratePlanetoid(
            Vector3 planetCenter,
            float radius,
            int tilesPerFace,
            int tileResolution,
            PlanetoidShapePreset preset,
            string planetName = "Planetoid",
            DPT_BiomeLibrary library = null,
            bool highDensityBorders = false,
            int biomeID = 0)
        {
            tilesPerFace = Mathf.Max(1, tilesPerFace);
            float tileSize = radius * 2f / tilesPerFace;

            string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(currentSceneName))
            {
                currentSceneName = "UnsavedScene";
            }
            string planetFolder = $"Assets/DPTGames/Vertex_3D_Terrain/Generated_Terrains/{currentSceneName}/{planetName}";
            DPT_SurfaceIOUtility.EnsureDirectoryExists(planetFolder);

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction($"Generate Planetoid ({planetName})");
            int undoGroup = Undo.GetCurrentGroup();
            List<Mesh> generatedDenseMeshes = highDensityBorders ? new List<Mesh>() : null;

            AssetDatabase.StartAssetEditing();
            try
            {
                Material sharedMat = DPT_SurfaceMeshGenerator.ResolveDefaultTerrainMaterial(library);
                bool isSphere = preset == PlanetoidShapePreset.Planetoid;

                GameObject root = new(planetName);
                root.transform.position = planetCenter;

                Dictionary<PlanetFace, GameObject[,]> faceGrids = new();
                foreach (PlanetFace face in Enum.GetValues(typeof(PlanetFace)))
                {
                    faceGrids[face] = GenerateCubeFace(
                        face,
                        planetCenter,
                        radius,
                        tilesPerFace,
                        tileSize,
                        tileResolution,
                        TerrainShapePreset.FlatPlane,
                        root.transform,
                        planetName,
                        library,
                        sharedMaterial: sharedMat,
                        isPlanetoidSphere: isSphere,
                        saveAssets: false,
                        highDensityBorders: highDensityBorders,
                        biomeID: biomeID);
                }

                if (highDensityBorders && generatedDenseMeshes != null)
                {
                    foreach (GameObject[,] grid in faceGrids.Values)
                    {
                        for (int r = 0; r < tilesPerFace; r++)
                        {
                            for (int c = 0; c < tilesPerFace; c++)
                            {
                                GameObject tile = grid[r, c];
                                if (tile != null && tile.TryGetComponent(out MeshFilter denseMf) && denseMf.sharedMesh != null)
                                {
                                    generatedDenseMeshes.Add(denseMf.sharedMesh);
                                }
                            }
                        }
                    }
                }

                if (isSphere)
                {
                    foreach (GameObject[,] grid in faceGrids.Values)
                    {
                        for (int r = 0; r < tilesPerFace; r++)
                        {
                            for (int c = 0; c < tilesPerFace; c++)
                            {
                                if (grid[r, c] != null)
                                {
                                    SpherizeTileMesh(grid[r, c], planetCenter, radius);
                                }
                            }
                        }
                    }
                }

                SurfaceNoiseSettings surfaceNoise = DPT_SurfaceMeshGenerator.GetCurrentSurfaceNoiseSettings();
                if (surfaceNoise.IsActive)
                {
                    foreach (GameObject[,] grid in faceGrids.Values)
                    {
                        for (int r = 0; r < tilesPerFace; r++)
                        {
                            for (int c = 0; c < tilesPerFace; c++)
                            {
                                if (grid[r, c] != null)
                                {
                                    DPT_SurfaceMeshGenerator.ApplyPlanetoidSurfaceNoise(
                                        grid[r, c],
                                        planetCenter,
                                        surfaceNoise);
                                }
                            }
                        }
                    }
                }

                if (tilesPerFace > 1)
                {
                    foreach (GameObject[,] grid in faceGrids.Values)
                    {
                        for (int r = 0; r < tilesPerFace; r++)
                        {
                            for (int c = 0; c < tilesPerFace; c++)
                            {
                                if (grid[r, c] == null)
                                {
                                    continue;
                                }
                                Mesh meshCurrent = grid[r, c].GetComponent<MeshFilter>().sharedMesh;
                                if (c + 1 < tilesPerFace && grid[r, c + 1] != null)
                                {
                                    StitchTileBorders(
                                        meshCurrent,
                                        grid[r, c + 1].GetComponent<MeshFilter>().sharedMesh,
                                        grid[r, c].transform,
                                        grid[r, c + 1].transform,
                                        TileEdge.East_PosX,
                                        TileEdge.West_NegX,
                                        explicitReversed: false);
                                }
                                if (r + 1 < tilesPerFace && grid[r + 1, c] != null)
                                {
                                    StitchTileBorders(
                                        meshCurrent,
                                        grid[r + 1, c].GetComponent<MeshFilter>().sharedMesh,
                                        grid[r, c].transform,
                                        grid[r + 1, c].transform,
                                        TileEdge.North_PosZ,
                                        TileEdge.South_NegZ,
                                        explicitReversed: false);
                                }
                            }
                        }
                    }
                }

                HashSet<(PlanetFace, TileEdge)> stitchedEdges = new();
                TileEdge[] allEdges = { TileEdge.South_NegZ, TileEdge.North_PosZ, TileEdge.West_NegX, TileEdge.East_PosX };

                foreach (PlanetFace faceA in faceGrids.Keys)
                {
                    foreach (TileEdge edgeA in allEdges)
                    {
                        if (stitchedEdges.Contains((faceA, edgeA)))
                        {
                            continue;
                        }

                        if (!DPT_CanonicalTileTopology.TryGetCrossFaceNeighbor(faceA, edgeA, out PlanetFace faceB, out TileEdge edgeB, out bool reversed))
                        {
                            continue;
                        }

                        GameObject[] tilesA = GetEdgeTilesInOrder(faceGrids[faceA], edgeA);
                        GameObject[] tilesB = GetEdgeTilesInOrder(faceGrids[faceB], edgeB);

                        for (int i = 0; i < tilesA.Length; i++)
                        {
                            int j = reversed ? (tilesB.Length - 1 - i) : i;
                            if (j < 0 || j >= tilesB.Length || tilesA[i] == null || tilesB[j] == null)
                            {
                                continue;
                            }

                            StitchTileBorders(
                                tilesA[i].GetComponent<MeshFilter>().sharedMesh,
                                tilesB[j].GetComponent<MeshFilter>().sharedMesh,
                                tilesA[i].transform,
                                tilesB[j].transform,
                                edgeA,
                                edgeB,
                                reversed);
                        }

                        _ = stitchedEdges.Add((faceA, edgeA));
                        _ = stitchedEdges.Add((faceB, edgeB));
                    }
                }

                for (int cornerId = 0; cornerId < 8; cornerId++)
                {
                    (PlanetFace face, TileCorner corner)[] group = DPT_CanonicalTileTopology.GetFaceCornersForCubeCorner(cornerId);
                    if (group == null)
                    {
                        continue;
                    }

                    List<PlanetoidCornerTile> cornerTiles = new();
                    foreach ((PlanetFace face, TileCorner corner) in group)
                    {
                        GameObject tile = GetGridCornerTile(faceGrids[face], corner);
                        if (tile == null)
                        {
                            continue;
                        }

                        cornerTiles.Add(new PlanetoidCornerTile
                        {
                            mesh = tile.GetComponent<MeshFilter>().sharedMesh,
                            transform = tile.transform,
                            corner = corner
                        });
                    }
                    WeldPlanetoidCorner(cornerTiles);
                }

                List<DPT_GroundBrushUtility.TerrainTileContext> allActiveContexts = new();
                foreach (GameObject[,] grid in faceGrids.Values)
                {
                    for (int r = 0; r < tilesPerFace; r++)
                    {
                        for (int c = 0; c < tilesPerFace; c++)
                        {
                            GameObject tile = grid[r, c];
                            if (tile != null && tile.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                            {
                                allActiveContexts.Add(new DPT_GroundBrushUtility.TerrainTileContext
                                {
                                    gameObject = tile,
                                    transform = tile.transform,
                                    meshFilter = mf,
                                    mesh = mf.sharedMesh,
                                    collider = tile.GetComponent<MeshCollider>()
                                });
                            }
                        }
                    }
                }

                if (allActiveContexts.Count > 1)
                {
                    DPT_TileSeamLedger.EnsureSeamsForTileSet(allActiveContexts);
                    string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(allActiveContexts[0].gameObject);
                    if (!string.IsNullOrEmpty(folder))
                    {
                        DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                    }
                }

                bool isSmooth = DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.brushSettings == null || DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded;
                DPT_SurfaceMeshProcessor.RebakeWorldUVs(allActiveContexts, null, isSmooth, library, recordUndo: false);

                if (sharedMat != null)
                {
                    foreach (Transform tileTransform in root.transform)
                    {
                        if (tileTransform.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != sharedMat)
                        {
                            mr.sharedMaterial = sharedMat;
                        }
                    }
                }

                Selection.activeGameObject = root;
                if (SceneView.lastActiveSceneView != null)
                {
                    Bounds planetBounds = new(planetCenter, Vector3.one * (radius * 2.5f));
                    _ = SceneView.lastActiveSceneView.Frame(planetBounds, instant: false);
                }

                Undo.RegisterCreatedObjectUndo(root, "DPT Terrain: Generate Planetoid");
                Undo.CollapseUndoOperations(undoGroup);
                return root;
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                if (highDensityBorders && generatedDenseMeshes != null)
                {
                    for (int i = 0; i < generatedDenseMeshes.Count; i++)
                    {
                        Mesh generatedMesh = generatedDenseMeshes[i];
                        if (generatedMesh != null)
                        {
                            SetHighDensityBorders(generatedMesh, true, tileResolution);
                        }
                    }
                }

                AssetDatabase.SaveAssets();
            }
        }

        public static GameObject GenerateSingleMeshPlanetoid(
            Vector3 planetCenter,
            float radius,
            ContinuousSphereTopology topology,
            int resolution,
            string planetName = "Planetoid",
            DPT_BiomeLibrary library = null,
            SingleMeshPlanetoidShape shape = SingleMeshPlanetoidShape.Sphere,
            float roundness = 0.5f,
            int biomeID = 0)
        {
            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction($"Generate Planetoid ({planetName})");
            int undoGroup = Undo.GetCurrentGroup();

            ContinuousSphereTopology effectiveTopology =
                shape == SingleMeshPlanetoidShape.Sphere
                    ? topology
                    : ContinuousSphereTopology.CubeSphere;

            GameObject go = DPT_SurfaceMeshGenerator.CreateSingleMeshPlanetoid(
                planetName,
                radius,
                effectiveTopology,
                resolution,
                planetCenter,
                library,
                targetFolder: null,
                parent: null,
                selectAndFrame: true,
                shape: shape,
                roundness: roundness,
                biomeID: biomeID);

            if (go != null)
            {
                DPT_SurfaceMeshGenerator.ApplyPlanetoidSurfaceNoise(
                    go,
                    planetCenter,
                    DPT_SurfaceMeshGenerator.GetCurrentSurfaceNoiseSettings(),
                    useSurfaceNormals: shape != SingleMeshPlanetoidShape.Sphere);
            }

            if (go != null &&
                go.TryGetComponent(out MeshFilter generatedFilter) &&
                generatedFilter.sharedMesh != null)
            {
                SetSingleMeshPlanetoidMetadata(
                    generatedFilter.sharedMesh,
                    effectiveTopology,
                    resolution,
                    radius,
                    shape,
                    roundness);
                AssetDatabase.SaveAssets();
            }

            Undo.CollapseUndoOperations(undoGroup);
            return go;
        }
        public static bool TryIdentifyPlanetFace(Quaternion rotation, out PlanetFace face)
        {
            const float angleTolDeg = 1f;
            foreach (PlanetFace candidate in Enum.GetValues(typeof(PlanetFace)))
            {
                if (Quaternion.Angle(rotation, DPT_CanonicalTileTopology.GetPlanetFaceRotation(candidate)) <= angleTolDeg)
                {
                    face = candidate;
                    return true;
                }
            }

            face = default;
            return false;
        }
        private static (Vector3 a, Vector3 b) EdgeEndpointsWorld(Transform trans, TileEdge edge, float half)
        {
            (Vector3 a, Vector3 b) = edge switch
            {
                TileEdge.South_NegZ => (new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half)),
                TileEdge.North_PosZ => (new Vector3(-half, 0f, half), new Vector3(half, 0f, half)),
                TileEdge.West_NegX => (new Vector3(-half, 0f, -half), new Vector3(-half, 0f, half)),
                TileEdge.East_PosX => (new Vector3(half, 0f, -half), new Vector3(half, 0f, half)),
                _ => (Vector3.zero, Vector3.zero),
            };
            return (trans.TransformPoint(a), trans.TransformPoint(b));
        }
        public static bool TryFindCrossFaceEdgeMatch(Transform srcTrans, Transform nbrTrans, float size, out TileEdge edgeSrc, out TileEdge edgeNbr, out bool reversed)
        {
            edgeSrc = default;
            edgeNbr = default;
            reversed = false;

            if (srcTrans == null || nbrTrans == null ||
                !IsPlanetoidTile(srcTrans.gameObject) || !IsPlanetoidTile(nbrTrans.gameObject))
            {
                return false;
            }

            if (!TryIdentifyPlanetFace(srcTrans.rotation, out PlanetFace srcFace) ||
                !TryIdentifyPlanetFace(nbrTrans.rotation, out PlanetFace nbrFaceActual))
            {
                return false;
            }

            float half = size * 0.5f;
            float tol = Mathf.Max(0.5f, size * 0.25f);
            TileEdge[] allEdges = { TileEdge.South_NegZ, TileEdge.North_PosZ, TileEdge.West_NegX, TileEdge.East_PosX };

            foreach (TileEdge candidateEdge in allEdges)
            {
                if (!DPT_CanonicalTileTopology.TryGetCrossFaceNeighbor(srcFace, candidateEdge, out PlanetFace predictedNbrFace, out TileEdge predictedNbrEdge, out bool predictedReversed)
                    || predictedNbrFace != nbrFaceActual)
                {
                    continue;
                }

                (Vector3 srcA, Vector3 srcB) = EdgeEndpointsWorld(srcTrans, candidateEdge, half);
                (Vector3 nbrA, Vector3 nbrB) = EdgeEndpointsWorld(nbrTrans, predictedNbrEdge, half);

                bool sameDir = Vector3.Distance(srcA, nbrA) <= tol && Vector3.Distance(srcB, nbrB) <= tol;
                bool revDir = Vector3.Distance(srcA, nbrB) <= tol && Vector3.Distance(srcB, nbrA) <= tol;

                if (!sameDir && !revDir)
                {
                    continue;
                }

                if (revDir != predictedReversed && sameDir != !predictedReversed)
                {
                    Debug.LogWarning($"DPT_SurfaceTileManager: cross-face edge match direction disagreed with the topology table ({srcFace}.{candidateEdge} -> {predictedNbrFace}.{predictedNbrEdge}). Using the measured direction.");
                }

                edgeSrc = candidateEdge;
                edgeNbr = predictedNbrEdge;
                reversed = revDir;
                return true;
            }

            return false;
        }

        public static void StitchTileBorders(
            Mesh sourceMesh,
            Mesh neighborMesh,
            Transform srcTrans = null,
            Transform nbrTrans = null,
            TileEdge? explicitEdgeSrc = null,
            TileEdge? explicitEdgeNbr = null,
            bool? explicitReversed = null)
        {
            if (sourceMesh == null || neighborMesh == null || srcTrans == null || nbrTrans == null)
            {
                return;
            }

            Vector3 srcPos = srcTrans.position;
            Vector3 nbrPos = nbrTrans.position;

            (float srcNomW, float srcNomL, int srcRes) = GetTileNominalDimensions(sourceMesh);
            (float nbrNomW, float nbrNomL, int nbrRes) = GetTileNominalDimensions(neighborMesh);
            float size = Mathf.Max(srcNomW, nbrNomW);
            int srcBoundaryRes = GetBoundaryResolution(sourceMesh, srcRes);
            int nbrBoundaryRes = GetBoundaryResolution(neighborMesh, nbrRes);
            int res = Mathf.Max(srcBoundaryRes, nbrBoundaryRes);

            TileEdge edgeSrc;
            TileEdge edgeNbr;
            bool reversed;
            bool foundEdges;

            if (explicitEdgeSrc.HasValue && explicitEdgeNbr.HasValue && explicitReversed.HasValue)
            {
                edgeSrc = explicitEdgeSrc.Value;
                edgeNbr = explicitEdgeNbr.Value;
                reversed = explicitReversed.Value;
                foundEdges = true;
            }
            else
            {
                reversed = false;
                foundEdges = DPT_CanonicalTileTopology.TryGetAdjacentEdges(srcPos, nbrPos, size, srcTrans.rotation, out edgeSrc, out edgeNbr);
                if (!foundEdges)
                {
                    foundEdges = TryFindCrossFaceEdgeMatch(srcTrans, nbrTrans, size, out edgeSrc, out edgeNbr, out reversed);
                }
            }

            if (!foundEdges)
            {
                return;
            }

            List<int>[] completeSource = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(
                sourceMesh, sourceMesh.vertices, edgeSrc, srcBoundaryRes, srcNomW, srcNomL);
            List<int>[] completeNeighbor = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(
                neighborMesh, neighborMesh.vertices, edgeNbr, nbrBoundaryRes, nbrNomW, nbrNomL);
            bool connectedBorder = completeSource != null && completeNeighbor != null;
            if (!connectedBorder)
            {
                Debug.LogWarning("[Vertex Terrain] Could not trace a complete tile border. Repair the damaged border before joining it to a neighbour.", srcTrans.gameObject);
                return;
            }
            bool needsRefinement = connectedBorder && (completeSource.Length != completeNeighbor.Length ||
                completeSource.Length > srcBoundaryRes + 1 || completeNeighbor.Length > nbrBoundaryRes + 1);
            if (needsRefinement)
            {
                DPT_UndoUtility.RecordTileUndo(sourceMesh, "Match Tile Borders", srcTrans.gameObject);
                DPT_UndoUtility.RecordTileUndo(neighborMesh, "Match Tile Borders", nbrTrans.gameObject);
                if (!DPT_SurfaceMathUtility.MatchTileBorderTopology(sourceMesh, neighborMesh, srcTrans, nbrTrans,
                    ref completeSource, ref completeNeighbor, reversed))
                {
                    return;
                }
            }
            if (connectedBorder)
            {
                res = completeSource.Length - 1;
            }

            Vector3[] srcVerts = sourceMesh.vertices;
            Color32[] srcColors = sourceMesh.colors32;
            Vector3[] srcNorms = sourceMesh.normals;
            List<Vector4> srcUV2 = new(); sourceMesh.GetUVs(2, srcUV2);
            List<Vector4> srcUV3 = new(); sourceMesh.GetUVs(3, srcUV3);

            Vector3[] nbrVerts = neighborMesh.vertices;
            _ = neighborMesh.colors32 != null && neighborMesh.colors32.Length == nbrVerts.Length ? neighborMesh.colors32 : new Color32[nbrVerts.Length];
            Vector3[] nbrNorms = neighborMesh.normals != null && neighborMesh.normals.Length == nbrVerts.Length ? neighborMesh.normals : new Vector3[nbrVerts.Length];
            List<Vector4> nbrUV2 = new(); neighborMesh.GetUVs(2, nbrUV2);
            if (nbrUV2.Count != nbrVerts.Length)
            {
                nbrUV2.Clear();
                for (int i = 0; i < nbrVerts.Length; i++)
                {
                    nbrUV2.Add(Vector4.zero);
                }
            }
            List<Vector4> nbrUV3 = new(); neighborMesh.GetUVs(3, nbrUV3);
            if (nbrUV3.Count != nbrVerts.Length)
            {
                nbrUV3.Clear();
                for (int i = 0; i < nbrVerts.Length; i++)
                {
                    nbrUV3.Add(Vector4.zero);
                }
            }

            bool hasSrcCols = srcColors != null && srcColors.Length == srcVerts.Length;
            bool hasSrcNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasSrcUV2 = srcUV2.Count == srcVerts.Length;
            bool hasSrcUV3 = srcUV3.Count == srcVerts.Length;

            List<int>[] srcEdgeNodes = completeSource;
            List<int>[] nbrEdgeNodes = completeNeighbor;

            for (int k = 0; k <= res; k++)
            {
                List<int> srcIndices = (srcEdgeNodes != null && k < srcEdgeNodes.Length) ? srcEdgeNodes[k] : null;
                int nbrK = reversed ? (res - k) : k;
                List<int> nbrIndices = (nbrEdgeNodes != null && nbrK < nbrEdgeNodes.Length) ? nbrEdgeNodes[nbrK] : null;

                if (srcIndices == null || srcIndices.Count == 0 || nbrIndices == null || nbrIndices.Count == 0)
                {
                    continue;
                }

                int s0 = srcIndices[0];
                Vector3 srcWPos = srcTrans.TransformPoint(srcVerts[s0]);
                Vector3 nbrLocalPos = nbrTrans.InverseTransformPoint(srcWPos);
                _ = hasSrcCols ? srcColors[s0] : new Color32(0, 0, 0, 255);
                _ = hasSrcUV2 ? srcUV2[s0] : Vector4.zero;
                _ = hasSrcUV3 ? srcUV3[s0] : Vector4.zero;

                Vector3 wNorm = hasSrcNorms ? srcTrans.TransformDirection(srcNorms[s0]).normalized : Vector3.up;
                Vector3 nbrLocalNorm = nbrTrans.InverseTransformDirection(wNorm).normalized;

                for (int i = 0; i < nbrIndices.Count; i++)
                {
                    int ni = nbrIndices[i];
                    if (ni < nbrVerts.Length)
                    {
                        nbrVerts[ni] = nbrLocalPos;
                        if (nbrNorms.Length > ni)
                        {
                            nbrNorms[ni] = nbrLocalNorm;
                        }
                    }
                }
            }

            neighborMesh.vertices = nbrVerts;
            neighborMesh.normals = nbrNorms;
            if (!IsPlanetoidTile(nbrTrans.gameObject))
            {
                DPT_SurfaceMathUtility.ApplyTriplanarTangents(neighborMesh);
            }
            neighborMesh.RecalculateBounds();
            neighborMesh.UploadMeshData(false);
            EditorUtility.SetDirty(neighborMesh);

            if (nbrTrans.TryGetComponent(out MeshCollider mc))
            {
                mc.sharedMesh = null;
                mc.sharedMesh = neighborMesh;
            }
            if (srcTrans.TryGetComponent(out MeshCollider srcMc))
            {
                srcMc.sharedMesh = null;
                srcMc.sharedMesh = sourceMesh;
            }
            DPT_GroundBrushUtility.TerrainTileContext srcCtx = new()
            {
                gameObject = srcTrans.gameObject,
                transform = srcTrans,
                mesh = sourceMesh,
                meshFilter = srcTrans.GetComponent<MeshFilter>(),
                collider = srcTrans.GetComponent<MeshCollider>()
            };
            DPT_GroundBrushUtility.TerrainTileContext nbrCtx = new()
            {
                gameObject = nbrTrans.gameObject,
                transform = nbrTrans,
                mesh = neighborMesh,
                meshFilter = nbrTrans.GetComponent<MeshFilter>(),
                collider = nbrTrans.GetComponent<MeshCollider>()
            };
            _ = DPT_TileSeamLedger.BuildAndRegisterCanonicalSeam(srcCtx, nbrCtx, edgeSrc, edgeNbr, reversed);

            EditorUtility.SetDirty(neighborMesh);
        }
        public static void SpherizeTileMesh(GameObject tileGo, Vector3 planetCenter, float radius)
        {
            if (tileGo == null || !tileGo.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
            {
                return;
            }

            Mesh mesh = mf.sharedMesh;
            Transform tr = tileGo.transform;
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals ?? new Vector3[verts.Length];
            Vector4[] tangents = new Vector4[verts.Length];

            Vector3 faceRightW = tr.right;
            Vector3 faceFwdW = tr.forward;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 worldPos = tr.TransformPoint(verts[i]);
                Vector3 fromCenter = worldPos - planetCenter;
                float dist = fromCenter.magnitude;
                if (dist < 0.0001f)
                {
                    continue;
                }

                Vector3 dir = fromCenter / dist;
                float elevationOffset = verts[i].y;
                Vector3 projectedWorld = planetCenter + (dir * (radius + elevationOffset));

                verts[i] = tr.InverseTransformPoint(projectedWorld);
                norms[i] = tr.InverseTransformDirection(dir).normalized;

                Vector3 orthoTangentW = faceRightW - (Vector3.Dot(faceRightW, dir) * dir);
                if (orthoTangentW.sqrMagnitude < 0.001f)
                {
                    orthoTangentW = faceFwdW - (Vector3.Dot(faceFwdW, dir) * dir);
                }
                orthoTangentW = orthoTangentW.normalized;

                Vector3 crossB = Vector3.Cross(dir, orthoTangentW);
                float handedness = (Vector3.Dot(crossB, faceFwdW) < 0f) ? -1.0f : 1.0f;
                Vector3 tangentL = tr.InverseTransformDirection(orthoTangentW).normalized;
                tangents[i] = new Vector4(tangentL.x, tangentL.y, tangentL.z, handedness);
            }

            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tangents;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);

            if (tileGo.TryGetComponent(out MeshCollider mc))
            {
                mc.sharedMesh = null;
                mc.sharedMesh = mesh;
            }
        }
        public struct PlanetoidCornerTile
        {
            public Mesh mesh;
            public Transform transform;
            public TileCorner corner;
        }
        public static void WeldPlanetoidCorner(
            IReadOnlyList<PlanetoidCornerTile> tiles,
            HashSet<GameObject> writableTiles = null)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            List<(Mesh mesh, Transform trans, Vector3[] verts, Vector3[] norms, List<int> flatIdx, bool writable)> perTile = new();

            foreach (PlanetoidCornerTile t in tiles)
            {
                if (t.mesh == null || t.transform == null)
                {
                    continue;
                }

                (float w, float l, int res) = GetTileNominalDimensions(t.mesh);
                // UNT0042: Snapshot each corner tile once.
#pragma warning disable UNT0042
                Vector3[] verts = t.mesh.vertices;
#pragma warning restore UNT0042
                List<int> idx = DPT_CanonicalTileTopology.GetCornerVertexIndices(t.mesh, verts, t.corner, res, w, l);
                if (idx == null || idx.Count == 0 || idx[0] >= verts.Length)
                {
                    continue;
                }
                // UNT0042: Snapshot each corner tile's normals once before the later seam update.
#pragma warning disable UNT0042
                Vector3[] norms = t.mesh.normals;
#pragma warning restore UNT0042
                bool hasNorms = norms != null && norms.Length == verts.Length;
                bool writable = writableTiles == null || writableTiles.Contains(t.transform.gameObject);

                perTile.Add((t.mesh, t.transform, verts, hasNorms ? norms : new Vector3[verts.Length], idx, writable));
            }

            if (perTile.Count < 2)
            {
                return;
            }

            bool hasProtectedAuthority = false;
            if (writableTiles != null)
            {
                for (int i = 0; i < perTile.Count; i++)
                {
                    if (!perTile[i].writable)
                    {
                        hasProtectedAuthority = true;
                        break;
                    }
                }
            }

            Vector3 posSum = Vector3.zero;
            Vector3 normSum = Vector3.zero;
            int sourceCount = 0;

            for (int i = 0; i < perTile.Count; i++)
            {
                (_, Transform trans, Vector3[] verts, Vector3[] norms, List<int> flatIdx, bool writable) = perTile[i];
                if (hasProtectedAuthority && writable)
                {
                    continue;
                }

                int firstIdx = flatIdx[0];
                posSum += trans.TransformPoint(verts[firstIdx]);

                Vector3 localNorm = firstIdx < norms.Length ? norms[firstIdx] : Vector3.up;
                normSum += trans.TransformDirection(localNorm).normalized;
                sourceCount++;
            }

            if (sourceCount == 0)
            {
                return;
            }

            Vector3 targetWorldPos = posSum / sourceCount;
            Vector3 targetWorldNorm = normSum.sqrMagnitude > 0.0001f ? normSum.normalized : Vector3.up;

            for (int i = 0; i < perTile.Count; i++)
            {
                (Mesh mesh, Transform trans, Vector3[] verts, Vector3[] norms, List<int> flatIdx, bool writable) = perTile[i];
                if (writableTiles != null && !writable)
                {
                    continue;
                }

                Vector3 localPos = trans.InverseTransformPoint(targetWorldPos);
                Vector3 localNorm = trans.InverseTransformDirection(targetWorldNorm).normalized;

                foreach (int vi in flatIdx)
                {
                    if (vi >= 0 && vi < verts.Length)
                    {
                        verts[vi] = localPos;
                        if (vi < norms.Length)
                        {
                            norms[vi] = localNorm;
                        }
                    }
                }
                // UNT0042: This writes the updated vertex buffer.
#pragma warning disable UNT0042
                mesh.vertices = verts;
#pragma warning restore UNT0042
                if (norms.Length == verts.Length)
                {
                    // UNT0042: This writes the updated normal buffer.
#pragma warning disable UNT0042
                    mesh.normals = norms;
#pragma warning restore UNT0042
                }
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
                EditorUtility.SetDirty(mesh);

                if (trans.TryGetComponent(out MeshCollider mc))
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mesh;
                }
            }
        }


        public static bool TryParsePlanetoidTileName(string name, out string prefix, out PlanetFace face, out int row, out int col)
        {
            prefix = string.Empty;
            face = default;
            row = 0;
            col = 0;

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            string[] parts = name.Split('_');
            if (parts.Length < 4)
            {
                return false;
            }

            if (!int.TryParse(parts[^1], out col) ||
                !int.TryParse(parts[^2], out row) ||
                !Enum.TryParse(parts[^3], out face))
            {
                return false;
            }

            prefix = string.Join("_", parts, 0, parts.Length - 3);
            return true;
        }

        public static bool GetPlanetoidContext(
            GameObject tileOrRoot,
            out Vector3 planetCenter,
            out float radius,
            out int tilesPerFace,
            out float tileSize,
            out int tileResolution,
            out PlanetoidShapePreset preset,
            out List<GameObject> allTiles)
        {
            planetCenter = Vector3.zero;
            radius = 100f;
            tilesPerFace = 1;
            tileSize = 30f;
            tileResolution = 64;
            preset = PlanetoidShapePreset.Planetoid;
            allTiles = new List<GameObject>();

            if (tileOrRoot == null)
            {
                return false;
            }

            if (tileOrRoot.transform.childCount > 0 && (tileOrRoot.GetComponent<MeshFilter>() == null || !DPT_GroundBrushUtility.IsTerrainTile(tileOrRoot)))
            {
                for (int i = 0; i < tileOrRoot.transform.childCount; i++)
                {
                    GameObject child = tileOrRoot.transform.GetChild(i).gameObject;
                    if (child.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && DPT_GroundBrushUtility.IsTerrainTile(child) && IsPlanetoidTile(child))
                    {
                        allTiles.Add(child);
                    }
                }
            }
            else
            {
                if (tileOrRoot.transform.parent != null)
                {
                    Transform parent = tileOrRoot.transform.parent;
                    for (int i = 0; i < parent.childCount; i++)
                    {
                        GameObject child = parent.GetChild(i).gameObject;
                        if (child.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && DPT_GroundBrushUtility.IsTerrainTile(child) && IsPlanetoidTile(child))
                        {
                            allTiles.Add(child);
                        }
                    }
                }
                else
                {
                    if (TryParsePlanetoidTileName(tileOrRoot.name, out string prefix, out _, out _, out _))
                    {
                        MeshFilter[] allMfs = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
                        foreach (MeshFilter mf in allMfs)
                        {
                            if (mf != null && mf.gameObject.name.StartsWith(prefix + "_") && IsPlanetoidTile(mf.gameObject))
                            {
                                allTiles.Add(mf.gameObject);
                            }
                        }
                    }
                    if (!allTiles.Contains(tileOrRoot) && IsPlanetoidTile(tileOrRoot))
                    {
                        allTiles.Add(tileOrRoot);
                    }
                }
            }

            if (allTiles.Count == 0)
            {
                allTiles.Add(tileOrRoot);
            }
            Vector3 sumPos = Vector3.zero;
            int validCount = 0;
            foreach (GameObject t in allTiles)
            {
                if (t != null)
                {
                    sumPos += t.transform.position;
                    validCount++;
                }
            }
            planetCenter = validCount > 0
                ? sumPos / validCount
                : tileOrRoot.transform.parent != null ? tileOrRoot.transform.parent.position : tileOrRoot.transform.position;

            GameObject sampleTile = allTiles.Contains(tileOrRoot) && tileOrRoot.GetComponent<MeshFilter>() != null ? tileOrRoot : allTiles[0];

            float r = Mathf.Abs(Vector3.Dot(sampleTile.transform.position - planetCenter, sampleTile.transform.up));
            if (r <= 1f && sampleTile.TryGetComponent(out MeshFilter mfSample) && mfSample.sharedMesh != null)
            {
                Bounds b = mfSample.sharedMesh.bounds;
                float maxExtent = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
                if (maxExtent > 1f)
                {
                    r = maxExtent;
                }
            }
            if (r > 1f)
            {
                radius = r;
            }
            else if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.newPlanetoidRadius > 1f)
            {
                radius = DPT_Vertex3DTerrainUI.Instance.newPlanetoidRadius;
            }

            int maxIdx = 0;
            foreach (GameObject t in allTiles)
            {
                if (TryParsePlanetoidTileName(t.name, out _, out _, out int row, out int col))
                {
                    maxIdx = Mathf.Max(maxIdx, row, col);
                }
            }
            tilesPerFace = Mathf.Max(1, maxIdx + 1);
            if (maxIdx == 0 && allTiles.Count > 1)
            {
                tilesPerFace = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(allTiles.Count / 6f)));
            }

            tileSize = radius * 2f / tilesPerFace;

            MeshFilter sampleFilter = sampleTile.GetComponent<MeshFilter>();
            Mesh sampleMesh = null;

            if (sampleFilter != null)
            {
                sampleMesh = sampleFilter.sharedMesh;
            }
            if (sampleMesh != null && sampleMesh.vertexCount > 0)
            {
                (_, _, int nomRes) = GetTileNominalDimensions(sampleMesh);
                if (nomRes is >= 8 and <= 512)
                {
                    tileResolution = nomRes;
                }
                else
                {
                    int vertR = Mathf.RoundToInt(Mathf.Sqrt(sampleMesh.vertexCount)) - 1;
                    if (vertR is >= 8 and <= 512)
                    {
                        tileResolution = vertR;
                    }
                }
            }
            else if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.newPlanetoidTileResolution >= 8)
            {
                tileResolution = DPT_Vertex3DTerrainUI.Instance.newPlanetoidTileResolution;
            }

            preset = PlanetoidShapePreset.Planetoid;
            if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.newPlanetoidPreset == PlanetoidShapePreset.Cube)
            {
                preset = PlanetoidShapePreset.Cube;
            }
            else if (sampleMesh != null && sampleMesh.vertexCount > 0)
            {
                Vector3[] verts = sampleMesh.vertices;
                float maxDist = 0f;
                int checkCount = Mathf.Min(verts.Length, 100);
                for (int vi = 0; vi < checkCount; vi++)
                {
                    float d = Vector3.Distance(sampleTile.transform.TransformPoint(verts[vi]), planetCenter);
                    if (d > maxDist)
                    {
                        maxDist = d;
                    }
                }
                if (maxDist > radius * 1.35f)
                {
                    preset = PlanetoidShapePreset.Cube;
                }
            }

            return true;
        }

        public static void ResetPlanetoid(
            GameObject rootOrTile,
            DPT_BiomeLibrary library,
            SurfacePipelineMode pipelineMode,
            PlanetoidShapePreset? explicitPreset = null,
            HashSet<GameObject> allowedTiles = null)
        {
            if (rootOrTile == null)
            {
                return;
            }

            if (!GetPlanetoidContext(
                rootOrTile,
                out Vector3 planetCenter,
                out float radius,
                out int tilesPerFace,
                out float tileSize,
                out int tileResolution,
                out PlanetoidShapePreset detectedPreset,
                out List<GameObject> allTiles))
            {
                return;
            }

            PlanetoidShapePreset preset = explicitPreset ?? detectedPreset;

            List<GameObject> tilesToReset = new();
            foreach (GameObject t in allTiles)
            {
                if (t != null && (allowedTiles == null || allowedTiles.Contains(t)))
                {
                    tilesToReset.Add(t);
                }
            }

            if (tilesToReset.Count == 0)
            {
                return;
            }

            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Reset Planetoid Surface");
            int undoGroup = Undo.GetCurrentGroup();

            if (allTiles.Count == 1 && !TryParsePlanetoidTileName(allTiles[0].name, out _, out _, out _, out _))
            {
                GameObject singleGo = allTiles[0];
                if (singleGo.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    Mesh destinationMesh = mf.sharedMesh;
                    DPT_UndoUtility.RecordTileUndo(destinationMesh, "Reset Planetoid Surface", singleGo);

                    ContinuousSphereTopology topo =
                        DPT_Vertex3DTerrainUI.Instance != null
                            ? DPT_Vertex3DTerrainUI.Instance.newPlanetoidTopology
                            : ContinuousSphereTopology.CubeSphere;

                    int resetResolution = tileResolution;
                    float resetRadius = radius;
                    SingleMeshPlanetoidShape resetShape = SingleMeshPlanetoidShape.Sphere;

                    if (!TryReadSingleMeshPlanetoidMetadata(
                            destinationMesh,
                            out topo,
                            out resetResolution,
                            out resetRadius,
                            out resetShape,
                            out float resetRoundness))
                    {
                        ContinuousSphereTopology preferredTopology =
                            DPT_Vertex3DTerrainUI.Instance != null
                                ? DPT_Vertex3DTerrainUI.Instance.newPlanetoidTopology
                                : ContinuousSphereTopology.CubeSphere;

                        if (!TryInferSingleMeshSphereSettings(
                                destinationMesh,
                                preferredTopology,
                                out topo,
                                out resetResolution))
                        {
                            topo = preferredTopology;

                            if (DPT_Vertex3DTerrainUI.Instance != null)
                            {
                                resetResolution =
                                    DPT_Vertex3DTerrainUI.Instance.newPlanetoidSubdivisions;
                            }
                        }

                        EntityId destinationId = destinationMesh.GetEntityId();
                        if (_nominalDimensionsCache.TryGetValue(
                                destinationId,
                                out (float w, float l, int res) cachedSingle) &&
                            cachedSingle.w > 0.001f)
                        {
                            resetRadius = cachedSingle.w * 0.5f;
                        }
                        else if (TryInferSingleMeshRadius(destinationMesh, out float inferredRadius))
                        {
                            resetRadius = inferredRadius;
                        }
                    }

                    resetRadius = Mathf.Max(0.001f, resetRadius);

                    Mesh newMesh = DPT_SurfaceMeshGenerator.GenerateContinuousPlanetoidMesh(
                        singleGo.name,
                        resetRadius,
                        topo,
                        resetResolution,
                        resetShape,
                        resetRoundness);
                    DPT_SurfaceMeshProcessor.SafeOverwriteMesh(newMesh, destinationMesh);
                    UnityEngine.Object.DestroyImmediate(newMesh);

                    SetSingleMeshPlanetoidMetadata(
                        destinationMesh,
                        topo,
                        resetResolution,
                        resetRadius,
                        resetShape,
                        resetRoundness);

                    DPT_SurfaceMeshGenerator.ApplyPlanetoidSurfaceNoise(
                        singleGo,
                        planetCenter,
                        DPT_SurfaceMeshGenerator.GetCurrentSurfaceNoiseSettings(),
                        useSurfaceNormals: resetShape != SingleMeshPlanetoidShape.Sphere);

                    destinationMesh.RecalculateBounds();
                    destinationMesh.UploadMeshData(false);

                    DPT_SurfaceMeshProcessor.ResetMeshPainting(
                        destinationMesh,
                        library,
                        pipelineMode);

                    if (singleGo.TryGetComponent(out MeshCollider mc))
                    {
                        mc.sharedMesh = null;
                        mc.sharedMesh = destinationMesh;
                    }

                    DPT_GroundBrushUtility.TerrainTileContext sCtx = new()
                    {
                        gameObject = singleGo,
                        transform = singleGo.transform,
                        meshFilter = mf,
                        mesh = destinationMesh,
                        collider = singleGo.GetComponent<MeshCollider>()
                    };
                    bool isSm = DPT_Vertex3DTerrainUI.Instance == null ||
                                DPT_Vertex3DTerrainUI.Instance.brushSettings == null ||
                                DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded;

                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                        new List<DPT_GroundBrushUtility.TerrainTileContext> { sCtx },
                        null,
                        isSm,
                        library,
                        recordUndo: false);

                    EditorUtility.SetDirty(destinationMesh);
                    AssetDatabase.SaveAssets();
                    Undo.CollapseUndoOperations(undoGroup);
                    return;
                }
            }

            string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tilesToReset[0]);
            DPT_UndoUtility.RecordFolderLedgerUndo(tilesToReset[0], "Reset Planetoid Surface");

            foreach (GameObject t in tilesToReset)
            {
                DPT_TileSeamLedger.ClearSeamsForTile(t);
            }

            Dictionary<PlanetFace, GameObject[,]> faceGrids = new();
            foreach (PlanetFace face in Enum.GetValues(typeof(PlanetFace)))
            {
                faceGrids[face] = new GameObject[tilesPerFace, tilesPerFace];
            }

            foreach (GameObject tile in allTiles)
            {
                if (tile == null)
                {
                    continue;
                }

                if (TryParsePlanetoidTileName(tile.name, out _, out PlanetFace face, out int row, out int col))
                {
                    if (row >= 0 && row < tilesPerFace && col >= 0 && col < tilesPerFace)
                    {
                        faceGrids[face][row, col] = tile;
                        continue;
                    }
                }

                if (TryIdentifyPlanetFace(tile.transform.rotation, out PlanetFace faceFromRot))
                {
                    Quaternion faceRot = DPT_CanonicalTileTopology.GetPlanetFaceRotation(faceFromRot);
                    Vector3 localFace = Quaternion.Inverse(faceRot) * (tile.transform.position - planetCenter);
                    float half = (tilesPerFace - 1) * 0.5f;
                    int c = Mathf.Clamp(Mathf.RoundToInt((localFace.x / tileSize) + half), 0, tilesPerFace - 1);
                    int r = Mathf.Clamp(Mathf.RoundToInt((localFace.z / tileSize) + half), 0, tilesPerFace - 1);
                    faceGrids[faceFromRot][r, c] = tile;
                }
            }

            foreach (GameObject t in tilesToReset)
            {
                if (!t.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                {
                    continue;
                }

                DPT_UndoUtility.RecordTileUndo(mf.sharedMesh, "Reset Planetoid Surface", t);
                bool preserveHighDensityBorders =
                    HasHighDensityBorders(mf.sharedMesh) ||
                    TryInferHighDensityBorderTopology(mf.sharedMesh, tileResolution);

                SetHighDensityBorders(mf.sharedMesh, preserveHighDensityBorders, tileResolution);

                DPT_SurfaceMeshGenerator.RestoreCleanFlatGeometry(
                    mf.sharedMesh,
                    tileResolution,
                    TerrainShapePreset.FlatPlane,
                    tileSize,
                    tileSize);
                SetHighDensityBorders(mf.sharedMesh, preserveHighDensityBorders, tileResolution);

                DPT_SurfaceMeshProcessor.ResetMeshPainting(mf.sharedMesh, library, pipelineMode);
            }

            foreach (PlanetFace face in faceGrids.Keys)
            {
                GameObject[,] grid = faceGrids[face];
                for (int r = 0; r < tilesPerFace; r++)
                {
                    for (int c = 0; c < tilesPerFace; c++)
                    {
                        if (grid[r, c] == null)
                        {
                            continue;
                        }

                        if (r > 0 && grid[r - 1, c] != null)
                        {
                            bool aReset = allowedTiles == null || allowedTiles.Contains(grid[r - 1, c]);
                            bool bReset = allowedTiles == null || allowedTiles.Contains(grid[r, c]);
                            if (aReset && bReset)
                            {
                                StitchTileBorders(
                                    grid[r - 1, c].GetComponent<MeshFilter>().sharedMesh,
                                    grid[r, c].GetComponent<MeshFilter>().sharedMesh,
                                    grid[r - 1, c].transform,
                                    grid[r, c].transform);
                            }
                        }
                        if (c > 0 && grid[r, c - 1] != null)
                        {
                            bool aReset = allowedTiles == null || allowedTiles.Contains(grid[r, c - 1]);
                            bool bReset = allowedTiles == null || allowedTiles.Contains(grid[r, c]);
                            if (aReset && bReset)
                            {
                                StitchTileBorders(
                                    grid[r, c - 1].GetComponent<MeshFilter>().sharedMesh,
                                    grid[r, c].GetComponent<MeshFilter>().sharedMesh,
                                    grid[r, c - 1].transform,
                                    grid[r, c].transform);
                            }
                        }
                    }
                }
            }

            if (preset == PlanetoidShapePreset.Planetoid)
            {
                foreach (GameObject t in tilesToReset)
                {
                    SpherizeTileMesh(t, planetCenter, radius);
                }
            }

            SurfaceNoiseSettings resetSurfaceNoise = DPT_SurfaceMeshGenerator.GetCurrentSurfaceNoiseSettings();
            if (resetSurfaceNoise.IsActive)
            {
                foreach (GameObject t in tilesToReset)
                {
                    DPT_SurfaceMeshGenerator.ApplyPlanetoidSurfaceNoise(
                        t,
                        planetCenter,
                        resetSurfaceNoise);
                }
            }

            if (allowedTiles != null)
            {
                foreach (PlanetFace face in faceGrids.Keys)
                {
                    GameObject[,] grid = faceGrids[face];
                    for (int r = 0; r < tilesPerFace; r++)
                    {
                        for (int c = 0; c < tilesPerFace; c++)
                        {
                            GameObject current = grid[r, c];
                            if (current == null)
                            {
                                continue;
                            }

                            if (r > 0 && grid[r - 1, c] != null)
                            {
                                GameObject a = grid[r - 1, c];
                                GameObject b = current;
                                bool aReset = allowedTiles.Contains(a);
                                bool bReset = allowedTiles.Contains(b);
                                if (aReset != bReset)
                                {
                                    GameObject authority = aReset ? b : a;
                                    GameObject resetTile = aReset ? a : b;
                                    StitchTileBorders(
                                        authority.GetComponent<MeshFilter>().sharedMesh,
                                        resetTile.GetComponent<MeshFilter>().sharedMesh,
                                        authority.transform,
                                        resetTile.transform);
                                }
                            }

                            if (c > 0 && grid[r, c - 1] != null)
                            {
                                GameObject a = grid[r, c - 1];
                                GameObject b = current;
                                bool aReset = allowedTiles.Contains(a);
                                bool bReset = allowedTiles.Contains(b);
                                if (aReset != bReset)
                                {
                                    GameObject authority = aReset ? b : a;
                                    GameObject resetTile = aReset ? a : b;
                                    StitchTileBorders(
                                        authority.GetComponent<MeshFilter>().sharedMesh,
                                        resetTile.GetComponent<MeshFilter>().sharedMesh,
                                        authority.transform,
                                        resetTile.transform);
                                }
                            }
                        }
                    }
                }
            }

            HashSet<(PlanetFace, TileEdge)> stitchedEdges = new();
            TileEdge[] allEdges = { TileEdge.South_NegZ, TileEdge.North_PosZ, TileEdge.West_NegX, TileEdge.East_PosX };

            foreach (PlanetFace faceA in faceGrids.Keys)
            {
                foreach (TileEdge edgeA in allEdges)
                {
                    if (stitchedEdges.Contains((faceA, edgeA)))
                    {
                        continue;
                    }

                    if (!DPT_CanonicalTileTopology.TryGetCrossFaceNeighbor(faceA, edgeA, out PlanetFace faceB, out TileEdge edgeB, out bool reversed))
                    {
                        continue;
                    }

                    if (!faceGrids.ContainsKey(faceB))
                    {
                        continue;
                    }

                    GameObject[] edgeTilesA = GetEdgeTilesInOrder(faceGrids[faceA], edgeA);
                    GameObject[] edgeTilesB = GetEdgeTilesInOrder(faceGrids[faceB], edgeB);

                    for (int i = 0; i < edgeTilesA.Length; i++)
                    {
                        int j = reversed ? (edgeTilesB.Length - 1 - i) : i;

                        if (j < 0 ||
                            j >= edgeTilesB.Length ||
                            edgeTilesA[i] == null ||
                            edgeTilesB[j] == null)
                        {
                            continue;
                        }

                        GameObject tileA = edgeTilesA[i];
                        GameObject tileB = edgeTilesB[j];
                        bool aReset = allowedTiles == null || allowedTiles.Contains(tileA);
                        bool bReset = allowedTiles == null || allowedTiles.Contains(tileB);

                        if (aReset && bReset)
                        {
                            StitchTileBorders(
                                tileA.GetComponent<MeshFilter>().sharedMesh,
                                tileB.GetComponent<MeshFilter>().sharedMesh,
                                tileA.transform,
                                tileB.transform,
                                edgeA,
                                edgeB,
                                reversed);
                        }
                        else if (aReset && !bReset)
                        {
                            StitchTileBorders(
                                tileB.GetComponent<MeshFilter>().sharedMesh,
                                tileA.GetComponent<MeshFilter>().sharedMesh,
                                tileB.transform,
                                tileA.transform,
                                edgeB,
                                edgeA,
                                reversed);
                        }
                        else if (!aReset && bReset)
                        {
                            StitchTileBorders(
                                tileA.GetComponent<MeshFilter>().sharedMesh,
                                tileB.GetComponent<MeshFilter>().sharedMesh,
                                tileA.transform,
                                tileB.transform,
                                edgeA,
                                edgeB,
                                reversed);
                        }
                    }

                    _ = stitchedEdges.Add((faceA, edgeA));
                    _ = stitchedEdges.Add((faceB, edgeB));
                }
            }

            for (int cornerId = 0; cornerId < 8; cornerId++)
            {
                (PlanetFace face, TileCorner corner)[] group = DPT_CanonicalTileTopology.GetFaceCornersForCubeCorner(cornerId);
                if (group == null)
                {
                    continue;
                }

                List<PlanetoidCornerTile> cornerTiles = new();
                bool anyInAllowed = false;
                foreach ((PlanetFace face, TileCorner corner) in group)
                {
                    if (!faceGrids.TryGetValue(face, out GameObject[,] grid) || grid == null)
                    {
                        continue;
                    }

                    GameObject tile = GetGridCornerTile(grid, corner);
                    if (tile == null)
                    {
                        continue;
                    }

                    if (allowedTiles == null || allowedTiles.Contains(tile))
                    {
                        anyInAllowed = true;
                    }

                    cornerTiles.Add(new PlanetoidCornerTile
                    {
                        mesh = tile.GetComponent<MeshFilter>().sharedMesh,
                        transform = tile.transform,
                        corner = corner
                    });
                }

                if (cornerTiles.Count >= 2 && anyInAllowed)
                {
                    WeldPlanetoidCorner(cornerTiles, allowedTiles);
                }
            }

            foreach (GameObject t in tilesToReset)
            {
                if (t != null && t.TryGetComponent(out MeshCollider mc) && t.TryGetComponent(out MeshFilter mf))
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mf.sharedMesh;
                }
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allContexts = new();
            List<DPT_GroundBrushUtility.TerrainTileContext> resetContexts = new();
            HashSet<GameObject> resetSet = new(tilesToReset);

            foreach (GameObject tile in allTiles)
            {
                if (tile != null && tile.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    DPT_GroundBrushUtility.TerrainTileContext ctx = new()
                    {
                        gameObject = tile,
                        transform = tile.transform,
                        meshFilter = mf,
                        mesh = mf.sharedMesh,
                        collider = tile.GetComponent<MeshCollider>()
                    };

                    allContexts.Add(ctx);
                    if (resetSet.Contains(tile))
                    {
                        resetContexts.Add(ctx);
                    }
                }
            }

            bool isSmooth = DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.brushSettings == null || DPT_Vertex3DTerrainUI.Instance.brushSettings.isSmoothShaded;

            if (allContexts.Count > 1)
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(allContexts);
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> syncContexts =
                allowedTiles == null ? allContexts : resetContexts;

            if (syncContexts.Count > 1)
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(syncContexts);
                DPT_TileSeamLedger.SynchronizeSeams(syncContexts, isSmooth);
                DPT_TileSeamLedger.SynchronizeSeamBiomes(syncContexts);
            }

            if (!string.IsNullOrEmpty(folder))
            {
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
            }

            DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                syncContexts,
                null,
                isSmooth,
                library,
                recordUndo: false,
                includeSeamPartners: allowedTiles == null);

            Undo.CollapseUndoOperations(undoGroup);
        }

        public static void ResetPlanetoidTile(
            GameObject tileGo,
            DPT_BiomeLibrary library,
            SurfacePipelineMode pipelineMode,
            PlanetoidShapePreset? explicitPreset = null)
        {
            if (tileGo == null)
            {
                return;
            }

            ResetPlanetoid(tileGo, library, pipelineMode, explicitPreset, new HashSet<GameObject> { tileGo });
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleTileManagerSceneClosing;
            UnityEditor.EditorApplication.playModeStateChanged -= HandleTileManagerPlayModeChanged;
        }
#endif
    }
}
