using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_EditorCompat
    {
        public static T[] FindSceneObjects<T>(FindObjectsInactive inactive = FindObjectsInactive.Exclude) where T : UnityEngine.Object
        {
#if UNITY_6000_5_OR_NEWER
            return Object.FindObjectsByType<T>(inactive);
#else
            return Object.FindObjectsByType<T>(inactive, FindObjectsSortMode.None);
#endif
        }
    }
}