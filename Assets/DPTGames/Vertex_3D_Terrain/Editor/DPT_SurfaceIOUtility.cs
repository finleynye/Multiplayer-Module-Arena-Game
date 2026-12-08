using System.IO;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceIOUtility
    {
        public static void EnsureDirectoryExists(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder))
            {
                return;
            }
            assetFolder = assetFolder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(assetFolder) || Directory.Exists(assetFolder))
            {
                return;
            }

            string[] parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next) && !Directory.Exists(next))
                {
                    _ = AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        public static Mesh SaveMeshAsset(Mesh mesh, string folderPath, string assetName, bool overwrite = true)
        {
            if (mesh == null)
            {
                return null;
            }

            EnsureDirectoryExists(folderPath);
            string fullPath = $"{folderPath}/{assetName}.asset";
            if (!overwrite) fullPath = AssetDatabase.GenerateUniqueAssetPath(fullPath);
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(fullPath);
            if (existing != null && overwrite)
            {
                DPT_SurfaceMeshProcessor.SafeOverwriteMesh(mesh, existing);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folderPath);
                DPT_TileSeamLedger.FlushLedgerAssetToDisk(folderPath);
                return existing;
            }

            Mesh copy = UnityEngine.Object.Instantiate(mesh);
            try
            {
                copy.name = assetName;
                AssetDatabase.CreateAsset(copy, fullPath);
                AssetDatabase.SaveAssets();
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folderPath);
                DPT_TileSeamLedger.FlushLedgerAssetToDisk(folderPath);
                return copy;
            }
            finally
            {
                if (copy != null && !EditorUtility.IsPersistent(copy))
                    UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        public static GameObject SaveAsNewPrefab(GameObject instance, string folderPath, string prefabName)
        {
            if (instance == null)
            {
                return null;
            }

            EnsureDirectoryExists(folderPath);
            string fullPath = $"{folderPath}/{prefabName}.prefab";

            GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(instance, fullPath, InteractionMode.UserAction);
            AssetDatabase.SaveAssets();
            return prefab;
        }
    }
}
