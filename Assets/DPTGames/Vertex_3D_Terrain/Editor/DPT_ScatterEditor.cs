using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    internal static partial class DPT_ScatterEditorBridge
    {
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static DPT_ScatterRenderer[] renderers = new DPT_ScatterRenderer[0];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<Mesh, int> dirtyCounts = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static double nextTick, nextDiscovery;

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_ScatterEditorBridge()
#endif
        {
            DPT_ScatterRenderer.EditorStrokeActive = () => DPT_BrushMeshCache.StrokeActive;
            DPT_ScatterRenderer.EditorToolSelected = () => DPT_Vertex3DTerrainUI.Instance != null &&
                (DPT_Vertex3DTerrainUI.Instance.ActiveGeometryMode != DPT_Vertex3DTerrainUI.GeometryToolMode.None ||
                 DPT_Vertex3DTerrainUI.Instance.ActiveSurfaceMode != DPT_Vertex3DTerrainUI.SurfaceToolMode.None);
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            EditorApplication.hierarchyChanged -= Invalidate;
            EditorApplication.hierarchyChanged += Invalidate;
            Undo.undoRedoPerformed -= HandleUndoRedo;
            Undo.undoRedoPerformed += HandleUndoRedo;
            DPT_ScatterRenderer.PreviewChanged -= SceneView.RepaintAll;
            DPT_ScatterRenderer.PreviewChanged += SceneView.RepaintAll;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
        }

        private static void HandlePlayModeChanged(PlayModeStateChange change)
        {
            renderers = new DPT_ScatterRenderer[0];
            dirtyCounts.Clear();
            nextTick = nextDiscovery = 0;
        }

        private static void HandleUndoRedo()
        {
            DPT_GroundBrushUtility.CancelActiveInteractionTracking();
            Invalidate();
        }

        private static void Invalidate()
        {
            nextDiscovery = 0;
            dirtyCounts.Clear();
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            foreach (DPT_ScatterRenderer renderer in renderers)
            {
                if (renderer != null)
                {
                    renderer.Rebuild();
                }
            }
        }

        private static void TrackMesh(Mesh mesh, HashSet<Mesh> alive)
        {
            if (mesh == null || !alive.Add(mesh))
            {
                return;
            }

            int count = EditorUtility.GetDirtyCount(mesh);
            if (dirtyCounts.TryGetValue(mesh, out int old) && old != count)
            {
                DPT_ScatterRenderer.NotifyMeshChanged(mesh);
            }

            dirtyCounts[mesh] = count;
        }

        private static void Update()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < nextTick)
            {
                return;
            }

            nextTick = now + 0.1;
            if (now >= nextDiscovery)
            {
                renderers = DPT_EditorCompat.FindSceneObjects<DPT_ScatterRenderer>();
                nextDiscovery = now + 1;
                HashSet<Mesh> alive = new();

                foreach (DPT_ScatterRenderer renderer in renderers)
                {
                    if (renderer == null || !renderer.editorPreview || !renderer.isActiveAndEnabled)
                    {
                        continue;
                    }

                    Transform root = renderer.terrainRoot != null ? renderer.terrainRoot : renderer.transform;
                    MeshFilter[] sources = renderer.sources != null && renderer.sources.Length > 0
                        ? renderer.sources
                        : root.GetComponentsInChildren<MeshFilter>();

                    foreach (MeshFilter source in sources)
                    {
                        TrackMesh(source != null ? source.sharedMesh : null, alive);
                    }
                    if (renderer.profile != null && renderer.profile.scatterDefinitions != null)
                    {
                        foreach (DPT_ScatterProfile.ScatterDefinition definition in renderer.profile.scatterDefinitions)
                        {
                            if (definition?.variants != null)
                            {
                                foreach (DPT_ScatterProfile.Variant variant in definition.variants)
                                {
                                    if (variant != null && variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.CustomMesh)
                                    {
                                        TrackMesh(variant.mesh, alive);
                                        TrackMesh(variant.farMesh, alive);
                                    }
                                }
                            }
                        }
                    }
                }

                List<Mesh> dead = new();
                foreach (Mesh mesh in dirtyCounts.Keys)
                {
                    if (!alive.Contains(mesh))
                    {
                        dead.Add(mesh);
                    }
                }

                foreach (Mesh mesh in dead)
                {
                    _ = dirtyCounts.Remove(mesh);
                }
            }

            foreach (DPT_ScatterRenderer renderer in renderers)
            {
                if (renderer != null)
                {
                    renderer.Tick();
                }
            }
            foreach (DPT_ScatterRenderer renderer in renderers)
            {
                if (renderer != null && renderer.editorPreview && !renderer.EditorPreviewHidden && renderer.animateEditorPreview && renderer.isActiveAndEnabled && renderer.InstanceCount > 0)
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    SceneView.RepaintAll();
                    break;
                }
            }
        }

#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.update -= Update;
            EditorApplication.hierarchyChanged -= Invalidate;
            Undo.undoRedoPerformed -= HandleUndoRedo;
            DPT_ScatterRenderer.PreviewChanged -= SceneView.RepaintAll;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
        }
#endif
    }

    [CustomEditor(typeof(DPT_ScatterRenderer))]
    [CanEditMultipleObjects]
    internal sealed partial class DPT_ScatterRendererEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                DPT_Localization.T("This component is managed automatically by Vertex 3D Terrain. Add meshes and density rules from a TerrainAtlas biome's 3D Scatter section, and use Scatter Settings in the main tool for global controls."),
                MessageType.Info);

            _ = DrawDefaultInspector();

            if (targets.Length == 1)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)target;
                EditorGUILayout.HelpBox(
                    DPT_Localization.T($"{renderer.TileCount} terrain sources, {renderer.InstanceCount:N0} scatter instances. {renderer.Status}"),
                    MessageType.None);
            }
            else
            {
                long sourceCount = 0, instanceCount = 0;
                foreach (var selected in targets)
                {
                    DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                    sourceCount += renderer.TileCount;
                    instanceCount += renderer.InstanceCount;
                }
                EditorGUILayout.HelpBox(
                    DPT_Localization.T($"{targets.Length} selected scatter renderers, {sourceCount} terrain sources, {instanceCount:N0} scatter instances."),
                    MessageType.None);
            }

            DrawRenderingBreakdown();

            if (GUILayout.Button(DPT_Localization.T("Rebuild Scatter")))
            {
                foreach (var selected in targets)
                {
                    DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                    renderer.Rebuild();
                }

                SceneView.RepaintAll();
            }
        }
    }
}
