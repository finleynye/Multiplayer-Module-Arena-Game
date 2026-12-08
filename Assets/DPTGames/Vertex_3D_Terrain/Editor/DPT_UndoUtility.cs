using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    public static partial class DPT_UndoUtility
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<Mesh> _recordedMeshes = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<string> _recordedFolders = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<int> _terrainUndoGroups = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<int, List<WeakReference<Mesh>>> _terrainMeshesByGroup = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int _recordedGroup = -1;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int _actionDepth;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _biomeRefreshQueued;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _nextRetainedStatePrune;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _legacyPreviewCleanupPending = true;
        private delegate void GetUndoRecords(List<string> undo, List<string> redo);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly GetUndoRecords _getUndoRecords = CreateUndoRecordsReader();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Func<int, int> _getUndoGroup = CreateUndoGroupReader();

        private const string TerrainUndoPrefix = "DPT Terrain: ";

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_UndoUtility()
#endif
        {
            Undo.undoRedoEvent -= OnUndoRedoEvent;
            Undo.undoRedoEvent += OnUndoRedoEvent;
            EditorApplication.playModeStateChanged -= HandleUndoPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleUndoPlayModeChanged;
            EditorApplication.update += PruneRetainedStateWhenIdle;
            EditorApplication.delayCall += PruneRetainedState;
        }

        private static GetUndoRecords CreateUndoRecordsReader()
        {
            MethodInfo method = typeof(Undo).GetMethod("GetRecords", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(List<string>), typeof(List<string>) }, null);
            try { return method != null ? (GetUndoRecords)method.CreateDelegate(typeof(GetUndoRecords)) : null; }
            catch (ArgumentException) { return null; }
            catch (MemberAccessException) { return null; }
        }

        private static Func<int, int> CreateUndoGroupReader()
        {
            MethodInfo method = typeof(Undo).GetMethod("GetGroupFromStack", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            try { return method != null ? (Func<int, int>)method.CreateDelegate(typeof(Func<int, int>)) : null; }
            catch (ArgumentException) { return null; }
            catch (MemberAccessException) { return null; }
        }

        private static void PruneRetainedStateWhenIdle()
        {
            if (EditorApplication.timeSinceStartup < _nextRetainedStatePrune ||
                EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || _actionDepth != 0 || GUIUtility.hotControl != 0)
            {
                return;
            }

            _nextRetainedStatePrune = EditorApplication.timeSinceStartup + 5.0;
            PruneRetainedState();
        }

        private static void PruneRetainedState()
        {
            if (_legacyPreviewCleanupPending)
            {
                _legacyPreviewCleanupPending = false;
                DPT_Vertex3DTerrainUI.PruneOrphanedLiveMicroAtlasPreviews();
            }
            DPT_FaceMaskTool.PruneOrphanedUndoStates();
            HashSet<int> historyGroups = null;
            if (_getUndoRecords != null && _getUndoGroup != null)
            {
                List<string> undo = new(), redo = new();
                _getUndoRecords(undo, redo);
                historyGroups = new();
                for (int i = 0; i < undo.Count + redo.Count; i++)
                {
                    _ = historyGroups.Add(_getUndoGroup(i));
                }
            }

            List<int> obsolete = new();
            foreach (KeyValuePair<int, List<WeakReference<Mesh>>> entry in _terrainMeshesByGroup)
            {
                _ = entry.Value.RemoveAll(reference => !reference.TryGetTarget(out Mesh mesh) || mesh == null);
                if (entry.Value.Count == 0 || (historyGroups != null && !historyGroups.Contains(entry.Key)))
                {
                    obsolete.Add(entry.Key);
                }
            }
            foreach (int group in obsolete)
            {
                _ = _terrainMeshesByGroup.Remove(group);
            }

            if (historyGroups != null)
            {
                _terrainUndoGroups.IntersectWith(historyGroups);
            }
            else
            {
                foreach (int group in obsolete)
                {
                    _ = _terrainUndoGroups.Remove(group);
                }
            }

            _ = _recordedMeshes.RemoveWhere(mesh => mesh == null);
            if (historyGroups != null && !historyGroups.Contains(_recordedGroup))
            {
                ClearStrokeTracking();
            }

            foreach (DPT_BiomeUndoBinding binding in Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>())
            {
                if (binding.library == null || string.IsNullOrEmpty(binding.folder) || !AssetDatabase.IsValidFolder(binding.folder))
                {
                    UnityEngine.Object.DestroyImmediate(binding);
                }
            }
        }

        private static void HandleUndoPlayModeChanged(PlayModeStateChange change)
        {
            ClearStrokeTracking();
            _terrainUndoGroups.Clear();
            _terrainMeshesByGroup.Clear();
            _actionDepth = 0;
            EditorApplication.delayCall -= RefreshBiomesAfterUndo;
            _biomeRefreshQueued = false;
        }

        private static void OnUndoRedoEvent(in UndoRedoInfo info)
        {
            HandleGlobalUndoRedo(info.undoName, info.undoGroup);
        }

        public static void BeginStroke()
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            Undo.IncrementCurrentGroup();
            ClearStrokeTracking();
        }

        public static void ClearStrokeTracking()
        {
            _recordedMeshes.Clear();
            _recordedFolders.Clear();
            _recordedGroup = Undo.GetCurrentGroup();
        }

        private static void EnsureRecordingGroup()
        {
            if (_recordedGroup != Undo.GetCurrentGroup())
            {
                ClearStrokeTracking();
            }
        }

        public static void SetTerrainGroupName(string actionName)
        {
            Undo.SetCurrentGroupName(GetTerrainUndoName(actionName));
        }
        public sealed class TerrainActionScope : IDisposable
        {
            private readonly int _group;
            private readonly string _name;
            private bool _disposed;

            internal TerrainActionScope(string actionName)
            {
                if (_actionDepth == 0)
                {
                    DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                    BeginStroke();
                    SetTerrainGroupName(actionName);
                }
                _actionDepth++;
                _group = Undo.GetCurrentGroup();
                _name = actionName;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                if (--_actionDepth == 0)
                {
                    SetTerrainGroupName(_name);
                    Undo.FlushUndoRecordObjects();
                    Undo.CollapseUndoOperations(_group);
                    ClearStrokeTracking();
                    Undo.IncrementCurrentGroup();
                }
            }
        }

        public static TerrainActionScope BeginTerrainAction(string actionName)
        {
            return new TerrainActionScope(actionName);
        }

        private static string GetTerrainUndoName(string actionName)
        {
            return string.IsNullOrEmpty(actionName)
                ? TerrainUndoPrefix.TrimEnd()
                : actionName.StartsWith(TerrainUndoPrefix)
                ? actionName
                : TerrainUndoPrefix + actionName;
        }

        public static void RecordTileUndo(Mesh mesh, string actionName, GameObject tileGo = null)
        {
            DPT_MeshEditingRendering.Prepare(tileGo);
            EnsureRecordingGroup();
            string terrainUndoName = GetTerrainUndoName(actionName);

            if (mesh != null && _recordedMeshes.Add(mesh))
            {
                _ = _terrainUndoGroups.Add(Undo.GetCurrentGroup());
                int group = Undo.GetCurrentGroup();
                if (!_terrainMeshesByGroup.TryGetValue(group, out List<WeakReference<Mesh>> meshes))
                {
                    meshes = new List<WeakReference<Mesh>>();
                    _terrainMeshesByGroup[group] = meshes;
                }
                meshes.Add(new WeakReference<Mesh>(mesh));
                Undo.RegisterCompleteObjectUndo(mesh, terrainUndoName);
            }

            if (tileGo != null)
            {
                RecordFolderLedgerUndo(tileGo, terrainUndoName);
            }
        }

        public static void RecordTileUndo(DPT_GroundBrushUtility.TerrainTileContext tile, string actionName)
        {
            RecordTileUndo(tile.mesh, actionName, tile.gameObject);
        }

        public static void RecordTilesUndo(IEnumerable<DPT_GroundBrushUtility.TerrainTileContext> tiles, string actionName)
        {
            if (tiles == null)
            {
                return;
            }

            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                RecordTileUndo(tile, actionName);
            }
        }

        public static void RecordFolderLedgerUndo(GameObject tileGo, string actionName)
        {
            if (tileGo == null)
            {
                return;
            }

            string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tileGo);
            RecordFolderLedgerUndo(folder, actionName);
        }

        public static void RecordFolderLedgerUndo(string folder, string actionName)
        {
            EnsureRecordingGroup();
            if (!string.IsNullOrEmpty(folder) && _recordedFolders.Add(folder))
            {
                _ = _terrainUndoGroups.Add(Undo.GetCurrentGroup());
                string terrainUndoName = GetTerrainUndoName(actionName);
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                DPT_TileSeamLedger.RecordLedgerUndo(folder, terrainUndoName);
            }
        }

        private static void ReconcileUiToolModes(DPT_Vertex3DTerrainUI ui)
        {
            if (ui == null || ui.brushSettings == null)
            {
                return;
            }

            if (ui.isPathMode || ui.isFaceMaskMode)
            {
                ui.isGradientMode = false;
                ui.brushSettings.isSculptMode = false;
                ui.brushSettings.isSmoothMode = false;
                ui.brushSettings.isGrabMode = false;
                ui.brushSettings.isCaveMode = false;
                ui.brushSettings.isCleanupMode = false;

                ui.brushSettings.isPaintMode = false;
                ui.brushSettings.isBlendMode = false;
                ui.brushSettings.isFillMode = false;
                ui.brushSettings.isSmearMode = false;
                ui.brushSettings.isDustingMode = false;
                ui.brushSettings.isEyedropperMode = false;
                ui.brushSettings.dustingFillMode = false;
            }
            else if (ui.isGradientMode)
            {
                ui.isPathMode = false;
                ui.isFaceMaskMode = false;
                ui.brushSettings.isSculptMode = false;
                ui.brushSettings.isSmoothMode = false;
                ui.brushSettings.isGrabMode = false;
                ui.brushSettings.isCaveMode = false;
                ui.brushSettings.isCleanupMode = false;
            }

            ui.UpdateBrushActiveState();
        }

        private static bool IsUiOnlyUndo(string actionName)
        {
            return !string.IsNullOrEmpty(actionName) && (actionName.StartsWith("Spline Node") ||
                   actionName.Contains("Spline Node") ||
                   actionName == "Toggle Spline Loop" ||
                   actionName == "Subdivide Spline Path" ||
                   actionName == "Adjust Path Settings" ||
                   actionName == "Adjust Path Width" ||
                   actionName == "Adjust Path Radius" ||
                   actionName == "Cancel & Clear Path" ||
                   actionName == "Change Node Width" ||
                   actionName == "Reset Node Width" ||
                   actionName == "Apply Node Width to All" ||
                   actionName == "Scale Node Width" ||
                   actionName == "Align Volume Path Rotations" ||
                   actionName == "Clear Used Endpoint Face Pins" ||
                   actionName == "Clear Endpoint Face Pin" ||
                   actionName == "Select Endpoint Faces" ||
                   actionName == "Add Path Ramp Stop" ||
                   actionName == "Reset Path Ramp" ||
                   actionName == "Remove Path Ramp Stop" ||
                   actionName == "Change Geometry Brush Color" ||
                   actionName == "Change Paint Brush Color" ||
                   IsGradientSettingsUndo(actionName) ||
                   actionName == "Path Settings" ||
                   actionName == "Spline Loop" ||
                   actionName == "Node Width" ||
                   actionName == "Subdivide Spline" ||
                   actionName == "Clear Spline" ||
                   actionName == "Cancel & Clear" ||
                   actionName == "Mask Selection" ||
                   actionName == "Clear Face Mask" ||
                   actionName == "Select Faces by Slope" ||
                   actionName == "Select Faces by Biome" ||
                   actionName == "Select All Faces" ||
                   actionName == "Grow Face Mask" ||
                   actionName == "Shrink Face Mask" ||
                   actionName == "Invert Face Mask" ||
                   actionName == "Marquee Select Faces" ||
                   actionName == "Modify Face Mask" ||
                   actionName == "Add Face To Mask" ||
                   actionName == "Remove Face From Mask");
        }

        private static bool IsKnownTerrainActionName(string actionName)
        {
            return !string.IsNullOrEmpty(actionName) && (actionName.StartsWith(TerrainUndoPrefix) ||
                   actionName == "Create & Paint Spline Path" ||
                   actionName == "Create & Paint Tunnel Path" ||
                   actionName == "Create Bridge Path" ||
                   actionName == "Reset Planetoid Surface" ||
                   actionName == "Create Terrain Surface" ||
                   actionName == "Create Continuous Planetoid" ||
                   actionName == "Create Floating Island" ||
                   actionName == "Create Neighbor Terrain Tile" ||
                   actionName.StartsWith("Generate Planetoid") ||
                   actionName == "Extrude Mask Selection" ||
                   actionName == "Flatten Mask Selection" ||
                   actionName == "Fill Biome On Mask" ||
                   actionName == "Subdivide Mask Selection" ||
                   actionName == "Fill Selected Hole(s)" ||
                   actionName == "Delete Masked Faces");
        }

        private static bool IsGradientTerrainAction(string actionName)
        {
            if (string.IsNullOrEmpty(actionName))
            {
                return false;
            }

            string bareName = actionName.StartsWith(TerrainUndoPrefix)
                ? actionName[TerrainUndoPrefix.Length..]
                : actionName;

            return bareName is "Apply Surface Gradient" or
                   "Apply Cone Volume Gradient" or
                   "Apply Altitude Gradient" or
                   "Apply Slope Gradient" or
                   "Gradient Surface Brush";
        }

        private static bool IsGradientSettingsUndo(string actionName)
        {
            return actionName is "Adjust Altitude Gradient" or
                   "Adjust Directional Gradient" or
                   "Adjust Slope Gradient" or
                   "Place Directional Gradient" or
                   "Fit Mountain Cone" or
                   "Snap Cone Peak" or
                   "Reset Cone" or
                   "Adjust Gradient Settings" or
                   "Add Elevation Stop" or
                   "Remove Elevation Stop" or
                   "Reset Elevation Ramp" or
                   "Place Cone Volume" or
                   "Relocate Cone Volume" or
                   "Move Cone Peak" or
                   "Move Cone Base" or
                   "Resize Cone Peak Radius" or
                   "Resize Cone Base Radius";
        }

        private static bool IsBiomeUndo(string actionName)
        {
            return actionName is "Edit Biome Settings" or
                   "Add Biome" or
                   "Duplicate Biome" or
                   "Delete Biome" or
                   "Delete Selected Biomes" or
                   "Swap Biomes" or
                   "Reorder Biomes" or
                   "Merge Biomes" or
                   "Auto-Populate Biome from Folder" or
                   "Transform Color Ramp" or
                   "Reset Color Ramp Transform";
        }

        private static void RefreshGradientPreview(DPT_Vertex3DTerrainUI ui)
        {
            if (ui != null) ui.RefreshActiveGradientPreviewAction();
        }

        private static List<DPT_GroundBrushUtility.TerrainTileContext> GetSceneTerrainTiles()
        {
            HashSet<Mesh> recorded = new();
            foreach (List<WeakReference<Mesh>> meshes in _terrainMeshesByGroup.Values)
            {
                foreach (WeakReference<Mesh> reference in meshes)
                {
                    if (reference.TryGetTarget(out Mesh mesh) && mesh != null)
                    {
                        _ = recorded.Add(mesh);
                    }
                }
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = new();
            foreach (MeshFilter filter in DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Include))
            {
                if (filter == null || filter.sharedMesh == null || !filter.gameObject.scene.IsValid() ||
                    (!DPT_GroundBrushUtility.IsTerrainTile(filter.gameObject) && !recorded.Contains(filter.sharedMesh)))
                {
                    continue;
                }
                _ = filter.TryGetComponent(out MeshCollider collider);
                tiles.Add(new DPT_GroundBrushUtility.TerrainTileContext
                {
                    gameObject = filter.gameObject,
                    transform = filter.transform,
                    meshFilter = filter,
                    mesh = filter.sharedMesh,
                    collider = collider
                });
            }
            return tiles;
        }

        private static List<DPT_GroundBrushUtility.TerrainTileContext> GetUndoTerrainTiles(
            List<DPT_GroundBrushUtility.TerrainTileContext> sceneTiles, int undoGroup)
        {
            if (!_terrainMeshesByGroup.TryGetValue(undoGroup, out List<WeakReference<Mesh>> references))
            {
                return sceneTiles;
            }
            HashSet<Mesh> meshes = new();
            foreach (WeakReference<Mesh> reference in references)
            {
                if (reference.TryGetTarget(out Mesh mesh) && mesh != null)
                {
                    _ = meshes.Add(mesh);
                }
            }

            return meshes.Count > 0 ? sceneTiles.FindAll(tile => meshes.Contains(tile.mesh)) : sceneTiles;
        }

        public static void RegisterBiomeUndoBinding(DPT_BiomeLibrary library, string folder, string prefix, Material material)
        {
            _ = GetBiomeUndoBinding(library, folder, prefix, material);
        }

        private static void MigrateLegacySharedBiomeBindings()
        {
            DPT_BiomeUndoBinding[] bindings = Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>();
            foreach (DPT_BiomeUndoBinding old in bindings)
            {
                if (old == null || string.IsNullOrEmpty(old.folder))
                {
                    continue;
                }

                string prefix = DPT_GroundAtlasCompiler.NormalizeSharedOutputPrefix(old.folder, old.prefix, old.material);
                if (prefix == old.prefix)
                {
                    continue;
                }

                DPT_BiomeUndoBinding canonical = System.Array.Find(bindings, b => b != null && b != old &&
                    b.folder == old.folder && b.prefix == prefix);
                if (canonical != null)
                {
                    UnityEngine.Object.DestroyImmediate(old);
                }
                else
                {
                    old.prefix = prefix;
                    old.microSignature = old.detailSignature = null;
                }
            }
        }

        private static DPT_BiomeUndoBinding GetBiomeUndoBinding(DPT_BiomeLibrary library, string folder, string prefix, Material material)
        {
            if (library == null || string.IsNullOrEmpty(folder))
            {
                return null;
            }

            MigrateLegacySharedBiomeBindings();
            prefix = DPT_GroundAtlasCompiler.NormalizeSharedOutputPrefix(folder, prefix, material);
            foreach (DPT_BiomeUndoBinding binding in Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>())
            {
                if (binding.folder == folder && binding.prefix == prefix)
                {
                    if (binding.library != library)
                    {
                        binding.microSignature = binding.detailSignature = binding.emissionSignature = binding.seamSignature = null;
                    }
                    else if (material != null && binding.material != material)
                    {
                        binding.emissionSignature = binding.seamSignature = null;
                    }
                    binding.library = library;
                    if (material != null)
                    {
                        binding.material = material;
                    }

                    return binding;
                }
            }
            DPT_BiomeUndoBinding created = ScriptableObject.CreateInstance<DPT_BiomeUndoBinding>();
            created.hideFlags = HideFlags.HideAndDontSave;
            created.library = library;
            created.folder = folder;
            created.prefix = prefix;
            created.material = material;
            return created;
        }

        [Serializable] private sealed class AtlasInputs { public List<BiomePreset> biomes; }
        [Serializable]
        private sealed class DetailInputs
        {
            public TextureArrayResolution resolution;
            public TextureArrayCompression compression;
            public bool mipmaps;
            public List<DetailPresetInputs> biomes = new();
        }
        [Serializable]
        private sealed class DetailPresetInputs
        {
            public Texture2D detail, source, normal, packed, metallicMap, smoothness, emissiveMask;
            public PBRTextureInputMode pbrMode;
            public PackedChannelMapping mapping;
            public bool invertHeight, isRoughness;
            public float roughness, metallic;
        }
        [Serializable] private sealed class VertexInputs { public List<VertexPresetInputs> biomes = new(); }
        [Serializable]
        private struct VertexPresetInputs
        {
            public int id;
            public float value;
            public bool pulse;
        }
        private sealed class BiomeOutputState
        {
            public string micro, detail, emission, seams;
        }

        private static string VertexInputSignature(DPT_BiomeLibrary library, bool seams)
        {
            VertexInputs inputs = new();
            foreach (BiomePreset preset in library.terrainBiomes)
            {
                inputs.biomes.Add(new VertexPresetInputs
                {
                    id = preset.id,
                    value = seams ? preset.seamBlendStrength : preset.emissiveIntensity,
                    pulse = !seams && preset.enablePulse
                });
            }

            return Hash128.Compute(JsonUtility.ToJson(inputs)).ToString();
        }

        private static BiomeOutputState GetBiomeOutputState(DPT_BiomeLibrary library)
        {
            DetailInputs detail = new()
            {
                resolution = library.compileResolution,
                compression = library.compressionMode,
                mipmaps = library.generateMipmaps
            };
            System.Text.StringBuilder dependencies = new();
            HashSet<Texture2D> textures = new();
            foreach (BiomePreset p in library.terrainBiomes)
            {
                detail.biomes.Add(new DetailPresetInputs
                {
                    detail = p.detailTexture,
                    source = p.sourceRGBTexture,
                    normal = p.normalMap,
                    packed = p.packedPBRMap,
                    metallicMap = p.metallicMap,
                    smoothness = p.smoothnessMap,
                    emissiveMask = p.emissiveMaskMap,
                    pbrMode = p.pbrInputMode,
                    mapping = p.packedMapping,
                    invertHeight = p.invertHeight,
                    isRoughness = p.isRoughnessMap,
                    roughness = p.roughness,
                    metallic = p.metallic
                });
                void AddTexture(Texture2D texture)
                {
                    if (texture == null || !textures.Add(texture))
                    {
                        return;
                    }

                    string path = AssetDatabase.GetAssetPath(texture);
                    _ = dependencies.Append(texture.GetEntityId().ToString()).Append(':');
                    if (!string.IsNullOrEmpty(path))
                    {
                        _ = dependencies.Append(AssetDatabase.GetAssetDependencyHash(path));
                    }

                    _ = dependencies.Append(';');
                }
                AddTexture(p.mergedRampLookup); AddTexture(p.detailTexture); AddTexture(p.sourceRGBTexture); AddTexture(p.normalMap);
                AddTexture(p.packedPBRMap); AddTexture(p.metallicMap); AddTexture(p.smoothnessMap); AddTexture(p.emissiveMaskMap);
            }
            string textureState = dependencies.ToString();
            return new BiomeOutputState
            {
                micro = Hash128.Compute(JsonUtility.ToJson(new AtlasInputs { biomes = library.terrainBiomes }) + textureState).ToString(),
                detail = Hash128.Compute(JsonUtility.ToJson(detail) + textureState).ToString(),
                emission = VertexInputSignature(library, false),
                seams = VertexInputSignature(library, true)
            };
        }
        internal static void NotifyBiomeOutputCompiled(DPT_BiomeLibrary library, string folder, string filename, bool detail)
        {
            string suffix = detail ? "_DetailArray.asset" : "_MicroAtlas.png";
            if (!filename.StartsWith("SYS_", StringComparison.Ordinal) || !filename.EndsWith(suffix, StringComparison.Ordinal))
            {
                return;
            }

            string prefix = filename.Substring(4, filename.Length - 4 - suffix.Length);
            DPT_BiomeUndoBinding binding = GetBiomeUndoBinding(library, folder, prefix, null);
            if (binding == null)
            {
                return;
            }

            BiomeOutputState state = GetBiomeOutputState(library);
            if (detail)
            {
                binding.detailSignature = state.detail;
            }
            else
            {
                binding.microSignature = state.micro;
            }
        }

        internal static bool HasCurrentBiomeOutputs(DPT_BiomeLibrary library, string folder, string prefix, Material material)
        {
            DPT_BiomeUndoBinding binding = GetBiomeUndoBinding(library, folder, prefix, material);
            if (binding == null)
            {
                return false;
            }

            BiomeOutputState state = GetBiomeOutputState(library);
            return binding.microSignature == state.micro && binding.detailSignature == state.detail &&
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/SYS_{binding.prefix}_MicroAtlas.png") != null &&
                AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{folder}/SYS_{binding.prefix}_DetailArray.asset") != null;
        }

        internal static void NotifyBiomeEmissionRebaked(GameObject target, DPT_BiomeLibrary library)
        {
            if (!target.TryGetComponent(out MeshRenderer renderer))
            {
                return;
            }

            string signature = null;
            foreach (DPT_BiomeUndoBinding binding in Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>())
            {
                if (binding.library == library && binding.material == renderer.sharedMaterial)
                {
                    binding.emissionSignature = signature ??= VertexInputSignature(library, false);
                }
            }
        }

        internal static void NotifyBiomeSeamWeightsUpdated(
            IEnumerable<DPT_GroundBrushUtility.TerrainTileContext> tiles, DPT_BiomeLibrary library)
        {
            HashSet<Material> materials = new();
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.gameObject != null && tile.gameObject.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial != null)
                {
                    _ = materials.Add(renderer.sharedMaterial);
                }
            }

            string signature = null;
            foreach (DPT_BiomeUndoBinding binding in Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>())
            {
                if (binding.library == library && materials.Contains(binding.material))
                {
                    binding.seamSignature = signature ??= VertexInputSignature(library, true);
                }
            }
        }

        private static void QueueBiomeUndoRefresh(DPT_Vertex3DTerrainUI ui)
        {
            if (ui != null) ui.PrepareBiomeUndoRefresh();
            if (_biomeRefreshQueued)
            {
                return;
            }

            _biomeRefreshQueued = true;
            EditorApplication.delayCall += RefreshBiomesAfterUndo;
        }

        private static void RefreshBiomesAfterUndo()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _biomeRefreshQueued = false;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RefreshBiomesAfterUndo;
                return;
            }
            _biomeRefreshQueued = false;
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = null;
            Dictionary<DPT_BiomeLibrary, BiomeOutputState> states = new();
            MigrateLegacySharedBiomeBindings();
            foreach (DPT_BiomeUndoBinding binding in Resources.FindObjectsOfTypeAll<DPT_BiomeUndoBinding>())
            {
                if (binding.library == null || !AssetDatabase.IsValidFolder(binding.folder))
                {
                    UnityEngine.Object.DestroyImmediate(binding);
                    continue;
                }
                try
                {
                    if (binding.material != null && binding.material.HasProperty("_PipelineMode") && binding.material.GetFloat("_PipelineMode") >= 0.5f)
                    {
                        continue;
                    }

                    if (!states.TryGetValue(binding.library, out BiomeOutputState state))
                    {
                        states.Add(binding.library, state = GetBiomeOutputState(binding.library));
                    }

                    string atlasFile = $"SYS_{binding.prefix}_MicroAtlas.png";
                    string detailFile = $"SYS_{binding.prefix}_DetailArray.asset";
                    Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{binding.folder}/{atlasFile}");
                    Texture2DArray details = AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{binding.folder}/{detailFile}");
                    bool microChanged = binding.microSignature != state.micro || atlas == null;
                    bool detailChanged = binding.detailSignature != state.detail || details == null;
                    bool emissionChanged = binding.emissionSignature != state.emission;
                    bool seamsChanged = binding.seamSignature != state.seams;
                    if (!microChanged && !detailChanged && !emissionChanged && !seamsChanged)
                    {
                        continue;
                    }

                    if (microChanged)
                    {
                        atlas = DPT_GroundAtlasCompiler.CompileMicroAtlas(binding.library, binding.folder, atlasFile);
                    }

                    if (detailChanged)
                    {
                        details = DPT_GroundAtlasCompiler.CompileDetailArray(binding.library, binding.folder, detailFile);
                    }

                    if (binding.material != null &&
                        (!binding.material.HasProperty("_PipelineMode") || binding.material.GetFloat("_PipelineMode") < 0.5f))
                    {
                        if (microChanged || detailChanged)
                        {
                            DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(
                            binding.material, atlas, details, binding.library.terrainBiomes.Count);
                        }

                        tiles ??= GetSceneTerrainTiles();
                        List<DPT_GroundBrushUtility.TerrainTileContext> matching = new();
                        foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
                        {
                            if (tile.gameObject.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial == binding.material)
                            {
                                matching.Add(tile);
                                if (emissionChanged)
                                {
                                    DPT_SurfaceMeshProcessor.RebakeMeshEmission(tile.gameObject, binding.library);
                                }
                            }
                        }
                        if (seamsChanged)
                        {
                            DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(matching, binding.library);
                        }

                        binding.emissionSignature = state.emission;
                        binding.seamSignature = state.seams;
                    }
                }
                catch (Exception exception)
                {
                    UnityEngine.Debug.LogException(exception);
                }
            }
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            RefreshGradientPreview(ui);
            if (ui != null) ui.Repaint();
            SceneView.RepaintAll();
        }

        private static void HandleGlobalUndoRedo(string actionName, int undoGroup)
        {
            DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            ClearStrokeTracking();

            bool isUiOnly = IsUiOnlyUndo(actionName);
            bool isBiomeUndo = IsBiomeUndo(actionName);
            bool isTerrainUndo = _terrainUndoGroups.Contains(undoGroup) ||
                                 IsKnownTerrainActionName(actionName);
            if (!isUiOnly && !isTerrainUndo && !isBiomeUndo)
            {
                return;
            }

            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                ReconcileUiToolModes(ui);
            }

            if (isBiomeUndo)
            {
                QueueBiomeUndoRefresh(ui);
            }

            if (isUiOnly)
            {
                if (ui != null)
                {
                    ui.SyncMaskFromSerialized();
                    if (IsGradientSettingsUndo(actionName))
                    {
                        DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                        RefreshGradientPreview(ui);
                    }
                    ui.Repaint();
                }
                SceneView.RepaintAll();
                return;
            }

            if (!isTerrainUndo)
            {
                SceneView.RepaintAll();
                return;
            }

            bool isGradientUndo = IsGradientTerrainAction(actionName);

            bool isSmooth = ui == null || ui.brushSettings == null || ui.brushSettings.isSmoothShaded;

            DPT_GroundBrushUtility.InvalidateActiveTileCache();
            List<DPT_GroundBrushUtility.TerrainTileContext> sceneTiles = GetSceneTerrainTiles();
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = GetUndoTerrainTiles(sceneTiles, undoGroup);

            if (allTiles == null || allTiles.Count == 0)
            {
                GameObject active = (ui != null && ui.targetObject != null) ? ui.targetObject : Selection.activeGameObject;
                if (active != null && active.TryGetComponent<MeshFilter>(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    Mesh singleMesh = mf.sharedMesh;
                    int[] restoredTris = singleMesh.triangles;
                    singleMesh.triangles = restoredTris;


                    singleMesh.RecalculateBounds();
                    if (!isGradientUndo)
                        DPT_SurfaceMeshProcessor.RebakeWorldUVs(active, isSmooth, ui != null ? ui.groundLibrary : null, recordUndo: false, recalculateNormals: false);
                    DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(singleMesh);
                    DPT_GroundBrushUtility.ClearMeshGeometryCache(singleMesh);
                    DPT_GroundBrushUtility.ClearMeshTopologyCache(singleMesh);
                    singleMesh.UploadMeshData(false);
                    if (active.TryGetComponent(out MeshCollider mc))
                    {
                        mc.sharedMesh = null;
                        mc.sharedMesh = singleMesh;
                    }
                    EditorUtility.SetDirty(singleMesh);
                }
                SceneView.RepaintAll();
                if (ui != null)
                {
                    ui.SyncMaskFromSerialized();
                    ui.Repaint();
                }
                return;
            }

            DPT_TileSeamLedger.ClearAllSeams();
            HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in sceneTiles)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tile.gameObject);
                if (!string.IsNullOrEmpty(folder) && folders.Add(folder))
                {
                    DPT_TileSeamLedger.RestoreActiveSeamsFromLedgerAsset(folder, sceneTiles, clearExisting: false);
                }
            }

            if (allTiles.Count > 1 && (DPT_TileSeamLedger.ActiveSeams == null || DPT_TileSeamLedger.ActiveSeams.Count == 0))
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(allTiles);
            }

            for (int i = 0; i < allTiles.Count; i++)
            {
                if (allTiles[i].gameObject != null && allTiles[i].mesh != null)
                {
                    DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(allTiles[i].gameObject, allTiles[i].mesh);
                }
            }

            DPT_TileSeamLedger.PruneDeadSeamNodes();

            for (int i = 0; i < allTiles.Count; i++)
            {
                Mesh m = allTiles[i].mesh;
                if (m != null)
                {
                    int[] restoredTris = m.triangles;
                    m.triangles = restoredTris;

                }
            }

            if (!isGradientUndo)
                DPT_SurfaceMeshProcessor.RebakeWorldUVs(allTiles, null, isSmooth, ui != null ? ui.groundLibrary : null, recordUndo: false, recalculateNormals: false);

            for (int i = 0; i < allTiles.Count; i++)
            {
                Mesh m = allTiles[i].mesh;
                if (m != null)
                {
                    DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(m);
                    DPT_GroundBrushUtility.ClearMeshGeometryCache(m);
                    DPT_GroundBrushUtility.ClearMeshTopologyCache(m);
                    m.UploadMeshData(false);

                    if (allTiles[i].collider != null)
                    {
                        allTiles[i].collider.sharedMesh = null;
                        allTiles[i].collider.sharedMesh = m;
                    }
                    EditorUtility.SetDirty(m);
                }
            }

            if (ui != null)
            {
                ui.SyncMaskFromSerialized();
                ui.Repaint();
            }

            SceneView.RepaintAll();
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            Undo.undoRedoEvent -= OnUndoRedoEvent;
            EditorApplication.playModeStateChanged -= HandleUndoPlayModeChanged;
            EditorApplication.update -= PruneRetainedStateWhenIdle;
            EditorApplication.delayCall -= PruneRetainedState;
        }
