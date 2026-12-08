using DPT.Core.Editor;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        [System.NonSerialized] private Dictionary<GameObject, TerrainTileEntry> _tileQueryEntries;
        [System.NonSerialized] private HashSet<GameObject> _knownSceneTerrainTiles = new();
        [System.NonSerialized] private bool _sceneTerrainSyncPending;

        private void RemapGenerationBiomeSelections(System.Func<int, int> remap)
        {
            newTerrainBiomeID = remap(newTerrainBiomeID);
            newPlanetoidBiomeID = remap(newPlanetoidBiomeID);
            newIslandTopBiomeID = remap(newIslandTopBiomeID);
            newIslandBottomBiomeID = remap(newIslandBottomBiomeID);
        }

        private void DrawGenerationBiomeSelector(string label, ref int biomeID)
        {
            List<BiomePreset> biomes = groundLibrary != null ? groundLibrary.GetActiveBiomes(brushSettings.pipelineMode) : null;
            List<GUIContent> labels = new();
            List<int> ids = new();
            if (biomes != null)
            {
                foreach (BiomePreset biome in biomes)
                {
                    if (biome == null || biome.id < 0 || biome.id > 255) continue;
                    ids.Add(biome.id);
                    labels.Add(new GUIContent($"{biome.id}: {biome.name}"));
                }
            }
            if (ids.Count == 0)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("Assign a biome library to choose the starting terrain biome."), MessageType.Info);
                return;
            }
            int selected = Mathf.Max(0, ids.IndexOf(biomeID));
            selected = EditorGUILayout.Popup(DPT_TerrainHotkeys.Content(label, "Biome applied to the new terrain when it is generated."), selected, labels.ToArray());
            biomeID = ids[selected];
        }

        private long GetTotalTileVertexCount()
        {
            long total = 0;
            if (targetTiles == null) return total;
            var countedTiles = new HashSet<GameObject>();
            foreach (TerrainTileEntry entry in targetTiles)
            {
                if (entry == null || entry.tile == null || !countedTiles.Add(entry.tile)) continue;
                if (entry.tile.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                    total += filter.sharedMesh.vertexCount;
            }
            return total;
        }

        public sealed class TileStatusQueryScope : System.IDisposable
        {
            private readonly DPT_Vertex3DTerrainUI _ui;
            private readonly Dictionary<GameObject, TerrainTileEntry> _previous;
            private bool _disposed;

            internal TileStatusQueryScope(DPT_Vertex3DTerrainUI ui)
            {
                _ui = ui;
                if (ui == null) return;
                _previous = ui._tileQueryEntries;
                if (_previous != null) return;
                ui._tileQueryEntries = new Dictionary<GameObject, TerrainTileEntry>();
                if (ui.targetTiles == null) return;
                foreach (TerrainTileEntry entry in ui.targetTiles)
                {
                    if (entry != null && entry.tile != null && !ui._tileQueryEntries.ContainsKey(entry.tile))
                        ui._tileQueryEntries.Add(entry.tile, entry);
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_ui != null) _ui._tileQueryEntries = _previous;
            }
        }
        public static TileStatusQueryScope BeginTileStatusQuery()
        {
            return new TileStatusQueryScope(Instance);
        }

        private TerrainTileEntry GetTileStatusEntry(GameObject go)
        {
            if (_tileQueryEntries != null)
                return _tileQueryEntries.TryGetValue(go, out TerrainTileEntry entry) ? entry : null;
            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (targetTiles[i] != null && targetTiles[i].tile == go) return targetTiles[i];
            }
            return null;
        }

        public bool HasTileInTargetList(GameObject go)
        {
            if (go == null || targetTiles == null)
            {
                return false;
            }

            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (targetTiles[i] != null && targetTiles[i].tile == go)
                {
                    return true;
                }
            }
            return false;
        }

        public void EnsureTileInTargetList(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            targetTiles ??= new();
            if (!HasTileInTargetList(go))
            {
                targetTiles.Add(new TerrainTileEntry(go, true, true));
                DPT_GroundBrushUtility.MarkTileCacheDirty();
            }
        }

        public bool GetTileActive(GameObject go)
        {
            if (go == null || !go.activeInHierarchy || targetTiles == null || targetTiles.Count == 0)
            {
                return false;
            }

            TerrainTileEntry entry = GetTileStatusEntry(go);
            return entry != null && entry.isActive;
        }

        public static bool IsTileActive(GameObject go)
        {
            return go != null && go.activeInHierarchy && (Instance == null || Instance.GetTileActive(go));
        }

        public bool GetTilePaintable(GameObject go)
        {
            if (go == null || !go.activeInHierarchy || targetTiles == null || targetTiles.Count == 0)
            {
                return false;
            }

            TerrainTileEntry entry = GetTileStatusEntry(go);
            return entry != null && entry.isActive && entry.isPaintable;
        }

        public bool GetTileSculptable(GameObject go)
        {
            if (go == null || !go.activeInHierarchy || targetTiles == null || targetTiles.Count == 0)
            {
                return false;
            }

            TerrainTileEntry entry = GetTileStatusEntry(go);
            return entry != null && entry.isActive && entry.isSculptable;
        }

        public static bool IsTilePaintable(GameObject go)
        {
            return go != null && go.activeInHierarchy && (Instance == null || Instance.GetTilePaintable(go));
        }

        public static bool IsTileSculptable(GameObject go)
        {
            return go != null && go.activeInHierarchy && (Instance == null || Instance.GetTileSculptable(go));
        }

        private static Vector3 ResolveGeneratedSpawnPosition(
            SurfaceSpawnPosition spawnPosition,
            Vector3 positionOffset)
        {
            switch (spawnPosition)
            {
                case SurfaceSpawnPosition.PositionOffset:
                    return positionOffset;

                case SurfaceSpawnPosition.SceneViewCenter:
                    return SceneView.lastActiveSceneView != null
                        ? SceneView.lastActiveSceneView.pivot
                        : Vector3.zero;

                case SurfaceSpawnPosition.GroundSnappedView:
                    if (SceneView.lastActiveSceneView != null)
                    {
                        Vector3 pivot = SceneView.lastActiveSceneView.pivot;
                        return new Vector3(pivot.x, 0f, pivot.z);
                    }
                    return Vector3.zero;

                case SurfaceSpawnPosition.WorldOrigin:
                default:
                    return Vector3.zero;
            }
        }

        private static void DrawGeneratedSpawnControls(
            ref SurfaceSpawnPosition spawnPosition,
            ref Vector3 positionOffset)
        {
            spawnPosition = (SurfaceSpawnPosition)DPT_ResponsiveGUI.EnumPopup(
                new GUIContent(
                    DPT_Localization.T("Spawn Position"),
                    DPT_Localization.T("World Origin: (0,0,0). Position Offset: absolute XYZ position relative to world origin. Scene View Center: camera orbit pivot. Ground-Snapped View: camera XZ with Y=0.")),
                spawnPosition);

            if (spawnPosition == SurfaceSpawnPosition.PositionOffset)
            {
                positionOffset = DPT_ResponsiveGUI.Vector3Field(
                    new GUIContent(
                        DPT_Localization.T("Position Offset"),
                        DPT_Localization.T("Absolute XYZ position measured from world origin.")),
                    positionOffset);
            }
        }

        private void DrawSurfaceVariationControls()
        {
            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

            surfaceVariationEnabled = DPT_ResponsiveGUI.Toggle(
                new GUIContent(
                    DPT_Localization.T("Surface Variation"),
                    DPT_Localization.T("Adds deterministic height variation to generated terrain, planetoids and floating-island tops.")),
                surfaceVariationEnabled);

            if (surfaceVariationEnabled)
            {
                surfaceNoiseStrength = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Strength", "Maximum height displacement in world meters."),
                    surfaceNoiseStrength,
                    0f,
                    100f);

                surfaceNoiseFeatureSize = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Feature Size", "Approximate world-space size of the largest noise features. Larger values create broader hills."),
                    surfaceNoiseFeatureSize,
                    1f,
                    1000f);

                surfaceNoiseOctaves = DPT_ResponsiveGUI.IntSlider(
                    DPT_TerrainHotkeys.Content("Detail", "Number of fractal noise layers. Higher values add finer detail."),
                    surfaceNoiseOctaves,
                    1,
                    6);

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                surfaceNoiseSeed = EditorGUILayout.IntField(
                    new GUIContent(
                        DPT_Localization.T("World Seed"),
                        DPT_Localization.T("Controls the deterministic world noise pattern. It stays unchanged until you edit it or press Randomize.")),
                    surfaceNoiseSeed);

                if (DPT_ResponsiveGUI.Button(
                    new GUIContent(
                        DPT_Localization.T("Randomize"),
                        DPT_Localization.T("Choose a new world seed.")),
                    PremiumStyles.MiniBtn,
                    GUILayout.Width(92f)))
                {
                    int previousSeed = surfaceNoiseSeed;
                    surfaceNoiseSeed = System.Guid.NewGuid().GetHashCode();
                    if (surfaceNoiseSeed == previousSeed)
                    {
                        surfaceNoiseSeed = unchecked(previousSeed + 1);
                    }

                    GUI.changed = true;
                    GUI.FocusControl(null);
                }

                DPT_ResponsiveGUI.EndHorizontal();
            }

            DPT_ResponsiveGUI.EndVertical();
        }

        private static string GetUniqueGeneratedObjectName(string requestedName, string fallbackName)
        {
            string cleanName = string.IsNullOrWhiteSpace(requestedName)
                ? fallbackName
                : requestedName.Trim().Replace(" ", "_");

            if (!SceneObjectNameExists(cleanName))
            {
                return cleanName;
            }

            int lastUnderscore = cleanName.LastIndexOf('_');
            string prefix;
            int index;

            if (lastUnderscore >= 0 &&
                lastUnderscore < cleanName.Length - 1 &&
                int.TryParse(cleanName[(lastUnderscore + 1)..], out int existingIndex))
            {
                prefix = cleanName[..(lastUnderscore + 1)];
                index = existingIndex + 1;
            }
            else
            {
                prefix = cleanName + "_";
                index = 1;
            }

            string candidate;
            do
            {
                candidate = $"{prefix}{index:00}";
                index++;
            }
            while (SceneObjectNameExists(candidate));

            return candidate;
        }

        private static bool SceneObjectNameExists(string objectName)
        {
            for (int sceneIndex = 0; sceneIndex < UnityEngine.SceneManagement.SceneManager.sceneCount; sceneIndex++)
            {
                UnityEngine.SceneManagement.Scene scene =
                    UnityEngine.SceneManagement.SceneManager.GetSceneAt(sceneIndex);

                if (!scene.isLoaded)
                {
                    continue;
                }

                GameObject[] roots = scene.GetRootGameObjects();
                foreach (GameObject root in roots)
                {
                    Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                    foreach (Transform t in transforms)
                    {
                        if (t != null && t.name == objectName)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        internal static bool IsSceneObjectInTargetStage(GameObject go)
        {
            return go != null && !EditorUtility.IsPersistent(go) && go.scene.IsValid() && go.scene.isLoaded &&
                   UnityEditor.SceneManagement.StageUtility.GetStageHandle(go) ==
                   UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle();
        }

        private void HandleSceneTerrainHierarchyChanged()
        {
            _sceneTerrainSyncPending = true;
            DPT_GroundBrushUtility.MarkTileCacheDirty();
        }

        private void RefreshSceneTerrainTargetsIfNeeded()
        {
            if (!_sceneTerrainSyncPending || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode) return;
            _sceneTerrainSyncPending = false;
            SyncSceneTerrainTilesInternal(onlyNewTiles: true);
            UpdateTargetFromSelection();
            Repaint();
            SceneView.RepaintAll();
        }

        private void UpdateTargetFromSelection()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            GameObject selected = Selection.activeGameObject;
            if (!IsSceneObjectInTargetStage(selected) || !selected.activeInHierarchy) return;

            MeshFilter[] filters = selected.GetComponentsInChildren<MeshFilter>();
            GameObject selectedTile = null;
            bool hasNewTiles = false;
            foreach (MeshFilter filter in filters)
            {
                GameObject go = filter.gameObject;
                if (!IsSceneObjectInTargetStage(go) || !DPT_GroundBrushUtility.IsTerrainTile(go)) continue;
                if (!HasTileInTargetList(go) && (_knownSceneTerrainTiles == null || !_knownSceneTerrainTiles.Contains(go)))
                    hasNewTiles = true;
                if (selectedTile == null) selectedTile = go;
            }
            if (hasNewTiles) SyncSceneTerrainTilesInternal(onlyNewTiles: true);
            if (selectedTile == null || !HasTileInTargetList(selectedTile) || targetObject == selectedTile) return;
            DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            targetObject = selectedTile;
            Repaint();
            SceneView.RepaintAll();
        }

        public void SyncSceneTerrainTiles()
        {
            SyncSceneTerrainTilesInternal(onlyNewTiles: false);
        }

        private void SyncSceneTerrainTilesInternal(bool onlyNewTiles)
        {
            targetTiles ??= new();
            _knownSceneTerrainTiles ??= new();
            _ = targetTiles.RemoveAll(e => e == null || !IsSceneObjectInTargetStage(e.tile));

            HashSet<GameObject> sceneTiles = new();
            HashSet<string> folders = new(System.StringComparer.OrdinalIgnoreCase);
            MeshFilter[] filters = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Include);
            foreach (MeshFilter mf in filters)
            {
                if (mf == null || mf.sharedMesh == null || !IsSceneObjectInTargetStage(mf.gameObject) ||
                    !DPT_GroundBrushUtility.IsTerrainTile(mf.gameObject)) continue;
                GameObject go = mf.gameObject;
                sceneTiles.Add(go);
                if (onlyNewTiles && _knownSceneTerrainTiles.Contains(go)) continue;
                EnsureTileInTargetList(go);
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(go);
                if (!string.IsNullOrEmpty(folder)) folders.Add(folder);
            }
            _knownSceneTerrainTiles = sceneTiles;

            if (!IsSceneObjectInTargetStage(targetObject) || !HasTileInTargetList(targetObject))
            {
                targetObject = null;
                foreach (TerrainTileEntry entry in targetTiles)
                {
                    if (entry.isActive && entry.tile.activeInHierarchy) { targetObject = entry.tile; break; }
                }
            }

            DPT_GroundBrushUtility.MarkTileCacheDirty();
            if (folders.Count == 0) return;
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            foreach (string folder in folders)
                DPT_TileSeamLedger.RestoreActiveSeamsFromLedgerAsset(folder, allTiles, clearExisting: false);
        }

        public void PopulateTargetTilesFromScene()
        {
            SyncSceneTerrainTiles();
            Repaint();
            SceneView.RepaintAll();
        }

        public void AddSelectedToTargetTiles()
        {
            targetTiles ??= new();
            GameObject[] sel = Selection.gameObjects;
            if (sel == null || sel.Length == 0)
            {
                return;
            }

            foreach (GameObject go in sel)
            {
                if (go == null)
                {
                    continue;
                }

                if (DPT_GroundBrushUtility.IsTerrainTile(go) && !HasTileInTargetList(go))
                {
                    targetTiles.Add(new TerrainTileEntry(go, true, true));
                }
                else
                {
                    foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
                    {
                        GameObject child = filter.gameObject;
                        if (IsSceneObjectInTargetStage(child) && DPT_GroundBrushUtility.IsTerrainTile(child))
                            EnsureTileInTargetList(child);
                    }
                }
            }
            if (targetTiles.Count > 0 && targetObject == null)
            {
                targetObject = targetTiles[0].tile;
            }
            DPT_GroundBrushUtility.MarkTileCacheDirty();
            Repaint();
            SceneView.RepaintAll();
        }

        public void SetAllTargetTilesActive(bool state)
        {
            if (targetTiles == null)
            {
                return;
            }

            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (targetTiles[i] != null)
                {
                    targetTiles[i].isActive = state;
                }
            }
            DPT_GroundBrushUtility.MarkTileCacheDirty();
            Repaint();
            SceneView.RepaintAll();
        }

        public void SetAllTargetTilesPaintable(bool state)
        {
            if (targetTiles == null)
            {
                return;
            }

            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (targetTiles[i] != null)
                {
                    targetTiles[i].isPaintable = state;
                }
            }
            DPT_GroundBrushUtility.MarkTileCacheDirty();
            Repaint();
            SceneView.RepaintAll();
        }

        public void SetAllTargetTilesSculptable(bool state)
        {
            if (targetTiles == null)
            {
                return;
            }

            for (int i = 0; i < targetTiles.Count; i++)
            {
                if (targetTiles[i] != null)
                {
                    targetTiles[i].isSculptable = state;
                }
            }
            DPT_GroundBrushUtility.MarkTileCacheDirty();
            Repaint();
            SceneView.RepaintAll();
        }

        private const int CreationPreviewTerrainMaxResolution = 32;
        private const int CreationPreviewIslandMaxResolution = 32;
        private const int CreationPreviewSphereMaxResolution = 32;
        private const int CreationPreviewIcosphereMaxSubdivisions = 4;

        private void InvalidateCreationPreview()
        {
            _creationPreviewHash = int.MinValue;
        }

        private void DestroyCreationPreviewMesh()
        {
            if (_creationPreviewMesh != null)
            {
                DestroyImmediate(_creationPreviewMesh);
                _creationPreviewMesh = null;
            }
        }

        private void DisposeCreationPreview()
        {
            DestroyCreationPreviewMesh();
            _creationPreviewHash = int.MinValue;

            if (_creationPreviewMaterial != null)
            {
                DestroyImmediate(_creationPreviewMaterial);
                _creationPreviewMaterial = null;
            }
        }

        private int GetCreationPreviewHash()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + (int)terrainCreationType;
                hash = (hash * 31) + (surfaceVariationEnabled ? 1 : 0);
                if (surfaceVariationEnabled)
                {
                    hash = (hash * 31) + surfaceNoiseSeed;
                    hash = (hash * 31) + surfaceNoiseStrength.GetHashCode();
                    hash = (hash * 31) + surfaceNoiseFeatureSize.GetHashCode();
                    hash = (hash * 31) + surfaceNoiseOctaves;
                }

                switch (terrainCreationType)
                {
                    case TerrainCreationType.FlatTerrain:
                        hash = (hash * 31) + newTerrainSize.GetHashCode();
                        hash = (hash * 31) + (int)newTerrainPreset;
                        hash = (hash * 31) + Mathf.Min(newTerrainResolution, CreationPreviewTerrainMaxResolution);
                        if (surfaceVariationEnabled)
                        {
                            Vector3 noiseOrigin = ResolveGeneratedSpawnPosition(newTerrainSpawnPos, newTerrainSpawnOffset);
                            hash = (hash * 31) + noiseOrigin.x.GetHashCode();
                            hash = (hash * 31) + noiseOrigin.z.GetHashCode();
                        }
                        break;

                    case TerrainCreationType.Planet:
                        hash = (hash * 31) + newPlanetoidRadius.GetHashCode();
                        hash = (hash * 31) + (int)newPlanetoidStructure;
                        if (newPlanetoidStructure == PlanetoidStructure.SingleMesh)
                        {
                            hash = (hash * 31) + (int)newSingleMeshPlanetoidShape;
                            if (newSingleMeshPlanetoidShape == SingleMeshPlanetoidShape.RoundedCube)
                            {
                                hash = (hash * 31) + newSingleMeshPlanetoidRoundness.GetHashCode();
                            }

                            hash = (hash * 31) + (int)newPlanetoidTopology;
                            int previewResolution =
                                newSingleMeshPlanetoidShape == SingleMeshPlanetoidShape.Sphere &&
                                newPlanetoidTopology == ContinuousSphereTopology.Icosphere
                                    ? Mathf.Min(newPlanetoidSubdivisions, CreationPreviewIcosphereMaxSubdivisions)
                                    : Mathf.Min(newPlanetoidSubdivisions, CreationPreviewSphereMaxResolution);
                            hash = (hash * 31) + previewResolution;
                        }
                        else
                        {
                            hash = (hash * 31) + (int)newPlanetoidPreset;
                        }
                        break;

                    case TerrainCreationType.FloatingIsland:
                        hash = (hash * 31) + newIslandWidth.GetHashCode();
                        hash = (hash * 31) + newIslandLength.GetHashCode();
                        hash = (hash * 31) + newIslandDepth.GetHashCode();
                        hash = (hash * 31) + (int)newIslandBottomShape;
                        hash = (hash * 31) + (int)newIslandPlateauShape;
                        hash = (hash * 31) + (int)newIslandTopPreset;
                        hash = (hash * 31) + newIslandNoise.GetHashCode();
                        hash = (hash * 31) + (newIslandRoundEdges ? 1 : 0);
                        if (newIslandRoundEdges)
                        {
                            hash = (hash * 31) + newIslandEdgeRoundness.GetHashCode();
                        }
                        hash = (hash * 31) + Mathf.Min(newIslandResolution, CreationPreviewIslandMaxResolution);
                        break;
                }

                return hash;
            }
        }

        private Mesh BuildCreationPreviewMesh()
        {
            Mesh previewMesh;

            switch (terrainCreationType)
            {
                case TerrainCreationType.FlatTerrain:
                    {
                        int previewResolution = Mathf.Clamp(
                            Mathf.Min(newTerrainResolution, CreationPreviewTerrainMaxResolution),
                            8,
                            CreationPreviewTerrainMaxResolution);

                        previewMesh = DPT_SurfaceMeshGenerator.GenerateStandardTerrainMesh(
                            "DPT_Terrain_CreationPreview",
                            NewTerrainWidth,
                            NewTerrainLength,
                            previewResolution,
                            newTerrainPreset,
                            highDensityBorders: false);
                        break;
                    }

                case TerrainCreationType.Planet:
                    {
                        if (newPlanetoidStructure == PlanetoidStructure.MultiTile &&
                            newPlanetoidPreset == PlanetoidShapePreset.Cube)
                        {
                            previewMesh = BuildCreationPreviewCubeMesh(newPlanetoidRadius);
                            break;
                        }

                        ContinuousSphereTopology previewTopology = newPlanetoidStructure == PlanetoidStructure.SingleMesh
                            ? newPlanetoidTopology
                            : ContinuousSphereTopology.CubeSphere;
                        SingleMeshPlanetoidShape previewShape = newPlanetoidStructure == PlanetoidStructure.SingleMesh
                            ? newSingleMeshPlanetoidShape
                            : SingleMeshPlanetoidShape.Sphere;

                        int previewResolution =
                            previewShape == SingleMeshPlanetoidShape.Sphere &&
                            previewTopology == ContinuousSphereTopology.Icosphere
                                ? Mathf.Clamp(Mathf.Min(newPlanetoidSubdivisions, CreationPreviewIcosphereMaxSubdivisions), 1, CreationPreviewIcosphereMaxSubdivisions)
                                : Mathf.Clamp(Mathf.Min(
                                    newPlanetoidStructure == PlanetoidStructure.SingleMesh ? newPlanetoidSubdivisions : 24,
                                    CreationPreviewSphereMaxResolution), 8, CreationPreviewSphereMaxResolution);

                        previewMesh = DPT_SurfaceMeshGenerator.GenerateContinuousPlanetoidMesh(
                            "DPT_Planetoid_CreationPreview",
                            newPlanetoidRadius,
                            previewTopology,
                            previewResolution,
                            previewShape,
                            newSingleMeshPlanetoidRoundness);
                        break;
                    }

                case TerrainCreationType.FloatingIsland:
                default:
                    {
                        int previewResolution = Mathf.Clamp(
                            Mathf.Min(newIslandResolution, CreationPreviewIslandMaxResolution),
                            8,
                            CreationPreviewIslandMaxResolution);

                        previewMesh = DPT_SurfaceMeshGenerator.GenerateFloatingIslandMesh(
                            "DPT_FloatingIsland_CreationPreview",
                            newIslandWidth,
                            newIslandLength,
                            newIslandDepth,
                            previewResolution,
                            newIslandBottomShape,
                            newIslandPlateauShape,
                            newIslandNoise,
                            newIslandTopPreset,
                            newIslandRoundEdges,
                            newIslandEdgeRoundness);
                        break;
                    }
            }

            if (previewMesh != null)
            {
                SurfaceNoiseSettings surfaceNoise = DPT_SurfaceMeshGenerator.GetCurrentSurfaceNoiseSettings();
                if (surfaceNoise.IsActive)
                {
                    if (terrainCreationType == TerrainCreationType.FlatTerrain)
                    {
                        Vector3 previewPosition = ResolveGeneratedSpawnPosition(newTerrainSpawnPos, newTerrainSpawnOffset);
                        DPT_SurfaceMeshGenerator.ApplyPlanarSurfaceNoise(
                            previewMesh,
                            Matrix4x4.TRS(previewPosition, Quaternion.identity, Vector3.one),
                            surfaceNoise);
                    }
                    else if (terrainCreationType == TerrainCreationType.Planet)
                    {
                        DPT_SurfaceMeshGenerator.ApplyPlanetoidSurfaceNoise(
                            previewMesh,
                            Matrix4x4.identity,
                            Vector3.zero,
                            surfaceNoise,
                            useSurfaceNormals:
                                newPlanetoidStructure == PlanetoidStructure.SingleMesh &&
                                newSingleMeshPlanetoidShape != SingleMeshPlanetoidShape.Sphere);
                    }
                }

                previewMesh.hideFlags = HideFlags.HideAndDontSave;
            }

            return previewMesh;
        }

        private static Mesh BuildCreationPreviewCubeMesh(float halfExtent)
        {
            float r = Mathf.Max(0.001f, halfExtent);
            Vector3[] vertices =
            {
                new(-r, -r,  r), new( r, -r,  r), new( r,  r,  r), new(-r,  r,  r),
                new( r, -r, -r), new(-r, -r, -r), new(-r,  r, -r), new( r,  r, -r),
                new(-r, -r, -r), new(-r, -r,  r), new(-r,  r,  r), new(-r,  r, -r),
                new( r, -r,  r), new( r, -r, -r), new( r,  r, -r), new( r,  r,  r),
                new(-r,  r,  r), new( r,  r,  r), new( r,  r, -r), new(-r,  r, -r),
                new(-r, -r, -r), new( r, -r, -r), new( r, -r,  r), new(-r, -r,  r)
            };

            int[] triangles =
            {
                0, 1, 2, 0, 2, 3,
                4, 5, 6, 4, 6, 7,
                8, 9, 10, 8, 10, 11,
                12, 13, 14, 12, 14, 15,
                16, 17, 18, 16, 18, 19,
                20, 21, 22, 20, 22, 23
            };

            Mesh mesh = new()
            {
                name = "DPT_PlanetoidCube_CreationPreview",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                vertices = vertices,
                triangles = triangles,
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Vector3 GetCreationPreviewPosition()
        {
            return terrainCreationType switch
            {
                TerrainCreationType.FlatTerrain => ResolveGeneratedSpawnPosition(newTerrainSpawnPos, newTerrainSpawnOffset),
                TerrainCreationType.Planet => ResolveGeneratedSpawnPosition(newPlanetoidSpawnPos, newPlanetoidSpawnOffset),
                TerrainCreationType.FloatingIsland => ResolveGeneratedSpawnPosition(newIslandSpawnPos, newIslandSpawnOffset),
                _ => Vector3.zero
            };
        }

        private Material GetOrCreateCreationPreviewMaterial()
        {
            if (_creationPreviewMaterial != null)
            {
                return _creationPreviewMaterial;
            }

            Shader previewShader = Shader.Find("Hidden/Internal-Colored");
            if (previewShader == null)
            {
                return null;
            }

            _creationPreviewMaterial = new Material(previewShader)
            {
                name = "DPT Terrain Creation Preview",
                hideFlags = HideFlags.HideAndDontSave
            };
            _creationPreviewMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _creationPreviewMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _creationPreviewMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            _creationPreviewMaterial.SetInt("_ZWrite", 0);
            _creationPreviewMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            return _creationPreviewMaterial;
        }

        private void EnsureCreationPreviewMesh()
        {
            if (!showCreateTerrainPanel || !liveCreationPreview || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            int previewHash = GetCreationPreviewHash();
            if (_creationPreviewMesh != null && _creationPreviewHash == previewHash)
            {
                return;
            }

            DestroyCreationPreviewMesh();
            _creationPreviewHash = previewHash;

            try
            {
                _creationPreviewMesh = BuildCreationPreviewMesh();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"DPT Terrain creation preview could not be generated: {ex.Message}");
                _creationPreviewMesh = null;
            }
        }

        private void DrawCreationPreviewSceneGUI(SceneView sceneView)
        {
            if (!foldoutTarget || !showCreateTerrainPanel || !liveCreationPreview || sceneView == null ||
                EditorApplication.isPlayingOrWillChangePlaymode || Event.current == null ||
                Event.current.type != EventType.Repaint)
            {
                return;
            }

            EnsureCreationPreviewMesh();
            if (_creationPreviewMesh == null)
            {
                return;
            }

            Material previewMaterial = GetOrCreateCreationPreviewMaterial();
            if (previewMaterial == null)
            {
                return;
            }

            Matrix4x4 matrix = Matrix4x4.TRS(GetCreationPreviewPosition(), Quaternion.identity, Vector3.one);

            previewMaterial.SetColor("_Color", new Color(0.58f, 0.60f, 0.62f, 0.42f));
            if (previewMaterial.SetPass(0))
            {
                Graphics.DrawMeshNow(_creationPreviewMesh, matrix);
            }

            bool previousWireframe = GL.wireframe;
            try
            {
                GL.wireframe = true;
                previewMaterial.SetColor("_Color", new Color(0.18f, 0.19f, 0.20f, 0.28f));
                if (previewMaterial.SetPass(0))
                {
                    Graphics.DrawMeshNow(_creationPreviewMesh, matrix);
                }
            }
            finally
            {
                GL.wireframe = previousWireframe;
            }
        }

        private void DrawTerrainCreationTypeButton(TerrainCreationType type, string label, string tooltip, GUIStyle style)
        {
            GUI.backgroundColor = terrainCreationType == type ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(label), DPT_Localization.T(tooltip)), style, GUILayout.ExpandWidth(true), GUILayout.Height(24)))
            {
                if (terrainCreationType != type)
                {
                    terrainCreationType = type;
                    GUI.changed = true;
                    InvalidateCreationPreview();
                    SceneView.RepaintAll();
                }
                GUI.FocusControl(null);
            }
            DPT_TooltipHelper.Set(tooltip);
        }

        private void DrawTargetSection()
        {
            foldoutTarget = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutTarget, DPT_Localization.T("Mode Settings & Target"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutTarget)
            {
                DisposeCreationPreview();
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 135f;

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Pipeline Mode:"), DPT_Localization.TextWidth(135, DPT_Localization.T("Pipeline Mode:"), GUI.skin.label));
            bool isTerrainMode = brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas;
            bool isDirectMode = brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor;

            GUI.backgroundColor = isTerrainMode ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Terrain Textures", "Multi-biome terrain pipeline blending up to 3 biomes per triangle with texture arrays, height blending, and contact transitions."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(true)))
            {
                brushSettings.pipelineMode = SurfacePipelineMode.TerrainAtlas;
                UpdateMaterialPipelineVariant(targetObject, SurfacePipelineMode.TerrainAtlas);
            }
            DPT_TooltipHelper.Set("Terrain Textures: Multi-biome terrain blending up to 3 biomes per triangle with texture arrays.");

            GUI.backgroundColor = isDirectMode ? DPT_CoreGUI.ButtonGreen : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Vertex Painting", "Paints lightweight direct PBR vertex colors, baking metallic and roughness to UV3 and AO to UV2 for props and static meshes without texture arrays."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(true)))
            {
                brushSettings.pipelineMode = SurfacePipelineMode.DirectVertexColor;
                UpdateMaterialPipelineVariant(targetObject, SurfacePipelineMode.DirectVertexColor);
            }
            DPT_TooltipHelper.Set("Vertex Painting: Paints direct PBR vertex colors, baking metallic/roughness into UV3 and AO into UV2.");
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();
            EditorGUILayout.Space(2);

            GUI.backgroundColor = showCreateTerrainPanel ? DPT_CoreGUI.ButtonOrange : DPT_CoreGUI.ButtonBlue;
            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T("Create Terrain"), DPT_Localization.T("Show or hide terrain creation settings. Choose Flat Terrain, Planet or Floating Island below.")), PremiumStyles.MiniBtn, GUILayout.ExpandWidth(true), GUILayout.Height(26)))
            {
                showCreateTerrainPanel = !showCreateTerrainPanel;
                if (showCreateTerrainPanel)
                {
                    InvalidateCreationPreview();
                }
                else
                {
                    DisposeCreationPreview();
                }
                SceneView.RepaintAll();
            }
            DPT_TooltipHelper.Set("Create Terrain: Choose a terrain type and configure its generator.");
            GUI.backgroundColor = Color.white;

            bool trackCreationPreviewChanges = showCreateTerrainPanel;
            if (trackCreationPreviewChanges)
            {
                EditorGUI.BeginChangeCheck();
            }

            if (showCreateTerrainPanel)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DrawTerrainCreationTypeButton(TerrainCreationType.FlatTerrain, "Flat Terrain", "Generate a terrain tile with sculpting and painting materials ready to use.", PremiumStyles.MiniBtnLeft);
                DrawTerrainCreationTypeButton(TerrainCreationType.Planet, "Planet", "Generate a planet as one continuous mesh or multiple stitched terrain tiles.", PremiumStyles.MiniBtnMid);
                DrawTerrainCreationTypeButton(TerrainCreationType.FloatingIsland, "Floating Island", "Generate a floating island with a walkable plateau and rock underside.", PremiumStyles.MiniBtnRight);
                GUI.backgroundColor = Color.white;
                DPT_ResponsiveGUI.EndHorizontal();

                bool previousLivePreview = liveCreationPreview;
                liveCreationPreview = DPT_ResponsiveGUI.Toggle(
                    new GUIContent(
                        DPT_Localization.T("Live Preview"),
                        DPT_Localization.T("Shows a temporary reduced-resolution grey mesh in the Scene View. The final generated terrain still uses the selected full resolution.")),
                    liveCreationPreview);

                if (liveCreationPreview != previousLivePreview)
                {
                    if (liveCreationPreview)
                    {
                        InvalidateCreationPreview();
                    }
                    else
                    {
                        DisposeCreationPreview();
                    }
                    SceneView.RepaintAll();
                }

            }

            bool showPlanetoidPanel = showCreateTerrainPanel && terrainCreationType == TerrainCreationType.Planet;
            bool showFloatingIslandPanel = showCreateTerrainPanel && terrainCreationType == TerrainCreationType.FloatingIsland;

            if (showCreateTerrainPanel && terrainCreationType == TerrainCreationType.FlatTerrain)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

                newTerrainName = DPT_ResponsiveGUI.TextField(DPT_TerrainHotkeys.Content("Surface Name"), newTerrainName);
                DrawGeneratedSpawnControls(ref newTerrainSpawnPos, ref newTerrainSpawnOffset);
                DrawGenerationBiomeSelector("Starting Biome", ref newTerrainBiomeID);
                newTerrainPreset = (TerrainShapePreset)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Shape Preset"), newTerrainPreset);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Quick Size:"), DPT_Localization.TextWidth(135, DPT_Localization.T("Quick Size:"), GUI.skin.label));
                float[] qSizes = { 25f, 50f, 100f, 250f, 500f, 1000f };
                for (int q = 0; q < qSizes.Length; q++)
                {
                    float qs = qSizes[q];
                    bool isCur = Mathf.Approximately(newTerrainSize, qs);
                    GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonBlue : Color.white;
                    GUIStyle style = (q == 0) ? PremiumStyles.MiniBtnLeft : (q == qSizes.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content($"{qs:0}m", "Set the size of each new terrain tile in metres."), style, GUILayout.ExpandWidth(true)))
                    {
                        newTerrainSize = qs;
                        GUI.changed = true;
                    }
                }
                GUI.backgroundColor = Color.white;
                DPT_ResponsiveGUI.EndHorizontal();

                newTerrainSize = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Tile Size (Square)", "Width and length of the square terrain surface in world meters."), newTerrainSize, 5f, 2000f);
                newTerrainResolution = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Grid Subdivisions", "Subdivision density along X and Z axes (32=Low, 64=Standard, 128=High, 256=Ultra)."), newTerrainResolution, 16, 256);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Space(EditorGUIUtility.labelWidth);
                int[] presetRes = { 32, 64, 128, 256 };
                string[] presetLabels = { "32 (Low)", "64 (Standard)", "128 (High)", "256 (Ultra)" };
                for (int p = 0; p < presetRes.Length; p++)
                {
                    bool isCur = newTerrainResolution == presetRes[p];
                    GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonBlue : Color.white;
                    GUIStyle style = (p == 0) ? PremiumStyles.MiniBtnLeft : (p == presetRes.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(presetLabels[p]), DPT_Localization.T("Terrain density preset: change subdivision resolution.")), style, GUILayout.ExpandWidth(true)))
                    {
                        newTerrainResolution = presetRes[p];
                        GUI.changed = true;
                        GUI.FocusControl(null);
                    }
                }
                GUI.backgroundColor = Color.white;
                DPT_ResponsiveGUI.EndHorizontal();
                EditorGUILayout.Space(2);

                newTerrainHighDensityBorders = DPT_ResponsiveGUI.Toggle(
                    new GUIContent(
                        DPT_Localization.T("High Density Borders"),
                        DPT_Localization.T("Doubles only the permanent tile-boundary vertex density. The interior grid stays at the selected resolution, giving seams more geometry for sculpting without quadrupling the whole tile.")),
                    newTerrainHighDensityBorders);


                DrawSurfaceVariationControls();

                int totalTris = (newTerrainResolution * newTerrainResolution * 2) +
                                (newTerrainHighDensityBorders ? newTerrainResolution * 4 : 0);
                int totalVerts = totalTris * 3;
                float spacing = newTerrainSize / Mathf.Max(1, newTerrainResolution);
                string borderText = newTerrainHighDensityBorders
                    ? $" | <b>Border:</b> {newTerrainResolution * 2} segments/edge"
                    : string.Empty;
                DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Mesh Complexity:</b> {totalVerts:N0} vertices | {totalTris:N0} triangles | <b>Spacing:</b> {spacing:0.00}m / quad{borderText}"), RichLabelStyle);

                EditorGUILayout.Space(4);
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(" Generate Surface", "Creates the subdivided mesh, spawns it in the scene, assigns VCTerrain material, and sets it as the active painting target."), GUILayout.Height(30)))
                {
                    Vector3 terrainSpawnPosition = ResolveGeneratedSpawnPosition(
                        newTerrainSpawnPos,
                        newTerrainSpawnOffset);

                    GameObject newTerrain = DPT_SurfaceMeshGenerator.CreateTerrainSurface(
                        newTerrainName,
                        NewTerrainWidth,
                        NewTerrainLength,
                        newTerrainResolution,
                        newTerrainPreset,
                        groundLibrary,
                        newTerrainSpawnPos,
                        explicitPosition: terrainSpawnPosition,
                        highDensityBorders: newTerrainHighDensityBorders,
                        biomeID: newTerrainBiomeID);

                    if (newTerrain != null)
                    {
                        targetObject = newTerrain;
                        EnsureTileInTargetList(newTerrain);
                        UpdateMaterialPipelineVariant(newTerrain, brushSettings.pipelineMode, recompileLibrary: false);
                        if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
                        {
                            BindLibraryForCreatedTerrain();
                        }

                        List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                        if (allTiles.Count > 1)
                        {
                            DPT_TileSeamLedger.EnsureSeamsForTileSet(allTiles);
                            string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(newTerrain);
                            if (!string.IsNullOrEmpty(folder))
                            {
                                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                            }
                        }

                        DisposeCreationPreview();
                        showCreateTerrainPanel = false;
                        Repaint();
                        SceneView.RepaintAll();
                    }
                }
                DPT_TooltipHelper.Set("Generate & Paint: Creates terrain mesh with VCTerrain material and selects it as active target.");
                GUI.backgroundColor = Color.white;

                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
            }

            if (showPlanetoidPanel)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
                EditorGUILayout.HelpBox(DPT_Localization.T("Generates planetoid terrain. Single Continuous Mesh supports Sphere, Cube and Rounded Cube shapes, while Multi-Tile supports tiled spherical or cube planetoids."), MessageType.Info);
                newPlanetoidName = DPT_ResponsiveGUI.TextField(DPT_TerrainHotkeys.Content("Planetoid Name"), newPlanetoidName);
                DrawGeneratedSpawnControls(ref newPlanetoidSpawnPos, ref newPlanetoidSpawnOffset);
                DrawGenerationBiomeSelector("Starting Biome", ref newPlanetoidBiomeID);
                newPlanetoidRadius = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Radius", "Distance from center to surface."), newPlanetoidRadius, 10f, 2000f);

                newPlanetoidStructure = (PlanetoidStructure)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Mesh Structure", "Single continuous mesh (0 seams, 1 GameObject) vs Multi-tile cube-sphere (6 faces of tiles)."), newPlanetoidStructure);

                if (newPlanetoidStructure == PlanetoidStructure.SingleMesh)
                {
                    newSingleMeshPlanetoidShape = (SingleMeshPlanetoidShape)DPT_ResponsiveGUI.EnumPopup(
                        DPT_TerrainHotkeys.Content(
                            "Shape Preset",
                            "Sphere uses the selected sphere topology. Cube creates a welded subdivided cube. Rounded Cube smoothly blends the cube toward a sphere."),
                        newSingleMeshPlanetoidShape);

                    if (newSingleMeshPlanetoidShape == SingleMeshPlanetoidShape.RoundedCube)
                    {
                        newSingleMeshPlanetoidRoundness = DPT_ResponsiveGUI.Slider(
                            DPT_TerrainHotkeys.Content(
                                "Roundness",
                                "Blends the cube toward a sphere. 0 is a cube and 1 is fully spherical."),
                            newSingleMeshPlanetoidRoundness,
                            0f,
                            1f);
                    }

                    int vertsTotal = 0;
                    int trisTotal = 0;

                    if (newSingleMeshPlanetoidShape == SingleMeshPlanetoidShape.Sphere)
                    {
                        newPlanetoidTopology = (ContinuousSphereTopology)DPT_ResponsiveGUI.EnumPopup(
                            DPT_TerrainHotkeys.Content(
                                "Sphere Topology",
                                "CubeSphere: welded quad grid, uniform density. Icosphere: geodesic equilateral triangles. UVSphere: classic latitude/longitude rings."),
                            newPlanetoidTopology);

                        switch (newPlanetoidTopology)
                        {
                            case ContinuousSphereTopology.CubeSphere:
                                newPlanetoidSubdivisions = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Face Grid Density", "Quads per face along each axis (32=Standard, 64=High, 96=Ultra)."), newPlanetoidSubdivisions, 8, 128);
                                int n = newPlanetoidSubdivisions;
                                vertsTotal = (6 * n * n) + 2;
                                trisTotal = 6 * n * n * 2;
                                break;

                            case ContinuousSphereTopology.Icosphere:
                                newPlanetoidSubdivisions = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Subdivision Level", "Number of recursive icosahedron splits (3=1.2k tris, 4=5.1k tris, 5=20k tris, 6=81k tris)."), newPlanetoidSubdivisions, 1, 7);
                                int s = newPlanetoidSubdivisions;
                                vertsTotal = 2 + (10 * (1 << (2 * s)));
                                trisTotal = 20 * (1 << (2 * s));
                                break;

                            case ContinuousSphereTopology.UVSphere:
                                newPlanetoidSubdivisions = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Resolution", "Latitude rings and longitude segments (32=Standard, 64=High, 128=Ultra)."), newPlanetoidSubdivisions, 8, 128);
                                int rings = Mathf.Clamp(newPlanetoidSubdivisions, 8, 256);
                                int segs = Mathf.Clamp(newPlanetoidSubdivisions * 2, 16, 512);
                                vertsTotal = ((rings - 1) * segs) + 2;
                                trisTotal = ((rings - 2) * segs * 2) + (2 * segs);
                                break;
                        }
                    }
                    else
                    {
                        newPlanetoidSubdivisions = DPT_ResponsiveGUI.IntSlider(
                            DPT_TerrainHotkeys.Content(
                                "Face Grid Density",
                                "Quads per cube face along each axis. Higher values provide more geometry for sculpting the planetoid."),
                            newPlanetoidSubdivisions,
                            8,
                            128);
                        int n = newPlanetoidSubdivisions;
                        vertsTotal = (6 * n * n) + 2;
                        trisTotal = 6 * n * n * 2;
                    }
                    DrawSurfaceVariationControls();

                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Total:</b> 1 continuous mesh | {vertsTotal:N0} vertices | {trisTotal:N0} triangles (0 seams)"), RichLabelStyle);
                }
                else
                {
                    newPlanetoidPreset = (PlanetoidShapePreset)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Shape Preset"), newPlanetoidPreset);
                    newPlanetoidTilesPerFace = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Tiles Per Face (NxN)", "Grid dimension per cube face (NxN tiles). E.g., 1 = 1x1 (6 tiles total), 2 = 2x2 = 4 per face (24 tiles total), 4 = 4x4 = 16 per face (96 tiles total across 6 faces)."), newPlanetoidTilesPerFace, 1, 8);
                    newPlanetoidTileSize = newPlanetoidRadius * 2f / Mathf.Max(1, newPlanetoidTilesPerFace);
                    using (new EditorGUI.DisabledScope(true))
                    {
                        _ = DPT_ResponsiveGUI.FloatField(DPT_TerrainHotkeys.Content("Tile Size (Auto)", "Calculated as (2 * Radius) / TilesPerFace to ensure faces meet seamlessly."), newPlanetoidTileSize);
                    }
                    newPlanetoidTileResolution = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Tile Grid Subdivisions", "Subdivision density per tile (32=Low, 64=Standard, 128=High, 256=Ultra)."), newPlanetoidTileResolution, 16, 256);
                    newPlanetoidHighDensityBorders = DPT_ResponsiveGUI.Toggle(
                        new GUIContent(
                            DPT_Localization.T("High Density Borders"),
                            DPT_Localization.T("Doubles each tile edge's vertex density before cube-sphere projection. Same-face seams, cross-face seams and cube corners use the denser boundary topology.")),
                        newPlanetoidHighDensityBorders);


                    DrawSurfaceVariationControls();

                    int tilesPerFaceTotal = newPlanetoidTilesPerFace * newPlanetoidTilesPerFace;
                    int tilesTotal = tilesPerFaceTotal * 6;
                    int trisPerTile = (newPlanetoidTileResolution * newPlanetoidTileResolution * 2) +
                                      (newPlanetoidHighDensityBorders ? newPlanetoidTileResolution * 4 : 0);
                    string borderText = newPlanetoidHighDensityBorders
                        ? $" | border {newPlanetoidTileResolution * 2} seg/edge"
                        : string.Empty;
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Total:</b> {tilesTotal:N0} tiles ({newPlanetoidTilesPerFace}x{newPlanetoidTilesPerFace} = {tilesPerFaceTotal} per face \u00d7 6 faces) | ~{(long)tilesTotal * trisPerTile:N0} triangles{borderText}"), RichLabelStyle);
                }
                EditorGUILayout.Space(4);
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(newPlanetoidStructure == PlanetoidStructure.SingleMesh ? " Generate Continuous Planetoid" : " Generate Planetoid"), DPT_Localization.T("Generates the planetoid terrain surface.")), GUILayout.Height(30)))
                {
                    string generatedPlanetoidName = GetUniqueGeneratedObjectName(newPlanetoidName, "Planetoid_00");
                    Vector3 planetoidSpawnPosition = ResolveGeneratedSpawnPosition(
                        newPlanetoidSpawnPos,
                        newPlanetoidSpawnOffset);

                    if (newPlanetoidStructure == PlanetoidStructure.SingleMesh)
                    {
                        GameObject newPlanetoid = DPT_SurfaceTileManager.GenerateSingleMeshPlanetoid(
                            planetoidSpawnPosition,
                            newPlanetoidRadius,
                            newPlanetoidTopology,
                            newPlanetoidSubdivisions,
                            generatedPlanetoidName,
                            groundLibrary,
                            newSingleMeshPlanetoidShape,
                            newSingleMeshPlanetoidRoundness,
                            biomeID: newPlanetoidBiomeID);

                        if (newPlanetoid != null)
                        {
                            newPlanetoidName = GetUniqueGeneratedObjectName(generatedPlanetoidName, "Planetoid_00");
                            targetObject = newPlanetoid;
                            EnsureTileInTargetList(newPlanetoid);

                            DPT_GroundAtlasCompiler.ApplyPipelineModeToObjects(new List<GameObject> { newPlanetoid }, brushSettings.pipelineMode, groundLibrary);

                            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
                            {
                                BindLibraryForCreatedTerrain();
                            }

                            DisposeCreationPreview();
                            showCreateTerrainPanel = false;
                            Repaint();
                            SceneView.RepaintAll();
                        }
                    }
                    else
                    {
                        GameObject newPlanetoid = DPT_SurfaceTileManager.GeneratePlanetoid(
                            planetoidSpawnPosition,
                            newPlanetoidRadius,
                            newPlanetoidTilesPerFace,
                            newPlanetoidTileResolution,
                            newPlanetoidPreset,
                            generatedPlanetoidName,
                            groundLibrary,
                            highDensityBorders: newPlanetoidHighDensityBorders,
                            biomeID: newPlanetoidBiomeID);

                        if (newPlanetoid != null)
                        {
                            newPlanetoidName = GetUniqueGeneratedObjectName(generatedPlanetoidName, "Planetoid_00");

                            if (newPlanetoid.transform.childCount > 0)
                            {
                                targetObject = newPlanetoid.transform.GetChild(0).gameObject;
                            }

                            foreach (Transform tileTransform in newPlanetoid.transform)
                            {
                                EnsureTileInTargetList(tileTransform.gameObject);
                            }

                            List<GameObject> planetoidTiles = new();
                            foreach (Transform t in newPlanetoid.transform)
                            {
                                planetoidTiles.Add(t.gameObject);
                            }

                            if (targetObject != null)
                            {
                                MeshRenderer targetRenderer = targetObject.GetComponent<MeshRenderer>();

                                if (targetRenderer != null && targetRenderer.sharedMaterial != null)
                                {
                                    Material sharedMat = targetRenderer.sharedMaterial;

                                    foreach (GameObject tile in planetoidTiles)
                                    {
                                        if (tile != null && tile.TryGetComponent(out MeshRenderer mr))
                                        {
                                            mr.sharedMaterial = sharedMat;
                                        }
                                    }
                                }
                            }

                            DPT_GroundAtlasCompiler.ApplyPipelineModeToObjects(planetoidTiles, brushSettings.pipelineMode, groundLibrary);

                            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
                            {
                                BindLibraryForCreatedTerrain();
                            }

                            DisposeCreationPreview();
                            showCreateTerrainPanel = false;
                            Repaint();
                            SceneView.RepaintAll();
                        }
                    }
                }
                DPT_TooltipHelper.Set("Generate Planetoid: Creates and sets up the planetoid terrain.");
                GUI.backgroundColor = Color.white;

                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
            }

            if (showFloatingIslandPanel)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
                EditorGUILayout.HelpBox(DPT_Localization.T("Generates an encapsulated floating island mesh. Top plateau is flat and walkable for biomes/paths, while the underside tapers into a sculpted rock keel."), MessageType.Info);

                newIslandName = DPT_ResponsiveGUI.TextField(DPT_TerrainHotkeys.Content("Island Name"), newIslandName);
                DrawGeneratedSpawnControls(ref newIslandSpawnPos, ref newIslandSpawnOffset);
                DrawGenerationBiomeSelector("Top Biome", ref newIslandTopBiomeID);
                DrawGenerationBiomeSelector("Bottom Biome", ref newIslandBottomBiomeID);
                using (new EditorGUI.DisabledScope(newIslandTopBiomeID == newIslandBottomBiomeID))
                {
                    newIslandBiomeBlendWidth = DPT_ResponsiveGUI.Slider(
                        DPT_TerrainHotkeys.Content("Edge Blend Width", "Distance in metres on each side of the rim over which the top and bottom biomes blend. The shared rim is an equal mix."),
                        newIslandBiomeBlendWidth, 0.1f, Mathf.Max(0.1f, Mathf.Min(newIslandWidth, newIslandLength, newIslandDepth) * 0.5f));
                }
                newIslandWidth = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Width (X)", "Width of the floating island in world meters."), newIslandWidth, 10f, 500f);
                newIslandLength = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Length (Z)", "Length of the floating island in world meters."), newIslandLength, 10f, 500f);
                newIslandDepth = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Underside Depth (Y)", "Depth of the downward rock keel/spire."), newIslandDepth, 5f, 300f);

                newIslandPlateauShape = (IslandPlateauShape)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Plateau Shape"), newIslandPlateauShape);
                newIslandBottomShape = (IslandBottomShape)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Bottom Keel Shape"), newIslandBottomShape);
                newIslandTopPreset = (TerrainShapePreset)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Top Surface Preset"), newIslandTopPreset);
                newIslandNoise = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Rock Jaggedness", "Procedural 3D rock noise and cliff crags on the underside."), newIslandNoise, 0f, 1f);

                newIslandRoundEdges = DPT_ResponsiveGUI.Toggle(
                    new GUIContent(
                        DPT_Localization.T("Round Plateau Edge"),
                        DPT_Localization.T("Rounds the transition from the walkable top into the island underside using the existing mesh rows, without adding topology.")),
                    newIslandRoundEdges);

                if (newIslandRoundEdges)
                {
                    float maxEdgeRadius = Mathf.Max(
                        0.25f,
                        Mathf.Min(
                            Mathf.Min(newIslandWidth, newIslandLength) * 0.125f,
                            newIslandDepth * 0.25f));

                    newIslandEdgeRoundness = DPT_ResponsiveGUI.Slider(
                        new GUIContent(
                            DPT_Localization.T("Edge Radius"),
                            DPT_Localization.T("Approximate world-space radius of the rounded rim. The generator bends existing surface rows rather than inserting extra edge loops.")),
                        newIslandEdgeRoundness,
                        0.10f,
                        maxEdgeRadius);
                }

                newIslandResolution = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Grid Subdivisions", "Resolution per face (32=Low, 64=Standard, 96=High, 128=Ultra)."), newIslandResolution, 16, 128);

                DrawSurfaceVariationControls();

                EditorGUILayout.Space(4);
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(" Generate Floating Island", "Creates the encapsulated island mesh, spawns it in the scene, assigns VCTerrain material, and selects it."), GUILayout.Height(30)))
                {
                    string generatedIslandName = GetUniqueGeneratedObjectName(newIslandName, "Floating_Island_00");
                    Vector3 islandSpawnPosition = ResolveGeneratedSpawnPosition(
                        newIslandSpawnPos,
                        newIslandSpawnOffset);

                    GameObject islandGo = DPT_SurfaceMeshGenerator.CreateFloatingIslandSurface(
                        generatedIslandName,
                        newIslandWidth,
                        newIslandLength,
                        newIslandDepth,
                        newIslandResolution,
                        newIslandBottomShape,
                        newIslandPlateauShape,
                        newIslandNoise,
                        newIslandTopPreset,
                        groundLibrary,
                        newIslandSpawnPos,
                        explicitPosition: islandSpawnPosition,
                        roundEdges: newIslandRoundEdges,
                        edgeRoundness: newIslandEdgeRoundness,
                        topBiomeID: newIslandTopBiomeID,
                        bottomBiomeID: newIslandBottomBiomeID,
                        biomeBlendWidth: newIslandBiomeBlendWidth);

                    if (islandGo != null)
                    {
                        newIslandName = GetUniqueGeneratedObjectName(generatedIslandName, "Floating_Island_00");
                        targetObject = islandGo;
                        EnsureTileInTargetList(islandGo);
                        UpdateMaterialPipelineVariant(islandGo, brushSettings.pipelineMode, recompileLibrary: false);
                        if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
                        {
                            BindLibraryForCreatedTerrain();
                        }

                        DisposeCreationPreview();
                        showCreateTerrainPanel = false;
                        Repaint();
                        SceneView.RepaintAll();
                    }
                }
                DPT_TooltipHelper.Set("Generate Island: Creates encapsulated floating island terrain mesh and selects it.");
                GUI.backgroundColor = Color.white;

                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
            }

            if (trackCreationPreviewChanges && EditorGUI.EndChangeCheck())
            {
                if (liveCreationPreview && showCreateTerrainPanel)
                {
                    SceneView.RepaintAll();
                }
            }

            targetTiles ??= new();

            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Target Terrain Tiles ({targetTiles.Count})</b>"), RichLabelStyle);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Refresh Scene", "Scans the scene and automatically registers any terrain tiles."), EditorStyles.miniButton, GUILayout.Height(18)))
            {
                SyncSceneTerrainTiles();
                Repaint();
                SceneView.RepaintAll();
            }
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Add Selected", "Adds selected Hierarchy GameObject to the target list if it is a terrain tile."), EditorStyles.miniButton, GUILayout.Height(18)))
            {
                AddSelectedToTargetTiles();
            }
            if (targetTiles.Count > 0 && DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear", "Clears all target tile entries."), EditorStyles.miniButton, GUILayout.Height(18)))
            {
                Undo.RecordObject(this, "Clear Target Tiles");
                DPT_UndoUtility.RecordFolderLedgerUndo(targetObject, "Clear Target Tiles (Seams)");
                DPT_TileSeamLedger.ClearAllSeams();
                string folder = targetObject != null ? DPT_TileSeamLedger.GetTerrainFolderForTile(targetObject) : null;
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                targetTiles.Clear();
                targetObject = null;
                DPT_GroundBrushUtility.MarkTileCacheDirty();
                Repaint();
                SceneView.RepaintAll();
            }
            DPT_ResponsiveGUI.EndHorizontal();

            if (targetTiles.Count == 0)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("No terrain tiles detected in the scene. Click 'Create Terrain' above or drop a GameObject below to register it."), MessageType.Info);

                EditorGUI.BeginChangeCheck();
                GameObject dropped = (GameObject)DPT_ResponsiveGUI.ObjectField(DPT_TerrainHotkeys.Content("+ Add Terrain Tile", "Drag and drop any terrain mesh GameObject here to register it as an active target tile."), null, typeof(GameObject), true);
                if (EditorGUI.EndChangeCheck() && dropped != null)
                {
                    if (DPT_GroundBrushUtility.IsTerrainTile(dropped))
                    {
                        EnsureTileInTargetList(dropped);
                        targetObject = dropped;
                    }
                    else
                    {
                        foreach (Transform child in dropped.transform)
                        {
                            if (child != null && DPT_GroundBrushUtility.IsTerrainTile(child.gameObject))
                            {
                                EnsureTileInTargetList(child.gameObject);
                                if (targetObject == null)
                                {
                                    targetObject = child.gameObject;
                                }
                            }
                        }
                    }
                    DPT_GroundBrushUtility.MarkTileCacheDirty();
                    Repaint();
                    SceneView.RepaintAll();
                }
            }
            else
            {
                DPT_ResponsiveGUI.Label(new GUIContent(DPT_Localization.T($"<b>Total Vertices:</b> {GetTotalTileVertexCount():N0}"),
                    DPT_Localization.T("Combined mesh vertex count for every listed tile, including tiles disabled for editing. Shared seam copies count toward each tile's mesh.")), RichLabelStyle);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Quick Toggles:"), DPT_Localization.TextWidth(90, DPT_Localization.T("Quick Toggles:"), GUI.skin.label));
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Active ON", "Enable active for selected target tiles."), EditorStyles.miniButtonLeft))
                {
                    SetAllTargetTilesActive(true);
                }

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Active OFF", "Disable active for selected target tiles."), EditorStyles.miniButtonMid))
                {
                    SetAllTargetTilesActive(false);
                }

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Paint ON", "Enable paint for selected target tiles."), EditorStyles.miniButtonMid))
                {
                    SetAllTargetTilesPaintable(true);
                }

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Paint OFF", "Disable paint for selected target tiles."), EditorStyles.miniButtonMid))
                {
                    SetAllTargetTilesPaintable(false);
                }

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Sculpt ON", "Enable sculpt for selected target tiles."), EditorStyles.miniButtonMid))
                {
                    SetAllTargetTilesSculptable(true);
                }

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Sculpt OFF", "Disable sculpt for selected target tiles."), EditorStyles.miniButtonRight))
                {
                    SetAllTargetTilesSculptable(false);
                }

                DPT_ResponsiveGUI.EndHorizontal();
                EditorGUILayout.Space(2);

                int removeIdx = -1;
                for (int i = 0; i < targetTiles.Count; i++)
                {
                    TerrainTileEntry entry = targetTiles[i];
                    if (entry == null || entry.tile == null)
                    {
                        continue;
                    }

                    bool isInspected = entry.tile == targetObject;
                    _ = DPT_ResponsiveGUI.BeginHorizontal(isInspected ? EditorStyles.selectionRect : EditorStyles.helpBox);

                    GUI.backgroundColor = isInspected ? DPT_CoreGUI.ButtonGreen : (entry.isActive ? DPT_CoreGUI.ButtonBlue : new Color(0.85f, 0.22f, 0.22f));
                    string targetBtnText = isInspected ? "Target" : "Target";
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(targetBtnText, "Click to set this tile as the active inspected target."), EditorStyles.miniButton, DPT_Localization.TextWidth(62, DPT_TerrainHotkeys.Content(targetBtnText, "Click to set this tile as the active inspected target."), EditorStyles.miniButton), GUILayout.Height(20)))
                    {
                        targetObject = entry.tile;
                        Selection.activeGameObject = entry.tile;
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = Color.white;

                    GUI.backgroundColor = entry.isActive ? DPT_CoreGUI.ButtonBlue : new Color(0.85f, 0.22f, 0.22f);
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Active", "Toggle whether this tile is active. Blue = Active, Red = Inactive. Multiple tiles can be active at the same time."), EditorStyles.miniButton, DPT_Localization.TextWidth(50, DPT_TerrainHotkeys.Content("Active", "Toggle whether this tile is active. Blue = Active, Red = Inactive. Multiple tiles can be active at the same time."), EditorStyles.miniButton), GUILayout.Height(20)))
                    {
                        entry.isActive = !entry.isActive;
                        DPT_GroundBrushUtility.MarkTileCacheDirty();
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = Color.white;
                    EditorGUI.BeginChangeCheck();
                    entry.tile = (GameObject)DPT_ResponsiveGUI.ObjectField(entry.tile, typeof(GameObject), true, GUILayout.ExpandWidth(true));
                    DPT_TooltipHelper.Set("Adjust tile.");
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (entry.tile != null)
                        {
                            targetObject = entry.tile;
                        }

                        DPT_GroundBrushUtility.MarkTileCacheDirty();
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = entry.isPaintable ? DPT_CoreGUI.ButtonGreen : new Color(0.45f, 0.45f, 0.45f);
                    if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(entry.isPaintable ? "Paint: ON" : "Paint: OFF"), DPT_Localization.T("Toggle whether brush paint strokes and boundary color synchronization affect this tile.")), EditorStyles.miniButton, DPT_Localization.TextWidth(75, new GUIContent(DPT_Localization.T(entry.isPaintable ? "Paint: ON" : "Paint: OFF"), DPT_Localization.T("Toggle whether brush paint strokes and boundary color synchronization affect this tile.")), EditorStyles.miniButton), GUILayout.Height(20)))
                    {
                        entry.isPaintable = !entry.isPaintable;
                        DPT_GroundBrushUtility.MarkTileCacheDirty();
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = entry.isSculptable ? DPT_CoreGUI.ButtonOrange : new Color(0.45f, 0.45f, 0.45f);
                    if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(entry.isSculptable ? "Sculpt: ON" : "Sculpt: OFF"), DPT_Localization.T("Toggle whether sculpt, cave, smooth, and height synchronization affect this tile.")), EditorStyles.miniButton, DPT_Localization.TextWidth(78, new GUIContent(DPT_Localization.T(entry.isSculptable ? "Sculpt: ON" : "Sculpt: OFF"), DPT_Localization.T("Toggle whether sculpt, cave, smooth, and height synchronization affect this tile.")), EditorStyles.miniButton), GUILayout.Height(20)))
                    {
                        entry.isSculptable = !entry.isSculptable;
                        DPT_GroundBrushUtility.MarkTileCacheDirty();
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = Color.white;
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("✕", "Remove tile from target list"), EditorStyles.miniButton, DPT_Localization.TextWidth(22, DPT_TerrainHotkeys.Content("✕", "Remove tile from target list"), EditorStyles.miniButton), GUILayout.Height(20)))
                    {
                        removeIdx = i;
                    }

                    DPT_ResponsiveGUI.EndHorizontal();
                }

                if (removeIdx >= 0 && removeIdx < targetTiles.Count)
                {
                    Undo.RecordObject(this, "Remove Target Tile");
                    GameObject removedGo = targetTiles[removeIdx]?.tile;
                    if (removedGo != null)
                    {
                        DPT_UndoUtility.RecordFolderLedgerUndo(removedGo, "Remove Tile Seams");
                        DPT_TileSeamLedger.ClearSeamsForTile(removedGo);
                        string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(removedGo);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                        }
                    }

                    targetTiles.RemoveAt(removeIdx);
                    DPT_GroundBrushUtility.MarkTileCacheDirty();
                    if (targetTiles.Count > 0 && (targetObject == null || removeIdx >= targetTiles.Count))
                    {
                        targetObject = targetTiles[0].tile;
                    }
                    Repaint();
                    SceneView.RepaintAll();
                }

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                GameObject extraDropped = (GameObject)DPT_ResponsiveGUI.ObjectField(DPT_TerrainHotkeys.Content("+ Add Terrain Tile", "Drag and drop another terrain GameObject here to add it to the list."), null, typeof(GameObject), true);
                if (EditorGUI.EndChangeCheck() && extraDropped != null)
                {
                    if (DPT_GroundBrushUtility.IsTerrainTile(extraDropped))
                    {
                        EnsureTileInTargetList(extraDropped);
                        targetObject = extraDropped;
                    }
                    else
                    {
                        foreach (Transform child in extraDropped.transform)
                        {
                            if (child != null && DPT_GroundBrushUtility.IsTerrainTile(child.gameObject))
                            {
                                EnsureTileInTargetList(child.gameObject);
                                if (targetObject == null)
                                {
                                    targetObject = child.gameObject;
                                }
                            }
                        }
                    }
                    DPT_GroundBrushUtility.MarkTileCacheDirty();
                    Repaint();
                    SceneView.RepaintAll();
                }
                DPT_ResponsiveGUI.EndHorizontal();
            }

            DPT_ResponsiveGUI.EndVertical();

            if (targetObject != null)
            {
                MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                MeshRenderer mr = targetObject.GetComponent<MeshRenderer>();
                Material mat = mr != null ? mr.sharedMaterial : null;

                if (mesh != null)
                {
                    int vCount = mesh.vertexCount;
                    int tCount = (int)mesh.GetIndexCount(0) / 3;
                    long meshBytes = (vCount * 52L) + (tCount * 6L);
                    Texture detailArr = mr != null && mr.sharedMaterial != null ? mr.sharedMaterial.GetTexture("_Ground_Detail_Array") : null;
                    string targetArrayDebug = "Estimated array memory";
                    long arrayBytes = detailArr != null
                        ? DPT_SurfaceFootprintComparer.GetTextureVRAMBytes(detailArr, out targetArrayDebug)
                        : ((groundLibrary != null && groundLibrary.terrainBiomes != null ? groundLibrary.terrainBiomes.Count : 16) * 2L * 512 * 512);

                    _ = DPT_ResponsiveGUI.BeginHorizontal(PremiumStyles.InnerPanel);
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Active:</b> {targetObject.name}"), RichLabelStyle);
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Verts:</b> {vCount:N0}"), RichLabelStyle);
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Tris:</b> {tCount:N0}"), RichLabelStyle);
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Mesh:</b> {DPT_SurfaceFootprintComparer.FormatBytes(meshBytes)}"), RichLabelStyle);
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content($"<b>Array:</b> {DPT_SurfaceFootprintComparer.FormatBytes(arrayBytes)}", targetArrayDebug), RichLabelStyle);
                    DPT_ResponsiveGUI.EndHorizontal();

                    bool isVCTerrainShader = mat != null && mat.shader != null && mat.shader.name.Contains("SH_DPT_VCTerrain");

                    if (mat == null || !isVCTerrainShader)
                    {
                        EditorGUILayout.Space(2);
                        _ = DPT_ResponsiveGUI.BeginHorizontal(EditorStyles.helpBox);
                        string warningText = $"'{targetObject.name}' does not have the VCTerrain Shader assigned.";
                        const string btnText = "Assign VCTerrain Material";

                        DPT_ResponsiveGUI.Label(DPT_Localization.T(warningText), EditorStyles.wordWrappedMiniLabel);
                        GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                        if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(btnText), DPT_Localization.T("Assign the VCTerrain material to the current target.")), EditorStyles.miniButton, DPT_Localization.TextWidth(140, new GUIContent(DPT_Localization.T(btnText), DPT_Localization.T("Assign the VCTerrain material to the current target.")), EditorStyles.miniButton), GUILayout.Height(20)))
                        {
                            SetupVCTerrainMaterial(targetObject);
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.EndHorizontal();
                    }
                }

                GameObject activeSource = (Selection.activeGameObject != null && DPT_GroundBrushUtility.IsTerrainTile(Selection.activeGameObject) && !DPT_SurfaceTileManager.IsPlanetoidTile(Selection.activeGameObject) && !DPT_SurfaceTileManager.IsIslandTile(Selection.activeGameObject))
                    ? Selection.activeGameObject
                    : targetObject;

                if (!showPlanetoidPanel && !showFloatingIslandPanel && activeSource != null && !DPT_SurfaceTileManager.IsPlanetoidTile(activeSource) && !DPT_SurfaceTileManager.IsIslandTile(activeSource))
                {
                    EditorGUILayout.Space(2);
                    _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"Tile Expansion ({activeSource.name})"), RichLabelStyle);

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Add Neighbor Tile:"), DPT_Localization.TextWidth(135, DPT_Localization.T("Add Neighbor Tile:"), GUI.skin.label));

                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("North (+Z)", "Generates a seamless adjacent terrain tile to the North matching boundary height and biomes."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(true)))
                    {
                        GameObject nTile = DPT_SurfaceTileManager.CreateNeighborTile(activeSource, DPT_SurfaceTileManager.NeighborDirection.North_PosZ, groundLibrary);
                        if (nTile != null)
                        {
                            EnsureTileInTargetList(nTile);
                            targetObject = nTile;
                            Selection.activeGameObject = nTile;
                        }
                    }
                    DPT_TooltipHelper.Set("North (+Z): Spawns a seamless adjacent terrain tile to the North.");

                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("South (-Z)", "Generates a seamless adjacent terrain tile to the South matching boundary height and biomes."), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(true)))
                    {
                        GameObject nTile = DPT_SurfaceTileManager.CreateNeighborTile(activeSource, DPT_SurfaceTileManager.NeighborDirection.South_NegZ, groundLibrary);
                        if (nTile != null)
                        {
                            EnsureTileInTargetList(nTile);
                            targetObject = nTile;
                            Selection.activeGameObject = nTile;
                        }
                    }
                    DPT_TooltipHelper.Set("South (-Z): Spawns a seamless adjacent terrain tile to the South.");

                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("East (+X)", "Generates a seamless adjacent terrain tile to the East matching boundary height and biomes."), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(true)))
                    {
                        GameObject nTile = DPT_SurfaceTileManager.CreateNeighborTile(activeSource, DPT_SurfaceTileManager.NeighborDirection.East_PosX, groundLibrary);
                        if (nTile != null)
                        {
                            EnsureTileInTargetList(nTile);
                            targetObject = nTile;
                            Selection.activeGameObject = nTile;
                        }
                    }
                    DPT_TooltipHelper.Set("East (+X): Spawns a seamless adjacent terrain tile to the East.");

                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("West (-X)", "Generates a seamless adjacent terrain tile to the West matching boundary height and biomes."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(true)))
                    {
                        GameObject nTile = DPT_SurfaceTileManager.CreateNeighborTile(activeSource, DPT_SurfaceTileManager.NeighborDirection.West_NegX, groundLibrary);
                        if (nTile != null)
                        {
                            EnsureTileInTargetList(nTile);
                            targetObject = nTile;
                            Selection.activeGameObject = nTile;
                        }
                    }
                    DPT_TooltipHelper.Set("West (-X): Spawns a seamless adjacent terrain tile to the West.");

                    DPT_ResponsiveGUI.EndHorizontal();
                    DPT_ResponsiveGUI.EndVertical();
                    EditorGUILayout.Space(2);
                }
            }

            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Mesh Actions:"), DPT_Localization.TextWidth(110, DPT_Localization.T("Mesh Actions:"), GUI.skin.label));

            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Rebake World", "Re-projects UV0 along X and Z axes in world-meter units so 1.0 tiling scale equals exactly 1 meter repeat."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(true)))
            {
                DPT_GroundBrushUtility.MarkTileCacheDirty();

                List<DPT_GroundBrushUtility.TerrainTileContext> rebakeTiles =
                    DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

                bool rebakeSmooth = brushSettings == null || brushSettings.isSmoothShaded;

                if (rebakeTiles != null && rebakeTiles.Count > 0)
                {
                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                        rebakeTiles,
                        null,
                        rebakeSmooth,
                        groundLibrary,
                        recordUndo: true,
                        minSmoothDot: -1.0f,
                        includeSeamPartners: true,
                        recalculateNormals: true);
                    for (int i = 0; i < rebakeTiles.Count; i++)
                    {
                        DPT_GroundBrushUtility.TerrainTileContext tile = rebakeTiles[i];
                        if (tile.mesh != null && tile.collider != null)
                        {
                            tile.collider.sharedMesh = null;
                            tile.collider.sharedMesh = tile.mesh;
                        }
                    }
                }
                else if (targetObject != null)
                {
                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                        targetObject,
                        rebakeSmooth,
                        groundLibrary,
                        recordUndo: true,
                        minSmoothDot: -1.0f,
                        includeSeamPartners: true,
                        recalculateNormals: true);

                    if (targetObject.TryGetComponent(out MeshFilter rebakeMf) &&
                        rebakeMf.sharedMesh != null &&
                        targetObject.TryGetComponent(out MeshCollider rebakeMc))
                    {
                        rebakeMc.sharedMesh = null;
                        rebakeMc.sharedMesh = rebakeMf.sharedMesh;
                    }
                }

                SceneView.RepaintAll();
                Repaint();
            }
            DPT_TooltipHelper.Set("Rebake World: Recomputes world-space planar UV coordinates across the surface to ensure seamless texture mapping across terrain size changes.");

            GUI.backgroundColor = DPT_CoreGUI.BrandCyan;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Decimate Mesh", "Smart Planar Decimation: Analyzes the entire mesh and removes redundant flat/coplanar polygons while strictly protecting 100% of resolution along biome blending borders and sharp edges."), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(true)))
            {
                ExecuteSmartGeometryCleanup();
            }
            DPT_TooltipHelper.Set("Decimate Mesh: Removes redundant flat polygons to optimize performance while preserving 100% of the resolution on biome blend borders.");
            GUI.backgroundColor = Color.white;

            GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Reset Surface", "Performs a complete reset of the terrain, flattening 3D geometry back to baseline and restoring default Biome #0."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(true)))
            {
                ResetAll();
            }
            GUI.backgroundColor = Color.white;
            DPT_TooltipHelper.Set("Reset Surface: Completely resets 3D geometry height and painting back to a fresh starting state.");
            DPT_ResponsiveGUI.EndHorizontal();

            const string decimateStrengthTip = "How aggressively Decimate Mesh removes eligible vertices in one operation. Low values retain more geometry; 1 performs full cleanup; 0 makes no changes. Sharp features, biome borders and tile boundaries remain protected.";
            decimationStrength = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T("Decimate Strength"), DPT_Localization.T(decimateStrengthTip)), decimationStrength, 0f, 1f);
            DPT_TooltipHelper.Set(decimateStrengthTip);

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private readonly struct ResetBoundaryAnchor
        {
            public readonly GameObject authorityTile;
            public readonly GameObject resetTile;

            public ResetBoundaryAnchor(GameObject authorityTile, GameObject resetTile)
            {
                this.authorityTile = authorityTile;
                this.resetTile = resetTile;
            }
        }

        private static List<ResetBoundaryAnchor> CaptureResetBoundaryAnchors(IList<GameObject> resetTiles)
        {
            List<ResetBoundaryAnchor> result = new();
            if (resetTiles == null || resetTiles.Count == 0)
            {
                return result;
            }

            HashSet<GameObject> resetSet = new();
            for (int i = 0; i < resetTiles.Count; i++)
            {
                if (resetTiles[i] != null)
                {
                    _ = resetSet.Add(resetTiles[i]);
                }
            }

            foreach (GameObject resetTile in resetSet)
            {
                List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(resetTile);
                for (int s = 0; s < seams.Count; s++)
                {
                    TileSeam seam = seams[s];
                    if (seam == null)
                    {
                        continue;
                    }

                    seam.EnsureGameObjectsLinked();
                    bool resetIsA = seam.tileAGo == resetTile || seam.tileAName == resetTile.name;
                    bool resetIsB = seam.tileBGo == resetTile || seam.tileBName == resetTile.name;
                    if (!resetIsA && !resetIsB)
                    {
                        continue;
                    }

                    GameObject authority = resetIsA ? seam.tileBGo : seam.tileAGo;
                    if (authority == null || resetSet.Contains(authority))
                    {
                        continue;
                    }

                    if (!authority.TryGetComponent(out MeshFilter authorityMf) || authorityMf.sharedMesh == null ||
                        !resetTile.TryGetComponent(out MeshFilter resetMf) || resetMf.sharedMesh == null)
                    {
                        continue;
                    }

                    bool exists = false;
                    for (int i = 0; i < result.Count; i++)
                    {
                        if (result[i].authorityTile == authority && result[i].resetTile == resetTile)
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        result.Add(new ResetBoundaryAnchor(authority, resetTile));
                    }
                }
            }

            return result;
        }

        private static void RestoreResetBoundaryAnchors(List<ResetBoundaryAnchor> anchors)
        {
            if (anchors == null)
            {
                return;
            }

            for (int i = 0; i < anchors.Count; i++)
            {
                GameObject authority = anchors[i].authorityTile;
                GameObject resetTile = anchors[i].resetTile;
                if (authority == null || resetTile == null)
                {
                    continue;
                }

                if (!authority.TryGetComponent(out MeshFilter authorityMf) || authorityMf.sharedMesh == null ||
                    !resetTile.TryGetComponent(out MeshFilter resetMf) || resetMf.sharedMesh == null)
                {
                    continue;
                }

                DPT_SurfaceTileManager.StitchTileBorders(
                    authorityMf.sharedMesh,
                    resetMf.sharedMesh,
                    authority.transform,
                    resetTile.transform);
            }
        }

        private static List<DPT_GroundBrushUtility.TerrainTileContext> BuildResetTileContexts(IList<GameObject> resetTiles)
        {
            List<DPT_GroundBrushUtility.TerrainTileContext> contexts = new();
            if (resetTiles == null)
            {
                return contexts;
            }

            for (int i = 0; i < resetTiles.Count; i++)
            {
                GameObject go = resetTiles[i];
                if (go == null || !go.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                {
                    continue;
                }

                contexts.Add(new DPT_GroundBrushUtility.TerrainTileContext
                {
                    gameObject = go,
                    transform = go.transform,
                    meshFilter = mf,
                    mesh = mf.sharedMesh,
                    collider = go.GetComponent<MeshCollider>()
                });
            }

            return contexts;
        }

        private static void SynchronizeResetTileSet(IList<GameObject> resetTiles, bool isSmooth)
        {
            List<DPT_GroundBrushUtility.TerrainTileContext> contexts = BuildResetTileContexts(resetTiles);
            if (contexts.Count < 2)
            {
                return;
            }

            DPT_TileSeamLedger.EnsureSeamsForTileSet(contexts);
            DPT_TileSeamLedger.SynchronizeSeams(contexts, isSmooth);
            DPT_TileSeamLedger.SynchronizeSeamBiomes(contexts);
        }

        private void ResetSculptAndCaves()
        {
            if (targetObject == null)
            {
                return;
            }

            if (!IsTileActive(targetObject))
            {
                Debug.LogWarning(DPT_Localization.T("Active tile is not marked active in the Target Terrain Tiles list."), this);
                return;
            }

            MeshFilter filter = targetObject.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            bool isPlanetoid = DPT_SurfaceTileManager.IsPlanetoidTile(targetObject);
            bool isIsland = !isPlanetoid && DPT_SurfaceTileManager.IsIslandTile(targetObject);
            string dialogMsg = isPlanetoid
                ? $"Are you sure you want to reset all sculpted geometry and caves on '{mesh.name}' back to the original planetoid shape?"
                : isIsland
                    ? $"Are you sure you want to reset all sculpted geometry and caves on '{mesh.name}' back to the original floating island shape?"
                    : $"Are you sure you want to reset all sculpted geometry and caves on '{mesh.name}' back to the '{newTerrainPreset}' preset shape?";

            if (EditorUtility.DisplayDialog(DPT_Localization.T("Reset Sculpt & Caves?"), DPT_Localization.T(dialogMsg), DPT_Localization.T("Yes, Reset"), DPT_Localization.T("Cancel")))
            {
                const string undoLabel = "Reset Sculpt & Caves";
                using var undoScope = DPT_UndoUtility.BeginTerrainAction(undoLabel);
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(targetObject);
                DPT_UndoUtility.RecordTileUndo(mesh, undoLabel, targetObject);

                if (isPlanetoid)
                {
                    DPT_SurfaceTileManager.ResetPlanetoid(targetObject, groundLibrary, brushSettings.pipelineMode, PlanetoidShapePreset.Planetoid);
                    SceneView.RepaintAll();
                    Repaint();
                    return;
                }
                (float tileW, float tileL, int tileRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
                List<GameObject> resetTiles = new() { targetObject };
                List<ResetBoundaryAnchor> boundaryAnchors = CaptureResetBoundaryAnchors(resetTiles);
                DPT_TileSeamLedger.ClearSeamsForTile(targetObject);

                if (isIsland)
                {
                    DPT_SurfaceMeshGenerator.RestoreIslandGeometry(
                        mesh,
                        tileW,
                        tileL,
                        newIslandDepth,
                        tileRes,
                        newIslandBottomShape,
                        newIslandPlateauShape,
                        newIslandNoise,
                        newIslandTopPreset,
                        newIslandRoundEdges,
                        newIslandEdgeRoundness);
                }
                else
                {
                    DPT_SurfaceMeshGenerator.RestoreCleanFlatGeometry(mesh, tileRes, newTerrainPreset, tileW, tileL, targetObject.transform);
                }

                if (targetObject.TryGetComponent(out MeshCollider mc))
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = mesh;
                }
                EditorUtility.SetDirty(mesh);

                bool isSmooth = brushSettings != null && brushSettings.isSmoothShaded;
                SynchronizeResetTileSet(resetTiles, isSmooth);
                RestoreResetBoundaryAnchors(boundaryAnchors);

                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                DPT_TileSeamLedger.EnsureSeamsForTileSet(allTiles);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                    targetObject,
                    isSmooth,
                    recordUndo: false,
                    includeSeamPartners: false);

                SceneView.RepaintAll();
                Repaint();
            }
        }

        private void ResetAll()
        {
            List<GameObject> activeTargetList = new();
            if (targetTiles != null && targetTiles.Count > 0)
            {
                for (int i = 0; i < targetTiles.Count; i++)
                {
                    if (targetTiles[i] != null && targetTiles[i].isActive && targetTiles[i].tile != null)
                    {
                        activeTargetList.Add(targetTiles[i].tile);
                    }
                }
            }

            if (activeTargetList.Count == 0)
            {
                Debug.LogWarning(DPT_Localization.T("No active terrain tiles selected in the Target Terrain Tiles list."), this);
                return;
            }

            if (targetObject == null || !activeTargetList.Contains(targetObject))
            {
                targetObject = activeTargetList[0];
            }

            bool isTargetPlanetoid = DPT_SurfaceTileManager.IsPlanetoidTile(targetObject);
            bool isTargetIsland = DPT_SurfaceTileManager.IsIslandTile(targetObject);
            string dialogTitle = isTargetPlanetoid ? "Reset Planetoid Surface?" :
                isTargetIsland ? "Reset Floating Island Surface?" : "Reset Terrain Surface?";
            string dialogMsg = isTargetPlanetoid
                ? $"Are you sure you want to reset the surface of '{targetObject.name}' back to the original planetoid shape and default biome?\n\nChoose 'Reset Entire Planetoid' to reset all active tiles of this planetoid."
                : isTargetIsland
                    ? $"Are you sure you want to regenerate '{targetObject.name}' using the current floating-island settings, including the selected top and bottom biomes?\n\nChoose 'Reset All Active Tiles' to reset all active tiles."
                    : $"Are you sure you want to reset the surface of '{targetObject.name}' back to '{newTerrainPreset}' and default biome?\n\nChoose 'Reset All Active Tiles' to reset all active tiles.";

            string btnAll = isTargetPlanetoid ? "Reset Entire Planetoid" : "Reset All Active Tiles";
            int choice = EditorUtility.DisplayDialogComplex(DPT_Localization.T(dialogTitle), DPT_Localization.T(dialogMsg), DPT_Localization.T("Reset Active Tile"), DPT_Localization.T("Cancel"), DPT_Localization.T(btnAll));
            if (choice == 1)
            {
                return;
            }

            const string undoLabel = "Reset Surface";
            using var undoScope = DPT_UndoUtility.BeginTerrainAction(undoLabel);
            string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(targetObject);

            List<GameObject> tilesToReset = new();
            if (choice == 0)
            {
                tilesToReset.Add(targetObject);
            }
            else if (choice == 2)
            {
                if (isTargetPlanetoid)
                {
                    Transform planetoidParent = targetObject.transform.parent;
                    if (planetoidParent != null)
                    {
                        foreach (Transform t in planetoidParent)
                        {
                            if (activeTargetList.Contains(t.gameObject) && DPT_SurfaceTileManager.IsPlanetoidTile(t.gameObject))
                            {
                                tilesToReset.Add(t.gameObject);
                            }
                        }
                    }
                    if (tilesToReset.Count == 0)
                    {
                        if (DPT_SurfaceTileManager.TryParsePlanetoidTileName(targetObject.name, out string prefix, out _, out _, out _))
                        {
                            foreach (GameObject go in activeTargetList)
                            {
                                if (go != null && go.name.StartsWith(prefix + "_") && DPT_SurfaceTileManager.IsPlanetoidTile(go))
                                {
                                    tilesToReset.Add(go);
                                }
                            }
                        }
                    }
                    if (tilesToReset.Count == 0)
                    {
                        tilesToReset.Add(targetObject);
                    }
                }
                else
                {
                    foreach (GameObject go in activeTargetList)
                    {
                        if (!DPT_SurfaceTileManager.IsPlanetoidTile(go))
                        {
                            tilesToReset.Add(go);
                        }
                    }
                }
            }

            List<GameObject> planetoidTiles = new();
            List<GameObject> islandTiles = new();
            List<GameObject> standardTerrainTiles = new();

            foreach (GameObject go in tilesToReset)
            {
                if (DPT_SurfaceTileManager.IsPlanetoidTile(go))
                {
                    planetoidTiles.Add(go);
                }
                else if (DPT_SurfaceTileManager.IsIslandTile(go))
                {
                    islandTiles.Add(go);
                }
                else
                {
                    standardTerrainTiles.Add(go);
                }
            }

            List<ResetBoundaryAnchor> islandBoundaryAnchors = CaptureResetBoundaryAnchors(islandTiles);
            List<ResetBoundaryAnchor> standardBoundaryAnchors = CaptureResetBoundaryAnchors(standardTerrainTiles);
            foreach (GameObject go in tilesToReset)
            {
                if (go.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    DPT_UndoUtility.RecordTileUndo(filter.sharedMesh, undoLabel, go);
                }
            }

            if (planetoidTiles.Count > 0)
            {
                HashSet<GameObject> processedRoots = new();
                foreach (GameObject pTile in planetoidTiles)
                {
                    if (pTile == null)
                    {
                        continue;
                    }

                    GameObject rootOrParent = pTile.transform.parent != null ? pTile.transform.parent.gameObject : pTile;
                    if (processedRoots.Add(rootOrParent))
                    {
                        HashSet<GameObject> tilesForThisPlanet = new();
                        foreach (GameObject pt in planetoidTiles)
                        {
                            if (pt != null)
                            {
                                if ((pt.transform.parent != null && pt.transform.parent.gameObject == rootOrParent) || pt == rootOrParent)
                                {
                                    _ = tilesForThisPlanet.Add(pt);
                                }
                                else if (DPT_SurfaceTileManager.TryParsePlanetoidTileName(pTile.name, out string prefix, out _, out _, out _) &&
                                         pt.name.StartsWith(prefix + "_"))
                                {
                                    _ = tilesForThisPlanet.Add(pt);
                                }
                            }
                        }

                        DPT_SurfaceTileManager.ResetPlanetoid(
                            pTile,
                            groundLibrary,
                            brushSettings.pipelineMode,
                            PlanetoidShapePreset.Planetoid,
                            tilesForThisPlanet);
                    }
                }
            }

            if (islandTiles.Count > 0)
            {
                foreach (GameObject go in islandTiles)
                {
                    DPT_TileSeamLedger.ClearSeamsForTile(go);
                }

                foreach (GameObject go in islandTiles)
                {
                    if (!go.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                    {
                        continue;
                    }

                    DPT_UndoUtility.RecordTileUndo(filter.sharedMesh, undoLabel, go);
                    (float tileW, float tileL, int tileRes) = DPT_SurfaceTileManager.GetTileNominalDimensions(filter.sharedMesh);

                    DPT_SurfaceMeshProcessor.ResetMeshSurface(
                        filter.sharedMesh,
                        groundLibrary,
                        brushSettings.pipelineMode,
                        tileRes,
                        newIslandTopPreset,
                        tileW,
                        tileL,
                        isIsland: true,
                        islandDepth: newIslandDepth,
                        islandBottomShape: newIslandBottomShape,
                        islandPlateauShape: newIslandPlateauShape,
                        islandNoiseStrength: newIslandNoise,
                        islandRoundEdges: newIslandRoundEdges,
                        islandEdgeRoundness: newIslandEdgeRoundness,
                        islandTopBiomeID: newIslandTopBiomeID,
                        islandBottomBiomeID: newIslandBottomBiomeID,
                        islandBiomeBlendWidth: newIslandBiomeBlendWidth);

                    if (go.TryGetComponent(out MeshCollider mc))
                    {
                        mc.sharedMesh = null;
                        mc.sharedMesh = filter.sharedMesh;
                    }
                }

                bool isSmooth = brushSettings != null && brushSettings.isSmoothShaded;
                RestoreResetBoundaryAnchors(islandBoundaryAnchors);

                List<DPT_GroundBrushUtility.TerrainTileContext> islandCtxTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                DPT_TileSeamLedger.EnsureSeamsForTileSet(islandCtxTiles);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                foreach (GameObject go in islandTiles)
                {
                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                        go,
                        isSmooth,
                        recordUndo: false,
                        includeSeamPartners: false);
                }
            }

            if (standardTerrainTiles.Count > 0)
            {
                GameObject baseOriginTile = standardTerrainTiles.Contains(targetObject) ? targetObject : standardTerrainTiles[0];
                if (standardTerrainTiles.Count > 1)
                {
                    float minSqrDist = float.MaxValue;
                    foreach (GameObject go in standardTerrainTiles)
                    {
                        float sqrDist = go.transform.position.sqrMagnitude;
                        if (sqrDist < minSqrDist)
                        {
                            minSqrDist = sqrDist;
                            baseOriginTile = go;
                        }
                    }
                }

                Dictionary<GameObject, (float w, float l, int res)> tileDims = new();
                foreach (GameObject go in standardTerrainTiles)
                {
                    if (go.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                    {
                        tileDims[go] = DPT_SurfaceTileManager.GetTileNominalDimensions(filter.sharedMesh);
                    }
                }

                foreach (GameObject go in standardTerrainTiles)
                {
                    DPT_TileSeamLedger.ClearSeamsForTile(go);
                }

                foreach (GameObject go in standardTerrainTiles)
                {
                    if (!go.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                    {
                        continue;
                    }

                    DPT_UndoUtility.RecordTileUndo(filter.sharedMesh, undoLabel, go);
                    TerrainShapePreset presetToApply = (go == baseOriginTile) ? newTerrainPreset : TerrainShapePreset.FlatPlane;
                    (float tileW, float tileL, int tileRes) = tileDims.TryGetValue(go, out (float w, float l, int res) dims)
                        ? dims
                        : DPT_SurfaceTileManager.GetTileNominalDimensions(filter.sharedMesh);

                    DPT_SurfaceMeshProcessor.ResetMeshSurface(
                        filter.sharedMesh,
                        groundLibrary,
                        brushSettings.pipelineMode,
                        tileRes,
                        presetToApply,
                        tileW,
                        tileL);

                    if (go.TryGetComponent(out MeshCollider mc))
                    {
                        mc.sharedMesh = null;
                        mc.sharedMesh = filter.sharedMesh;
                    }
                }

                bool isSmooth = brushSettings != null && brushSettings.isSmoothShaded;
                SynchronizeResetTileSet(standardTerrainTiles, isSmooth);
                RestoreResetBoundaryAnchors(standardBoundaryAnchors);

                List<DPT_GroundBrushUtility.TerrainTileContext> activeTileContexts = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                DPT_TileSeamLedger.EnsureSeamsForTileSet(activeTileContexts);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                List<DPT_GroundBrushUtility.TerrainTileContext> resetContexts = BuildResetTileContexts(standardTerrainTiles);
                if (resetContexts.Count > 0)
                {
                    DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                        resetContexts,
                        null,
                        isSmooth,
                        groundLibrary,
                        recordUndo: false,
                        includeSeamPartners: false);
                }
            }

            SceneView.RepaintAll();
            Repaint();
        }

        private void BindLibraryForCreatedTerrain()
        {
            if (groundLibrary == null) return;
            string folder = GetTargetMaterialFolderAndPrefix(out string prefix, out Material material);
            if (!DPT_UndoUtility.HasCurrentBiomeOutputs(groundLibrary, folder, prefix, material))
            {
                AutoCompileAndBindLibrary();
                return;
            }
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/SYS_{prefix}_MicroAtlas.png");
            Texture2DArray details = AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{folder}/SYS_{prefix}_DetailArray.asset");
            if (material != null &&
                ((!material.HasProperty("_Ground_Micro_Atlas") || material.GetTexture("_Ground_Micro_Atlas") == atlas) &&
                 (!material.HasProperty("_Ground_Detail_Array") || material.GetTexture("_Ground_Detail_Array") == details) &&
                 (!material.HasProperty("_Total_Grounds_Count") || material.GetFloat("_Total_Grounds_Count") == groundLibrary.terrainBiomes.Count)))
                return;
            DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(material, atlas, details, groundLibrary.terrainBiomes.Count);
        }

        private void SetupVCTerrainMaterial(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            DPT_GroundAtlasCompiler.ConfigureVCTerrainMaterial(go);

            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }
        }
    }
}
