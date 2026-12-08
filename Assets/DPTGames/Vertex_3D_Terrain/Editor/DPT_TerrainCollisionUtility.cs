using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_TerrainCollisionUtility
    {
        internal static void EnablePreBake(Mesh mesh, bool convex = false)
        {
#if UNITY_6000_6_OR_NEWER
            if (mesh == null || mesh.HasPreBakeCollisionMesh(convex)) return;
            mesh.SetPreBakeCollisionMesh(convex, true);
            EditorUtility.SetDirty(mesh);
#else
            if (mesh != null && !PlayerSettings.bakeCollisionMeshes)
            {
                PlayerSettings.bakeCollisionMeshes = true;
            }
#endif
        }
    }
}