#endif
    }
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    internal static partial class DPT_MeshEditingRendering
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly System.Reflection.PropertyInfo GPUAllowed =
            typeof(Renderer).GetProperty("allowGPUDrivenRendering",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<MeshRenderer> EditedRenderers = new();

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_MeshEditingRendering()
#endif
        {
            AssemblyReloadEvents.beforeAssemblyReload += Restore;
            EditorApplication.quitting += Restore;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += OnSceneClosing;
        }

        internal static void Prepare(GameObject target)
        {
            if (target == null || Application.isPlaying || GPUAllowed == null ||
                !GPUAllowed.CanRead || !GPUAllowed.CanWrite ||
                !target.TryGetComponent(out MeshRenderer renderer) || EditedRenderers.Contains(renderer))
            {
                return;
            }

            if (!(bool)GPUAllowed.GetValue(renderer))
            {
                return;
            }

            GPUAllowed.SetValue(renderer, false);
            _ = EditedRenderers.Add(renderer);
            if (DPT_Vertex3DTerrainUI.Instance == null)
            {
                EditorApplication.delayCall -= RestoreWithoutWindow;
                EditorApplication.delayCall += RestoreWithoutWindow;
            }
        }

        private static void RestoreWithoutWindow()
        {
            if (DPT_Vertex3DTerrainUI.Instance == null)
            {
                Restore();
            }
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                Restore();
            }
        }

        private static void OnSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            foreach (MeshRenderer renderer in EditedRenderers)
            {
                if (renderer != null && renderer.gameObject.scene == scene)
                {
                    RestoreRenderer(renderer);
                }
            }

            _ = EditedRenderers.RemoveWhere(renderer => renderer == null || renderer.gameObject.scene == scene);
        }

        private static void RestoreRenderer(MeshRenderer renderer)
        {
            Type exclusionType = Type.GetType(
                "UnityEngine.Rendering.DisallowGPUDrivenRendering, Unity.RenderPipelines.Core.Runtime", false);
            if (exclusionType != null)
            {
                PropertyInfo recursive = exclusionType.GetProperty("applyToChildrenRecursively");
                for (Transform parent = renderer.transform; parent != null; parent = parent.parent)
                {
                    if (parent.GetComponent(exclusionType) is Behaviour exclusion && exclusion.enabled &&
                        (parent == renderer.transform || (recursive != null && (bool)recursive.GetValue(exclusion))))
                    {
                        return;
                    }
                }
            }
            GPUAllowed.SetValue(renderer, true);
        }

        internal static void Restore()
        {
            EditorApplication.delayCall -= RestoreWithoutWindow;
            foreach (MeshRenderer renderer in EditedRenderers)
            {
                if (renderer != null)
                {
                    RestoreRenderer(renderer);
                }
            }

            EditedRenderers.Clear();
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            Restore();
            AssemblyReloadEvents.beforeAssemblyReload -= Restore;
            EditorApplication.quitting -= Restore;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= OnSceneClosing;
        }
