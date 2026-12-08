using UnityEditor;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_EditorStaticLifecycle
    {
        [InitializeOnLoadMethod]
        private static void Register()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Reset;
            AssemblyReloadEvents.beforeAssemblyReload += Reset;
            EditorApplication.quitting -= Reset;
            EditorApplication.quitting += Reset;
        }

        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.ExitingPlayMode)
                Reset();
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
#endif
        private static void Reset()
        {
            DPT_GroundBrushUtility.FinishActiveInteraction();
            DPT_GroundBrushUtility.UpdateWorklight(UnityEngine.Vector3.zero, UnityEngine.Vector3.up, false);
            DPT_GroundBrushUtility.CleanupMaterials();
            DPT_FaceMaskTool.CleanupMaterials();
            DPT_BrushMeshCache.EndStroke();
            DPT_MeshQueryCache.CompletePendingBuilds();
            DPT_BrushMeshCache.Invalidate();
            DPT_EditingMaskUtility.ResetTransientState();
            DPT_SurfaceTunnelUtility.ResetTransientState();
            DPT_ResponsiveGUI.ResetTransientState();
            DPT_TerrainHotkeys.CancelRecording();
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Reset;
            EditorApplication.quitting -= Reset;
        }
#endif
    }
}
