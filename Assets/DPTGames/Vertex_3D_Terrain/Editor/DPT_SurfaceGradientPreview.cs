using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_SurfaceGradientUtility
    {
        private sealed class GradientMeshPreview
        {
            public DPT_Vertex3DTerrainUI owner;
            public GameObject target;
            public DPT_Vertex3DTerrainUI.GradientSubMode mode;
            public int targetCount;
            public Mesh source;
            public Mesh preview;
            public readonly List<MeshFilter> filters = new();
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, GradientMeshPreview> _gradientPreviews = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, Mesh> _gradientPreviewSources = new();

        public static bool HasActivePreview => _gradientPreviews.Count > 0;

        internal static Mesh OriginalGradientMesh(Mesh mesh) =>
            mesh != null && _gradientPreviewSources.TryGetValue(mesh, out Mesh source) ? source : mesh;
        public static bool ApplyGradientPreview(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Action<Mesh, Transform> paint)
        {
            RestoreGradientPreview();
            if (tiles == null || paint == null) return false;
            try
            {
                foreach (var tile in tiles)
                {
                    Mesh source = OriginalGradientMesh(tile.mesh);
                    MeshFilter filter = tile.meshFilter != null ? tile.meshFilter :
                        tile.gameObject != null ? tile.gameObject.GetComponent<MeshFilter>() : null;
                    if (source == null || !source.isReadable || filter == null ||
                        !DPT_Vertex3DTerrainUI.IsTilePaintable(filter.gameObject)) continue;
                    if (!_gradientPreviews.TryGetValue(source, out var entry))
                    {
                        var clone = UnityEngine.Object.Instantiate(source);
                        clone.name = source.name + " (Gradient Preview)";
                        clone.hideFlags = HideFlags.HideAndDontSave;
                        var owner = DPT_Vertex3DTerrainUI.Instance;
                        entry = new GradientMeshPreview { source = source, preview = clone, owner = owner,
                            target = owner != null ? owner.targetObject : null,
                            mode = owner != null ? owner.gradientSubMode : default,
                            targetCount = owner != null && owner.targetTiles != null ? owner.targetTiles.Count : 0 };
                        _gradientPreviews.Add(source, entry);
                        _gradientPreviewSources.Add(clone, source);
                        entry.filters.Add(filter);
                        filter.sharedMesh = clone;
                        paint(clone, tile.transform);
                    }
                    else
                    {
                        entry.filters.Add(filter);
                        filter.sharedMesh = entry.preview;
                    }
                }
                return HasActivePreview;
            }
            catch
            {
                RestoreGradientPreview();
                throw;
            }
        }

        public static void RestoreGradientPreview()
        {
            if (!HasActivePreview) return;
            foreach (var entry in _gradientPreviews.Values)
            {
                foreach (MeshFilter filter in entry.filters)
                    if (filter != null && filter.sharedMesh == entry.preview) filter.sharedMesh = entry.source;
                if (entry.preview == null) continue;
                DPT_GroundBrushUtility.ClearMeshGeometryCache(entry.preview);
                DPT_GroundBrushUtility.ClearMeshTopologyCache(entry.preview);
                DPT_SurfaceMathUtility.InvalidateConnectivityCache(entry.preview);
                DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(entry.preview);
                UnityEngine.Object.DestroyImmediate(entry.preview);
            }
            _gradientPreviews.Clear();
            _gradientPreviewSources.Clear();
            DPT_GroundBrushUtility.InvalidateActiveTileCache();
        }

        private static void RegisterGradientPreviewLifecycle()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= RestoreGradientPreview;
            AssemblyReloadEvents.beforeAssemblyReload += RestoreGradientPreview;
            EditorApplication.quitting -= RestoreGradientPreview;
            EditorApplication.quitting += RestoreGradientPreview;
            EditorSceneManager.sceneSaving -= BeforeSavingGradientScene;
            EditorSceneManager.sceneSaving += BeforeSavingGradientScene;
            EditorApplication.update -= ValidateGradientPreviewState;
            EditorApplication.update += ValidateGradientPreviewState;
        }

        private static void UnregisterGradientPreviewLifecycle()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= RestoreGradientPreview;
            EditorApplication.quitting -= RestoreGradientPreview;
            EditorSceneManager.sceneSaving -= BeforeSavingGradientScene;
            EditorApplication.update -= ValidateGradientPreviewState;
        }

        private static void ValidateGradientPreviewState()
        {
            foreach (var entry in _gradientPreviews.Values)
            {
                var owner = entry.owner;
                bool valid = owner != null && owner.isGradientMode &&
                    owner.ActiveGeometryMode == DPT_Vertex3DTerrainUI.GeometryToolMode.None &&
                    owner.targetObject == entry.target && owner.gradientSubMode == entry.mode &&
                    (owner.targetTiles?.Count ?? 0) == entry.targetCount;
                if (valid)
                    foreach (var filter in entry.filters)
                        if (filter == null || !DPT_Vertex3DTerrainUI.IsTileActive(filter.gameObject) ||
                            !DPT_Vertex3DTerrainUI.IsTilePaintable(filter.gameObject)) { valid = false; break; }
                if (!valid) { RestoreGradientPreview(); break; }
            }
        }

        private static void BeforeSavingGradientScene(Scene scene, string path) => RestoreGradientPreview();
    }

    internal sealed class DPT_GradientPreviewSaveGuard : AssetModificationProcessor
    {
        private static string[] OnWillSaveAssets(string[] paths)
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            return paths;
        }
    }
}