#endif
    }
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    internal static partial class DPT_APVSceneViewGuard
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly System.Reflection.FieldInfo SceneCallbacks = typeof(SceneView).GetField(
            "duringSceneGui", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Action<SceneView> _probeCallback;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static System.Reflection.PropertyInfo _probeInstance;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static System.Reflection.PropertyInfo _probeInitialized;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _wrapped;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int _repaintCallOffset = -1;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_APVSceneViewGuard()
#endif
        {
            SceneView.beforeSceneGui += BeforeSceneGUI;
            AssemblyReloadEvents.beforeAssemblyReload += RestoreCallback;
            EditorApplication.quitting += RestoreCallback;
        }

        private static bool ResolveCallback()
        {
            if (_probeCallback != null)
            {
                return true;
            }

            if (SceneCallbacks == null)
            {
                return false;
            }

            var type = Type.GetType("UnityEngine.Rendering.ProbeReferenceVolume, Unity.RenderPipelines.Core.Runtime", false);
            MethodInfo method = type?.GetMethod("SceneGUI", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                null, new[] { typeof(SceneView) }, null);
            PropertyInfo instance = type?.GetProperty("instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            PropertyInfo initialized = type?.GetProperty("isInitialized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            if (method == null || method.ReturnType != typeof(void) || instance == null || initialized?.PropertyType != typeof(bool))
            {
                return false;
            }

            _probeInstance = instance;
            _probeInitialized = initialized;
            _probeCallback = (Action<SceneView>)Delegate.CreateDelegate(typeof(Action<SceneView>), method);
            _repaintCallOffset = FindFinalRepaintCall(method);
            return true;
        }

        private static bool IsProbeInitialized()
        {
            var instance = _probeInstance?.GetValue(null);
            return instance != null && (bool)_probeInitialized.GetValue(instance);
        }

        private static bool HasProbeCallback()
        {
            if (SceneCallbacks?.GetValue(null) is not Action<SceneView> callbacks)
            {
                return false;
            }

            foreach (Delegate callback in callbacks.GetInvocationList())
            {
                if (callback.Equals(_probeCallback))
                {
                    return true;
                }
            }

            return false;
        }

        private static void BeforeSceneGUI(SceneView sceneView)
        {
            RestoreCallback();
            if (!ResolveCallback() || !HasProbeCallback())
            {
                return;
            }

            while (HasProbeCallback())
            {
                SceneView.duringSceneGui -= _probeCallback;
            }

            SceneView.duringSceneGui += SafeSceneGUI;
            _wrapped = true;
        }

        private static void RestoreCallback()
        {
            if (!_wrapped)
            {
                return;
            }

            SceneView.duringSceneGui -= SafeSceneGUI;
            _wrapped = false;
            if (IsProbeInitialized() && !HasProbeCallback())
            {
                SceneView.duringSceneGui += _probeCallback;
            }
        }

        private static void SafeSceneGUI(SceneView sceneView)
        {
            RestoreCallback();
            if (!IsProbeInitialized() || sceneView == null || sceneView.camera == null ||
                Event.current == null || SceneView.currentDrawingSceneView == null)
            {
                return;
            }

            try { _probeCallback(sceneView); }
            catch (NullReferenceException error) when (IsMissingRepaintView(error))
            {
                sceneView.Repaint();
            }
        }

        private static int FindFinalRepaintCall(System.Reflection.MethodInfo method)
        {
            var code = method.GetMethodBody()?.GetILAsByteArray();
            if (code == null)
            {
                return -1;
            }

            for (int offset = code.Length - 5; offset >= Math.Max(0, code.Length - 16); offset--)
            {
                if (code[offset] != 0x6f)
                {
                    continue;
                }

                System.Reflection.MethodBase target;
                try { target = method.Module.ResolveMethod(BitConverter.ToInt32(code, offset + 1)); }
                catch (ArgumentException) { continue; }
                if (target.DeclaringType == typeof(EditorWindow) && target.Name == nameof(EditorWindow.Repaint))
                {
                    return offset;
                }
            }
            return -1;
        }

        private static bool IsMissingRepaintView(NullReferenceException error)
        {
            if (_repaintCallOffset < 0 || SceneView.currentDrawingSceneView != null)
            {
                return false;
            }

            StackFrame frame = new System.Diagnostics.StackTrace(error, false).GetFrame(0);
            return frame != null && frame.GetMethod().Equals(_probeCallback.Method) &&
                frame.GetILOffset() == _repaintCallOffset;
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            RestoreCallback();
            SceneView.beforeSceneGui -= BeforeSceneGUI;
            AssemblyReloadEvents.beforeAssemblyReload -= RestoreCallback;
            EditorApplication.quitting -= RestoreCallback;
        }
#endif
    }

    internal sealed class DPT_BiomeUndoBinding : ScriptableObject
    {
        public DPT_BiomeLibrary library;
        public string folder;
        public string prefix;
        public Material material;
        public string microSignature;
        public string detailSignature;
        public string emissionSignature;
        public string seamSignature;
    }
}
