using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DPT.Vertex3DTerrain.Editor
{
    [Serializable]
    public class SeamNode
    {
        public Vector3 localPosA;
        public Vector3 localPosB;
        public float arcLength;
        public List<int> vertIndicesA = new();
        public List<int> vertIndicesB = new();

        public SeamNode Clone()
        {
            return new SeamNode
            {
                localPosA = localPosA,
                localPosB = localPosB,
                arcLength = arcLength,
                vertIndicesA = new List<int>(vertIndicesA),
                vertIndicesB = new List<int>(vertIndicesB)
            };
        }
    }

    [Serializable]
    public class TileSeam
    {
        public string tileAName;
        public string tileBName;
        public bool isXSeam;
        public float seamCoordinateWorld;

        public List<SeamNode> nodes = new();
        public List<SeamNode> featureNodes = new();

        [NonSerialized] public GameObject tileAGo;
        [NonSerialized] public GameObject tileBGo;

        public void EnsureGameObjectsLinked(List<DPT_GroundBrushUtility.TerrainTileContext> searchTiles = null)
        {
            nodes ??= new();
            featureNodes ??= new();

            static GameObject Resolve(string name, List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
            {
                if (string.IsNullOrEmpty(name))
                {
                    return null;
                }

                GameObject go = GameObject.Find(name);
                if (go == null && tiles != null)
                {
                    DPT_GroundBrushUtility.TerrainTileContext found = tiles.Find(t => t.gameObject != null && t.gameObject.name == name);
                    if (found.gameObject != null)
                    {
                        go = found.gameObject;
                    }
                }
                return go;
            }
            if (tileAGo == null || tileAGo.name != tileAName)
            {
                tileAGo = Resolve(tileAName, searchTiles);
            }

            if (tileBGo == null || tileBGo.name != tileBName)
            {
                tileBGo = Resolve(tileBName, searchTiles);
            }
        }
    }
    internal sealed class DPT_EdgeKeyComparer : IEqualityComparer<long>
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static readonly DPT_EdgeKeyComparer Instance = new();
        public bool Equals(long a, long b)
        {
            return a == b;
        }

        public int GetHashCode(long key)
        {
            unchecked
            {
                ulong value = (ulong)key;
                value ^= value >> 33;
                value *= 0xff51afd7ed558ccdUL;
                value ^= value >> 33;
                value *= 0xc4ceb9fe1a85ec53UL;
                value ^= value >> 33;
                return (int)value;
            }
        }
    }

    public static partial class DPT_TileSeamLedger
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static readonly Dictionary<string, TileSeam> ActiveSeams = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<string, DPT_SeamLedgerAsset> LedgerAssetsByFolder = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int[] s_RemapGridHead = new int[65536];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int[] s_RemapGridNext = new int[65536];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> s_RemapVertsScratch = new();

        public static long PackEdgeKey(int a, int b)
        {
            return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        }
        public static DPT_SeamLedgerAsset GetOrCreateLedgerAsset(string terrainFolder)
        {
            if (string.IsNullOrEmpty(terrainFolder))
            {
                return null;
            }

            if (LedgerAssetsByFolder.TryGetValue(terrainFolder, out DPT_SeamLedgerAsset cached) && cached != null)
            {
                return cached;
            }

            if (!AssetDatabase.IsValidFolder(terrainFolder))
            {
                _ = LedgerAssetsByFolder.Remove(terrainFolder);
                _ = _knownTerrainFolders.Remove(terrainFolder);
                return null;
            }

            string assetPath = Path.Combine(terrainFolder, "Terrain_SeamLedger.asset").Replace('\\', '/');
            DPT_SeamLedgerAsset asset = AssetDatabase.LoadAssetAtPath<DPT_SeamLedgerAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<DPT_SeamLedgerAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
                AssetDatabase.SaveAssets();
            }

            LedgerAssetsByFolder[terrainFolder] = asset;
            return asset;
        }
        public static void RecordLedgerUndo(string terrainFolder, string actionName)
        {
            DPT_SeamLedgerAsset asset = GetOrCreateLedgerAsset(terrainFolder);
            if (asset == null)
            {
                return;
            }

            Undo.RegisterCompleteObjectUndo(asset, actionName);
        }
        public static void SyncLedgerAssetFromActiveSeams(string terrainFolder)
        {
            if (string.IsNullOrEmpty(terrainFolder))
            {
                return;
            }

            DPT_SeamLedgerAsset asset = GetOrCreateLedgerAsset(terrainFolder);
            if (asset == null)
            {
                return;
            }

            List<TileSeam> folderSeams = new();
            foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
            {
                TileSeam s = kvp.Value;
                if (s == null)
                {
                    continue;
                }

                string fA = s.tileAGo != null ? GetTerrainFolderForTile(s.tileAGo) : null;
                string fB = s.tileBGo != null ? GetTerrainFolderForTile(s.tileBGo) : null;
                if (string.Equals(fA, terrainFolder, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fB, terrainFolder, StringComparison.OrdinalIgnoreCase))
                {
                    folderSeams.Add(s);
                }
            }

            if (folderSeams.Count == 0 && ActiveSeams.Count > 0)
            {
                return;
            }

            asset.seams.Clear();
            asset.seams.AddRange(folderSeams);
            EditorUtility.SetDirty(asset);
        }
        public static void RestoreActiveSeamsFromLedgerAsset(string terrainFolder, List<DPT_GroundBrushUtility.TerrainTileContext> searchTiles, bool clearExisting = true)
        {
            TrackTerrainFolder(terrainFolder);
            if (clearExisting)
            {
                ClearAllSeams();
            }
            DPT_SeamLedgerAsset asset = GetOrCreateLedgerAsset(terrainFolder);
            if (asset == null || asset.seams == null)
            {
                return;
            }

            for (int i = 0; i < asset.seams.Count; i++)
            {
                TileSeam seam = asset.seams[i];
                if (seam == null || string.IsNullOrEmpty(seam.tileAName) || string.IsNullOrEmpty(seam.tileBName))
                {
                    continue;
                }

                string key = GetSeamKey(seam.tileAName, seam.tileBName);
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                seam.EnsureGameObjectsLinked(searchTiles);
                s_SeamsByTileName = null;
                ActiveSeams[key] = seam;
            }
        }
        public static void FlushLedgerAssetToDisk(string terrainFolder)
        {
            if (string.IsNullOrEmpty(terrainFolder))
            {
                return;
            }

            SyncLedgerAssetFromActiveSeams(terrainFolder);
            AssetDatabase.SaveAssets();
        }

        public static string GetSeamKey(string nameA, string nameB)
        {
            return string.IsNullOrEmpty(nameA) || string.IsNullOrEmpty(nameB)
                ? string.Empty
                : nameA.CompareTo(nameB) < 0 ? $"{nameA}___{nameB}" : $"{nameB}___{nameA}";
        }

        public static string GetSeamKey(GameObject a, GameObject b)
        {
            return a == null || b == null ? string.Empty : GetSeamKey(a.name, b.name);
        }

        public static void ClearAllSeams()
        {
            s_SeamsByTileName = null;
            ActiveSeams.Clear();
            DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
        }

        public static void ClearSeamIndicesForTile()
        {
            DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
        }

        public static void ClearSeamsForTile(GameObject tile)
        {
            if (tile == null)
            {
                return;
            }

            string tName = tile.name;
            HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
            string tileFolder = GetTerrainFolderForTile(tile);
            if (!string.IsNullOrEmpty(tileFolder))
            {
                _ = folders.Add(tileFolder);
            }

            foreach (KeyValuePair<string, DPT_SeamLedgerAsset> kvp in LedgerAssetsByFolder)
            {
                if (kvp.Value != null && kvp.Value.seams != null &&
                    kvp.Value.seams.Exists(s => s != null && (s.tileAName == tName || s.tileBName == tName)))
                {
                    _ = folders.Add(kvp.Key);
                }
            }
            foreach (TileSeam seam in ActiveSeams.Values)
            {
                if (seam == null || (seam.tileAName != tName && seam.tileBName != tName))
                {
                    continue;
                }

                GameObject partner = seam.tileAName == tName ? seam.tileBGo : seam.tileAGo;
                string partnerFolder = partner != null ? GetTerrainFolderForTile(partner) : null;
                if (!string.IsNullOrEmpty(partnerFolder))
                {
                    _ = folders.Add(partnerFolder);
                }
            }
            foreach (string folder in folders)
            {
                DPT_UndoUtility.RecordFolderLedgerUndo(folder, "Clear Tile Seams");
            }

            foreach (string folder in folders)
            {
                DPT_SeamLedgerAsset asset = GetOrCreateLedgerAsset(folder);
                if (asset != null && asset.seams != null &&
                    asset.seams.RemoveAll(s => s != null && (s.tileAName == tName || s.tileBName == tName)) > 0)
                {
                    EditorUtility.SetDirty(asset);
                }
            }

            DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
            List<string> keysToRemove = new();
            foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
            {
                if (kvp.Value.tileAName == tName || kvp.Value.tileBName == tName)
                {
                    keysToRemove.Add(kvp.Key);
                }
            }
            for (int i = 0; i < keysToRemove.Count; i++)
            {
                s_SeamsByTileName = null;
                _ = ActiveSeams.Remove(keysToRemove[i]);
            }
        }

        public static void PruneDeadSeamNodes()
        {
            foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
            {
                TileSeam seam = kvp.Value;
                bool bothTilesAlive = seam.tileAGo != null && seam.tileBGo != null;

                if (seam.featureNodes != null)
                {
                    for (int n = seam.featureNodes.Count - 1; n >= 0; n--)
                    {
                        SeamNode node = seam.featureNodes[n];
                        bool hasA = node.vertIndicesA != null && node.vertIndicesA.Count > 0;
                        bool hasB = node.vertIndicesB != null && node.vertIndicesB.Count > 0;

                        if (!hasA && !hasB)
                        {
                            if (bothTilesAlive)
                            {
                                Debug.LogWarning($"[DPT_TileSeamLedger] ABNORMAL NODE PRUNE: TunnelNode #{n} in seam '{seam.tileAName} <-> {seam.tileBName}' was pruned because both tiles lost their vertex indices.\n" +
                                                 $"Both tiles are still active in the scene. posA: {node.localPosA}, posB: {node.localPosB}\n" +
                                                 $"Callstack:\n{new System.Diagnostics.StackTrace(1, true)}");
                            }
                            seam.featureNodes.RemoveAt(n);
                        }
                        else if (!hasA || !hasB)
                        {
                            if (bothTilesAlive)
                            {
                                Debug.LogWarning($"[DPT_TileSeamLedger] ASYMMETRIC TUNNEL NODE: TunnelNode #{n} in seam '{seam.tileAName} <-> {seam.tileBName}' has vertices on only one tile: (hasA={hasA} [{node.vertIndicesA?.Count ?? 0} verts], hasB={hasB} [{node.vertIndicesB?.Count ?? 0} verts]).");
                            }
                        }
                    }
                }

                if (seam.nodes != null)
                {
                    for (int n = seam.nodes.Count - 1; n >= 0; n--)
                    {
                        SeamNode node = seam.nodes[n];
                        bool hasA = node.vertIndicesA != null && node.vertIndicesA.Count > 0;
                        bool hasB = node.vertIndicesB != null && node.vertIndicesB.Count > 0;
                        if (!hasA && !hasB)
                        {
                            seam.nodes.RemoveAt(n);
                        }
                    }
                }
            }
        }

        public static void RegisterSeam(TileSeam seam)
        {
            if (seam == null || string.IsNullOrEmpty(seam.tileAName) || string.IsNullOrEmpty(seam.tileBName))
            {
                return;
            }

            string key = GetSeamKey(seam.tileAName, seam.tileBName);
            s_SeamsByTileName = null;
            ActiveSeams[key] = seam;
        }
        public static void RegisterFeatureConnection(
            GameObject first, GameObject second, IEnumerable<Vector3> worldPositions)
        {
            if (first == null || second == null || first == second || worldPositions == null ||
                !first.TryGetComponent(out MeshFilter firstFilter) || firstFilter.sharedMesh == null ||
                !second.TryGetComponent(out MeshFilter secondFilter) || secondFilter.sharedMesh == null)
            {
                return;
            }

            TileSeam seam = GetSeam(first, second);
            bool isNew = seam == null;
            if (isNew)
            {
                Vector3 a = first.transform.position, b = second.transform.position;
                bool isX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
                seam = new TileSeam
                {
                    tileAName = first.name,
                    tileBName = second.name,
                    tileAGo = first,
                    tileBGo = second,
                    isXSeam = isX,
                    seamCoordinateWorld = isX ? (a.x + b.x) * 0.5f : (a.z + b.z) * 0.5f
                };
            }
            seam.featureNodes ??= new();
            bool firstIsA = seam.tileAGo == first;
            GameObject aTile = firstIsA ? first : second;
            GameObject bTile = firstIsA ? second : first;

            Dictionary<Vector3Int, List<int>> IndexVertices(GameObject tile, Mesh mesh)
            {
                Dictionary<Vector3Int, List<int>> index = new();
                Vector3[] vertices = mesh.vertices;
                HashSet<int> used = new(mesh.triangles);
                foreach (int v in used)
                {
                    Vector3Int key = DPT_ArchFootprintTopology.PositionKey(tile.transform.TransformPoint(vertices[v]));
                    if (!index.TryGetValue(key, out List<int> list))
                    {
                        index[key] = list = new();
                    }

                    list.Add(v);
                }
                return index;
            }

            Mesh meshA = firstIsA ? firstFilter.sharedMesh : secondFilter.sharedMesh;
            Mesh meshB = firstIsA ? secondFilter.sharedMesh : firstFilter.sharedMesh;
            Dictionary<Vector3Int, List<int>> indicesA = IndexVertices(aTile, meshA);
            Dictionary<Vector3Int, List<int>> indicesB = IndexVertices(bTile, meshB);
            Vector3[] verticesA = meshA.vertices, verticesB = meshB.vertices;

            List<int> Match(Vector3 world, GameObject tile, Vector3[] vertices,
                Dictionary<Vector3Int, List<int>> index)
            {
                Vector3Int key = DPT_ArchFootprintTopology.PositionKey(world);
                List<int> result = new();
                for (int x = -1; x <= 1; x++)
                {
                    for (int y = -1; y <= 1; y++)
                    {
                        for (int z = -1; z <= 1; z++)
                        {
                            if (index.TryGetValue(key + new Vector3Int(x, y, z), out List<int> candidates))
                            {
                                foreach (int v in candidates)
                                {
                                    if ((tile.transform.TransformPoint(vertices[v]) - world).sqrMagnitude <= 1e-8f)
                                    {
                                        result.Add(v);
                                    }
                                }
                            }
                        }
                    }
                }

                return result;
            }

            HashSet<Vector3Int> seen = new();
            foreach (Vector3 world in worldPositions)
            {
                if (!seen.Add(DPT_ArchFootprintTopology.PositionKey(world)))
                {
                    continue;
                }

                List<int> a = Match(world, aTile, verticesA, indicesA);
                List<int> b = Match(world, bTile, verticesB, indicesB);
                if (a.Count == 0 || b.Count == 0)
                {
                    continue;
                }

                SeamNode node = seam.featureNodes.Find(n => n != null &&
                    (aTile.transform.TransformPoint(n.localPosA) - world).sqrMagnitude <= 1e-8f);
                if (node == null)
                {
                    node = new SeamNode();
                    seam.featureNodes.Add(node);
                }
                node.localPosA = aTile.transform.InverseTransformPoint(world);
                node.localPosB = bTile.transform.InverseTransformPoint(world);
                node.vertIndicesA = a;
                node.vertIndicesB = b;
            }
            if (isNew && seam.featureNodes.Count > 0)
            {
                RegisterSeam(seam);
            }
        }


        public static TileSeam GetSeam(GameObject a, GameObject b)
        {
            if (a == null || b == null)
            {
                return null;
            }

            string key = GetSeamKey(a, b);
            if (ActiveSeams.TryGetValue(key, out TileSeam seam))
            {
                seam.EnsureGameObjectsLinked();
                return seam;
            }

            return null;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, (int indexCount, int vertexCount, HashSet<int> boundaryVerts)> _boundaryCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<string> _knownTerrainFolders = new();

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, Vector3[]> _seamVertBufferCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<EntityId, Vector3[]> _seamNormBufferCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> _seamScratchList = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool s_IsSceneTransitioning = false;

        private static Vector3[] RentSeamBuffer(EntityId entityId, Dictionary<EntityId, Vector3[]> cache, List<Vector3> scratch)
        {
            if (!cache.TryGetValue(entityId, out Vector3[] buffer) || buffer.Length != scratch.Count)
            {
                buffer = new Vector3[scratch.Count];
                cache[entityId] = buffer;
            }

            scratch.CopyTo(buffer);
            return buffer;
        }

        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterBoundaryCacheInvalidation()
        {
            UnityEditor.EditorApplication.hierarchyChanged -= _boundaryCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged += _boundaryCache.Clear;

            UnityEditor.EditorApplication.hierarchyChanged -= _seamVertBufferCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged += _seamVertBufferCache.Clear;

            UnityEditor.EditorApplication.hierarchyChanged -= _seamNormBufferCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged += _seamNormBufferCache.Clear;

            UnityEditor.EditorApplication.hierarchyChanged -= HandleHierarchyChangedCleanup;
            UnityEditor.EditorApplication.hierarchyChanged += HandleHierarchyChangedCleanup;

            EditorSceneManager.sceneClosing -= HandleSceneClosing;
            EditorSceneManager.sceneClosing += HandleSceneClosing;

            EditorSceneManager.sceneOpened -= HandleSceneOpened;
            EditorSceneManager.sceneOpened += HandleSceneOpened;

            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange change)
        {
            s_SeamQueryDepth = 0;
            s_SeamsByTileName = null;
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                if (ActiveSeams.Count > 0)
                {
                    HashSet<string> activeFolders = new();
                    foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
                    {
                        TileSeam seam = kvp.Value;
                        if (seam == null)
                        {
                            continue;
                        }

                        if (seam.tileAGo != null)
                        {
                            string fA = GetTerrainFolderForTile(seam.tileAGo);
                            if (!string.IsNullOrEmpty(fA))
                            {
                                _ = activeFolders.Add(fA);
                            }
                        }
                        if (seam.tileBGo != null)
                        {
                            string fB = GetTerrainFolderForTile(seam.tileBGo);
                            if (!string.IsNullOrEmpty(fB))
                            {
                                _ = activeFolders.Add(fB);
                            }
                        }
                    }

                    foreach (string folder in activeFolders)
                    {
                        FlushLedgerAssetToDisk(folder);
                    }
                }

                s_SeamsByTileName = null;

                ActiveSeams.Clear();
                _boundaryCache.Clear();
                _seamVertBufferCache.Clear();
                _seamNormBufferCache.Clear();
                DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                s_SeamsByTileName = null;
                ActiveSeams.Clear();
                LedgerAssetsByFolder.Clear();
                _boundaryCache.Clear();
                _seamVertBufferCache.Clear();
                _seamNormBufferCache.Clear();
                DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
                s_IsSceneTransitioning = false;
            }
        }

        private static void HandleSceneClosing(Scene scene, bool removingScene)
        {
            s_IsSceneTransitioning = true;

            if (ActiveSeams.Count > 0)
            {
                HashSet<string> activeFolders = new();
                foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
                {
                    TileSeam seam = kvp.Value;
                    if (seam == null)
                    {
                        continue;
                    }

                    if (seam.tileAGo != null)
                    {
                        string fA = GetTerrainFolderForTile(seam.tileAGo);
                        if (!string.IsNullOrEmpty(fA))
                        {
                            _ = activeFolders.Add(fA);
                        }
                    }
                    if (seam.tileBGo != null)
                    {
                        string fB = GetTerrainFolderForTile(seam.tileBGo);
                        if (!string.IsNullOrEmpty(fB))
                        {
                            _ = activeFolders.Add(fB);
                        }
                    }
                }

                foreach (string folder in activeFolders)
                {
                    SyncLedgerAssetFromActiveSeams(folder);
                }
            }

            s_SeamsByTileName = null;

            ActiveSeams.Clear();
            _boundaryCache.Clear();
            _seamVertBufferCache.Clear();
            _seamNormBufferCache.Clear();
            DPT_SurfaceMeshProcessor.ClearSeamIndicesCache();
        }

        private static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            s_IsSceneTransitioning = false;
        }

        public static void TrackTerrainFolder(string folder)
        {
            if (!string.IsNullOrEmpty(folder))
            {
                _ = _knownTerrainFolders.Add(folder);
            }
        }

        private static void HandleHierarchyChangedCleanup()
        {
            if (s_IsSceneTransitioning || ActiveSeams.Count == 0)
            {
                return;
            }

            List<string> deadKeys = new();
            HashSet<string> foldersToSync = new();

            foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
            {
                TileSeam seam = kvp.Value;
                bool destroyedA = !System.Object.ReferenceEquals(seam.tileAGo, null) && seam.tileAGo == null;
                bool destroyedB = !System.Object.ReferenceEquals(seam.tileBGo, null) && seam.tileBGo == null;
                if (destroyedA || destroyedB)
                {
                    deadKeys.Add(kvp.Key);
                    if (!destroyedA || !destroyedB)
                    {
                        GameObject survivor = destroyedA ? seam.tileBGo : seam.tileAGo;
                        if (survivor != null)
                        {
                            string survivorFolder = GetTerrainFolderForTile(survivor);
                            if (!string.IsNullOrEmpty(survivorFolder))
                            {
                                _ = foldersToSync.Add(survivorFolder);
                            }
                        }
                    }
                    continue;
                }

                GameObject goA = seam.tileAGo != null ? seam.tileAGo : GameObject.Find(seam.tileAName);
                GameObject goB = seam.tileBGo != null ? seam.tileBGo : GameObject.Find(seam.tileBName);

                seam.tileAGo = goA;
                seam.tileBGo = goB;

                if (goA == null || goB == null)
                {
                    deadKeys.Add(kvp.Key);
                    GameObject survivor = goA != null ? goA : goB;
                    if (survivor != null)
                    {
                        string folder = GetTerrainFolderForTile(survivor);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            _ = foldersToSync.Add(folder);
                        }
                    }
                }
            }

            if (deadKeys.Count > 0)
            {
                for (int i = 0; i < deadKeys.Count; i++)
                {
                    s_SeamsByTileName = null;
                    _ = ActiveSeams.Remove(deadKeys[i]);
                }

                foreach (string folder in foldersToSync)
                {
                    SyncLedgerAssetFromActiveSeams(folder);
                }
                if (DPT_Vertex3DTerrainUI.Instance != null)
                {
                    _ = (DPT_Vertex3DTerrainUI.Instance.targetTiles?.RemoveAll(e => e == null || e.tile == null));
                    if (DPT_Vertex3DTerrainUI.Instance.targetObject == null && DPT_Vertex3DTerrainUI.Instance.targetTiles?.Count > 0)
                    {
                        DPT_Vertex3DTerrainUI.Instance.targetObject = DPT_Vertex3DTerrainUI.Instance.targetTiles[0].tile;
                    }
                    DPT_Vertex3DTerrainUI.Instance.Repaint();
                }
            }
        }

        public static HashSet<int> ComputeTopologicalBoundaryVertices(Mesh mesh)
        {
            if (mesh == null)
            {
                return new HashSet<int>();
            }

            int indexCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) : 0;
            int vertexCount = mesh.vertexCount;
            if (indexCount < 3 || vertexCount == 0)
            {
                return new HashSet<int>();
            }

            EntityId entityId = mesh.GetEntityId();
            if (_boundaryCache.TryGetValue(entityId, out (int indexCount, int vertexCount, HashSet<int> boundaryVerts) cached) &&
                cached.indexCount == indexCount &&
                cached.vertexCount == vertexCount)
            {
                return cached.boundaryVerts;
            }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 3)
            {
                return new HashSet<int>();
            }

            Dictionary<Vector3Int, int> posToCanonical = new();
            int[] repIdx = new int[verts.Length];
            const float invWeldTol = 1000f;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                Vector3Int k = new(Mathf.RoundToInt(p.x * invWeldTol), Mathf.RoundToInt(p.y * invWeldTol), Mathf.RoundToInt(p.z * invWeldTol));
                if (!posToCanonical.TryGetValue(k, out int rep))
                {
                    rep = i;
                    posToCanonical[k] = rep;
                }
                repIdx[i] = rep;
            }

            Dictionary<long, int> edgeCounts = new(tris.Length, DPT_EdgeKeyComparer.Instance);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int r0 = repIdx[tris[t]];
                int r1 = repIdx[tris[t + 1]];
                int r2 = repIdx[tris[t + 2]];
                if (r0 == r1 || r1 == r2 || r2 == r0)
                {
                    continue;
                }

                long e0 = PackEdgeKey(r0, r1);
                long e1 = PackEdgeKey(r1, r2);
                long e2 = PackEdgeKey(r2, r0);
                edgeCounts[e0] = edgeCounts.TryGetValue(e0, out int c0) ? c0 + 1 : 1;
                edgeCounts[e1] = edgeCounts.TryGetValue(e1, out int c1) ? c1 + 1 : 1;
                edgeCounts[e2] = edgeCounts.TryGetValue(e2, out int c2) ? c2 + 1 : 1;
            }

            HashSet<int> result = new();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                int r0 = repIdx[i0], r1 = repIdx[i1], r2 = repIdx[i2];
                if (r0 != r1 && edgeCounts.TryGetValue(PackEdgeKey(r0, r1), out int c0) && c0 == 1) { _ = result.Add(i0); _ = result.Add(i1); }
                if (r1 != r2 && edgeCounts.TryGetValue(PackEdgeKey(r1, r2), out int c1) && c1 == 1) { _ = result.Add(i1); _ = result.Add(i2); }
                if (r2 != r0 && edgeCounts.TryGetValue(PackEdgeKey(r2, r0), out int c2) && c2 == 1) { _ = result.Add(i2); _ = result.Add(i0); }
            }

            _boundaryCache[entityId] = (indexCount, vertexCount, result);
            return result;
        }
        public readonly struct VertexBoundaryInfo
        {
            public readonly bool IsBoundary;
            public readonly bool IsFeatureSeam;
            public readonly TileSeam Seam;
            public readonly SeamNode Node;

            public VertexBoundaryInfo(bool isBoundary, bool isTunnelMouth, TileSeam seam, SeamNode node)
            {
                IsBoundary = isBoundary;
                IsFeatureSeam = isTunnelMouth;
                Seam = seam;
                Node = node;
            }

            #if UNITY_6000_7_OR_NEWER
            [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            #endif
            public static readonly VertexBoundaryInfo Interior = new(false, false, null, null);
        }

        public static VertexBoundaryInfo ClassifyVertex(
            int vertIndex,
            HashSet<int> topoBoundarySet,
            (TileSeam seam, SeamNode node)? seamEntry)
        {
            if (seamEntry.HasValue && seamEntry.Value.seam != null)
            {
                TileSeam seam = seamEntry.Value.seam;
                SeamNode node = seamEntry.Value.node;
                bool isTunnel = seam.featureNodes != null && seam.featureNodes.Contains(node);
                return new VertexBoundaryInfo(true, isTunnel, seam, node);
            }

            bool isBoundary = topoBoundarySet != null && topoBoundarySet.Contains(vertIndex);
            return isBoundary ? new VertexBoundaryInfo(true, false, null, null) : VertexBoundaryInfo.Interior;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int s_SeamQueryDepth;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Dictionary<string, List<TileSeam>> s_SeamsByTileName;

        internal sealed class SeamQueryScope : System.IDisposable
        {
            private bool disposed;
            internal SeamQueryScope() { s_SeamQueryDepth++; }
            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                if (--s_SeamQueryDepth == 0)
                {
                    s_SeamsByTileName = null;
                }
            }
        }

        internal static SeamQueryScope BeginSeamQuery()
        {
            return new SeamQueryScope();
        }

        private static void EnsureSeamQueryIndex()
        {
            if (s_SeamsByTileName != null)
            {
                return;
            }

            s_SeamsByTileName = new Dictionary<string, List<TileSeam>>(System.StringComparer.Ordinal);
            foreach (TileSeam seam in ActiveSeams.Values)
            {
                if (seam == null)
                {
                    continue;
                }

                void Add(string name)
                {
                    if (name == null)
                    {
                        return;
                    }

                    if (!s_SeamsByTileName.TryGetValue(name, out List<TileSeam> seams))
                    {
                        s_SeamsByTileName.Add(name, seams = new List<TileSeam>());
                    }

                    seams.Add(seam);
                }
                Add(seam.tileAName);
                if (seam.tileBName != seam.tileAName)
                {
                    Add(seam.tileBName);
                }
            }
        }

        public static List<TileSeam> GetSeamsForTile(GameObject tile)
        {
            List<TileSeam> list = new();
            if (tile == null)
            {
                return list;
            }

            string tName = tile.name;
            if (s_SeamQueryDepth > 0)
            {
                EnsureSeamQueryIndex();
                if (s_SeamsByTileName.TryGetValue(tName, out List<TileSeam> matches))
                {
                    foreach (TileSeam seam in matches)
                    {
                        seam.EnsureGameObjectsLinked();
                        list.Add(seam);
                    }
                }

                return list;
            }

            foreach (KeyValuePair<string, TileSeam> kvp in ActiveSeams)
            {
                TileSeam s = kvp.Value;
                if (s.tileAName == tName || s.tileBName == tName)
                {
                    s.EnsureGameObjectsLinked();
                    list.Add(s);
                }
            }
            return list;
        }
        public static HashSet<int> GetPermanentBoundaryVertexIndices(GameObject tile, Mesh mesh)
        {
            using SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            HashSet<int> protectedVerts = new();
            if (tile == null || mesh == null || mesh.vertexCount == 0)
            {
                return protectedVerts;
            }

            List<TileSeam> seams = GetSeamsForTile(tile);
            HashSet<int> tunnelVerts = new();
            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                if (seam == null)
                {
                    continue;
                }

                bool isTileA = seam.tileAGo != null
                    ? seam.tileAGo == tile
                    : seam.tileAName == tile.name;

                bool isTileB = seam.tileBGo != null
                    ? seam.tileBGo == tile
                    : seam.tileBName == tile.name;

                if (isTileA == isTileB)
                {
                    continue;
                }

                if (seam.featureNodes != null)
                {
                    for (int n = 0; n < seam.featureNodes.Count; n++)
                    {
                        SeamNode node = seam.featureNodes[n];
                        if (node == null)
                        {
                            continue;
                        }

                        List<int> indices = isTileA ? node.vertIndicesA : node.vertIndicesB;
                        if (indices == null)
                        {
                            continue;
                        }

                        for (int i = 0; i < indices.Count; i++)
                        {
                            int vi = indices[i];
                            if (vi >= 0 && vi < mesh.vertexCount)
                            {
                                _ = tunnelVerts.Add(vi);
                            }
                        }
                    }
                }

                if (seam.nodes != null)
                {
                    for (int n = 0; n < seam.nodes.Count; n++)
                    {
                        SeamNode node = seam.nodes[n];
                        if (node == null)
                        {
                            continue;
                        }

                        List<int> indices = isTileA ? node.vertIndicesA : node.vertIndicesB;
                        if (indices == null)
                        {
                            continue;
                        }

                        for (int i = 0; i < indices.Count; i++)
                        {
                            int vi = indices[i];
                            if (vi >= 0 && vi < mesh.vertexCount)
                            {
                                _ = protectedVerts.Add(vi);
                            }
                        }
                    }
                }
            }
            if (DPT_SurfaceTileManager.IsIslandTile(tile) || DPT_SurfaceTileManager.IsPlanetoidTile(tile))
            {
                protectedVerts.ExceptWith(tunnelVerts);
                return protectedVerts;
            }
            (float width, float length, int resolution) =
                DPT_SurfaceTileManager.GetTileNominalDimensions(mesh);
            int edgeResolution = DPT_SurfaceTileManager.GetBoundaryResolution(mesh, resolution);

            Vector3[] verts = mesh.vertices;
            TileEdge[] edges =
            {
                TileEdge.South_NegZ,
                TileEdge.North_PosZ,
                TileEdge.West_NegX,
                TileEdge.East_PosX
            };

            var lookup = new DPT_CanonicalTileTopology.EdgeNodeLookup();
            for (int e = 0; e < edges.Length; e++)
            {
                List<int>[] edgeNodes = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(
                    mesh, verts, edges[e], edgeResolution, width, length, tunnelVerts, lookup);

                if (edgeNodes == null)
                {
                    continue;
                }

                for (int n = 0; n < edgeNodes.Length; n++)
                {
                    List<int> indices = edgeNodes[n];
                    if (indices == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < indices.Count; i++)
                    {
                        int vi = indices[i];
                        if (vi >= 0 && vi < mesh.vertexCount && !tunnelVerts.Contains(vi))
                        {
                            _ = protectedVerts.Add(vi);
                        }
                    }
                }
            }

            protectedVerts.ExceptWith(tunnelVerts);
            return protectedVerts;
        }

        public static List<TileSeam> GetSeamsForTiles(List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            List<TileSeam> result = new();
            if (tiles == null || tiles.Count < 2)
            {
                return result;
            }
            long pairCount = (long)tiles.Count * (tiles.Count - 1) / 2;
            if (pairCount > ActiveSeams.Count)
            {
                Dictionary<string, (int first, int second)> indices = new();
                bool ambiguousNames = false;
                for (int i = 0; i < tiles.Count; i++)
                {
                    GameObject go = tiles[i].gameObject;
                    if (go == null || string.IsNullOrEmpty(go.name))
                    {
                        continue;
                    }

                    string name = go.name;
                    if (name.Contains("___")) { ambiguousNames = true; break; }
                    if (indices.TryGetValue(name, out (int first, int second) existing))
                    {
                        if (existing.second < 0)
                        {
                            indices[name] = (existing.first, i);
                        }
                    }
                    else
                    {
                        indices.Add(name, (i, -1));
                    }
                }
                if (!ambiguousNames)
                {
                    List<(int first, int second, TileSeam seam)> ordered = new();
                    foreach (KeyValuePair<string, TileSeam> entry in ActiveSeams)
                    {
                        int separator = entry.Key.IndexOf("___", System.StringComparison.Ordinal);
                        if (separator < 0)
                        {
                            continue;
                        }

                        string a = entry.Key[..separator];
                        string b = entry.Key[(separator + 3)..];
                        if (!indices.TryGetValue(a, out (int first, int second) ia) || !indices.TryGetValue(b, out (int first, int second) ib))
                        {
                            continue;
                        }

                        if (a != b && a.CompareTo(b) == 0)
                        {
                            ambiguousNames = true;
                            break;
                        }
                        if (GetSeamKey(a, b) != entry.Key)
                        {
                            continue;
                        }

                        int first = System.Math.Min(ia.first, ib.first);
                        int second = a == b ? ia.second : System.Math.Max(ia.first, ib.first);
                        if (second >= 0)
                        {
                            ordered.Add((first, second, entry.Value));
                        }
                    }
                    if (!ambiguousNames)
                    {
                        ordered.Sort((a, b) => a.first != b.first
                            ? a.first.CompareTo(b.first) : a.second.CompareTo(b.second));
                        foreach ((int first, int second, TileSeam seam) in ordered)
                        {
                            seam.EnsureGameObjectsLinked(tiles);
                            result.Add(seam);
                        }
                        return result;
                    }
                }
            }

            HashSet<string> seenKeys = new();
            for (int i = 0; i < tiles.Count; i++)
            {
                for (int j = i + 1; j < tiles.Count; j++)
                {
                    string key = GetSeamKey(tiles[i].gameObject, tiles[j].gameObject);
                    if (string.IsNullOrEmpty(key) || !seenKeys.Add(key))
                    {
                        continue;
                    }

                    if (ActiveSeams.TryGetValue(key, out TileSeam seam))
                    {
                        seam.EnsureGameObjectsLinked(tiles);
                        result.Add(seam);
                    }
                }
            }

            return result;
        }

        public static string GetTerrainFolderForTile(GameObject go)
        {
            if (go == null)
            {
                return null;
            }

            if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (!string.IsNullOrEmpty(assetPath))
                {
                    return Path.GetDirectoryName(assetPath).Replace('\\', '/');
                }
            }
            return null;
        }
        public static void RemapSeamIndicesAfterRebuild(GameObject tile, Mesh mesh)
        {
            using SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            if (tile == null || mesh == null)
            {
                return;
            }

            string tName = tile.name;
            List<TileSeam> seams = GetSeamsForTile(tile);
            if (seams.Count == 0)
            {
                return;
            }

            s_RemapVertsScratch.Clear();
            mesh.GetVertices(s_RemapVertsScratch);
            int vertCount = s_RemapVertsScratch.Count;
            if (vertCount == 0)
            {
                return;
            }

            const int GridHashMask = 65535;
            if (s_RemapGridHead == null || s_RemapGridHead.Length != 65536)
            {
                s_RemapGridHead = new int[65536];
            }
            if (s_RemapGridNext == null || s_RemapGridNext.Length < vertCount)
            {
                s_RemapGridNext = new int[Mathf.Max(vertCount * 2, 65536)];
            }
            System.Array.Fill(s_RemapGridHead, -1);

            const float invCell = 2.0f;
            static int HashCell(int x, int y, int z)
            {
                unchecked
                {
                    int h = (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
                    return h & GridHashMask;
                }
            }

            for (int v = 0; v < vertCount; v++)
            {
                Vector3 p = s_RemapVertsScratch[v];
                int cx = Mathf.FloorToInt(p.x * invCell);
                int cy = Mathf.FloorToInt(p.y * invCell);
                int cz = Mathf.FloorToInt(p.z * invCell);
                int h = HashCell(cx, cy, cz);
                s_RemapGridNext[v] = s_RemapGridHead[h];
                s_RemapGridHead[h] = v;
            }
            const float weldGroupTolSqr = 1e-8f;

            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                bool isTileA = seam.tileAGo != null ? seam.tileAGo == tile : seam.tileAName == tName;
                bool isTileB = seam.tileBGo != null ? seam.tileBGo == tile : seam.tileBName == tName;
                if (!isTileA && !isTileB) continue;

                void RemapNodeList(List<SeamNode> nodes, bool isTunnel)
                {
                    if (nodes == null || nodes.Count == 0)
                    {
                        return;
                    }

                    float maxSearchDistSqr = 0.09f;
                    if (!isTunnel && nodes.Count > 1)
                    {
                        float step = 0f;
                        int sampleCount = 0;
                        for (int k = 0; k < nodes.Count - 1 && k < 5; k++)
                        {
                            Vector3 p0 = isTileA ? nodes[k].localPosA : nodes[k].localPosB;
                            Vector3 p1 = isTileA ? nodes[k + 1].localPosA : nodes[k + 1].localPosB;
                            float d = Vector3.Distance(p0, p1);
                            if (d > 0.001f)
                            {
                                step += d;
                                sampleCount++;
                            }
                        }
                        if (sampleCount > 0)
                        {
                            float avgStep = step / sampleCount;
                            float maxD = Mathf.Clamp(avgStep * 0.45f, 0.05f, 0.45f);
                            maxSearchDistSqr = maxD * maxD;
                        }
                    }

                    for (int n = 0; n < nodes.Count; n++)
                    {
                        SeamNode node = nodes[n];
                        Vector3 targetPos = isTileA ? node.localPosA : node.localPosB;
                        List<int> idxList = isTileA ? node.vertIndicesA : node.vertIndicesB;

                        int targetCx = Mathf.FloorToInt(targetPos.x * invCell);
                        int targetCy = Mathf.FloorToInt(targetPos.y * invCell);
                        int targetCz = Mathf.FloorToInt(targetPos.z * invCell);

                        int bestIdx = -1;
                        float bestSqrDist = float.MaxValue;

                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                for (int dz = -1; dz <= 1; dz++)
                                {
                                    int h = HashCell(targetCx + dx, targetCy + dy, targetCz + dz);
                                    int v = s_RemapGridHead[h];
                                    while (v != -1)
                                    {
                                        float dSqr = (s_RemapVertsScratch[v] - targetPos).sqrMagnitude;
                                        if (dSqr < bestSqrDist && dSqr <= maxSearchDistSqr)
                                        {
                                            bestSqrDist = dSqr;
                                            bestIdx = v;
                                        }
                                        v = s_RemapGridNext[v];
                                    }
                                }
                            }
                        }
                        if (bestIdx >= 0)
                        {
                            idxList.Clear();
                            Vector3 matchedPos = s_RemapVertsScratch[bestIdx];
                            int mCx = Mathf.FloorToInt(matchedPos.x * invCell);
                            int mCy = Mathf.FloorToInt(matchedPos.y * invCell);
                            int mCz = Mathf.FloorToInt(matchedPos.z * invCell);

                            for (int dx = -1; dx <= 1; dx++)
                            {
                                for (int dy = -1; dy <= 1; dy++)
                                {
                                    for (int dz = -1; dz <= 1; dz++)
                                    {
                                        int h = HashCell(mCx + dx, mCy + dy, mCz + dz);
                                        int v = s_RemapGridHead[h];
                                        while (v != -1)
                                        {
                                            if ((s_RemapVertsScratch[v] - matchedPos).sqrMagnitude <= (isTunnel ? 1e-8f : weldGroupTolSqr))
                                            {
                                                if (!idxList.Contains(v))
                                                {
                                                    idxList.Add(v);
                                                }
                                            }
                                            v = s_RemapGridNext[v];
                                        }
                                    }
                                }
                            }

                            if (isTileA)
                            {
                                node.localPosA = matchedPos;
                            }
                            else
                            {
                                node.localPosB = matchedPos;
                            }
                        }
                        else
                        {
                            bool hadValid = false;
                            for (int i = idxList.Count - 1; i >= 0; i--)
                            {
                                if (idxList[i] < 0 || idxList[i] >= vertCount)
                                {
                                    idxList.RemoveAt(i);
                                }
                                else
                                {
                                    hadValid = true;
                                }
                            }

                            if (!hadValid && isTunnel && seam.tileAGo != null && seam.tileBGo != null)
                            {
                                Debug.LogWarning($"[DPT_TileSeamLedger] FEATURE VERTEX REMAP FAILED on tile '{tName}' for node #{n} in seam '{seam.tileAName} <-> {seam.tileBName}'.\n" +
                                                 $"Target Pos: {targetPos}. No vertex was found within tolerance ({Mathf.Sqrt(maxSearchDistSqr):F3}m) during mesh rebuild.\n" +
                                                 $"Callstack:\n{new System.Diagnostics.StackTrace(1, true)}");
                            }
                        }
                    }
                }

                if (seam.nodes != null && seam.nodes.Count > 0)
                {
                    RemapNodeList(seam.nodes, isTunnel: false);
                }
                if (seam.featureNodes != null && seam.featureNodes.Count > 0)
                {
                    RemapNodeList(seam.featureNodes, isTunnel: true);
                }
            }
        }
        public static void ReconstructMissingTunnelNodes(TileSeam seam, bool force = false)
        {
            if (seam == null || seam.tileAGo == null || seam.tileBGo == null)
            {
                return;
            }

            if (!seam.tileAGo.TryGetComponent(out MeshFilter mfA) || mfA.sharedMesh == null ||
                !seam.tileBGo.TryGetComponent(out MeshFilter mfB) || mfB.sharedMesh == null)
            {
                return;
            }

            Mesh meshA = mfA.sharedMesh;
            Mesh meshB = mfB.sharedMesh;

            if (!force && seam.featureNodes != null && seam.featureNodes.Count > 0)
            {
                return;
            }

            Matrix4x4 l2wA = seam.tileAGo.transform.localToWorldMatrix;
            Matrix4x4 l2wB = seam.tileBGo.transform.localToWorldMatrix;
            static Bounds TransformMeshBounds(Mesh m, Matrix4x4 mat)
            {
                Bounds b = m.bounds;
                Vector3 c = mat.MultiplyPoint3x4(b.center);
                Vector3 ext = b.extents;
                Vector3 ax = mat.MultiplyVector(new Vector3(ext.x, 0, 0));
                Vector3 ay = mat.MultiplyVector(new Vector3(0, ext.y, 0));
                Vector3 az = mat.MultiplyVector(new Vector3(0, 0, ext.z));
                Vector3 newExt = new(
                    Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                    Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                    Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z)
                );
                return new Bounds(c, newExt * 2f);
            }

            Bounds worldBoxA = TransformMeshBounds(meshA, l2wA);
            Bounds worldBoxB = TransformMeshBounds(meshB, l2wB);
            worldBoxA.Expand(0.6f);
            worldBoxB.Expand(0.6f);

            if (!worldBoxA.Intersects(worldBoxB))
            {
                return;
            }
            Vector3 minOverlap = Vector3.Max(worldBoxA.min, worldBoxB.min);
            Vector3 maxOverlap = Vector3.Min(worldBoxA.max, worldBoxB.max);

            List<Vector3> vertsA = new();
            List<Vector3> vertsB = new();
            meshA.GetVertices(vertsA);
            meshB.GetVertices(vertsB);
            List<Vector3> normsA = new();
            List<Vector3> normsB = new();
            meshA.GetNormals(normsA);
            meshB.GetNormals(normsB);

            List<int> overlapA = new();
            List<Vector3> overlapWorldA = new();
            for (int i = 0; i < vertsA.Count; i++)
            {
                Vector3 wp = l2wA.MultiplyPoint3x4(vertsA[i]);
                if (wp.x >= minOverlap.x && wp.x <= maxOverlap.x &&
                    wp.y >= minOverlap.y && wp.y <= maxOverlap.y &&
                    wp.z >= minOverlap.z && wp.z <= maxOverlap.z)
                {
                    overlapA.Add(i);
                    overlapWorldA.Add(wp);
                }
            }

            if (overlapA.Count == 0)
            {
                return;
            }

            List<int> overlapB = new();
            List<Vector3> overlapWorldB = new();
            for (int i = 0; i < vertsB.Count; i++)
            {
                Vector3 wp = l2wB.MultiplyPoint3x4(vertsB[i]);
                if (wp.x >= minOverlap.x && wp.x <= maxOverlap.x &&
                    wp.y >= minOverlap.y && wp.y <= maxOverlap.y &&
                    wp.z >= minOverlap.z && wp.z <= maxOverlap.z)
                {
                    overlapB.Add(i);
                    overlapWorldB.Add(wp);
                }
            }

            if (overlapB.Count == 0)
            {
                return;
            }
            HashSet<int> surfaceClaimedA = new();
            HashSet<int> surfaceClaimedB = new();
            if (seam.nodes != null)
            {
                for (int n = 0; n < seam.nodes.Count; n++)
                {
                    if (seam.nodes[n].vertIndicesA != null)
                    {
                        surfaceClaimedA.UnionWith(seam.nodes[n].vertIndicesA);
                    }

                    if (seam.nodes[n].vertIndicesB != null)
                    {
                        surfaceClaimedB.UnionWith(seam.nodes[n].vertIndicesB);
                    }
                }
            }

            HashSet<int> existingClaimedA = new();
            HashSet<int> existingClaimedB = new();
            if (seam.featureNodes != null)
            {
                for (int n = 0; n < seam.featureNodes.Count; n++)
                {
                    if (seam.featureNodes[n].vertIndicesA != null)
                    {
                        existingClaimedA.UnionWith(seam.featureNodes[n].vertIndicesA);
                    }
                    if (seam.featureNodes[n].vertIndicesB != null)
                    {
                        existingClaimedB.UnionWith(seam.featureNodes[n].vertIndicesB);
                    }
                }
            }

            seam.featureNodes ??= new List<SeamNode>();
            if (force)
            {
                seam.featureNodes.Clear();
                existingClaimedA.Clear();
                existingClaimedB.Clear();
            }

            const float pairMatchDistSqr = 0.04f;
            const float weldTolSqr = 0.0025f;

            HashSet<int> usedA = new();
            HashSet<int> usedB = new();
            int addedCount = 0;

            for (int oa = 0; oa < overlapA.Count; oa++)
            {
                int viA = overlapA[oa];
                if (usedA.Contains(viA) || existingClaimedA.Contains(viA))
                {
                    continue;
                }

                Vector3 wPosA = overlapWorldA[oa];
                int bestOB = -1;
                float bestDist = pairMatchDistSqr;
                for (int ob = 0; ob < overlapB.Count; ob++)
                {
                    int viB = overlapB[ob];
                    if (usedB.Contains(viB) || existingClaimedB.Contains(viB))
                    {
                        continue;
                    }

                    float dSqr = (wPosA - overlapWorldB[ob]).sqrMagnitude;
                    if (dSqr < bestDist)
                    {
                        bestDist = dSqr;
                        bestOB = ob;
                    }
                }

                if (bestOB < 0)
                {
                    continue;
                }

                int bestViB = overlapB[bestOB];
                List<int> groupA = new();
                for (int k = 0; k < overlapA.Count; k++)
                {
                    if ((overlapWorldA[k] - wPosA).sqrMagnitude <= weldTolSqr)
                    {
                        groupA.Add(overlapA[k]);
                        _ = usedA.Add(overlapA[k]);
                    }
                }
                List<int> groupB = new();
                Vector3 wPosB = overlapWorldB[bestOB];
                for (int k = 0; k < overlapB.Count; k++)
                {
                    if ((overlapWorldB[k] - wPosB).sqrMagnitude <= weldTolSqr)
                    {
                        groupB.Add(overlapB[k]);
                        _ = usedB.Add(overlapB[k]);
                    }
                }
                bool allSurfaceA = true;
                for (int i = 0; i < groupA.Count; i++)
                {
                    int vi = groupA[i];
                    if (!surfaceClaimedA.Contains(vi))
                    {
                        if (vi < normsA.Count)
                        {
                            Vector3 wNorm = l2wA.MultiplyVector(normsA[vi]).normalized;
                            if (wNorm.y > 0.35f)
                            {
                                continue;
                            }
                        }
                        allSurfaceA = false;
                        break;
                    }
                }

                bool allSurfaceB = true;
                for (int i = 0; i < groupB.Count; i++)
                {
                    int vi = groupB[i];
                    if (!surfaceClaimedB.Contains(vi))
                    {
                        if (vi < normsB.Count)
                        {
                            Vector3 wNorm = l2wB.MultiplyVector(normsB[vi]).normalized;
                            if (wNorm.y > 0.35f)
                            {
                                continue;
                            }
                        }
                        allSurfaceB = false;
                        break;
                    }
                }

                if (allSurfaceA && allSurfaceB && seam.nodes != null && seam.nodes.Count > 0)
                {
                    continue;
                }

                bool alreadyClaimed = false;
                for (int i = 0; i < groupA.Count; i++)
                {
                    if (existingClaimedA.Contains(groupA[i])) { alreadyClaimed = true; break; }
                }
                if (!alreadyClaimed)
                {
                    for (int i = 0; i < groupB.Count; i++)
                    {
                        if (existingClaimedB.Contains(groupB[i])) { alreadyClaimed = true; break; }
                    }
                }
                if (alreadyClaimed)
                {
                    continue;
                }

                SeamNode newNode = new()
                {
                    vertIndicesA = groupA,
                    vertIndicesB = groupB,
                    localPosA = vertsA[viA],
                    localPosB = vertsB[bestViB],
                    arcLength = 0f
                };

                seam.featureNodes.Add(newNode);
                addedCount++;
            }

            if (addedCount > 0)
            {
                Debug.Log($"[DPT_TileSeamLedger] SUCCESS: '{seam.tileAName} <-> {seam.tileBName}' paired {addedCount} tunnel mouth nodes in <10ms!");
            }
        }

        // (Ctrl/Cmd) + (Shift) + (Alt) + F12
        [InitializeOnLoadMethod]
        private static void RegisterTunnelDebugHotkey()
        {
            SceneView.duringSceneGui -= OnSceneGUI_TunnelDebugHotkey;
            SceneView.duringSceneGui += OnSceneGUI_TunnelDebugHotkey;
        }

        private static void OnSceneGUI_TunnelDebugHotkey(SceneView sceneView)
        {
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.F12 &&
                (e.control || e.command) && e.shift && e.alt)
            {
                e.Use();
                DebugHotkeyReconstructTunnelNodes();
            }
        }

        public static void DebugHotkeyReconstructTunnelNodes()
        {
            Debug.Log("[DPT_TileSeamLedger] Triggered: Fast Tunnel Reconstruction pass.");

            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (tiles == null || tiles.Count < 2)
            {
                Debug.LogWarning("[DPT_TileSeamLedger] Not enough active terrain tiles found in the scene to reconstruct seams.");
                return;
            }

            EnsureSeamsForTileSet(tiles);

            int totalTunnelsReconstructed = 0;
            int preservedHealthyTunnels = 0;
            HashSet<string> foldersToFlush = new();

            for (int i = 0; i < tiles.Count; i++)
            {
                for (int j = i + 1; j < tiles.Count; j++)
                {
                    GameObject goA = tiles[i].gameObject;
                    GameObject goB = tiles[j].gameObject;
                    if (goA == null || goB == null)
                    {
                        continue;
                    }
                    (float wA, float lA, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tiles[i].mesh);
                    float maxDist = Mathf.Max(wA, lA) * 1.6f;
                    if ((goA.transform.position - goB.transform.position).sqrMagnitude > maxDist * maxDist)
                    {
                        continue;
                    }

                    string key = GetSeamKey(goA, goB);
                    if (!ActiveSeams.TryGetValue(key, out TileSeam seam) || seam == null)
                    {
                        string folder = GetTerrainFolderForTile(goA) ?? GetTerrainFolderForTile(goB);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            DPT_SeamLedgerAsset ledgerAsset = GetOrCreateLedgerAsset(folder);
                            if (ledgerAsset != null && ledgerAsset.seams != null)
                            {
                                seam = ledgerAsset.seams.Find(s => GetSeamKey(s.tileAName, s.tileBName) == key);
                            }
                        }

                        seam ??= new TileSeam
                        {
                            tileAName = goA.name,
                            tileBName = goB.name,
                            tileAGo = goA,
                            tileBGo = goB,
                            isXSeam = false,
                            seamCoordinateWorld = 0f
                        };
                    }

                    seam.tileAGo = seam.tileAName == goA.name ? goA : goB;
                    seam.tileBGo = seam.tileBName == goA.name ? goA : goB;

                    if (seam.featureNodes != null && seam.featureNodes.Count > 0)
                    {
                        s_SeamsByTileName = null;
                        ActiveSeams[key] = seam;
                        if (seam.tileAGo != null && seam.tileAGo.TryGetComponent(out MeshFilter mfA) && mfA.sharedMesh != null)
                        {
                            RemapSeamIndicesAfterRebuild(seam.tileAGo, mfA.sharedMesh);
                        }
                        if (seam.tileBGo != null && seam.tileBGo.TryGetComponent(out MeshFilter mfB) && mfB.sharedMesh != null)
                        {
                            RemapSeamIndicesAfterRebuild(seam.tileBGo, mfB.sharedMesh);
                        }
                        preservedHealthyTunnels += seam.featureNodes.Count;

                        string folder = GetTerrainFolderForTile(goA) ?? GetTerrainFolderForTile(goB);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            _ = foldersToFlush.Add(folder);
                        }
                        continue;
                    }

                    int countBefore = seam.featureNodes?.Count ?? 0;
                    ReconstructMissingTunnelNodes(seam, force: false);
                    int countAfter = seam.featureNodes?.Count ?? 0;
                    int newlyAdded = countAfter - countBefore;

                    if (newlyAdded > 0)
                    {
                        s_SeamsByTileName = null;
                        ActiveSeams[key] = seam;
                        totalTunnelsReconstructed += newlyAdded;

                        string folder = GetTerrainFolderForTile(goA) ?? GetTerrainFolderForTile(goB);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            _ = foldersToFlush.Add(folder);
                        }
                    }
                }
            }

            foreach (string folder in foldersToFlush)
            {
                FlushLedgerAssetToDisk(folder);
            }

            Debug.Log($"[DPT_TileSeamLedger] Tunnel pass complete: preserved {preservedHealthyTunnels} healthy tunnel nodes, reconstructed {totalTunnelsReconstructed} missing nodes.");

            SynchronizeSeams(tiles, isSmooth: true, updateColliders: false, uploadMeshData: true);
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(tiles, isSmoothShaded: true, recordUndo: false);
        }
        public static void SynchronizeSeams(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            bool isSmooth,
            Vector3? filterCenter = null,
            float filterRadius = 0f,
            bool updateColliders = false,
            bool uploadMeshData = true,
            bool joinSurfaceJunctionNormals = false)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            List<TileSeam> seams = GetSeamsForTiles(tiles);
            if (seams.Count == 0)
            {
                EnsureSeamsForTileSet(tiles);
                seams = GetSeamsForTiles(tiles);
            }
            if (seams.Count == 0)
            {
                return;
            }

            bool useFilter = filterCenter.HasValue && filterRadius > 0f;
            Vector3 fc = useFilter ? filterCenter.Value : Vector3.zero;
            float filterSqrRad = (filterRadius + 1.5f) * (filterRadius + 1.5f);
            static (Vector3[] verts, Vector3[] norms) GetTileSeamMeshData(Mesh m, bool smooth)
            {
                EntityId entityId = m.GetEntityId();

                m.GetVertices(_seamScratchList);
                Vector3[] verts = RentSeamBuffer(entityId, _seamVertBufferCache, _seamScratchList);

                Vector3[] norms = null;
                if (smooth)
                {
                    m.GetNormals(_seamScratchList);
                    if (_seamScratchList.Count == verts.Length)
                    {
                        norms = RentSeamBuffer(entityId, _seamNormBufferCache, _seamScratchList);
                    }
                }
                return (verts, norms);
            }

            Dictionary<GameObject, Vector3[]> tileVerts = new();
            Dictionary<GameObject, Vector3[]> tileNorms = new();
            Dictionary<GameObject, Matrix4x4> tileL2W = new();
            Dictionary<GameObject, Matrix4x4> tileW2L = new();

            for (int i = 0; i < tiles.Count; i++)
            {
                GameObject go = tiles[i].gameObject;
                Mesh m = tiles[i].mesh;
                if (go == null || m == null)
                {
                    continue;
                }

                if (useFilter && m.bounds.SqrDistance(go.transform.InverseTransformPoint(fc)) > filterSqrRad)
                {
                    continue;
                }

                (Vector3[] verts, Vector3[] norms) = GetTileSeamMeshData(m, isSmooth);
                tileVerts[go] = verts;
                tileNorms[go] = norms;
                tileL2W[go] = go.transform.localToWorldMatrix;
                tileW2L[go] = go.transform.worldToLocalMatrix;
            }

            if (tileVerts.Count < 2)
            {
                return;
            }

            HashSet<GameObject> modifiedTiles = new();

            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                GameObject goA = seam.tileAGo;
                GameObject goB = seam.tileBGo;

                if (goA == null || goB == null)
                {
                    continue;
                }

                if (DPT_SurfaceTileManager.IsPlanetoidTile(goA) != DPT_SurfaceTileManager.IsPlanetoidTile(goB))
                {
                    continue;
                }

                if (!tileVerts.TryGetValue(goA, out Vector3[] vertsA) || !tileVerts.TryGetValue(goB, out Vector3[] vertsB))
                {
                    continue;
                }

                Vector3[] normsA = tileNorms[goA];
                Vector3[] normsB = tileNorms[goB];
                Matrix4x4 l2wA = tileL2W[goA];
                Matrix4x4 w2lA = tileW2L[goA];
                Matrix4x4 l2wB = tileL2W[goB];
                Matrix4x4 w2lB = tileW2L[goB];

                for (int n = 0; n < seam.nodes.Count; n++)
                {
                    SeamNode node = seam.nodes[n];
                    bool hasA = node.vertIndicesA != null && node.vertIndicesA.Count > 0 && node.vertIndicesA[0] < vertsA.Length;
                    bool hasB = node.vertIndicesB != null && node.vertIndicesB.Count > 0 && node.vertIndicesB[0] < vertsB.Length;

                    if (!hasA && !hasB)
                    {
                        continue;
                    }

                    if (hasA && hasB)
                    {
                        int idxA0 = node.vertIndicesA[0];
                        int idxB0 = node.vertIndicesB[0];

                        Vector3 wPosA = l2wA.MultiplyPoint3x4(vertsA[idxA0]);
                        Vector3 wPosB = l2wB.MultiplyPoint3x4(vertsB[idxB0]);

                        if ((wPosA - wPosB).sqrMagnitude > 4.0f)
                        {
                            continue;
                        }

                        if (useFilter && ((wPosA - fc).sqrMagnitude > filterSqrRad || (wPosB - fc).sqrMagnitude > filterSqrRad))
                        {
                            continue;
                        }

                        Vector3 avgWPos = (wPosA + wPosB) * 0.5f;

                        Vector3 localA = w2lA.MultiplyPoint3x4(avgWPos);
                        Vector3 localB = w2lB.MultiplyPoint3x4(avgWPos);

                        node.localPosA = localA;
                        node.localPosB = localB;

                        for (int i = 0; i < node.vertIndicesA.Count; i++)
                        {
                            int idx = node.vertIndicesA[i];
                            if (idx < vertsA.Length)
                            {
                                vertsA[idx] = localA;
                            }
                        }
                        for (int i = 0; i < node.vertIndicesB.Count; i++)
                        {
                            int idx = node.vertIndicesB[i];
                            if (idx < vertsB.Length)
                            {
                                vertsB[idx] = localB;
                            }
                        }

                        if (isSmooth && normsA != null && normsB != null)
                        {
                            BlendSeamNodeNormals(node, normsA, normsB, l2wA, w2lA, l2wB, w2lB);
                        }

                        _ = modifiedTiles.Add(goA);
                        _ = modifiedTiles.Add(goB);
                    }
                    else
                    {
                        bool isA = hasA;
                        List<int> primIdxList = isA ? node.vertIndicesA : node.vertIndicesB;
                        Vector3[] primVerts = isA ? vertsA : vertsB;
                        Vector3[] otherVerts = isA ? vertsB : vertsA;
                        Vector3[] primNorms = isA ? normsA : normsB;
                        Vector3[] otherNorms = isA ? normsB : normsA;
                        Matrix4x4 primL2W = isA ? l2wA : l2wB;
                        Matrix4x4 primW2L = isA ? w2lA : w2lB;
                        Matrix4x4 otherL2W = isA ? l2wB : l2wA;
                        GameObject primGo = isA ? goA : goB;

                        int prevOther = -1, nextOther = -1;
                        for (int p = n - 1; p >= 0; p--)
                        {
                            List<int> oList = isA ? seam.nodes[p].vertIndicesB : seam.nodes[p].vertIndicesA;
                            if (oList != null && oList.Count > 0 && oList[0] < otherVerts.Length)
                            {
                                prevOther = p;
                                break;
                            }
                        }
                        for (int p = n + 1; p < seam.nodes.Count; p++)
                        {
                            List<int> oList = isA ? seam.nodes[p].vertIndicesB : seam.nodes[p].vertIndicesA;
                            if (oList != null && oList.Count > 0 && oList[0] < otherVerts.Length)
                            {
                                nextOther = p;
                                break;
                            }
                        }

                        if (prevOther >= 0 && nextOther >= 0)
                        {
                            int primIdx0 = primIdxList[0];
                            Vector3 wPosPrim = primL2W.MultiplyPoint3x4(primVerts[primIdx0]);
                            if (useFilter && (wPosPrim - fc).sqrMagnitude > filterSqrRad)
                            {
                                continue;
                            }

                            Vector3 wNormPrim = (primNorms != null && primIdx0 < primNorms.Length) ? primL2W.MultiplyVector(primNorms[primIdx0]).normalized : primGo.transform.up;
                            bool isPlanetoidTile = DPT_SurfaceTileManager.IsPlanetoidTile(primGo);
                            if (!isPlanetoidTile && wNormPrim.y < 0.3f)
                            {
                                continue;
                            }
                            if (isPlanetoidTile && Vector3.Dot(wNormPrim, primGo.transform.up) < 0.2f)
                            {
                                continue;
                            }
                            int o0Idx = isA ? seam.nodes[prevOther].vertIndicesB[0] : seam.nodes[prevOther].vertIndicesA[0];
                            int o1Idx = isA ? seam.nodes[nextOther].vertIndicesB[0] : seam.nodes[nextOther].vertIndicesA[0];
                            Vector3 wOther0 = otherL2W.MultiplyPoint3x4(otherVerts[o0Idx]);
                            Vector3 wOther1 = otherL2W.MultiplyPoint3x4(otherVerts[o1Idx]);

                            Vector3 seamDir = wOther1 - wOther0;
                            float seamLenSq = seamDir.sqrMagnitude;
                            float t = seamLenSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(wPosPrim - wOther0, seamDir) / seamLenSq) : 0.5f;

                            Vector3 interpW = Vector3.Lerp(wOther0, wOther1, t);

                            Vector3 upAxis = isPlanetoidTile ? primGo.transform.up : Vector3.up;
                            float heightDiff = Mathf.Abs(Vector3.Dot(wPosPrim - interpW, upAxis));
                            if (heightDiff > 0.4f)
                            {
                                continue;
                            }

                            Vector3 finalW = (wPosPrim + interpW) * 0.5f;

                            Vector3 localA = w2lA.MultiplyPoint3x4(finalW);
                            Vector3 localB = w2lB.MultiplyPoint3x4(finalW);
                            node.localPosA = localA;
                            node.localPosB = localB;

                            Vector3 localPrim = isA ? localA : localB;
                            for (int i = 0; i < primIdxList.Count; i++)
                            {
                                int idx = primIdxList[i];
                                if (idx < primVerts.Length)
                                {
                                    primVerts[idx] = localPrim;
                                }
                            }

                            if (isSmooth && primNorms != null && otherNorms != null)
                            {
                                Vector3 wNormOther0 = (o0Idx < otherNorms.Length) ? otherL2W.MultiplyVector(otherNorms[o0Idx]).normalized : Vector3.up;
                                Vector3 wNormOther1 = (o1Idx < otherNorms.Length) ? otherL2W.MultiplyVector(otherNorms[o1Idx]).normalized : Vector3.up;
                                Vector3 interpNormOther = Vector3.Lerp(wNormOther0, wNormOther1, t).normalized;

                                Vector3 sumNormPrim = Vector3.zero;
                                for (int i = 0; i < primIdxList.Count; i++)
                                {
                                    int idx = primIdxList[i];
                                    if (idx < primNorms.Length)
                                    {
                                        sumNormPrim += primL2W.MultiplyVector(primNorms[idx]);
                                    }
                                }
                                Vector3 wNormPrimInterp = sumNormPrim.sqrMagnitude > 0.0001f ? sumNormPrim.normalized : Vector3.up;
                                Vector3 avgNorm = (wNormPrimInterp + interpNormOther).normalized;
                                Vector3 localNormPrim = primW2L.MultiplyVector(avgNorm).normalized;

                                for (int i = 0; i < primIdxList.Count; i++)
                                {
                                    int idx = primIdxList[i];
                                    if (idx < primNorms.Length)
                                    {
                                        primNorms[idx] = localNormPrim;
                                    }
                                }
                            }

                            _ = modifiedTiles.Add(primGo);
                        }
                    }
                }
                if (seam.featureNodes != null)
                {
                    for (int n = 0; n < seam.featureNodes.Count; n++)
                    {
                        SeamNode node = seam.featureNodes[n];
                        bool hasA = node.vertIndicesA != null && node.vertIndicesA.Count > 0 && node.vertIndicesA[0] < vertsA.Length;
                        bool hasB = node.vertIndicesB != null && node.vertIndicesB.Count > 0 && node.vertIndicesB[0] < vertsB.Length;

                        if (!hasA && !hasB)
                        {
                            continue;
                        }

                        if (hasA && hasB)
                        {
                            int idxA0 = node.vertIndicesA[0];
                            int idxB0 = node.vertIndicesB[0];

                            Vector3 wPosA = l2wA.MultiplyPoint3x4(vertsA[idxA0]);
                            Vector3 wPosB = l2wB.MultiplyPoint3x4(vertsB[idxB0]);

                            if ((wPosA - wPosB).sqrMagnitude > 4.0f)
                            {
                                continue;
                            }

                            if (useFilter && ((wPosA - fc).sqrMagnitude > filterSqrRad || (wPosB - fc).sqrMagnitude > filterSqrRad))
                            {
                                continue;
                            }

                            Vector3 avgWPos = (wPosA + wPosB) * 0.5f;

                            Vector3 localA = w2lA.MultiplyPoint3x4(avgWPos);
                            Vector3 localB = w2lB.MultiplyPoint3x4(avgWPos);

                            node.localPosA = localA;
                            node.localPosB = localB;

                            for (int i = 0; i < node.vertIndicesA.Count; i++)
                            {
                                int idx = node.vertIndicesA[i];
                                if (idx < vertsA.Length)
                                {
                                    vertsA[idx] = localA;
                                }
                            }
                            for (int i = 0; i < node.vertIndicesB.Count; i++)
                            {
                                int idx = node.vertIndicesB[i];
                                if (idx < vertsB.Length)
                                {
                                    vertsB[idx] = localB;
                                }
                            }

                            if (isSmooth && normsA != null && normsB != null)
                            {
                                BlendSeamNodeNormals(node, normsA, normsB, l2wA, w2lA, l2wB, w2lB);
                            }

                            _ = modifiedTiles.Add(goA);
                            _ = modifiedTiles.Add(goB);
                        }
                        else if (hasA)
                        {
                            int idxA0 = node.vertIndicesA[0];
                            Vector3 wPosA = l2wA.MultiplyPoint3x4(vertsA[idxA0]);
                            if (useFilter && (wPosA - fc).sqrMagnitude > filterSqrRad)
                            {
                                continue;
                            }

                            Vector3 localA = w2lA.MultiplyPoint3x4(wPosA);
                            node.localPosA = localA;
                            node.localPosB = w2lB.MultiplyPoint3x4(wPosA);

                            for (int i = 0; i < node.vertIndicesA.Count; i++)
                            {
                                int idx = node.vertIndicesA[i];
                                if (idx < vertsA.Length)
                                {
                                    vertsA[idx] = localA;
                                }
                            }
                            _ = modifiedTiles.Add(goA);
                        }
                        else if (hasB)
                        {
                            int idxB0 = node.vertIndicesB[0];
                            Vector3 wPosB = l2wB.MultiplyPoint3x4(vertsB[idxB0]);
                            if (useFilter && (wPosB - fc).sqrMagnitude > filterSqrRad)
                            {
                                continue;
                            }

                            Vector3 localB = w2lB.MultiplyPoint3x4(wPosB);
                            node.localPosB = localB;
                            node.localPosA = w2lA.MultiplyPoint3x4(wPosB);

                            for (int i = 0; i < node.vertIndicesB.Count; i++)
                            {
                                int idx = node.vertIndicesB[i];
                                if (idx < vertsB.Length)
                                {
                                    vertsB[idx] = localB;
                                }
                            }
                            _ = modifiedTiles.Add(goB);
                        }
                    }
                }
            }
            if (isSmooth && joinSurfaceJunctionNormals)
            {
                var parents = new Dictionary<(GameObject go, int vertex), (GameObject go, int vertex)>();
                var copies = new Dictionary<(GameObject go, int vertex), List<int>>();
                (GameObject go, int vertex) Root((GameObject go, int vertex) key)
                {
                    if (!parents.TryGetValue(key, out (GameObject go, int vertex) parent))
                    {
                        return parents[key] = key;
                    }

                    if (parent != key)
                    {
                        parents[key] = parent = Root(parent);
                    }

                    return parent;
                }
                foreach (TileSeam seam in seams)
                {
                    if (seam.nodes.Count == 0 || seam.tileAGo == null || seam.tileBGo == null ||
                        !tileNorms.TryGetValue(seam.tileAGo, out Vector3[] a) || a == null ||
                        !tileNorms.TryGetValue(seam.tileBGo, out Vector3[] b) || b == null)
                    {
                        continue;
                    }

                    foreach (int n in new[] { 0, seam.nodes.Count - 1 })
                    {
                        SeamNode node = seam.nodes[n];
                        if (node.vertIndicesA.Count == 0 || node.vertIndicesB.Count == 0)
                        {
                            continue;
                        }

                        int ia = node.vertIndicesA[0], ib = node.vertIndicesB[0];
                        if (ia < 0 || ib < 0 || ia >= a.Length || ib >= b.Length)
                        {
                            continue;
                        }

                        Vector3 point = tileL2W[seam.tileAGo].MultiplyPoint3x4(tileVerts[seam.tileAGo][ia]);
                        Vector3 otherPoint = tileL2W[seam.tileBGo].MultiplyPoint3x4(tileVerts[seam.tileBGo][ib]);
                        if ((point - otherPoint).sqrMagnitude > 4f ||
                            (useFilter && ((point - fc).sqrMagnitude > filterSqrRad || (otherPoint - fc).sqrMagnitude > filterSqrRad)))
                        {
                            continue;
                        }

                        (GameObject tileAGo, int ia) keyA = (seam.tileAGo, ia); (GameObject tileBGo, int ib) keyB = (seam.tileBGo, ib);
                        copies[keyA] = node.vertIndicesA; copies[keyB] = node.vertIndicesB;
                        (GameObject go, int vertex) rootA = Root(keyA); (GameObject go, int vertex) rootB = Root(keyB);
                        if (rootA != rootB)
                        {
                            parents[rootB] = rootA;
                        }
                    }
                }
                var sums = new Dictionary<(GameObject go, int vertex), Vector3>();
                foreach (KeyValuePair<(GameObject go, int vertex), List<int>> entry in copies)
                {
                    (GameObject go, int vertex) root = Root(entry.Key);
                    _ = sums.TryGetValue(root, out Vector3 sum);
                    sums[root] = sum + tileL2W[entry.Key.go].MultiplyVector(tileNorms[entry.Key.go][entry.Key.vertex]).normalized;
                }
                foreach (KeyValuePair<(GameObject go, int vertex), List<int>> entry in copies)
                {
                    Vector3 normal = tileW2L[entry.Key.go].MultiplyVector(sums[Root(entry.Key)].normalized).normalized;
                    foreach (int vertex in entry.Value)
                    {
                        if (vertex >= 0 && vertex < tileNorms[entry.Key.go].Length)
                        {
                            if (Vector3.Dot(tileNorms[entry.Key.go][vertex], normal) > 0f)
                                tileNorms[entry.Key.go][vertex] = normal;
                        }
                    }
                }
            }
            for (int i = 0; i < tiles.Count; i++)
            {
                GameObject go = tiles[i].gameObject;
                Mesh m = tiles[i].mesh;
                if (go == null || m == null || !modifiedTiles.Contains(go))
                {
                    continue;
                }

                m.SetVertices(tileVerts[go]);
                if (isSmooth && tileNorms[go] != null)
                {
                    m.SetNormals(tileNorms[go]);
                }
                var seamIndices = new HashSet<int>();
                foreach (TileSeam seam in seams)
                {
                    bool isA = seam.tileAGo == go, isB = seam.tileBGo == go;
                    if (!isA && !isB)
                    {
                        continue;
                    }

                    void Include(List<SeamNode> nodes)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        foreach (SeamNode node in nodes)
                        {
                            List<int> indices = isA ? node.vertIndicesA : node.vertIndicesB;
                            if (indices != null)
                            {
                                seamIndices.UnionWith(indices);
                            }
                        }
                    }
                    Include(seam.nodes); Include(seam.featureNodes);
                }
                DPT_BrushMeshCache.SeamPositionsChanged(m, tileVerts[go], tileNorms[go], seamIndices);
                if (isSmooth && joinSurfaceJunctionNormals && tileNorms[go] != null)
                {
                    DPT_SurfaceMathUtility.RefreshPlanetoidSeamTangents(m, go.transform, tileNorms[go], seamIndices);
                }

                DPT_GroundBrushUtility.NotifyBrushPositionsChanged(m);
                m.RecalculateBounds();
                if (uploadMeshData)
                {
                    m.UploadMeshData(false);
                }
                EditorUtility.SetDirty(m);

                if (updateColliders && tiles[i].collider != null)
                {
                    tiles[i].collider.sharedMesh = null;
                    tiles[i].collider.sharedMesh = m;
                }
            }
        }

        public static void SynchronizeSeamBiomes(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3? filterCenter = null,
            float filterRadius = 0f)
        {
            SynchronizeSeamBiomes(tiles, filterCenter, filterRadius, null);
        }

        internal static void SynchronizeSeamBiomes(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3? filterCenter,
            float filterRadius,
            System.Action<Mesh> onMeshChanged)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            List<TileSeam> seams = GetSeamsForTiles(tiles);
            if (seams.Count == 0)
            {
                return;
            }
            static Color32[] GetTileColors(Mesh mesh)
            {
                Color32[] cols = mesh.colors32;
                return (cols != null && cols.Length == mesh.vertexCount) ? cols : null;
            }

            Dictionary<GameObject, Color32[]> tileCols = new();
            Dictionary<GameObject, List<Vector4>> tileUV2 = new();
            Dictionary<GameObject, Matrix4x4> tileL2W = new();
            HashSet<GameObject> modifiedTiles = new();

            bool useFilter = filterCenter.HasValue && filterRadius > 0f;
            Vector3 fc = useFilter ? filterCenter.Value : Vector3.zero;
            float filterSqrRad = (filterRadius + 0.5f) * (filterRadius + 0.5f);

            for (int i = 0; i < tiles.Count; i++)
            {
                GameObject go = tiles[i].gameObject;
                Mesh m = tiles[i].mesh;
                if (go == null || m == null)
                {
                    continue;
                }

                if (useFilter && m.bounds.SqrDistance(go.transform.InverseTransformPoint(fc)) > filterSqrRad)
                {
                    continue;
                }
                var seamVertices = new HashSet<int>();
                foreach (TileSeam seam in GetSeamsForTile(go))
                {
                    bool isA = seam.tileAGo == go || seam.tileAName == go.name;
                    void Gather(List<SeamNode> nodes)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        foreach (SeamNode node in nodes)
                        {
                            if (useFilter && (go.transform.TransformPoint(isA ? node.localPosA : node.localPosB) - fc).sqrMagnitude > filterSqrRad)
                            {
                                continue;
                            }

                            List<int> indices = isA ? node.vertIndicesA : node.vertIndicesB;
                            if (indices != null)
                            {
                                foreach (int index in indices)
                                {
                                    _ = seamVertices.Add(index);
                                }
                            }
                        }
                    }
                    Gather(seam.nodes); Gather(seam.featureNodes);
                }
                var faceIndices = m.triangles;
                var seamFaces = new HashSet<int>();
                for (int t = 0; t < faceIndices.Length; t += 3)
                {
                    if (seamVertices.Contains(faceIndices[t]) || seamVertices.Contains(faceIndices[t + 1]) || seamVertices.Contains(faceIndices[t + 2]))
                    {
                        _ = seamFaces.Add(t / 3);
                    }
                }

                if (seamFaces.Count > 0)
                {
                    _ = DPT_SurfaceVertexSharing.PrepareFaces(m, go.transform, seamFaces);
                }

                tileCols[go] = GetTileColors(m);
                List<Vector4> uv2 = new();
                m.GetUVs(2, uv2);
                tileUV2[go] = uv2.Count == m.vertexCount ? uv2 : null;
                tileL2W[go] = go.transform.localToWorldMatrix;
            }

            Dictionary<GameObject, HashSet<int>> modifiedVerts = new();

            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                GameObject goA = seam.tileAGo;
                GameObject goB = seam.tileBGo;
                if (goA == null || goB == null)
                {
                    continue;
                }

                if (!tileCols.TryGetValue(goA, out Color32[] colsA) || !tileCols.TryGetValue(goB, out Color32[] colsB))
                {
                    continue;
                }

                if (!tileUV2.TryGetValue(goA, out List<Vector4> uv2A) || !tileUV2.TryGetValue(goB, out List<Vector4> uv2B))
                {
                    continue;
                }

                if (colsA == null || colsB == null || uv2A == null || uv2B == null)
                {
                    continue;
                }

                Matrix4x4 l2wA = tileL2W[goA];

                void SyncBiomeNodeList(List<SeamNode> nodeList, bool isTunnelNodes = false)
                {
                    if (nodeList == null)
                    {
                        return;
                    }

                    for (int n = 0; n < nodeList.Count; n++)
                    {
                        SeamNode node = nodeList[n];
                        if (node.vertIndicesA.Count == 0 || node.vertIndicesB.Count == 0)
                        {
                            continue;
                        }

                        int idxA0 = node.vertIndicesA[0];
                        int idxB0 = node.vertIndicesB[0];
                        if (idxA0 >= colsA.Length || idxB0 >= colsB.Length)
                        {
                            continue;
                        }

                        if (useFilter)
                        {
                            Vector3 wPos = l2wA.MultiplyPoint3x4(node.localPosA);
                            if ((wPos - fc).sqrMagnitude > filterSqrRad)
                            {
                                continue;
                            }
                        }

                        Color32 cA = colsA[idxA0];
                        Color32 cB = colsB[idxB0];
                        Vector4 uA = uv2A[idxA0];
                        Vector4 uB = uv2B[idxB0];

                        Color32 finalCol = cA;
                        Vector4 finalUv2 = uA;

                        if (isTunnelNodes)
                        {
                            finalCol = cB;
                            finalUv2 = uB;
                        }
                        else
                        {
                            bool isPaintedA = cA.r != 0 || cA.g != 0 || cA.b != 0 || uA.x < 0.99f || uA.w > 0.01f;
                            bool isPaintedB = cB.r != 0 || cB.g != 0 || cB.b != 0 || uB.x < 0.99f || uB.w > 0.01f;

                            if (isPaintedB && !isPaintedA)
                            {
                                finalCol = cB;
                                finalUv2 = uB;
                            }
                            else if (isPaintedA && isPaintedB)
                            {
                                float weightA = Mathf.Max(uA.x, uA.w);
                                float weightB = Mathf.Max(uB.x, uB.w);
                                if (weightB > weightA)
                                {
                                    finalCol = cB;
                                    finalUv2 = uB;
                                }
                            }
                        }

                        bool ApplyBiomeChanges(List<int> vertIndices, Color32[] cols, List<Vector4> uv2, GameObject go)
                        {
                            bool anyChanged = false;
                            for (int i = 0; i < vertIndices.Count; i++)
                            {
                                int idx = vertIndices[i];
                                bool vertChanged = false;
                                if (idx < cols.Length && !cols[idx].Equals(finalCol))
                                {
                                    cols[idx] = finalCol;
                                    vertChanged = true;
                                }
                                if (idx < uv2.Count && !uv2[idx].Equals(finalUv2))
                                {
                                    uv2[idx] = finalUv2;
                                    vertChanged = true;
                                }
                                if (vertChanged)
                                {
                                    anyChanged = true;
                                    if (!modifiedVerts.TryGetValue(go, out HashSet<int> set))
                                    {
                                        set = new();
                                        modifiedVerts[go] = set;
                                    }
                                    _ = set.Add(idx);
                                }
                            }
                            return anyChanged;
                        }

                        if (ApplyBiomeChanges(node.vertIndicesA, colsA, uv2A, goA))
                        {
                            _ = modifiedTiles.Add(goA);
                        }

                        if (ApplyBiomeChanges(node.vertIndicesB, colsB, uv2B, goB))
                        {
                            _ = modifiedTiles.Add(goB);
                        }
                    }
                }

                SyncBiomeNodeList(seam.nodes, false);
                SyncBiomeNodeList(seam.featureNodes, true);
            }
            DPT_BiomeLibrary library = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.groundLibrary : null;
            if (library == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:DPT_BiomeLibrary");
                if (guids.Length > 0)
                {
                    library = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            for (int i = 0; i < tiles.Count; i++)
            {
                GameObject go = tiles[i].gameObject;
                Mesh m = tiles[i].mesh;
                if (go == null || m == null || !modifiedTiles.Contains(go))
                {
                    continue;
                }

                if (library != null && tileCols.TryGetValue(go, out Color32[] c) && c != null && tileUV2.TryGetValue(go, out List<Vector4> u) && u != null)
                {
                    if (modifiedVerts.TryGetValue(go, out HashSet<int> changedSet) && changedSet.Count > 0)
                    {
                        int[] tris = m.triangles;
                        bool isDirect = u.Count > 0 && u[0].y > -90f;
                        if (!isDirect)
                        {
                            List<Color32> colList = new(c);
                            for (int t = 0; t < tris.Length; t += 3)
                            {
                                int t0 = tris[t], t1 = tris[t + 1], t2 = tris[t + 2];
                                if (!changedSet.Contains(t0) && !changedSet.Contains(t1) && !changedSet.Contains(t2))
                                {
                                    continue;
                                }

                                Color32 c0 = colList[t0], c1 = colList[t1], c2 = colList[t2];
                                if (c0.r != c1.r || c0.g != c1.g || c0.b != c1.b || c0.r != c2.r || c0.g != c2.g || c0.b != c2.b)
                                {
                                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(t0, t1, t2, colList, u, library);
                                }
                            }
                            tileCols[go] = colList.ToArray();
                        }
                    }
                }

                if (tileCols.TryGetValue(go, out Color32[] finalC) && finalC != null)
                {
                    m.SetColors(finalC);
                }

                if (tileUV2.TryGetValue(go, out List<Vector4> finalU) && finalU != null)
                {
                    m.SetUVs(2, finalU);
                }

                m.UploadMeshData(false);
                EditorUtility.SetDirty(m);
                onMeshChanged?.Invoke(m);
            }
        }

        private struct TileCandidate
        {
            public int index;
            public DPT_GroundBrushUtility.TerrainTileContext ctx;
            public GameObject gameObject;
            public Transform transform;
            public Vector3 position;
            public Quaternion rotation;
            public Transform parent;
            public float size;
            public bool isPlanetoid;
            public bool isIsland;
        }

        public static void EnsureSeamsForTileSet(List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            int tileCount = tiles.Count;
            TileCandidate[] candidates = new TileCandidate[tileCount];
            float maxTileSize = 0f;
            HashSet<string> distinctFolders = new();

            for (int i = 0; i < tileCount; i++)
            {
                DPT_GroundBrushUtility.TerrainTileContext ctx = tiles[i];
                GameObject go = ctx.gameObject;
                if (go == null)
                {
                    continue;
                }

                Transform tr = ctx.transform != null ? ctx.transform : go.transform;
                (float w, float l, _) = ctx.mesh != null ? DPT_SurfaceTileManager.GetTileNominalDimensions(ctx.mesh) : (30f, 30f, 64);
                float sz = Mathf.Max(w, l);
                if (sz <= 0.001f)
                {
                    sz = 30f;
                }
                if (sz > maxTileSize)
                {
                    maxTileSize = sz;
                }

                string folder = GetTerrainFolderForTile(go);
                if (!string.IsNullOrEmpty(folder))
                {
                    _ = distinctFolders.Add(folder);
                }

                candidates[i] = new TileCandidate
                {
                    index = i,
                    ctx = ctx,
                    gameObject = go,
                    transform = tr,
                    position = tr.position,
                    rotation = tr.rotation,
                    parent = tr.parent,
                    size = sz,
                    isPlanetoid = DPT_SurfaceTileManager.IsPlanetoidTile(go),
                    isIsland = DPT_SurfaceTileManager.IsIslandTile(go)
                };
            }

            if (maxTileSize <= 0.001f)
            {
                maxTileSize = 30f;
            }

            Dictionary<string, TileSeam> savedSeamsByKey = new(StringComparer.Ordinal);
            foreach (string folder in distinctFolders)
            {
                DPT_SeamLedgerAsset ledgerAsset = GetOrCreateLedgerAsset(folder);
                if (ledgerAsset != null && ledgerAsset.seams != null)
                {
                    for (int sIdx = 0; sIdx < ledgerAsset.seams.Count; sIdx++)
                    {
                        TileSeam s = ledgerAsset.seams[sIdx];
                        if (s != null)
                        {
                            string sKey = GetSeamKey(s.tileAName, s.tileBName);
                            savedSeamsByKey[sKey] = s;
                        }
                    }
                }
            }

            float cellSize = maxTileSize * 1.5f;
            float invCellSize = 1f / cellSize;
            Dictionary<Vector3Int, List<int>> grid = new();

            for (int i = 0; i < tileCount; i++)
            {
                if (candidates[i].gameObject == null)
                {
                    continue;
                }

                Vector3 pos = candidates[i].position;
                Vector3Int cell = new(
                    Mathf.FloorToInt(pos.x * invCellSize),
                    Mathf.FloorToInt(pos.y * invCellSize),
                    Mathf.FloorToInt(pos.z * invCellSize));

                if (!grid.TryGetValue(cell, out List<int> list))
                {
                    list = new List<int>();
                    grid[cell] = list;
                }
                list.Add(i);
            }

            foreach (KeyValuePair<Vector3Int, List<int>> cellKvp in grid)
            {
                Vector3Int cell = cellKvp.Key;
                List<int> cellTiles = cellKvp.Value;

                for (int iIdx = 0; iIdx < cellTiles.Count; iIdx++)
                {
                    int i = cellTiles[iIdx];
                    ref TileCandidate candA = ref candidates[i];
                    GameObject goA = candA.gameObject;
                    if (goA == null)
                    {
                        continue;
                    }

                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                Vector3Int nbrCell = new(cell.x + dx, cell.y + dy, cell.z + dz);
                                if (!grid.TryGetValue(nbrCell, out List<int> nbrTiles))
                                {
                                    continue;
                                }

                                for (int jIdx = 0; jIdx < nbrTiles.Count; jIdx++)
                                {
                                    int j = nbrTiles[jIdx];
                                    if (j <= i)
                                    {
                                        continue;
                                    }

                                    ref TileCandidate candB = ref candidates[j];
                                    GameObject goB = candB.gameObject;
                                    if (goB == null)
                                    {
                                        continue;
                                    }
                                    if (candA.isIsland || candB.isIsland)
                                    {
                                        continue;
                                    }

                                    if (candA.isPlanetoid != candB.isPlanetoid)
                                    {
                                        continue;
                                    }
                                    if (candA.isPlanetoid && candB.isPlanetoid)
                                    {
                                        if (candA.parent != null && candB.parent != null && candA.parent != candB.parent)
                                        {
                                            continue;
                                        }
                                    }

                                    float distSq = (candA.position - candB.position).sqrMagnitude;
                                    float maxPairDist = Mathf.Max(candA.size, candB.size) * 1.8f;
                                    if (distSq > maxPairDist * maxPairDist)
                                    {
                                        continue;
                                    }

                                    bool reversed = false;
                                    bool isAdjacent = DPT_CanonicalTileTopology.TryGetAdjacentEdges(
                                        candA.position, candB.position, candA.size, candA.rotation,
                                        out TileEdge edgeA, out TileEdge edgeB);

                                    if (!isAdjacent)
                                    {
                                        isAdjacent = DPT_SurfaceTileManager.TryFindCrossFaceEdgeMatch(
                                            candA.transform, candB.transform, candA.size,
                                            out edgeA, out edgeB, out reversed);
                                    }

                                    string key = GetSeamKey(goA, goB);
                                    if (!ActiveSeams.TryGetValue(key, out TileSeam existingSeam))
                                    {
                                        if (savedSeamsByKey.TryGetValue(key, out TileSeam savedSeam))
                                        {
                                            savedSeam.EnsureGameObjectsLinked(tiles);
                                            s_SeamsByTileName = null;
                                            ActiveSeams[key] = savedSeam;
                                            existingSeam = savedSeam;
                                        }
                                    }

                                    if (existingSeam != null)
                                    {
                                        if (!isAdjacent && !candA.isPlanetoid)
                                        {
                                            existingSeam.nodes.Clear();
                                        }

                                        bool isCandA_TileA = existingSeam.tileAName == candA.gameObject.name;
                                        DPT_GroundBrushUtility.TerrainTileContext ctxA = isCandA_TileA ? candA.ctx : candB.ctx;
                                        DPT_GroundBrushUtility.TerrainTileContext ctxB = isCandA_TileA ? candB.ctx : candA.ctx;
                                        TileEdge eA = isCandA_TileA ? edgeA : edgeB;
                                        TileEdge eB = isCandA_TileA ? edgeB : edgeA;

                                        bool needsRebuild = existingSeam.nodes == null || existingSeam.nodes.Count == 0;

                                        if (!needsRebuild && isAdjacent)
                                        {
                                            (float widthA, float lengthA, int baseResA) = DPT_SurfaceTileManager.GetTileNominalDimensions(ctxA.mesh);
                                            (float widthB, float lengthB, int baseResB) = DPT_SurfaceTileManager.GetTileNominalDimensions(ctxB.mesh);
                                            _ = widthA;
                                            _ = lengthA;
                                            _ = widthB;
                                            _ = lengthB;
                                            int expectedEdgeResolution = Mathf.Max(
                                                DPT_SurfaceTileManager.GetBoundaryResolution(ctxA.mesh, baseResA),
                                                DPT_SurfaceTileManager.GetBoundaryResolution(ctxB.mesh, baseResB));
                                            if (existingSeam.nodes.Count != expectedEdgeResolution + 1 &&
                                                (existingSeam.nodes.Count < expectedEdgeResolution + 1 ||
                                                 !SurfaceNodeIndicesAreCurrent(existingSeam, ctxA.mesh, ctxB.mesh)))
                                            {
                                                needsRebuild = true;
                                            }
                                        }

                                        if (!needsRebuild && isAdjacent && existingSeam.nodes.Count > 1)
                                        {
                                            Vector3 locA = existingSeam.nodes[0].localPosA;
                                            Vector3 locB = existingSeam.nodes[0].localPosB;
                                            Vector3 wA0 = ctxA.transform.TransformPoint(locA);
                                            Vector3 wB0 = ctxB.transform.TransformPoint(locB);
                                            if ((wA0 - wB0).sqrMagnitude > candA.size * 0.3f * (candA.size * 0.3f))
                                            {
                                                needsRebuild = true;
                                            }
                                        }

                                        if (needsRebuild && isAdjacent)
                                        {
                                            _ = BuildAndRegisterCanonicalSeam(ctxA, ctxB, eA, eB, reversed: reversed, existingSeam: existingSeam, checkExisting: false);
                                        }

                                        continue;
                                    }

                                    if (isAdjacent)
                                    {
                                        _ = BuildAndRegisterCanonicalSeam(candA.ctx, candB.ctx, edgeA, edgeB, reversed: reversed, existingSeam: null, checkExisting: false);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            foreach (KeyValuePair<string, TileSeam> kvp in savedSeamsByKey)
            {
                if (!ActiveSeams.ContainsKey(kvp.Key))
                {
                    TileSeam s = kvp.Value;
                    s.EnsureGameObjectsLinked(tiles);
                    if (s.tileAGo != null && s.tileBGo != null)
                    {
                        bool touchesIsland =
                            DPT_SurfaceTileManager.IsIslandTile(s.tileAGo) ||
                            DPT_SurfaceTileManager.IsIslandTile(s.tileBGo);
                        bool hasFeatureConnection = s.featureNodes != null && s.featureNodes.Count > 0;
                        if (touchesIsland && !hasFeatureConnection)
                        {
                            continue;
                        }

                        s_SeamsByTileName = null;

                        ActiveSeams[kvp.Key] = s;
                        if (hasFeatureConnection)
                        {
                            if (s.tileAGo.TryGetComponent(out MeshFilter mfA) && mfA.sharedMesh != null)
                            {
                                RemapSeamIndicesAfterRebuild(s.tileAGo, mfA.sharedMesh);
                            }
                            if (s.tileBGo.TryGetComponent(out MeshFilter mfB) && mfB.sharedMesh != null)
                            {
                                RemapSeamIndicesAfterRebuild(s.tileBGo, mfB.sharedMesh);
                            }
                        }
                    }
                }
            }
        }
        private class BoundaryCluster
        {
            public Vector3 localPos;
            public Vector3 worldPos;
            public float seamParam;
            public List<int> indices = new();
            public bool isSurface;
            public bool isTunnelMouth;
        }

        private static (List<BoundaryCluster> surfaceClusters, List<BoundaryCluster> tunnelClusters) ExtractBoundaryClusters(
            Vector3[] verts,
            Vector3[] normals,
            int[] tris,
            Matrix4x4 l2w,
            bool isXSeam,
            float targetLocal,
            float halfPerp,
            List<SeamNode> existingTunnelNodes = null,
            bool isTileA = true)
        {
            List<BoundaryCluster> surfaceClusters = new();
            List<BoundaryCluster> tunnelClusters = new();

            if (verts == null || verts.Length == 0)
            {
                return (surfaceClusters, tunnelClusters);
            }

            List<BoundaryCluster> allClusters = new();
            Dictionary<long, List<int>> spatialGrid = new(DPT_EdgeKeyComparer.Instance);
            const float cellSize = 0.02f;
            const float invCell = 50f;

            Dictionary<Vector3Int, int> posToCanonical = new();
            int[] repIdx = new int[verts.Length];
            const float invWeldTol = 1000f;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 p = verts[i];
                Vector3Int k = new(Mathf.RoundToInt(p.x * invWeldTol), Mathf.RoundToInt(p.y * invWeldTol), Mathf.RoundToInt(p.z * invWeldTol));
                if (!posToCanonical.TryGetValue(k, out int rep))
                {
                    rep = i;
                    posToCanonical[k] = rep;
                }
                repIdx[i] = rep;
            }
            HashSet<int> openBoundaryVerts = new();
            if (tris != null)
            {
                Dictionary<long, int> edgeCounts = new(tris.Length, DPT_EdgeKeyComparer.Instance);

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int r0 = repIdx[tris[t]];
                    int r1 = repIdx[tris[t + 1]];
                    int r2 = repIdx[tris[t + 2]];
                    if (r0 == r1 || r1 == r2 || r2 == r0)
                    {
                        continue;
                    }

                    long e0 = PackEdgeKey(r0, r1);
                    long e1 = PackEdgeKey(r1, r2);
                    long e2 = PackEdgeKey(r2, r0);
                    edgeCounts[e0] = edgeCounts.TryGetValue(e0, out int c0) ? c0 + 1 : 1;
                    edgeCounts[e1] = edgeCounts.TryGetValue(e1, out int c1) ? c1 + 1 : 1;
                    edgeCounts[e2] = edgeCounts.TryGetValue(e2, out int c2) ? c2 + 1 : 1;
                }

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    int r0 = repIdx[i0], r1 = repIdx[i1], r2 = repIdx[i2];
                    if (r0 != r1 && edgeCounts.TryGetValue(PackEdgeKey(r0, r1), out int c0) && c0 == 1) { _ = openBoundaryVerts.Add(i0); _ = openBoundaryVerts.Add(i1); }
                    if (r1 != r2 && edgeCounts.TryGetValue(PackEdgeKey(r1, r2), out int c1) && c1 == 1) { _ = openBoundaryVerts.Add(i1); _ = openBoundaryVerts.Add(i2); }
                    if (r2 != r0 && edgeCounts.TryGetValue(PackEdgeKey(r2, r0), out int c2) && c2 == 1) { _ = openBoundaryVerts.Add(i2); _ = openBoundaryVerts.Add(i0); }
                }
            }

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 lp = verts[i];

                bool isExistingTunnel = false;
                if (existingTunnelNodes != null && existingTunnelNodes.Count > 0)
                {
                    for (int tn = 0; tn < existingTunnelNodes.Count; tn++)
                    {
                        Vector3 targetOldPos = isTileA ? existingTunnelNodes[tn].localPosA : existingTunnelNodes[tn].localPosB;
                        if ((lp - targetOldPos).sqrMagnitude <= 0.0025f)
                        {
                            isExistingTunnel = true;
                            break;
                        }
                    }
                }
                float distSeam = isXSeam ? Mathf.Abs(lp.x - targetLocal) : Mathf.Abs(lp.z - targetLocal);
                float distPerp = isXSeam ? (halfPerp - Mathf.Abs(lp.z)) : (halfPerp - Mathf.Abs(lp.x));
                bool onMatingSide = distSeam <= 0.10f && (distSeam <= Mathf.Max(0.001f, Mathf.Abs(distPerp)) || Mathf.Abs(distPerp) > 0.05f);
                if (!isExistingTunnel && (!openBoundaryVerts.Contains(i) || !onMatingSide))
                {
                    continue;
                }

                Vector3 wp = l2w.MultiplyPoint3x4(lp);
                float sp = isXSeam ? wp.z : wp.x;

                int cellX = Mathf.RoundToInt(sp * invCell);
                int cellY = Mathf.RoundToInt(wp.y * invCell);

                int foundClusterIdx = -1;
                for (int dx = -1; dx <= 1 && foundClusterIdx == -1; dx++)
                {
                    for (int dy = -1; dy <= 1 && foundClusterIdx == -1; dy++)
                    {
                        long key = ((long)(cellX + dx) << 32) | (uint)(cellY + dy);
                        if (spatialGrid.TryGetValue(key, out List<int> clusterIndices))
                        {
                            for (int k = 0; k < clusterIndices.Count; k++)
                            {
                                BoundaryCluster cand = allClusters[clusterIndices[k]];
                                if (Mathf.Abs(cand.seamParam - sp) <= cellSize && Mathf.Abs(cand.worldPos.y - wp.y) <= cellSize)
                                {
                                    foundClusterIdx = clusterIndices[k];
                                    break;
                                }
                            }
                        }
                    }
                }

                if (foundClusterIdx != -1)
                {
                    allClusters[foundClusterIdx].indices.Add(i);
                    if (isExistingTunnel)
                    {
                        allClusters[foundClusterIdx].isTunnelMouth = true;
                    }
                }
                else
                {
                    int newIdx = allClusters.Count;
                    allClusters.Add(new BoundaryCluster
                    {
                        localPos = lp,
                        worldPos = wp,
                        seamParam = sp,
                        indices = new List<int> { i },
                        isSurface = false,
                        isTunnelMouth = isExistingTunnel
                    });

                    long myKey = ((long)cellX << 32) | (uint)cellY;
                    if (!spatialGrid.TryGetValue(myKey, out List<int> list))
                    {
                        list = new List<int>();
                        spatialGrid[myKey] = list;
                    }
                    list.Add(newIdx);
                }
            }

            if (allClusters.Count == 0)
            {
                return (surfaceClusters, tunnelClusters);
            }

            int[] vertToCluster = new int[verts.Length];
            System.Array.Fill(vertToCluster, -1);
            for (int k = 0; k < allClusters.Count; k++)
            {
                List<int> idxList = allClusters[k].indices;
                for (int vi = 0; vi < idxList.Count; vi++)
                {
                    vertToCluster[idxList[vi]] = k;
                }
            }

            if (tris != null && tris.Length >= 3)
            {
                Dictionary<long, int> directedEdgeCounts = new(DPT_EdgeKeyComparer.Instance);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];

                    int c0 = vertToCluster[i0];
                    int c1 = vertToCluster[i1];
                    int c2 = vertToCluster[i2];

                    if (c0 >= 0 && c1 >= 0 && c0 != c1)
                    {
                        long e = ((long)c0 << 32) | (uint)c1;
                        directedEdgeCounts[e] = directedEdgeCounts.TryGetValue(e, out int cnt) ? cnt + 1 : 1;
                    }
                    if (c1 >= 0 && c2 >= 0 && c1 != c2)
                    {
                        long e = ((long)c1 << 32) | (uint)c2;
                        directedEdgeCounts[e] = directedEdgeCounts.TryGetValue(e, out int cnt) ? cnt + 1 : 1;
                    }
                    if (c2 >= 0 && c0 >= 0 && c2 != c0)
                    {
                        long e = ((long)c2 << 32) | (uint)c0;
                        directedEdgeCounts[e] = directedEdgeCounts.TryGetValue(e, out int cnt) ? cnt + 1 : 1;
                    }
                }

                Dictionary<int, List<int>> boundaryAdj = new();
                void AddBoundaryEdge(int u, int v)
                {
                    if (!boundaryAdj.TryGetValue(u, out List<int> uList)) { uList = new(); boundaryAdj[u] = uList; }
                    if (!boundaryAdj.TryGetValue(v, out List<int> vList)) { vList = new(); boundaryAdj[v] = vList; }
                    if (!uList.Contains(v))
                    {
                        uList.Add(v);
                    }

                    if (!vList.Contains(u))
                    {
                        vList.Add(u);
                    }
                }

                foreach (KeyValuePair<long, int> kvp in directedEdgeCounts)
                {
                    int a = (int)(kvp.Key >> 32);
                    int b = (int)(kvp.Key & 0xFFFFFFFF);
                    long oppKey = ((long)b << 32) | (uint)a;
                    if (!directedEdgeCounts.ContainsKey(oppKey))
                    {
                        AddBoundaryEdge(a, b);
                    }
                }
                int startClusterIdx = 0;
                int endClusterIdx = 0;
                float minParam = allClusters[0].seamParam;
                float maxParam = allClusters[0].seamParam;

                for (int i = 1; i < allClusters.Count; i++)
                {
                    float sp = allClusters[i].seamParam;
                    if (sp < minParam)
                    {
                        minParam = sp;
                        startClusterIdx = i;
                    }
                    if (sp > maxParam)
                    {
                        maxParam = sp;
                        endClusterIdx = i;
                    }
                }
                Queue<int> queue = new();
                Dictionary<int, int> parent = new();
                HashSet<int> visited = new();

                queue.Enqueue(startClusterIdx);
                _ = visited.Add(startClusterIdx);
                bool foundPath = false;

                while (queue.Count > 0)
                {
                    int curr = queue.Dequeue();
                    if (curr == endClusterIdx)
                    {
                        foundPath = true;
                        break;
                    }

                    if (boundaryAdj.TryGetValue(curr, out List<int> nbrs))
                    {
                        for (int n = 0; n < nbrs.Count; n++)
                        {
                            int nxt = nbrs[n];
                            if (!visited.Contains(nxt))
                            {
                                if (allClusters[nxt].isTunnelMouth)
                                {
                                    continue;
                                }

                                int repVi = allClusters[nxt].indices.Count > 0 ? allClusters[nxt].indices[0] : -1;
                                Vector3 repWNorm = (normals != null && repVi >= 0 && repVi < normals.Length)
                                    ? l2w.MultiplyVector(normals[repVi]).normalized : Vector3.up;
                                if (repWNorm.y < 0.2f)
                                {
                                    continue;
                                }

                                _ = visited.Add(nxt);
                                parent[nxt] = curr;
                                queue.Enqueue(nxt);
                            }
                        }
                    }
                }

                if (foundPath)
                {
                    HashSet<int> surfaceClustersSet = new();
                    int curr = endClusterIdx;
                    while (curr != startClusterIdx)
                    {
                        _ = surfaceClustersSet.Add(curr);
                        if (parent.TryGetValue(curr, out int p))
                        {
                            curr = p;
                        }
                        else
                        {
                            break;
                        }
                    }
                    _ = surfaceClustersSet.Add(startClusterIdx);

                    for (int i = 0; i < allClusters.Count; i++)
                    {
                        int repVi = allClusters[i].indices.Count > 0 ? allClusters[i].indices[0] : -1;
                        Vector3 repWNorm = (normals != null && repVi >= 0 && repVi < normals.Length)
                            ? l2w.MultiplyVector(normals[repVi]).normalized : Vector3.up;
                        bool hasOpenBoundaryEdge = boundaryAdj.ContainsKey(i);
                        allClusters[i].isSurface = surfaceClustersSet.Contains(i) && !allClusters[i].isTunnelMouth && repWNorm.y >= 0.2f && hasOpenBoundaryEdge;
                    }
                }
                else
                {
                    HashSet<int> surfaceClustersSet = new();

                    void TraverseSurfaceSegment(int startIdx)
                    {
                        if (startIdx < 0 || startIdx >= allClusters.Count)
                        {
                            return;
                        }

                        if (allClusters[startIdx].isTunnelMouth)
                        {
                            return;
                        }

                        Queue<int> q = new();
                        q.Enqueue(startIdx);
                        _ = surfaceClustersSet.Add(startIdx);

                        while (q.Count > 0)
                        {
                            int curr = q.Dequeue();
                            if (boundaryAdj.TryGetValue(curr, out List<int> nbrs))
                            {
                                for (int n = 0; n < nbrs.Count; n++)
                                {
                                    int nxt = nbrs[n];
                                    if (surfaceClustersSet.Contains(nxt))
                                    {
                                        continue;
                                    }

                                    if (allClusters[nxt].isTunnelMouth)
                                    {
                                        continue;
                                    }

                                    int repVi = allClusters[nxt].indices.Count > 0 ? allClusters[nxt].indices[0] : -1;
                                    if (normals != null && repVi >= 0 && repVi < normals.Length && normals[repVi].y < 0.5f)
                                    {
                                        continue;
                                    }

                                    _ = surfaceClustersSet.Add(nxt);
                                    q.Enqueue(nxt);
                                }
                            }
                        }
                    }

                    TraverseSurfaceSegment(startClusterIdx);
                    TraverseSurfaceSegment(endClusterIdx);

                    for (int i = 0; i < allClusters.Count; i++)
                    {
                        int repVi = allClusters[i].indices.Count > 0 ? allClusters[i].indices[0] : -1;
                        Vector3 repWNorm = (normals != null && repVi >= 0 && repVi < normals.Length)
                            ? l2w.MultiplyVector(normals[repVi]).normalized : Vector3.up;
                        bool hasOpenBoundaryEdge = boundaryAdj.ContainsKey(i);
                        allClusters[i].isSurface = surfaceClustersSet.Contains(i) && !allClusters[i].isTunnelMouth && repWNorm.y >= 0.2f && hasOpenBoundaryEdge;
                    }
                }
            }
            else
            {
                for (int i = 0; i < allClusters.Count; i++)
                {
                    int repVi = allClusters[i].indices.Count > 0 ? allClusters[i].indices[0] : -1;
                    Vector3 repWNorm = (normals != null && repVi >= 0 && repVi < normals.Length)
                        ? l2w.MultiplyVector(normals[repVi]).normalized : Vector3.up;
                    allClusters[i].isSurface = !allClusters[i].isTunnelMouth && repWNorm.y >= 0.2f;
                }
            }

            for (int i = 0; i < allClusters.Count; i++)
            {
                if (allClusters[i].isSurface)
                {
                    surfaceClusters.Add(allClusters[i]);
                }
                else if (allClusters[i].isTunnelMouth)
                {
                    tunnelClusters.Add(allClusters[i]);
                }
            }

            return (surfaceClusters, tunnelClusters);
        }

        public static TileSeam BuildAndRegisterCanonicalSeam(
            DPT_GroundBrushUtility.TerrainTileContext tileA,
            DPT_GroundBrushUtility.TerrainTileContext tileB,
            TileEdge edgeA,
            TileEdge edgeB,
            bool reversed = false,
            TileSeam existingSeam = null,
            bool checkExisting = true)
        {
            if (tileA.mesh == null || tileB.mesh == null)
            {
                return null;
            }

            Vector3 posA = tileA.transform.position;
            Vector3 posB = tileB.transform.position;
            bool isX = edgeA is TileEdge.East_PosX or TileEdge.West_NegX;
            float seamCoord = isX ? (posA.x + posB.x) * 0.5f : (posA.z + posB.z) * 0.5f;

            TileSeam seam = new()
            {
                tileAName = tileA.gameObject.name,
                tileBName = tileB.gameObject.name,
                tileAGo = tileA.gameObject,
                tileBGo = tileB.gameObject,
                isXSeam = isX,
                seamCoordinateWorld = seamCoord
            };

            (float wA, float lA, int resA) = DPT_SurfaceTileManager.GetTileNominalDimensions(tileA.mesh);
            (float wB, float lB, int resB) = DPT_SurfaceTileManager.GetTileNominalDimensions(tileB.mesh);
            int edgeResA = DPT_SurfaceTileManager.GetBoundaryResolution(tileA.mesh, resA);
            int edgeResB = DPT_SurfaceTileManager.GetBoundaryResolution(tileB.mesh, resB);
            int res = Mathf.Max(edgeResA, edgeResB);

            Vector3[] vertsA = tileA.mesh.vertices;
            Vector3[] vertsB = tileB.mesh.vertices;

            string seamKey = GetSeamKey(tileA.gameObject, tileB.gameObject);
            if (checkExisting && existingSeam == null && !ActiveSeams.TryGetValue(seamKey, out existingSeam))
            {
                string folder = GetTerrainFolderForTile(tileA.gameObject) ?? GetTerrainFolderForTile(tileB.gameObject);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_SeamLedgerAsset ledgerAsset = GetOrCreateLedgerAsset(folder);
                    if (ledgerAsset != null && ledgerAsset.seams != null)
                    {
                        existingSeam = ledgerAsset.seams.Find(s => GetSeamKey(s.tileAName, s.tileBName) == seamKey);
                    }
                }
            }

            HashSet<int> excludedA = null;
            HashSet<int> excludedB = null;

            if (existingSeam != null && existingSeam.featureNodes != null && existingSeam.featureNodes.Count > 0)
            {
                bool swapTunnelRoles = existingSeam.tileAName == tileB.gameObject.name;
                seam.featureNodes = new List<SeamNode>(existingSeam.featureNodes.Count);
                for (int t = 0; t < existingSeam.featureNodes.Count; t++)
                {
                    SeamNode src = existingSeam.featureNodes[t];
                    seam.featureNodes.Add(new SeamNode
                    {
                        localPosA = swapTunnelRoles ? src.localPosB : src.localPosA,
                        localPosB = swapTunnelRoles ? src.localPosA : src.localPosB,
                        vertIndicesA = new List<int>(swapTunnelRoles ? src.vertIndicesB : src.vertIndicesA),
                        vertIndicesB = new List<int>(swapTunnelRoles ? src.vertIndicesA : src.vertIndicesB),
                        arcLength = src.arcLength
                    });
                }

                excludedA = new HashSet<int>();
                excludedB = new HashSet<int>();

                for (int t = 0; t < seam.featureNodes.Count; t++)
                {
                    SeamNode tn = seam.featureNodes[t];
                    if (tn.vertIndicesA != null)
                    {
                        for (int i = 0; i < tn.vertIndicesA.Count; i++)
                        {
                            _ = excludedA.Add(tn.vertIndicesA[i]);
                        }
                    }
                    if (tn.vertIndicesB != null)
                    {
                        for (int i = 0; i < tn.vertIndicesB.Count; i++)
                        {
                            _ = excludedB.Add(tn.vertIndicesB[i]);
                        }
                    }
                }
            }

            List<int>[] edgeNodesA = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(tileA.mesh, vertsA, edgeA, res, wA, lA, excludedA);
            List<int>[] edgeNodesB = DPT_CanonicalTileTopology.GetCompleteEdgeNodeVertexIndices(tileB.mesh, vertsB, edgeB, res, wB, lB, excludedB);
            if (edgeNodesA == null || edgeNodesB == null || edgeNodesA.Length < 2 || edgeNodesA.Length != edgeNodesB.Length)
            {
                return null;
            }

            res = edgeNodesA.Length - 1;

            static Vector3 GetNominalEdgePosition(TileEdge edge, float u, float width, float length)
            {
                float halfW = width * 0.5f;
                float halfL = length * 0.5f;
                return edge switch
                {
                    TileEdge.South_NegZ => new Vector3(-halfW + (u * width), 0f, -halfL),
                    TileEdge.North_PosZ => new Vector3(-halfW + (u * width), 0f, halfL),
                    TileEdge.West_NegX => new Vector3(-halfW, 0f, -halfL + (u * length)),
                    TileEdge.East_PosX => new Vector3(halfW, 0f, -halfL + (u * length)),
                    _ => Vector3.zero,
                };
            }

            for (int k = 0; k <= res; k++)
            {
                int kB = reversed ? (res - k) : k;
                List<int> idxA = (edgeNodesA != null && k < edgeNodesA.Length) ? edgeNodesA[k] : new List<int>();
                List<int> idxB = (edgeNodesB != null && kB < edgeNodesB.Length) ? edgeNodesB[kB] : new List<int>();

                float u = (float)k / res;
                Vector3 defPosA = GetNominalEdgePosition(edgeA, u, wA, lA);
                Vector3 defPosB = GetNominalEdgePosition(edgeB, u, wB, lB);

                Vector3 posNodeA = (idxA.Count > 0 && idxA[0] < vertsA.Length) ? vertsA[idxA[0]] : defPosA;
                Vector3 posNodeB = (idxB.Count > 0 && idxB[0] < vertsB.Length) ? vertsB[idxB[0]] : defPosB;

                SeamNode node = new()
                {
                    vertIndicesA = idxA,
                    vertIndicesB = idxB,
                    localPosA = posNodeA,
                    localPosB = posNodeB,
                    arcLength = u
                };
                seam.nodes.Add(node);
            }

            s_SeamsByTileName = null;

            ActiveSeams[seamKey] = seam;
            return seam;
        }

        private static bool SurfaceNodeIndicesAreCurrent(TileSeam seam, Mesh meshA, Mesh meshB)
        {
            Vector3[] a = meshA.vertices, b = meshB.vertices;
            HashSet<int> seenA = new(), seenB = new();
            foreach (SeamNode node in seam.nodes)
            {
                static bool Matches(List<int> indices, Vector3[] vertices, Vector3 position, HashSet<int> seen)
                {
                    if (indices == null || indices.Count == 0 || !seen.Add(indices[0]))
                    {
                        return false;
                    }

                    foreach (int index in indices)
                    {
                        if (index < 0 || index >= vertices.Length || (vertices[index] - position).sqrMagnitude > 1e-8f)
                        {
                            return false;
                        }
                    }

                    return true;
                }
                if (!Matches(node.vertIndicesA, a, node.localPosA, seenA) ||
                    !Matches(node.vertIndicesB, b, node.localPosB, seenB))
                {
                    return false;
                }
            }
            return true;
        }

        public static TileSeam BuildAndRegisterSeamFromMeshes(
            DPT_GroundBrushUtility.TerrainTileContext tileA,
            DPT_GroundBrushUtility.TerrainTileContext tileB)
        {
            if (tileA.mesh == null || tileB.mesh == null)
            {
                return null;
            }

            (float size, _, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tileA.mesh);
            bool reversed = false;
            bool adjacent = DPT_CanonicalTileTopology.TryGetAdjacentEdges(tileA.transform.position, tileB.transform.position, size, tileA.transform.rotation, out TileEdge edgeA, out TileEdge edgeB);
            if (!adjacent)
            {
                adjacent = DPT_SurfaceTileManager.TryFindCrossFaceEdgeMatch(tileA.transform, tileB.transform, size, out edgeA, out edgeB, out reversed);
            }
            return adjacent
                ? BuildAndRegisterCanonicalSeam(tileA, tileB, edgeA, edgeB, reversed: reversed)
                : null;
        }

        private static void BlendSeamNodeNormals(
            SeamNode node,
            Vector3[] normsA, Vector3[] normsB,
            Matrix4x4 l2wA, Matrix4x4 w2lA,
            Matrix4x4 l2wB, Matrix4x4 w2lB)
        {
            Vector3 sumNorm = Vector3.zero;
            for (int vi = 0; vi < node.vertIndicesA.Count; vi++)
            {
                int idx = node.vertIndicesA[vi];
                if (idx < normsA.Length)
                {
                    sumNorm += l2wA.MultiplyVector(normsA[idx]);
                }
            }
            for (int vi = 0; vi < node.vertIndicesB.Count; vi++)
            {
                int idx = node.vertIndicesB[vi];
                if (idx < normsB.Length)
                {
                    sumNorm += l2wB.MultiplyVector(normsB[idx]);
                }
            }
            if (sumNorm.sqrMagnitude <= 0.0001f) return;
            Vector3 avgNorm = sumNorm.normalized;

            Vector3 localNormA = w2lA.MultiplyVector(avgNorm).normalized;
            Vector3 localNormB = w2lB.MultiplyVector(avgNorm).normalized;

            for (int i = 0; i < node.vertIndicesA.Count; i++)
            {
                int idx = node.vertIndicesA[i];
                if (idx < normsA.Length)
                {
                    if (Vector3.Dot(normsA[idx], localNormA) > 0f) normsA[idx] = localNormA;
                }
            }
            for (int i = 0; i < node.vertIndicesB.Count; i++)
            {
                int idx = node.vertIndicesB[i];
                if (idx < normsB.Length)
                {
                    if (Vector3.Dot(normsB[idx], localNormB) > 0f) normsB[idx] = localNormB;
                }
            }
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.EditorApplication.hierarchyChanged -= _boundaryCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged -= _seamVertBufferCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged -= _seamNormBufferCache.Clear;
            UnityEditor.EditorApplication.hierarchyChanged -= HandleHierarchyChangedCleanup;
            EditorSceneManager.sceneClosing -= HandleSceneClosing;
            EditorSceneManager.sceneOpened -= HandleSceneOpened;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            SceneView.duringSceneGui -= OnSceneGUI_TunnelDebugHotkey;
        }
#endif
    }

}
